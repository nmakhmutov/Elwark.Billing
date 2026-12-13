using System;
using Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Billing.Infrastructure.Migrations;

[DbContext(typeof(BillingDbContext))]
[Migration("20261212194047_InitialSchema")]
partial class _20261212194047_InitialSchema
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Billing.Infrastructure.Persistence.CheckoutRow", b =>
            {
                b.Property<Guid>("Id")
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<long>("AccountId")
                    .HasColumnType("bigint")
                    .HasColumnName("account_id");

                b.Property<long>("AmountMinor")
                    .HasColumnType("bigint")
                    .HasColumnName("amount_minor");

                b.Property<string>("Attributes")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("attributes");

                b.Property<DateTimeOffset>("CreatedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("created_at");

                b.Property<string>("Currency")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("currency");

                b.Property<DateTimeOffset>("ExpiresAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("expires_at");

                b.Property<string>("IdempotencyKey")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("idempotency_key");

                b.Property<Guid>("PriceId")
                    .HasColumnType("uuid")
                    .HasColumnName("price_id");

                b.Property<string>("ProductId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("product_id");

                b.Property<string>("ProviderId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_id");

                b.Property<string>("ProviderItem")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_item");

                b.Property<string>("ReturnUrl")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("return_url");

                b.Property<string>("Sku")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("sku");

                b.Property<int>("Status")
                    .HasColumnType("integer")
                    .HasColumnName("status");

                b.Property<DateTimeOffset?>("SupersededAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("superseded_at");

                b.Property<DateTimeOffset>("UpdatedAt")
                    .IsConcurrencyToken()
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("updated_at");

                b.Property<string>("Url")
                    .HasColumnType("text")
                    .HasColumnName("url");

                b.HasKey("Id")
                    .HasName("pk_checkouts");

                b.HasIndex("ExpiresAt")
                    .HasDatabaseName("ix_checkouts_expires_at")
                    .HasFilter("url IS NOT NULL");

                b.HasIndex("ProductId", "AccountId", "IdempotencyKey")
                    .IsUnique()
                    .HasDatabaseName("ix_checkouts_product_id_account_id_idempotency_key")
                    .HasFilter("superseded_at IS NULL");

                b.ToTable("checkouts");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OfferPriceRow", b =>
            {
                b.Property<Guid>("Id")
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<bool>("Active")
                    .HasColumnType("boolean")
                    .HasColumnName("active");

                b.Property<long>("AmountMinor")
                    .HasColumnType("bigint")
                    .HasColumnName("amount_minor");

                b.Property<string>("Country")
                    .HasColumnType("text")
                    .HasColumnName("country");

                b.Property<string>("Currency")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("currency");

                b.Property<string>("Sku")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("sku");

                b.Property<DateTimeOffset>("UpdatedAt")
                    .IsConcurrencyToken()
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("updated_at");

                b.HasKey("Id")
                    .HasName("pk_offer_prices");

                var index = b.HasIndex("Sku", "Currency", "Country")
                    .IsUnique()
                    .HasDatabaseName("ix_offer_prices_sku_currency_country");

                NpgsqlIndexBuilderExtensions.AreNullsDistinct(index, false);

                b.ToTable("offer_prices");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OfferRow", b =>
            {
                b.Property<string>("Sku")
                    .HasColumnType("text")
                    .HasColumnName("sku");

                b.Property<bool>("Active")
                    .HasColumnType("boolean")
                    .HasColumnName("active");

                b.Property<string>("Attributes")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("attributes");

                b.Property<string>("ProductId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("product_id");

                b.Property<DateTimeOffset>("UpdatedAt")
                    .IsConcurrencyToken()
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("updated_at");

                b.HasKey("Sku")
                    .HasName("pk_offers");

                b.HasIndex("ProductId", "Active", "Sku")
                    .HasDatabaseName("ix_offers_product_id_active_sku");

                b.ToTable("offers");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OrderRow", b =>
            {
                b.Property<Guid>("Id")
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<long>("AccountId")
                    .HasColumnType("bigint")
                    .HasColumnName("account_id");

                b.Property<long>("AmountMinor")
                    .HasColumnType("bigint")
                    .HasColumnName("amount_minor");

                b.Property<string>("Attributes")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("attributes");

                b.Property<Guid?>("CheckoutId")
                    .HasColumnType("uuid")
                    .HasColumnName("checkout_id");

                b.Property<DateTimeOffset>("CreatedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("created_at");

                b.Property<string>("Currency")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("currency");

                b.Property<Guid>("PriceId")
                    .HasColumnType("uuid")
                    .HasColumnName("price_id");

                b.Property<string>("ProductId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("product_id");

                b.Property<string>("ProviderId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_id");

                b.Property<string>("ProviderItem")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_item");

                b.Property<string>("ProviderOrderId")
                    .HasColumnType("text")
                    .HasColumnName("provider_order_id");

                b.Property<DateTimeOffset?>("PurchasedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("purchased_at");

                b.Property<string>("ReceiptUrl")
                    .HasColumnType("text")
                    .HasColumnName("receipt_url");

                b.Property<DateTimeOffset?>("ReversedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("reversed_at");

                b.Property<string>("Sku")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("sku");

                b.Property<int>("Status")
                    .HasColumnType("integer")
                    .HasColumnName("status");

                b.Property<DateTimeOffset>("UpdatedAt")
                    .IsConcurrencyToken()
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("updated_at");

                b.HasKey("Id")
                    .HasName("pk_orders");

                b.HasIndex("CheckoutId")
                    .HasDatabaseName("ix_orders_checkout_id");

                b.HasIndex("ProviderId", "ProviderOrderId")
                    .IsUnique()
                    .HasDatabaseName("ix_orders_provider_id_provider_order_id");

                b.HasIndex("AccountId", "PurchasedAt", "Id")
                    .HasDatabaseName("ix_orders_account_id_purchased_at_id");

                b.ToTable("orders");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OutboxRow", b =>
            {
                b.Property<Guid>("Id")
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<int>("Attempts")
                    .HasColumnType("integer")
                    .HasColumnName("attempts");

                b.Property<string>("EventType")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("event_type");

                b.Property<DateTimeOffset>("NextAttemptAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("next_attempt_at");

                b.Property<DateTimeOffset>("OccurredAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("occurred_at");

                b.Property<Guid>("OrderId")
                    .HasColumnType("uuid")
                    .HasColumnName("order_id");

                b.Property<string>("Payload")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("payload");

                b.Property<string>("ProductId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("product_id");

                b.HasKey("Id")
                    .HasName("pk_outbox");

                b.HasIndex("OrderId")
                    .HasDatabaseName("ix_outbox_order_id");

                b.HasIndex("NextAttemptAt", "Id")
                    .HasDatabaseName("ix_outbox_next_attempt_at_id");

                b.ToTable("outbox");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.ProviderEventRow", b =>
            {
                b.Property<Guid>("Id")
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<int>("Attempts")
                    .HasColumnType("integer")
                    .HasColumnName("attempts");

                b.Property<DateTimeOffset?>("NextAttemptAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("next_attempt_at");

                b.Property<Guid>("OrderId")
                    .HasColumnType("uuid")
                    .HasColumnName("order_id");

                b.Property<string>("Payload")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("payload");

                b.Property<string>("ProviderEventId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_event_id");

                b.Property<string>("ProviderId")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_id");

                b.Property<DateTimeOffset>("ReceivedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("received_at");

                b.Property<int>("Status")
                    .HasColumnType("integer")
                    .HasColumnName("status");

                b.HasKey("Id")
                    .HasName("pk_provider_events");

                b.HasIndex("OrderId")
                    .HasDatabaseName("ix_provider_events_order_id");

                b.HasIndex("NextAttemptAt", "Id")
                    .HasDatabaseName("ix_provider_events_next_attempt_at_id")
                    .HasFilter("next_attempt_at IS NOT NULL");

                b.HasIndex("ProviderId", "ProviderEventId")
                    .IsUnique()
                    .HasDatabaseName("ix_provider_events_provider_id_provider_event_id");

                b.ToTable("provider_events");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.ProviderItemRow", b =>
            {
                b.Property<Guid>("PriceId")
                    .HasColumnType("uuid")
                    .HasColumnName("price_id");

                b.Property<string>("ProviderId")
                    .HasColumnType("text")
                    .HasColumnName("provider_id");

                b.Property<bool>("Active")
                    .HasColumnType("boolean")
                    .HasColumnName("active");

                b.Property<int>("Priority")
                    .HasColumnType("integer")
                    .HasColumnName("priority");

                b.Property<string>("ProviderItem")
                    .IsRequired()
                    .HasColumnType("text")
                    .HasColumnName("provider_item");

                b.HasKey("PriceId", "ProviderId")
                    .HasName("pk_provider_items");

                b.HasIndex("ProviderId", "ProviderItem")
                    .HasDatabaseName("ix_provider_items_provider_id_provider_item");

                b.ToTable("provider_items");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.ProviderRow", b =>
            {
                b.Property<string>("Id")
                    .HasColumnType("text")
                    .HasColumnName("id");

                b.Property<string[]>("Currencies")
                    .IsRequired()
                    .HasColumnType("text[]")
                    .HasColumnName("currencies");

                b.Property<bool>("Enabled")
                    .HasColumnType("boolean")
                    .HasColumnName("enabled");

                b.Property<int>("Priority")
                    .HasColumnType("integer")
                    .HasColumnName("priority");

                b.Property<string>("SecretReference")
                    .HasColumnType("text")
                    .HasColumnName("secret_reference");

                b.Property<DateTimeOffset>("UpdatedAt")
                    .IsConcurrencyToken()
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("updated_at");

                b.HasKey("Id")
                    .HasName("pk_providers");

                b.ToTable("providers");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OfferPriceRow", b =>
            {
                b.HasOne("Billing.Infrastructure.Persistence.OfferRow", null)
                    .WithMany()
                    .HasForeignKey("Sku")
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired()
                    .HasConstraintName("fk_offer_prices_offers_sku");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OrderRow", b =>
            {
                b.HasOne("Billing.Infrastructure.Persistence.CheckoutRow", null)
                    .WithMany()
                    .HasForeignKey("CheckoutId")
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("fk_orders_checkouts_checkout_id");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.OutboxRow", b =>
            {
                b.HasOne("Billing.Infrastructure.Persistence.OrderRow", null)
                    .WithMany()
                    .HasForeignKey("OrderId")
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired()
                    .HasConstraintName("fk_outbox_orders_order_id");
            });

        modelBuilder.Entity("Billing.Infrastructure.Persistence.ProviderItemRow", b =>
            {
                b.HasOne("Billing.Infrastructure.Persistence.OfferPriceRow", null)
                    .WithMany()
                    .HasForeignKey("PriceId")
                    .OnDelete(DeleteBehavior.Cascade)
                    .IsRequired()
                    .HasConstraintName("fk_provider_items_offer_prices_price_id");

                b.HasOne("Billing.Infrastructure.Persistence.ProviderRow", null)
                    .WithMany()
                    .HasForeignKey("ProviderId")
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired()
                    .HasConstraintName("fk_provider_items_providers_provider_id");
            });
#pragma warning restore 612, 618
    }
}
