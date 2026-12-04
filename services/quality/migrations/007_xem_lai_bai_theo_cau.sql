-- Kien truc 3.45: labeler / admin xem lai bai theo TUNG CAU (giong / khac da so) sau khi cham.
-- Khong luu luc cham: lan dau co nguoi mo, API xep VIEC NEN (review_jobs) cho ca du an; worker viec_cho tinh lai
-- bang cham.cham_du_an roi giu tam ket qua tung bai (review_results) den expires_at (quality.review_cache_ttl).

-- Tham so gop luc cham (nguong tung cong cu, F1, cau tra loi mo) — tinh lai ra DUNG ket qua da cham du admin
-- doi setting sau do. NULL = du an cham truoc migration nay (dung setting hien tai).
ALTER TABLE project_gradings ADD COLUMN IF NOT EXISTS params jsonb NULL;

CREATE TABLE IF NOT EXISTS review_jobs (
    project_id    uuid PRIMARY KEY,
    state         varchar(10) NOT NULL,          -- pending | ready | failed
    requested_at  timestamptz NOT NULL,
    computed_at   timestamptz NULL,
    expires_at    timestamptz NULL,              -- ready: het han thi lan mo sau tinh lai
    error         text NULL
);
CREATE INDEX IF NOT EXISTS ix_review_jobs_pending ON review_jobs (requested_at) WHERE state = 'pending';

CREATE TABLE IF NOT EXISTS review_results (
    project_id  uuid NOT NULL,
    attempt_id  uuid NOT NULL,
    labeler_id  uuid NOT NULL,
    questions   jsonb NOT NULL,                  -- {"sampleId": "match" | "mismatch" | "skipped" | "notCounted"}
    PRIMARY KEY (project_id, attempt_id)
);

-- Bo luat "chon cung mot dap an lien tiep" (de nham, nguoi lam dung van bi nghi): ho so dang mo cua luat nay
-- khong con y nghia. Ho so da xu ly giu lai lam lich su.
DELETE FROM fraud_cases WHERE type = 'mot_nhan_lien_tuc' AND status = 'open';
