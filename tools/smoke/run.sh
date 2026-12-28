#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/../.."
umask 077
BILLING_SMOKE_DIR=$(mktemp -d)
export BILLING_SMOKE_DIR
project="billing-smoke-$(openssl rand -hex 8)"
export BILLING_DDL_PASSWORD BILLING_DB_PASSWORD BILLING_WORKER_CLIENT_SECRET BILLING_FAKE_WEBHOOK_SECRET
BILLING_DDL_PASSWORD=$(openssl rand -hex 32)
BILLING_DB_PASSWORD=$(openssl rand -hex 32)
BILLING_WORKER_CLIENT_SECRET=$(openssl rand -hex 32)
BILLING_FAKE_WEBHOOK_SECRET=$(openssl rand -hex 32)

compose() {
    timeout 600 docker compose -p "$project" -f docker-compose.yml -f tools/smoke/compose.yml "$@"
}
cleanup() {
    compose down --volumes --remove-orphans --rmi local
    for target in api cli; do
        if docker image inspect "$project-$target:local" > /dev/null 2>&1; then
            docker image rm "$project-$target:local" >/dev/null
        fi
    done
    rm -rf "$BILLING_SMOKE_DIR"
}
trap cleanup EXIT
openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:secp384r1 -nodes -days 1 \
    -subj '/CN=issuer' -addext 'subjectAltName=DNS:issuer' \
    -keyout "$BILLING_SMOKE_DIR/issuer.key" -out "$BILLING_SMOKE_DIR/issuer.crt" >/dev/null 2>&1
chmod 644 "$BILLING_SMOKE_DIR/issuer.crt"

compose build migrate api worker
compose up -d --wait --wait-timeout 120 api
psql() {
    compose exec -T postgres psql -X -v ON_ERROR_STOP=1 -At -U billing -d billing "$@"
}
psql < tools/smoke/seed.sql
marker="FROM checkouts WHERE id = '00000000-0000-7000-8000-000000000001'"
[[ $(psql -c "SELECT url IS NOT NULL $marker") == t ]]
settled="NOT EXISTS (SELECT FROM account_deletion_jobs WHERE account_id = 2)
    AND NOT EXISTS (SELECT FROM checkouts WHERE account_id = 2)"
[[ $(psql -c "SELECT $settled") == f ]]
refunded="EXISTS (SELECT FROM orders WHERE id = '00000000-0000-7000-8000-000000000003'
    AND status = 4 AND refund_check_status = 0)
    AND (SELECT count(*) FROM manual_refund_attempts WHERE order_id = '00000000-0000-7000-8000-000000000003'
        AND outcome = 4) = 1
    AND (SELECT count(*) FROM fake_refunds WHERE order_id = '00000000-0000-7000-8000-000000000003') = 1
    AND (SELECT count(*) FROM outbox WHERE order_id = '00000000-0000-7000-8000-000000000003'
        AND event_type = 'purchase_reversed') = 1"
[[ $(psql -c "SELECT $refunded") == f ]]
compose up -d --wait --wait-timeout 120 worker
for ((attempt=0; attempt<30; attempt++)); do
    if [[ $(psql -c "SELECT url IS NULL AND $settled AND $refunded $marker") == t ]]; then
        echo 'Worker → Api: cleared the expired URL, settled the account deletion and reconciled the refund.'
        exit 0
    fi
    sleep 1
done
echo 'The expired URL, account deletion or refund is still pending.' >&2
exit 1
