START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209211758_Phase119FolderToolsGestures') THEN
    ALTER TABLE inventory.items ADD deactivated boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209211758_Phase119FolderToolsGestures') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261209211758_Phase119FolderToolsGestures', '10.0.9');
    END IF;
END $EF$;
COMMIT;


