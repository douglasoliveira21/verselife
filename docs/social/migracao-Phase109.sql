START TRANSACTION;
ALTER TABLE social.groups ADD founder_user_id uuid;

ALTER TABLE social.groups ADD rules text NOT NULL DEFAULT '';

ALTER TABLE social.group_members ADD is_favorite boolean NOT NULL DEFAULT FALSE;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261202004626_Phase109GroupsRulesFounderFavorite', '10.0.9');

COMMIT;

