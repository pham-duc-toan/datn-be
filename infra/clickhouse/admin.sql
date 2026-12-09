-- ClickHouse database "admin" DO admin-svc SO HUU (kien truc 3.57). Chay boi ch-init moi lan up (IF NOT EXISTS).
--
-- CHI THEM, KHONG SUA / XOA: ClickHouse khong co trigger, nen bat bien duoc dam bao bang QUYEN — user admin_ch cua
-- admin-svc chi co SELECT + INSERT tren hai bang nay (ch-init cap). Bang do ch-init tao, admin-svc khong tao / doi /
-- xoa duoc bang, khong chay duoc ALTER ... UPDATE / DELETE, TRUNCATE, DROP PARTITION. Bang ghi nham (vd hai lan tong hop
-- cung mot ngay) khong sua de: doc lay dong ghi DAU TIEN cua moi ngay / moi id.

CREATE DATABASE IF NOT EXISTS admin;

-- Lich su request: MOT dong = MOT lan trao doi (client → he thong, hoac he thong → ben thu ba).
--   Cot loc (co chi muc): id, time, direction, user_id, correlation_id, status.
--   request / response: JSON nguyen van tu service ghi (header dang cap [ten, gia tri], body chu nguyen van, body file
--   chi size + sha256) — CHECK isValidJSON tu choi dong hong ngay luc ghi.
-- Giu 30 ngay: TTL xoa CA PHAN (ttl_only_drop_parts) khi moi dong trong phan da qua han — ClickHouse tu lam, admin-svc
-- khong can (va khong co) quyen xoa. Doi so ngay giu la viec van hanh: ALTER TABLE admin.request_log MODIFY TTL ...
-- bang tai khoan quan tri ClickHouse.
CREATE TABLE IF NOT EXISTS admin.request_log
(
    id              UUID,
    time            DateTime64(3, 'UTC'),
    direction       LowCardinality(String),
    user_id         String,
    correlation_id  String,
    status          Int32,
    request         String CODEC(ZSTD(3)),
    response        String CODEC(ZSTD(3)),
    INDEX ix_id id TYPE bloom_filter(0.01) GRANULARITY 4,
    INDEX ix_correlation correlation_id TYPE bloom_filter(0.01) GRANULARITY 4,
    INDEX ix_user user_id TYPE bloom_filter(0.01) GRANULARITY 4,
    CONSTRAINT request_la_json CHECK isValidJSON(request),
    CONSTRAINT response_la_json CHECK isValidJSON(response)
)
ENGINE = MergeTree
PARTITION BY toYYYYMMDD(time, 'Asia/Ho_Chi_Minh')
ORDER BY (time, id)
TTL toDateTime(time) + INTERVAL 30 DAY
SETTINGS ttl_only_drop_parts = 1, non_replicated_deduplication_window = 1000;

-- Thong ke ngay (trang tong quan admin): MOT dong = MOT ngay (gio Viet Nam) DA QUA, ghi mot lan khi du bon nguon
-- (identity, project, ledger, quality) tra loi cho ngay do; so lieu dong bang tai luc tong hop.
CREATE TABLE IF NOT EXISTS admin.thong_ke_ngay
(
    ngay                   Date,
    new_users              Int64,
    identities_verified    Int64,
    accounts_blocked       Int64,
    projects_published     Int64,
    projects_graded        Int64,
    projects_completed     Int64,
    attempts_submitted     Int64,
    appeals_opened         Int64,
    deposits_vnd           Int64,
    withdrawals_vnd        Int64,
    labeler_payouts_vnd    Int64,
    fraud_cases_confirmed  Int64,
    tong_hop_luc           DateTime64(3, 'UTC'),
    -- "job" (00:00 tu dong) | id admin bam "Tong hop ngay".
    tong_hop_boi           String,
    -- Moi lan tong hop mot ma (cac ngay ghi cung lo co cung ma).
    lan_tong_hop           UUID
)
ENGINE = MergeTree
PARTITION BY toYYYYMM(ngay)
ORDER BY ngay
SETTINGS non_replicated_deduplication_window = 1000;
