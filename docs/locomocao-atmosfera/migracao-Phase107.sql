START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    CREATE TABLE social.follows (
        id uuid NOT NULL,
        user_id uuid NOT NULL,
        followed_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_follows" PRIMARY KEY (id),
        CONSTRAINT "FK_follows_users_followed_user_id" FOREIGN KEY (followed_user_id) REFERENCES identity.users (id) ON DELETE CASCADE,
        CONSTRAINT "FK_follows_users_user_id" FOREIGN KEY (user_id) REFERENCES identity.users (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    CREATE TABLE social.mutes (
        id uuid NOT NULL,
        user_id uuid NOT NULL,
        muted_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_mutes" PRIMARY KEY (id),
        CONSTRAINT "FK_mutes_users_muted_user_id" FOREIGN KEY (muted_user_id) REFERENCES identity.users (id) ON DELETE CASCADE,
        CONSTRAINT "FK_mutes_users_user_id" FOREIGN KEY (user_id) REFERENCES identity.users (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    CREATE INDEX "IX_follows_followed_user_id" ON social.follows (followed_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    CREATE UNIQUE INDEX "IX_follows_user_id_followed_user_id" ON social.follows (user_id, followed_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    CREATE INDEX "IX_mutes_muted_user_id" ON social.mutes (muted_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    CREATE UNIQUE INDEX "IX_mutes_user_id_muted_user_id" ON social.mutes (user_id, muted_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201000630_Phase107SocialMuteFollow') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261201000630_Phase107SocialMuteFollow', '10.0.9');
    END IF;
END $EF$;
COMMIT;

