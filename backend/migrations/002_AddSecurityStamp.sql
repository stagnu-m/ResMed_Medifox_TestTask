BEGIN TRANSACTION;
ALTER TABLE "Users" ADD "SecurityStamp" TEXT NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

UPDATE "Users"
SET "SecurityStamp" = lower(
    hex(randomblob(4)) || '-' ||
    hex(randomblob(2)) || '-4' ||
    substr(hex(randomblob(2)), 2) || '-' ||
    substr('89ab', abs(random()) % 4 + 1, 1) ||
    substr(hex(randomblob(2)), 2) || '-' ||
    hex(randomblob(6))
)
WHERE "SecurityStamp" = '00000000-0000-0000-0000-000000000000';

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261221154925_AddSecurityStamp', '10.0.16');

COMMIT;

