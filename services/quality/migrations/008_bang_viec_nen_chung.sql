-- Kien truc 3.46: bang VIEC NEN dung chung, cung khuon voi bang jobs cua project-svc (shared/persistence/Jobs).
-- quality-svc hien co MOT loai viec: kind = 'review' (tinh ket qua xem lai bai theo tung cau cua mot du an,
-- dedupe_key = project_id). expires_at = ket qua con dung toi luc nao (quality.review_cache_ttl).
-- Bo chay: app/viec_nen.py — nhan viec FOR UPDATE SKIP LOCKED, thu lai co gian cach, qua jobs.lease thi lay lai,
-- het jobs.max_attempts thi failed.

CREATE TABLE IF NOT EXISTS jobs (
    id               uuid PRIMARY KEY,
    kind             varchar(30) NOT NULL,
    project_id       uuid NOT NULL,
    dedupe_key       varchar(300) NOT NULL,
    state            varchar(20) NOT NULL,
    payload          jsonb NOT NULL DEFAULT '{}'::jsonb,
    result           jsonb NULL,
    progress         integer NOT NULL DEFAULT 0,
    requested_by     uuid NULL,
    attempts         integer NOT NULL DEFAULT 0,
    next_attempt_at  timestamptz NULL,
    error            varchar(1000) NULL,
    created_at       timestamptz NOT NULL,
    started_at       timestamptz NULL,
    finished_at      timestamptz NULL,
    expires_at       timestamptz NULL,
    CONSTRAINT ck_jobs_state CHECK (state IN ('queued','processing','done','failed'))
);

-- Moi (loai, du an, khoa) chi MOT viec dang cho / dang chay: nhieu nguoi mo cung luc → mot viec.
CREATE UNIQUE INDEX IF NOT EXISTS ux_jobs_dang_chay ON jobs (kind, project_id, dedupe_key)
    WHERE state IN ('queued','processing');
CREATE INDEX IF NOT EXISTS ix_jobs_cho ON jobs (created_at) WHERE state IN ('queued','processing');
CREATE INDEX IF NOT EXISTS ix_jobs_project ON jobs (project_id, kind, created_at);

-- Chuyen viec cu: pending → queued, ready → done.
INSERT INTO jobs (id, kind, project_id, dedupe_key, state, payload, attempts, error,
                  created_at, started_at, finished_at, expires_at)
SELECT gen_random_uuid(), 'review', project_id, project_id::text,
       CASE state WHEN 'pending' THEN 'queued' WHEN 'ready' THEN 'done' ELSE 'failed' END,
       '{}'::jsonb,
       CASE WHEN state = 'pending' THEN 0 ELSE 1 END,
       left(error, 1000),
       requested_at,
       CASE WHEN state = 'pending' THEN NULL ELSE coalesce(computed_at, requested_at) END,
       CASE WHEN state = 'pending' THEN NULL ELSE coalesce(computed_at, requested_at) END,
       expires_at
FROM review_jobs;

DROP TABLE IF EXISTS review_jobs;
