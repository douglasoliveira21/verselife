START TRANSACTION;
ALTER TABLE inventory.folders ADD look_id uuid;

CREATE TABLE inventory.links (
    id uuid NOT NULL,
    owner_user_id uuid NOT NULL,
    folder_id uuid,
    target_item_id uuid NOT NULL,
    name character varying(160) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    deleted_at timestamp with time zone,
    deleted_with_folder_id uuid,
    CONSTRAINT "PK_links" PRIMARY KEY (id),
    CONSTRAINT "FK_links_users_owner_user_id" FOREIGN KEY (owner_user_id) REFERENCES identity.users (id) ON DELETE CASCADE
);

CREATE INDEX "IX_folders_look_id" ON inventory.folders (look_id);

CREATE INDEX "IX_links_owner_user_id_folder_id_deleted_at" ON inventory.links (owner_user_id, folder_id, deleted_at);

CREATE INDEX "IX_links_target_item_id" ON inventory.links (target_item_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261209182103_Phase117InventoryLinks', '10.0.9');

COMMIT;

