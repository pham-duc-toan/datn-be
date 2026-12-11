-- ml-svc (kiến trúc 3.58): bộ đệm vector nhúng theo NGUYÊN VĂN câu đã chuẩn hoá, bỏ khoá băm.
--
-- Khoá SHA-256 (3.19) là ánh xạ nhiều-về-một: về nguyên tắc hai câu khác nhau có thể ra cùng mã và nhận nhầm vector
-- của nhau. Giờ khoá là (tên mô hình, câu đã chuẩn hoá — bỏ khoảng trắng thừa) giữ nguyên văn, so đúng từng ký tự.
--
-- Ràng buộc duy nhất dùng chỉ mục HASH (EXCLUDE ... WITH =), không dùng btree: một dòng btree tối đa ~2,7 KB, câu
-- được nhúng dài tới ml.max_chars = 5000 ký tự (tiếng Việt có dấu ~15 KB). Chỉ mục hash chỉ để tìm ứng viên nhanh,
-- Postgres luôn so lại NGUYÊN VĂN (Recheck Cond) — hai câu khác nhau không bao giờ bị coi là một.
-- Câu đã chuẩn hoá không còn ký tự xuống dòng nên E'\n' ngăn tên mô hình với nội dung không nhầm được.
--
-- Bảng chỉ là bộ đệm (mất thì nhúng lại): xoá bảng cũ, không chuyển dữ liệu (mã băm không đọc ngược ra chữ được).
DROP TABLE IF EXISTS embedding_cache;

CREATE TABLE embedding_cache (
    model         varchar(200) NOT NULL,
    content       text NOT NULL,
    dim           integer NOT NULL,
    embedding     vector NOT NULL,
    created_at    timestamptz NOT NULL DEFAULT now(),
    last_used_at  timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT ux_embedding_cache_noi_dung EXCLUDE USING hash ((model || E'\n' || content) WITH =)
);
CREATE INDEX ix_embedding_cache_last_used ON embedding_cache (last_used_at);
