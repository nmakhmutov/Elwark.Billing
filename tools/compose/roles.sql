\getenv ddl_password BILLING_DDL_PASSWORD
\getenv runtime_password BILLING_DB_PASSWORD

SELECT :'ddl_password' = :'runtime_password' AS reused_password
\gset
\if :reused_password
DO $$ BEGIN RAISE EXCEPTION 'The DDL and runtime roles require distinct passwords.'; END $$;
\endif

BEGIN;
SELECT 'CREATE ROLE billing_ddl LOGIN' WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'billing_ddl')
\gexec
SELECT 'CREATE ROLE billing_runtime LOGIN' WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'billing_runtime')
\gexec
SET LOCAL password_encryption = 'scram-sha-256';
ALTER ROLE billing_ddl PASSWORD :'ddl_password';
ALTER ROLE billing_runtime PASSWORD :'runtime_password';
ALTER DATABASE billing OWNER TO billing_ddl;
SELECT format('ALTER TABLE %s OWNER TO billing_ddl', oid::regclass)
FROM pg_class
WHERE relnamespace = 'public'::regnamespace
  AND relowner = 'billing'::regrole AND relkind = 'r'
  AND relname IN ('__EFMigrationsHistory', 'checkouts', 'offers', 'providers', 'orders',
                  'provider_events', 'outbox', 'offer_prices', 'provider_items')
\gexec
COMMIT;
