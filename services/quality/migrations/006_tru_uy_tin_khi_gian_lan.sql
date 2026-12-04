-- Kien truc 3.44: admin xac nhan gian lan co the TRU UY TIN (so diem tu nhap) cho tung nguoi trong ho so.
-- Ghi lai de xem lai: [{"userId", "points", "before", "after"}] (diem cong bo truoc / sau). NULL = khong tru.
ALTER TABLE fraud_cases ADD COLUMN IF NOT EXISTS penalties jsonb NULL;
