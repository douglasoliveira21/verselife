START TRANSACTION;
ALTER TABLE social.messages ADD pinned_at timestamp with time zone;

ALTER TABLE social.groups ADD chat_locked_until timestamp with time zone;

ALTER TABLE social.groups ADD chat_mode character varying(8) NOT NULL DEFAULT 'open';

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261202103724_Phase111GroupChatModes', '10.0.9');

COMMIT;

