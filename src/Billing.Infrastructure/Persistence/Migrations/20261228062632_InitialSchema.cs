using System;
using Billing.Domain;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Billing.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228062632_InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "account_deletion_jobs",
            columns: table => new
            {
                account_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lease_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_account_deletion_jobs", x => x.account_id);
            });

        migrationBuilder.CreateTable(
            name: "account_deletion_receipts",
            columns: table => new
            {
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                account_fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_account_deletion_receipts", x => x.event_id);
            });

        migrationBuilder.CreateTable(
            name: "checkouts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<string>(type: "text", nullable: false),
                account_id = table.Column<long>(type: "bigint", nullable: false),
                idempotency_key = table.Column<string>(type: "text", nullable: true),
                sku = table.Column<string>(type: "text", nullable: false),
                country = table.Column<string>(type: "text", nullable: true),
                return_url = table.Column<string>(type: "text", nullable: true),
                price_id = table.Column<Guid>(type: "uuid", nullable: false),
                attributes = table.Column<SkuAttributes>(type: "jsonb", nullable: false),
                provider_id = table.Column<string>(type: "text", nullable: false),
                provider_item = table.Column<string>(type: "text", nullable: false),
                url = table.Column<string>(type: "text", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                provider_order_id = table.Column<string>(type: "text", nullable: true),
                declined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                currency = table.Column<string>(type: "text", nullable: false),
                amount_minor = table.Column<long>(type: "bigint", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_checkouts", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "fake_refunds",
            columns: table => new
            {
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<int>(type: "integer", nullable: false),
                checkout_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_order_id = table.Column<string>(type: "text", nullable: false),
                event_id = table.Column<string>(type: "text", nullable: false),
                currency = table.Column<string>(type: "text", nullable: false),
                amount_minor = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fake_refunds", x => new { x.order_id, x.sequence });
            });

        migrationBuilder.CreateTable(
            name: "offers",
            columns: table => new
            {
                sku = table.Column<string>(type: "text", nullable: false),
                product_id = table.Column<string>(type: "text", nullable: false),
                attributes = table.Column<SkuAttributes>(type: "jsonb", nullable: false),
                active = table.Column<bool>(type: "boolean", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_offers", x => x.sku);
            });

        migrationBuilder.CreateTable(
            name: "orders",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                checkout_id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<string>(type: "text", nullable: false),
                account_id = table.Column<long>(type: "bigint", nullable: true),
                sku = table.Column<string>(type: "text", nullable: false),
                price_id = table.Column<Guid>(type: "uuid", nullable: false),
                attributes = table.Column<SkuAttributes>(type: "jsonb", nullable: false),
                provider_id = table.Column<string>(type: "text", nullable: false),
                provider_item = table.Column<string>(type: "text", nullable: false),
                provider_order_id = table.Column<string>(type: "text", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                reversal_reason = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                purchased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reversed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                refund_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                refund_check_status = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                refund_review_reason = table.Column<int>(type: "integer", nullable: true),
                next_refund_check_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_refund_check_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                refund_check_lease = table.Column<Guid>(type: "uuid", nullable: true),
                refund_lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                currency = table.Column<string>(type: "text", nullable: false),
                amount_minor = table.Column<long>(type: "bigint", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_orders", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "provider_events",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_id = table.Column<string>(type: "text", nullable: false),
                provider_event_id = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                provider_order_id = table.Column<string>(type: "text", nullable: false),
                checkout_id = table.Column<Guid>(type: "uuid", nullable: true),
                refund_sequence = table.Column<int>(type: "integer", nullable: true),
                provider_item = table.Column<string>(type: "text", nullable: true),
                amount_minor = table.Column<long>(type: "bigint", nullable: false),
                currency = table.Column<string>(type: "text", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                review_reason = table.Column<int>(type: "integer", nullable: true),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                lease_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_provider_events", x => x.id);
                table.CheckConstraint("ck_provider_events_declined_columns", "kind <> 2 OR checkout_id IS NOT NULL");
                table.CheckConstraint("ck_provider_events_kind", "kind BETWEEN 1 AND 4");
                table.CheckConstraint("ck_provider_events_paid_columns", "kind <> 1 OR (checkout_id IS NOT NULL AND provider_item IS NOT NULL)");
            });

        migrationBuilder.CreateTable(
            name: "providers",
            columns: table => new
            {
                id = table.Column<string>(type: "text", nullable: false),
                enabled = table.Column<bool>(type: "boolean", nullable: false),
                priority = table.Column<int>(type: "integer", nullable: false),
                currencies = table.Column<string[]>(type: "text[]", nullable: false),
                secret_reference = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_providers", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "refund_check_limits",
            columns: table => new
            {
                provider_id = table.Column<string>(type: "text", nullable: false),
                available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lease = table.Column<Guid>(type: "uuid", nullable: true),
                lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_refund_check_limits", x => x.provider_id);
            });

        migrationBuilder.CreateTable(
            name: "offer_prices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sku = table.Column<string>(type: "text", nullable: false),
                country = table.Column<string>(type: "text", nullable: true),
                active = table.Column<bool>(type: "boolean", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                currency = table.Column<string>(type: "text", nullable: false),
                amount_minor = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_offer_prices", x => x.id);
                table.ForeignKey(
                    name: "fk_offer_prices_offers_sku",
                    column: x => x.sku,
                    principalTable: "offers",
                    principalColumn: "sku",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "manual_refund_attempts",
            columns: table => new
            {
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<int>(type: "integer", nullable: false),
                actor_id = table.Column<long>(type: "bigint", nullable: false),
                reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                outcome = table.Column<int>(type: "integer", nullable: false),
                resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                confirmation_id = table.Column<string>(type: "text", nullable: true),
                confirmation_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                confirmed_by = table.Column<long>(type: "bigint", nullable: true),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_manual_refund_attempts", x => new { x.order_id, x.sequence });
                table.CheckConstraint("ck_manual_refund_attempts_actor_id", "actor_id > 0");
                table.CheckConstraint("ck_manual_refund_attempts_confirmation", "(confirmation_reason IS NULL AND confirmed_by IS NULL AND confirmed_at IS NULL AND (confirmation_id IS NULL OR (outcome = 3 AND confirmation_id <> '' AND resolved_at IS NOT NULL))) OR (confirmation_id IS NOT NULL AND confirmation_id <> '' AND confirmation_reason IS NOT NULL AND confirmed_by IS NOT NULL AND confirmed_by > 0 AND confirmed_at IS NOT NULL)");
                table.CheckConstraint("ck_manual_refund_attempts_outcome", "outcome BETWEEN 1 AND 4");
                table.CheckConstraint("ck_manual_refund_attempts_sequence", "sequence > 0");
                table.ForeignKey(
                    name: "fk_manual_refund_attempts_order_order_id",
                    column: x => x.order_id,
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outbox",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<string>(type: "text", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<string>(type: "text", nullable: false),
                payload = table.Column<IBillingEventPayload>(type: "jsonb", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                lease_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox", x => x.id);
                table.ForeignKey(
                    name: "fk_outbox_orders_order_id",
                    column: x => x.order_id,
                    principalTable: "orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "provider_items",
            columns: table => new
            {
                price_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_id = table.Column<string>(type: "text", nullable: false),
                provider_item = table.Column<string>(type: "text", nullable: false),
                active = table.Column<bool>(type: "boolean", nullable: false),
                priority = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_provider_items", x => new { x.price_id, x.provider_id });
                table.ForeignKey(
                    name: "fk_provider_items_offer_prices_price_id",
                    column: x => x.price_id,
                    principalTable: "offer_prices",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_provider_items_payment_provider_provider_id",
                    column: x => x.provider_id,
                    principalTable: "providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_account_deletion_jobs_next_attempt_at_account_id",
            table: "account_deletion_jobs",
            columns: new[] { "next_attempt_at", "account_id" });

        migrationBuilder.CreateIndex(
            name: "ix_account_deletion_receipts_account_fingerprint",
            table: "account_deletion_receipts",
            column: "account_fingerprint");

        migrationBuilder.CreateIndex(
            name: "ix_account_deletion_receipts_received_at",
            table: "account_deletion_receipts",
            column: "received_at");

        migrationBuilder.CreateIndex(
            name: "ix_checkouts_account_id",
            table: "checkouts",
            column: "account_id");

        migrationBuilder.CreateIndex(
            name: "ix_checkouts_expires_at",
            table: "checkouts",
            column: "expires_at",
            filter: "url IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_checkouts_product_id_account_id_idempotency_key",
            table: "checkouts",
            columns: new[] { "product_id", "account_id", "idempotency_key" },
            unique: true,
            filter: "superseded_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_checkouts_provider_id_provider_order_id",
            table: "checkouts",
            columns: new[] { "provider_id", "provider_order_id" },
            unique: true,
            filter: "provider_order_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_manual_refund_attempts_confirmation_id",
            table: "manual_refund_attempts",
            column: "confirmation_id",
            filter: "confirmation_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_offer_prices_sku_country",
            table: "offer_prices",
            columns: new[] { "sku", "country" },
            unique: true,
            filter: "active")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_offers_product_id_active_sku",
            table: "offers",
            columns: new[] { "product_id", "active", "sku" });

        migrationBuilder.CreateIndex(
            name: "ix_orders_account_id_purchased_at_id",
            table: "orders",
            columns: new[] { "account_id", "purchased_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_orders_checkout_id",
            table: "orders",
            column: "checkout_id");

        migrationBuilder.CreateIndex(
            name: "ix_orders_provider_id_next_refund_check_at_id",
            table: "orders",
            columns: new[] { "provider_id", "next_refund_check_at", "id" },
            filter: "next_refund_check_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_orders_provider_id_provider_order_id",
            table: "orders",
            columns: new[] { "provider_id", "provider_order_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_orders_refund_check_status_refund_requested_at_id",
            table: "orders",
            columns: new[] { "refund_check_status", "refund_requested_at", "id" },
            filter: "refund_check_status <> 0");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_order_id_event_type",
            table: "outbox",
            columns: new[] { "order_id", "event_type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_order_id_sequence",
            table: "outbox",
            columns: new[] { "order_id", "sequence" });

        migrationBuilder.CreateIndex(
            name: "ix_outbox_product_id_next_attempt_at_sequence",
            table: "outbox",
            columns: new[] { "product_id", "next_attempt_at", "sequence" });

        migrationBuilder.CreateIndex(
            name: "ix_provider_events_checkout_id",
            table: "provider_events",
            column: "checkout_id");

        migrationBuilder.CreateIndex(
            name: "ix_provider_events_next_attempt_at_id",
            table: "provider_events",
            columns: new[] { "next_attempt_at", "id" },
            filter: "next_attempt_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_provider_events_provider_id_provider_event_id",
            table: "provider_events",
            columns: new[] { "provider_id", "provider_event_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_provider_events_provider_id_provider_order_id",
            table: "provider_events",
            columns: new[] { "provider_id", "provider_order_id" });

        migrationBuilder.CreateIndex(
            name: "ix_provider_events_received_at_id",
            table: "provider_events",
            columns: new[] { "received_at", "id" },
            filter: "status = 3");

        migrationBuilder.CreateIndex(
            name: "ix_provider_items_provider_id_provider_item",
            table: "provider_items",
            columns: new[] { "provider_id", "provider_item" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "account_deletion_jobs");

        migrationBuilder.DropTable(
            name: "account_deletion_receipts");

        migrationBuilder.DropTable(
            name: "checkouts");

        migrationBuilder.DropTable(
            name: "fake_refunds");

        migrationBuilder.DropTable(
            name: "manual_refund_attempts");

        migrationBuilder.DropTable(
            name: "outbox");

        migrationBuilder.DropTable(
            name: "provider_events");

        migrationBuilder.DropTable(
            name: "provider_items");

        migrationBuilder.DropTable(
            name: "refund_check_limits");

        migrationBuilder.DropTable(
            name: "orders");

        migrationBuilder.DropTable(
            name: "offer_prices");

        migrationBuilder.DropTable(
            name: "providers");

        migrationBuilder.DropTable(
            name: "offers");
    }
}
