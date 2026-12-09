-- Kien truc 3.56: trang tong quan admin hoi so lieu THANG tu service chu qua gRPC StatsSource (thay bang dem
-- stats_daily cua admin). quality dem ho so gian lan DA XAC NHAN theo ngay xu ly (gio Viet Nam) — quet khoang index.

CREATE INDEX IF NOT EXISTS ix_fraud_cases_da_xac_nhan ON fraud_cases (resolved_at) WHERE status = 'confirmed';
