-- Removes what gallery-seed.sql added for one account (links and stars cascade).
-- Variables (psql -v): user_name.
\set ON_ERROR_STOP on

SELECT id AS owner_id FROM users WHERE user_name = :'user_name' \gset

BEGIN;
DELETE FROM images WHERE owner_id = :owner_id AND original_file_name LIKE 'seed-%';
DELETE FROM tags WHERE owner_id = :owner_id AND normalized_name LIKE 'seed %';
COMMIT;
