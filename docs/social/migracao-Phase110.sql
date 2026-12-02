START TRANSACTION;
ALTER TABLE social.messages ADD delivered_at timestamp with time zone;

ALTER TABLE social.messages ADD edited_at timestamp with time zone;

ALTER TABLE social.messages ADD reply_to_message_id uuid;

CREATE TABLE social.conversation_settings (
    id uuid NOT NULL,
    owner_user_id uuid NOT NULL,
    other_user_id uuid NOT NULL,
    pinned boolean NOT NULL,
    archived boolean NOT NULL,
    muted boolean NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT "PK_conversation_settings" PRIMARY KEY (id),
    CONSTRAINT "FK_conversation_settings_users_other_user_id" FOREIGN KEY (other_user_id) REFERENCES identity.users (id) ON DELETE CASCADE,
    CONSTRAINT "FK_conversation_settings_users_owner_user_id" FOREIGN KEY (owner_user_id) REFERENCES identity.users (id) ON DELETE CASCADE
);

CREATE TABLE social.message_hides (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    message_id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL,
    CONSTRAINT "PK_message_hides" PRIMARY KEY (id),
    CONSTRAINT "FK_message_hides_users_user_id" FOREIGN KEY (user_id) REFERENCES identity.users (id) ON DELETE CASCADE
);

CREATE INDEX "IX_conversation_settings_other_user_id" ON social.conversation_settings (other_user_id);

CREATE UNIQUE INDEX "IX_conversation_settings_owner_user_id_other_user_id" ON social.conversation_settings (owner_user_id, other_user_id);

CREATE INDEX "IX_message_hides_message_id" ON social.message_hides (message_id);

CREATE UNIQUE INDEX "IX_message_hides_user_id_message_id" ON social.message_hides (user_id, message_id);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261202005522_Phase110PrivateConversations', '10.0.9');

COMMIT;

