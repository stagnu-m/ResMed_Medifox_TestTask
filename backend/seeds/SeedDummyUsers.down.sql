-- Rollback script for backend/seeds/SeedDummyUsers.sql
-- Removes only the 50 opt-in @demo.medifox.local dummy users while preserving seeded demo/real accounts.

BEGIN TRANSACTION;

DELETE FROM "Users"
WHERE "Email" LIKE '%@demo.medifox.local';

COMMIT;
