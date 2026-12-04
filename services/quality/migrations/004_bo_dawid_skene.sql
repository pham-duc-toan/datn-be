-- Kien truc 3.42: bo Dawid-Skene va chi so do tin cay (Krippendorff alpha, Fleiss kappa, STAPLE).
-- Uy tin chi con cau vang + ti le giong da so; uy tin ap dung ngay khi project-svc ghi xong project.graded,
-- khong con cho buoc DS (ds_at).
DROP TABLE IF EXISTS ds_skills;
DROP TABLE IF EXISTS project_metrics;
DROP TABLE IF EXISTS staple_skills;

ALTER TABLE reputations DROP COLUMN IF EXISTS ds_skill;

-- DROP COLUMN xoa luon hai chi muc dung ds_at (ix_project_gradings_ds, ix_project_gradings_uy_tin).
ALTER TABLE project_gradings DROP COLUMN IF EXISTS ds_at;
CREATE INDEX ix_project_gradings_uy_tin ON project_gradings (graded_at)
    WHERE graded_at IS NOT NULL AND reputation_at IS NULL;
