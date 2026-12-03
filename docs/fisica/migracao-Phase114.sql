START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261203000105_Phase114AssetCollision') THEN
    ALTER TABLE inventory.assets ADD collision_json jsonb;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261203000105_Phase114AssetCollision') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261203000105_Phase114AssetCollision', '10.0.9');
    END IF;
END $EF$;
COMMIT;

