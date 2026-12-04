-- Kien truc 3.43: uy tin cap nhat dan theo tung bai da cham (trung binh truot, he so theo so cau cua bai),
-- khong doc lai tong bang chung cua labeler qua gRPC (GetLabelerEvidence da bo).

-- Diem so thuc 0-100 (reputation la ban lam tron de cong bo). Lam tron moi lan thi he so nho lam diem ket.
-- NULL (dong ghi tay / truoc 3.43) → dung reputation lam diem cu.
ALTER TABLE reputations ADD COLUMN IF NOT EXISTS score double precision NULL;
UPDATE reputations SET score = reputation WHERE score IS NULL;

-- Bon cot gold_total / gold_correct / agree_total / agree_count nay la tong CONG DON tung bai (hien thi
-- GET /quality/me), khong con la tong doc tu project-svc.

-- Khong con hang cho tinh lai: uy tin cap nhat ngay trong transaction ap dung cham cua du an.
DROP TABLE IF EXISTS reputation_dirty;
