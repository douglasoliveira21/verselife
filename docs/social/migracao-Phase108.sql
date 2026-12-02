START TRANSACTION;
CREATE TABLE social.friend_settings (
    id uuid NOT NULL,
    owner_user_id uuid NOT NULL,
    friend_user_id uuid NOT NULL,
    favorite boolean NOT NULL,
    category character varying(40) NOT NULL,
    mute_notifications boolean NOT NULL,
    grants integer NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT "PK_friend_settings" PRIMARY KEY (id),
    CONSTRAINT "FK_friend_settings_users_friend_user_id" FOREIGN KEY (friend_user_id) REFERENCES identity.users (id) ON DELETE CASCADE,
    CONSTRAINT "FK_friend_settings_users_owner_user_id" FOREIGN KEY (owner_user_id) REFERENCES identity.users (id) ON DELETE CASCADE
);

CREATE INDEX "IX_friend_settings_friend_user_id" ON social.friend_settings (friend_user_id);

CREATE INDEX "IX_friend_settings_owner_user_id_category" ON social.friend_settings (owner_user_id, category);

CREATE UNIQUE INDEX "IX_friend_settings_owner_user_id_friend_user_id" ON social.friend_settings (owner_user_id, friend_user_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261202002749_Phase108SocialFriendSettings', '10.0.9');

COMMIT;

