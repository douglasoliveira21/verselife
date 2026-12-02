START TRANSACTION;
ALTER TABLE social.reports ADD category character varying(16) NOT NULL DEFAULT 'other';

ALTER TABLE social.reports ADD message_snapshot character varying(2000) NOT NULL DEFAULT '';

CREATE TABLE social.notices (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    type character varying(32) NOT NULL,
    title character varying(120) NOT NULL,
    body character varying(300) NOT NULL,
    from_user_id uuid,
    created_at timestamp with time zone NOT NULL,
    read_at timestamp with time zone,
    CONSTRAINT "PK_notices" PRIMARY KEY (id),
    CONSTRAINT "FK_notices_users_user_id" FOREIGN KEY (user_id) REFERENCES identity.users (id) ON DELETE CASCADE
);

CREATE INDEX "IX_notices_user_id_created_at" ON social.notices (user_id, created_at);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261202105058_Phase112SocialNoticesAndReports', '10.0.9');

COMMIT;

