START TRANSACTION;
ALTER TABLE inventory.folders ADD system_type character varying(24);

CREATE UNIQUE INDEX "IX_folders_owner_user_id_system_type" ON inventory.folders (owner_user_id, system_type) WHERE system_type IS NOT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261202115829_Phase113SystemFolders', '10.0.9');

COMMIT;

