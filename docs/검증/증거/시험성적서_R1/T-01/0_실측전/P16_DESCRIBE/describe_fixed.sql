SET SESSION TRANSACTION READ ONLY;
START TRANSACTION READ ONLY;
-- R1 T-01 P16 DESCRIBE (#13) fixed text. Read-only: information_schema / SHOW / @@vars / CURRENT_USER only. No row reads from business tables.
-- 1. server version
SELECT @@version AS version, @@version_comment AS version_comment;
-- 2. connection charset / collation
SELECT @@character_set_client AS cs_client, @@character_set_connection AS cs_connection, @@character_set_results AS cs_results, @@collation_connection AS coll_connection;
-- 3. current database (no default DB given on the command line) / database-level charset
SELECT DATABASE() AS current_db, @@character_set_database AS cs_database, @@collation_database AS coll_database;
-- 4. account / session read-only state
SELECT CURRENT_USER() AS current_user_name, @@session.transaction_read_only AS session_tx_read_only;
-- 5. grants of the current account
SHOW GRANTS;
-- 6. schemas (system schemas excluded)
SELECT SCHEMA_NAME, DEFAULT_CHARACTER_SET_NAME, DEFAULT_COLLATION_NAME
  FROM information_schema.SCHEMATA
 WHERE SCHEMA_NAME NOT IN ('information_schema','mysql','performance_schema','sys')
 ORDER BY SCHEMA_NAME;
-- 7. the four tables, in any schema
SELECT TABLE_SCHEMA, TABLE_NAME, ENGINE, TABLE_COLLATION
  FROM information_schema.TABLES
 WHERE TABLE_NAME IN ('landing_signups','tenants','bo_email_send_history','serial_verify_attempts')
 ORDER BY TABLE_SCHEMA, TABLE_NAME;
-- 8. columns of the four tables, in any schema
SELECT TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION, COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE,
       COLUMN_DEFAULT, QUOTE(COLUMN_DEFAULT) AS default_quoted, CHARACTER_SET_NAME, COLLATION_NAME
  FROM information_schema.COLUMNS
 WHERE TABLE_NAME IN ('landing_signups','tenants','bo_email_send_history','serial_verify_attempts')
 ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION;
-- 9. session read-only state at end
SELECT @@session.transaction_read_only AS session_tx_read_only_end;
ROLLBACK;
