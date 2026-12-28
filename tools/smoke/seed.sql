INSERT INTO checkouts (
    id, product_id, account_id, idempotency_key, sku, return_url, price_id, attributes,
    provider_id, provider_item, url, status, created_at, expires_at, updated_at, currency, amount_minor
)
SELECT
    '00000000-0000-7000-8000-000000000001', o.product_id, 1, 'smoke', o.sku, 'https://example.test/return',
    p.id, o.attributes, i.provider_id, i.provider_item, 'https://example.test/expired', 1,
    now() - interval '2 hours', now() - interval '1 hour', now() - interval '2 hours', p.currency, p.amount_minor
FROM offers o
JOIN offer_prices p ON p.sku = o.sku
JOIN provider_items i ON i.price_id = p.id
WHERE o.sku = 'folio.pro.v1.seats-2';

INSERT INTO checkouts (
    id, product_id, account_id, idempotency_key, sku, return_url, price_id, attributes,
    provider_id, provider_item, url, status, created_at, expires_at, updated_at, currency, amount_minor
)
SELECT '00000000-0000-7000-8000-000000000002', product_id, 2, 'delete-smoke', sku, return_url, price_id,
    attributes, provider_id, provider_item, 'https://example.test/active', 1, now(), now() + interval '1 hour',
    now(), currency, amount_minor
FROM checkouts WHERE id = '00000000-0000-7000-8000-000000000001';

INSERT INTO account_deletion_jobs (account_id, created_at, next_attempt_at) VALUES (2, now(), now());

INSERT INTO checkouts (
    id, product_id, account_id, idempotency_key, sku, return_url, price_id, attributes,
    provider_id, provider_item, provider_order_id, status, created_at, expires_at, updated_at, currency, amount_minor
)
SELECT '00000000-0000-7000-8000-000000000004', product_id, 3, 'refund-smoke', sku, return_url, price_id,
    attributes, provider_id, provider_item, 'smoke-refund-payment', 2,
    now() - interval '3 hours', now() - interval '2 hours', now() - interval '2 hours', currency, amount_minor
FROM checkouts WHERE id = '00000000-0000-7000-8000-000000000001';

INSERT INTO orders (
    id, checkout_id, product_id, account_id, sku, price_id, attributes, provider_id, provider_item,
    provider_order_id, status, created_at, purchased_at, updated_at, currency, amount_minor,
    refund_requested_at, refund_check_status, next_refund_check_at
)
SELECT '00000000-0000-7000-8000-000000000003', id, product_id, account_id, sku, price_id, attributes,
    provider_id, provider_item, 'smoke-refund-payment', 2, now() - interval '2 hours',
    now() - interval '2 hours', now() - interval '2 minutes', currency, amount_minor,
    now() - interval '2 minutes', 1, now() - interval '1 minute'
FROM checkouts WHERE id = '00000000-0000-7000-8000-000000000004';

INSERT INTO manual_refund_attempts (order_id, sequence, actor_id, reason, requested_at, outcome)
SELECT id, 1, 1, 'Smoke refund', refund_requested_at, 1
FROM orders WHERE id = '00000000-0000-7000-8000-000000000003';

INSERT INTO fake_refunds (order_id, sequence, checkout_id, provider_order_id, currency, amount_minor, event_id)
SELECT id, 1, checkout_id, provider_order_id, currency, amount_minor, 'smoke-refund-confirmed'
FROM orders WHERE id = '00000000-0000-7000-8000-000000000003';
