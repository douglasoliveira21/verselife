START TRANSACTION;
ALTER TABLE inventory.items ADD received_at timestamp with time zone;

ALTER TABLE inventory.items ADD received_from_user_id uuid;

ALTER TABLE inventory.item_offers ADD batch_id uuid;

ALTER TABLE inventory.item_offers ADD folder_path character varying(400);

CREATE INDEX "IX_items_owner_user_id_received_at" ON inventory.items (owner_user_id, received_at);

CREATE INDEX "IX_item_offers_batch_id" ON inventory.item_offers (batch_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261209173226_Phase116InventoryReceived', '10.0.9');

COMMIT;

