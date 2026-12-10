START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210135240_Phase120Library') THEN
    CREATE TABLE inventory.library_entries (
        id uuid NOT NULL,
        folder_id uuid,
        asset_id uuid NOT NULL,
        name character varying(160) NOT NULL,
        owner_rights integer NOT NULL,
        next_owner_rights integer NOT NULL,
        added_by_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        deleted_at timestamp with time zone,
        CONSTRAINT "PK_library_entries" PRIMARY KEY (id),
        CONSTRAINT "FK_library_entries_assets_asset_id" FOREIGN KEY (asset_id) REFERENCES inventory.assets (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210135240_Phase120Library') THEN
    CREATE TABLE inventory.library_folders (
        id uuid NOT NULL,
        parent_id uuid,
        name character varying(160) NOT NULL,
        created_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        deleted_at timestamp with time zone,
        CONSTRAINT "PK_library_folders" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210135240_Phase120Library') THEN
    CREATE INDEX "IX_library_entries_asset_id" ON inventory.library_entries (asset_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210135240_Phase120Library') THEN
    CREATE INDEX "IX_library_entries_folder_id_deleted_at" ON inventory.library_entries (folder_id, deleted_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210135240_Phase120Library') THEN
    CREATE INDEX "IX_library_folders_parent_id_deleted_at" ON inventory.library_folders (parent_id, deleted_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210135240_Phase120Library') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210135240_Phase120Library', '10.0.9');
    END IF;
END $EF$;
COMMIT;

