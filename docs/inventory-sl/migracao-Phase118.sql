START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209193020_Phase118BodyLayers') THEN
    ALTER TABLE identity.avatar_appearances ADD body_layers_json jsonb NOT NULL DEFAULT '[]';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209193020_Phase118BodyLayers') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261209193020_Phase118BodyLayers', '10.0.9');
    END IF;
END $EF$;
COMMIT;


