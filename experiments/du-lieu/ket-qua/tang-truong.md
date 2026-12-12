# Mô hình tăng trưởng dữ liệu (G5) — ƯỚC TÍNH

Tất cả con số dưới đây là **ước tính thuần số học**: không sinh người dùng ảo, không chạm vào kho nào. Công thức mỗi bảng:

> số dòng = tần suất hành vi (bảng giả định) × số ngày (tối đa bằng hạn giữ của bảng) ; dung lượng = số dòng × byte / dòng

Byte / dòng lấy từ `ket-qua/do-byte.json` (đo thật trên stack demo sau khi seed: `12/12/2026 20:15`). Bảng nào trong seed chưa đủ 300 dòng để đo (kích thước bị nhiễu bởi trang 8 KB của Postgres) thì dùng giá trị dự phòng theo kiểu cột + chỉ mục, đánh dấu **ước tính**. Chạy lại sau khi seed lại và đo lại: `py -3.12 experiments/du-lieu/mo_hinh_tang_truong.py` (không cần sửa tay).

## 1. Bảng giả định hành vi

| Giả định | Giá trị | Đơn vị | Căn cứ |
|---|---|---|---|
| dau | 0,1 | tỉ lệ | Người dùng hoạt động mỗi ngày trên tổng số đăng ký (DAU / MAU điển hình của nền tảng công việc theo nhu cầu) |
| ty_le_labeler | 0,95 | tỉ lệ | Người gán nhãn / tổng số đăng ký (đăng ký chọn một trong hai vai: người thuê hoặc người gán nhãn) |
| ty_le_chia_se | 0,25 | tỉ lệ | Người gán nhãn có tạo link kiếm tiền (chức năng của người gán nhãn, không phải vai riêng) / tổng số đăng ký |
| ty_le_thue | 0,05 | tỉ lệ | Người thuê (đăng dự án) / tổng số đăng ký |
| request_ngay | 120 | request / người hoạt động / ngày | Mọi request qua gateway; mỗi request là một dòng lịch sử request (chiều vào) |
| request_ra | 0,02 | tỉ lệ | Lượt gọi ra bên thứ ba (cổng thanh toán, Turnstile, Safe Browsing, email) trên mỗi request vào; mỗi lượt cũng một dòng lịch sử |
| bai_nop_ngay | 2 | bài / labeler hoạt động / ngày | Số bài (attempt) một labeler nộp mỗi ngày hoạt động |
| nhan_moi_bai | 10 | nhãn / bài | Số câu trả lời (annotation) trong một bài nộp |
| ty_le_tu_do | 0,1 | tỉ lệ | Bài nộp có một câu trả lời chữ tự do (sinh một vector 384 chiều ở quality + một dòng bộ đệm ở ml) |
| click_ngay | 30 | lượt / người tạo link hoạt động / ngày | Lượt vượt link hợp lệ do người xem phát sinh trên link của một người tạo link |
| hanh_vi_ngay | 40 | sự kiện / người hoạt động / ngày | Sự kiện gợi ý (xem / mở / thích / lướt qua) gửi lên reco |
| feed_ngay | 6 | lượt / người hoạt động / ngày | Số lần mở feed (mỗi lần ghi một dòng feed_served) |
| thong_bao_ngay | 4 | dòng / người hoạt động / ngày | Thông báo cá nhân tạo cho người đó (thông báo phát chung chỉ một dòng, bỏ qua) |
| email_ngay | 0,3 | email / người hoạt động / ngày | Email giao dịch (xác thực, thông báo tiền, kết quả) |
| lap_lai | 3 | lượt / mẫu | Số labeler cùng làm một mẫu (redundancy); số dự án suy ra từ khối lượng bài nộp: bài / dự án = mẫu × lặp lại ÷ nhãn mỗi bài |
| mau_du_an | 300 | mẫu / dự án | Số mẫu của một dự án (ảnh / văn bản / video) |
| thanh_vien_du_an | 20 | người / dự án | Số thành viên (project_members) trung bình mỗi dự án |
| tai_khoan_nguoi | 2 | tài khoản sổ cái / người | Ví khả dụng + ví hoa hồng; mỗi dự án thêm một tài khoản ký quỹ |
| rut_ngay | 0,01 | lệnh rút / người hoạt động / ngày | Lệnh rút tiền (ledger.withdrawals + payment.payouts) |
| nap_ngay | 0,005 | lệnh nạp / người hoạt động / ngày | Lệnh nạp tiền (payment.payment_intents) |
| so_xac_minh | 0,3 | tỉ lệ | Người có hồ sơ xác minh CCCD (2 ảnh / hồ sơ ở MinIO) |
| phien_moi_nguoi | 1,5 | dòng / người | Số phiên đăng nhập (login_sessions) còn lưu mỗi người |
| token_moi_nguoi | 2 | dòng / người | Mã xác thực email / đặt lại mật khẩu (account_tokens) còn lưu mỗi người |
| link_moi_nguoi | 5 | link / người tạo link | Số link một người tạo link tạo ra |
| su_kien_bai | 3 | event / bài | Event outbox phát ra cho mỗi bài nộp (project 2 + ledger 1) |
| su_kien_du_an | 8 | event / dự án | Event outbox phát ra suốt vòng đời một dự án (đăng, ký quỹ, đóng, chấm, quyết toán, …) |
| su_kien_nhan_ngay | 6 | event / người hoạt động / ngày | Event mà các service khác nhận về (processed_events) trên mỗi người hoạt động, cộng chung mọi service |
| nguoi_xem_du_an | 2000 | người / dự án | Số người xem trung bình tới khi dự án đóng (khoá seen:{dự án} của reco, không hạn) |
| du_an_dang_mo_ngay | 30 | ngày | Một dự án ở trạng thái đang nhận bài trung bình bao lâu (để đếm khoá Redis / tài liệu ES của dự án đang mở) |
| log_dong_request | 0,5 | dòng log / request | Dòng log kỹ thuật (stdout JSON → Filebeat → Elasticsearch) trên mỗi request |
| log_byte_dong | 600 | byte / dòng | Một dòng log JSON thô |
| es_nhan_log | 1,3 | hệ số | Elasticsearch giữ bản log lớn hơn bản thô (_source + chỉ mục đảo) |
| dung_luong_goc_request | 1 | hệ số | Nhân với kích thước dòng lịch sử request đo được (đo trên request nhỏ; request có thân lớn thì tăng) |
| kafka_nen | 0,35 | hệ số | Tỉ lệ nén lz4 của JSON trong topic Kafka |
| kafka_phong_bao_cong | 700 | byte | Một bản ghi click.validated / gate.solved (phong bì JSON, chưa nén) |
| anh_dai_dien | 0,5 | tỉ lệ | Người dùng có ảnh đại diện (~13 KB / ảnh) |
| du_an_video | 0,05 | tỉ lệ | Dự án dạng video (chỉ lưu file gốc — không chuyển mã, kien-truc 3.73) |
| video_mau | 100 | video / dự án video | Số video của một dự án video |
| video_byte | 15 MiB | byte / video | Một file video gốc (phát theo đoạn bằng Range, không có bản HLS) |
| xuat_du_an | 1048576.0 | byte / dự án | File xuất kết quả (một lần mỗi dự án; bucket exports) |

Hạn giữ theo thiết kế (`kien-truc-backend.md` mục 3.14, 3.56–3.57, 3.75 và cấu hình ILM): outbox đã gửi 7 ngày; processed_events 14 ngày; lịch sử request (ClickHouse) 30 ngày; click_events 13 tháng; reco_events / feed_served 90 ngày; thông báo + email giao dịch 180 ngày (`notification.retention_days`); topic Kafka 7 ngày; log Elasticsearch 7 ngày. Các bảng còn lại giữ mãi: users, accounts, transfers, annotations, attempts, samples, vector câu trả lời tự do, bộ đệm embedding.

Kiểm tra độ nhất quán ở 1 triệu người: 190.0 nghìn bài nộp / ngày → 2.1 nghìn dự án mới / ngày (1.3 dự án / người thuê / tháng), 1.1 triệu lượt chuyển tiền / ngày, 12.0 triệu request / ngày.

Giả định đỉnh: lượng ghi trong giờ cao điểm gấp **10 lần** mức trung bình ngày.

## 2. Trần giả định của từng kho

| Kho | Trần | Lý do |
|---|---|---|
| PostgreSQL — dung lượng mỗi CSDL | 500.0 GiB | Một CSDL Postgres một nút: dung lượng vẫn sao lưu / VACUUM / khôi phục trong thời gian chấp nhận được |
| PostgreSQL — ghi / giây mỗi CSDL | 3.0 nghìn / giây | Dòng ghi / giây bền (commit có fsync, có chỉ mục) trên một nút, ghi theo lô nhỏ |
| ClickHouse — dung lượng nén | 2.00 TiB | ClickHouse một nút, đĩa NVMe 2 TiB (dữ liệu nén) |
| Elasticsearch log — dung lượng | 1.00 TiB | Elasticsearch log một nút, đĩa 1 TiB |
| Elasticsearch log — tài liệu / giây | 5.0 nghìn / giây | Tài liệu log / giây một nút bền vững |
| Elasticsearch tìm kiếm — dung lượng | 25.0 GiB | Elasticsearch tìm kiếm: heap 512 MB × tỉ lệ đĩa:heap 50:1 (theo hướng dẫn của Elastic) |
| Redis — RAM mỗi instance | 24.0 GiB | Redis một instance: máy 32 GiB, chừa chỗ cho hệ điều hành, fork AOF / RDB |
| MinIO — dung lượng | 20.00 TiB | MinIO: một máy 20 TiB dữ liệu hữu dụng |
| Kafka — đĩa mỗi broker | 2.00 TiB | Một broker, đĩa 2 TiB |
| Kafka — bản ghi / giây | 20.0 nghìn / giây | Bản ghi / giây một phân vùng-broker với acks=all, lô nhỏ |
| RabbitMQ — tin / giây | 2.0 nghìn / giây | Tin / giây trên hàng đợi quorum một nút (có xác nhận + fsync) |

Đây là trần của **một nút phổ thông** (8–16 nhân, 32–64 GB RAM, NVMe) — con số thực của từng cụm phụ thuộc phần cứng; cách đọc kết quả là so **tỉ lệ**, không phải con số tuyệt đối.

## 3. Byte / dòng dùng trong mô hình

| Bảng | Byte / dòng | Nguồn |
|---|---|---|
| ClickHouse admin.request_log | 253 | ước tính |
| ClickHouse admin.thong_ke_ngay | 340 | ước tính |
| ClickHouse gate_db.click_events | 80 | ước tính |
| ClickHouse ledger.so_du_ngay | 50 | ước tính |
| ClickHouse ledger.transfers | 70 | ước tính |
| ClickHouse reco.feed_served | 258 | ước tính |
| ClickHouse reco.reco_events | 37 | ước tính |
| admin.outbox | 1000 | ước tính |
| admin.processed_events | 400 | ước tính |
| admin.settings | 430 | ước tính |
| gate.processed_events | 400 | ước tính |
| identity.account_tokens | 400 | ước tính |
| identity.identity_verifications | 900 | ước tính |
| identity.login_sessions | 450 | ước tính |
| identity.outbox | 1000 | ước tính |
| identity.users | 700 | ước tính |
| ledger.accounts | 300 | ước tính |
| ledger.earnings | 250 | ước tính |
| ledger.outbox | 1300 | ước tính |
| ledger.processed_events | 600 | ước tính |
| ledger.project_escrows | 300 | ước tính |
| ledger.transfers | 300 | ước tính |
| ledger.withdrawals | 450 | ước tính |
| link.links | 600 | ước tính |
| link.outbox | 1000 | ước tính |
| link.processed_events | 400 | ước tính |
| link.referrals | 300 | ước tính |
| ml.embedding_cache | 1800 | ước tính |
| notification.notifications | 700 | ước tính |
| notification.outbox | 1200 | ước tính |
| notification.processed_events | 380 | ước tính |
| notification.transactional_emails | 1400 | ước tính |
| payment.outbox | 1000 | ước tính |
| payment.payment_intents | 700 | ước tính |
| payment.payouts | 600 | ước tính |
| payment.processed_events | 400 | ước tính |
| project.annotations | 330 | ước tính |
| project.attempts | 600 | ước tính |
| project.outbox | 1200 | ước tính |
| project.processed_events | 450 | ước tính |
| project.project_members | 200 | ước tính |
| project.projects | 1500 | ước tính |
| project.sample_results | 400 | ước tính |
| project.samples | 900 | ước tính |
| quality.fraud_cases | 1000 | ước tính |
| quality.freetext_vectors | 1700 | ước tính |
| quality.outbox | 1500 | ước tính |
| quality.processed_events | 800 | ước tính |
| quality.project_gradings | 800 | ước tính |
| reco.labeler_profile | 700 | ước tính |
| reco.processed_events | 340 | ước tính |

## 4. Dung lượng theo quy mô

### 4.1. Sau 1 tháng

| Kho | 10 nghìn người | 100 nghìn người | 1 triệu người | Trần |
|---|---|---|---|---|
| PostgreSQL · project | 479.8 MiB | 4.7 GiB | 46.9 GiB | 500.0 GiB |
| PostgreSQL · ledger | 137.4 MiB | 1.3 GiB | 13.4 GiB | 500.0 GiB |
| PostgreSQL · notification | 104.2 MiB | 1.0 GiB | 10.2 GiB | 500.0 GiB |
| PostgreSQL · identity | 29.2 MiB | 291.9 MiB | 2.9 GiB | 500.0 GiB |
| PostgreSQL · quality | 18.0 MiB | 179.5 MiB | 1.8 GiB | 500.0 GiB |
| PostgreSQL · reco | 10.4 MiB | 104.3 MiB | 1.0 GiB | 500.0 GiB |
| PostgreSQL · link | 8.7 MiB | 87.2 MiB | 872.3 MiB | 500.0 GiB |
| PostgreSQL · ml | 4.9 MiB | 48.9 MiB | 489.2 MiB | 500.0 GiB |
| PostgreSQL · payment | 2.5 MiB | 24.8 MiB | 248.0 MiB | 500.0 GiB |
| PostgreSQL · admin | 1.1 MiB | 10.4 MiB | 103.4 MiB | 500.0 GiB |
| PostgreSQL · gate | 656.2 KiB | 6.4 MiB | 64.1 MiB | 500.0 GiB |
| ClickHouse (mọi bảng) | 1016.1 MiB | 9.9 GiB | 99.2 GiB | 2.00 TiB |
| Elasticsearch · log | 312.4 MiB | 3.1 GiB | 30.5 GiB | 1.00 TiB |
| Elasticsearch · tìm kiếm | 2.5 MiB | 24.7 MiB | 247.4 MiB | 25.0 GiB |
| Redis · gate | 668.7 MiB | 679.0 MiB | 781.7 MiB | 24.0 GiB |
| Redis · gateway | 0 B | 0 B | 0 B | 24.0 GiB |
| Redis · reco | 83.3 MiB | 833.0 MiB | 8.1 GiB | 24.0 GiB |
| MinIO (mọi bucket) | 57.9 GiB | 579.1 GiB | 5.66 TiB | 20.00 TiB |
| Kafka (giữ 7 ngày) | 853.9 MiB | 8.3 GiB | 83.4 GiB | 2.00 TiB |

### 4.2. Sau 1 năm

| Kho | 10 nghìn người | 100 nghìn người | 1 triệu người | Trần |
|---|---|---|---|---|
| PostgreSQL · project | 5.4 GiB | 53.9 GiB | 538.5 GiB | 500.0 GiB |
| PostgreSQL · ledger | 1.4 GiB | 13.5 GiB | 135.3 GiB | 500.0 GiB |
| PostgreSQL · notification | 564.8 MiB | 5.5 GiB | 55.2 GiB | 500.0 GiB |
| PostgreSQL · quality | 127.1 MiB | 1.2 GiB | 12.4 GiB | 500.0 GiB |
| PostgreSQL · ml | 59.5 MiB | 595.2 MiB | 5.8 GiB | 500.0 GiB |
| PostgreSQL · identity | 29.2 MiB | 291.9 MiB | 2.9 GiB | 500.0 GiB |
| PostgreSQL · reco | 10.4 MiB | 104.3 MiB | 1.0 GiB | 500.0 GiB |
| PostgreSQL · link | 8.7 MiB | 87.2 MiB | 872.3 MiB | 500.0 GiB |
| PostgreSQL · payment | 5.5 MiB | 55.1 MiB | 551.5 MiB | 500.0 GiB |
| PostgreSQL · admin | 1.1 MiB | 10.4 MiB | 103.4 MiB | 500.0 GiB |
| PostgreSQL · gate | 656.2 KiB | 6.4 MiB | 64.1 MiB | 500.0 GiB |
| ClickHouse (mọi bảng) | 1.6 GiB | 16.2 GiB | 162.1 GiB | 2.00 TiB |
| Elasticsearch · log | 312.4 MiB | 3.1 GiB | 30.5 GiB | 1.00 TiB |
| Elasticsearch · tìm kiếm | 2.5 MiB | 24.7 MiB | 247.4 MiB | 25.0 GiB |
| Redis · gate | 668.7 MiB | 679.0 MiB | 781.7 MiB | 24.0 GiB |
| Redis · gateway | 0 B | 0 B | 0 B | 24.0 GiB |
| Redis · reco | 83.3 MiB | 833.0 MiB | 8.1 GiB | 24.0 GiB |
| MinIO (mọi bucket) | 703.5 GiB | 6.87 TiB | 68.70 TiB | 20.00 TiB |
| Kafka (giữ 7 ngày) | 853.9 MiB | 8.3 GiB | 83.4 GiB | 2.00 TiB |

Tốc độ ghi đỉnh (dòng hoặc tin / giây) ở 1 triệu, so với trần:

| Chỉ số | 10 nghìn | 100 nghìn | 1 triệu | Trần |
|---|---|---|---|---|
| PostgreSQL · project (dòng ghi / giây, đỉnh) | 4.2 | 42.2 | 421.7 | 3.0 nghìn |
| PostgreSQL · ledger (dòng ghi / giây, đỉnh) | 3.7 | 36.8 | 367.8 | 3.0 nghìn |
| PostgreSQL · notification (dòng ghi / giây, đỉnh) | 0.8 | 7.6 | 76.2 | 3.0 nghìn |
| PostgreSQL · identity (dòng ghi / giây, đỉnh) | 0.4 | 4.5 | 44.9 | 3.0 nghìn |
| PostgreSQL · reco (dòng ghi / giây, đỉnh) | 0.3 | 3.4 | 33.6 | 3.0 nghìn |
| Elasticsearch · log (tài liệu / giây, đỉnh) | 6.9 | 69.4 | 694.4 | 5.0 nghìn |
| Kafka · request-log (bản ghi / giây, đỉnh) | 14.2 | 141.7 | 1416.7 | 20.0 nghìn |
| RabbitMQ (tin / giây, đỉnh) | 1.4 | 13.7 | 137.4 | 2.0 nghìn |

## 5. Bảng lớn nhất trong từng kho (1 triệu người, 1 năm)

| Kho | Bảng | Số dòng | Dung lượng | Ghi chú |
|---|---|---|---|---|
| PostgreSQL project | annotations | 693.5 triệu | 213.1 GiB | ước tính · HASH(project_id) × 64 phân vùng |
| PostgreSQL project | samples | 231.2 triệu | 193.8 GiB | ước tính |
| PostgreSQL ledger | transfers | 415.3 triệu | 116.0 GiB | ước tính · không chia phân vùng được (ràng buộc UNIQUE chống ghi trùng tiền) |
| ClickHouse | admin.request_log | 367.2 triệu | 86.7 GiB | ước tính · TTL 30 ngày |
| PostgreSQL project | sample_results | 231.2 triệu | 86.1 GiB | ước tính |
| PostgreSQL notification | notifications | 72.0 triệu | 46.9 GiB | ước tính · giữ 180 ngày |
| PostgreSQL project | attempts | 69.3 triệu | 38.8 GiB | ước tính |
| ClickHouse | ledger.transfers | 415.3 triệu | 27.1 GiB | ước tính · bản sao lịch sử, không TTL |
| ClickHouse | gate_db.click_events | 273.8 triệu | 20.4 GiB | ước tính · TTL 13 tháng |
| PostgreSQL ledger | earnings | 69.3 triệu | 16.1 GiB | ước tính |
| ClickHouse | reco.feed_served | 54.0 triệu | 13.0 GiB | ước tính · TTL 90 ngày |
| ClickHouse | reco.reco_events | 360.0 triệu | 12.4 GiB | ước tính · TTL 90 ngày |
| PostgreSQL quality | freetext_vectors | 6.9 triệu | 11.0 GiB | ước tính · vector 384 chiều, chưa có việc dọn |
| PostgreSQL notification | transactional_emails | 5.4 triệu | 7.0 GiB | ước tính · giữ 180 ngày |

MinIO (1 triệu người, 1 năm):

| Bucket | Dung lượng | Ghi chú |
|---|---|---|
| datasets | 12.84 TiB | mẫu của dự án (ảnh / văn bản) × byte / file đo được |
| media | 55.11 TiB | video gốc |
| identity-docs | 3.7 GiB | ảnh CCCD (2 ảnh / hồ sơ) |
| avatars | 6.0 GiB | ảnh đại diện |
| exports | 752.5 GiB | file xuất kết quả |

Redis (1 triệu người):

| Instance | Khoản | Dung lượng |
|---|---|---|
| redis-reco | aff:{u} + ex/skip/evd (hồ sơ + bộ đệm mỗi người đang hoạt động) | 419.6 MiB |
| redis-reco | feed:{u} + served:{u} (ảnh feed ~60 thẻ) | 1.1 GiB |
| redis-reco | seen:{dự án} (không hạn, mỗi người xem 56 byte) | 6.6 GiB |
| redis-reco | stream reco:events (chờ ghi xuống ClickHouse, ~vài chục giây) | 1.1 MiB |
| redis-gate | phiên cổng link đang mở (10 phút × 2 KB) | 101.7 MiB |
| redis-gate | gate:issued + trạng thái dự án bật cổng link | 12.4 MiB |
| redis-gate | stream gate:events khi relay chậm (trần 1.000.000 mục × 700 byte) | 667.6 MiB |
| redis-gateway | khoá thu hồi phiên / giới hạn tần suất (hiện đo 0 khoá) | 0 B |

Kafka (1 triệu người, giữ 7 ngày):

| Topic | Tin / ngày | Byte / tin (nén) | Dung lượng giữ |
|---|---|---|---|
| request-log | 12.2 triệu | 1015 | 81.0 GiB |
| gate.click-validated | 750.0 nghìn | 245 | 1.2 GiB |
| gate.solved | 750.0 nghìn | 245 | 1.2 GiB |

## 6. Kho nào chạm trần trước

Mọi con số trên đều tuyến tính theo số người dùng (cùng bảng giả định), nên từ kết quả 1 triệu người suy ra được **số người dùng tối đa trước khi chạm trần** của từng kho (sau 1 năm, bảng giả định gốc):

| Thứ tự | Kho / chỉ số | Kiểu | Chạm trần ở khoảng | Mức dùng ở 1 triệu người | Mở rộng thêm |
|---|---|---|---|---|---|
| 1 | MinIO (mọi bucket) | dung lượng | 291.1 nghìn người | 343 % | dễ (thêm nút) |
| 2 | PostgreSQL · project | dung lượng | 928.4 nghìn người | 108 % | khó (chia khoá, đổi truy vấn) |
| 3 | Redis · reco | dung lượng | 3.0 triệu người | 33.9 % | vừa (chia cụm theo khoá) |
| 4 | PostgreSQL · ledger | dung lượng | 3.7 triệu người | 27.1 % | khó (chia khoá, đổi truy vấn) |
| 5 | PostgreSQL · project (dòng ghi / giây, đỉnh) | tốc độ | 7.1 triệu người | 14.1 % | khó (chia khoá, đổi truy vấn) |
| 6 | Elasticsearch · log (tài liệu / giây, đỉnh) | tốc độ | 7.2 triệu người | 13.9 % | dễ (thêm nút) |
| 7 | PostgreSQL · ledger (dòng ghi / giây, đỉnh) | tốc độ | 8.2 triệu người | 12.3 % | khó (chia khoá, đổi truy vấn) |
| 8 | PostgreSQL · notification | dung lượng | 9.1 triệu người | 11.0 % | khó (chia khoá, đổi truy vấn) |
| 9 | ClickHouse (mọi bảng) | dung lượng | 12.6 triệu người | 7.9 % | dễ (thêm nút) |
| 10 | Kafka · request-log (bản ghi / giây, đỉnh) | tốc độ | 14.1 triệu người | 7.1 % | dễ (thêm nút) |

**Chạm trần trước: MinIO (mọi bucket)** (dung lượng), khoảng 291.1 nghìn người dùng đăng ký sau 1 năm với bảng giả định gốc.

**Kho khó mở rộng nhất chạm trần trước: PostgreSQL · project** (dung lượng), khoảng 928.4 nghìn người dùng. Kho "dễ" (MinIO, Kafka, ClickHouse, Elasticsearch) chỉ cần thêm nút khi chạm trần; Postgres thì phải đổi cách lưu / truy vấn nên cần làm sớm hơn.

### Độ nhạy (1 triệu người, 1 năm): ba kho gần trần nhất

| Kịch bản thay đổi | Kho 1 | Kho 2 | Kho 3 |
|---|---|---|---|
| Cơ sở (bảng giả định gốc) | MinIO (mọi bucket) (343 %) | PostgreSQL · project (108 %) | Redis · reco (33.9 %) |
| DAU 30 % thay vì 10 % | MinIO (mọi bucket) (1030 %) | PostgreSQL · project (323 %) | Redis · reco (102 %) |
| Dòng lịch sử request gấp 4 lần (thân request lớn) | MinIO (mọi bucket) (343 %) | PostgreSQL · project (108 %) | Redis · reco (33.9 %) |
| Mỗi labeler nộp 6 bài / ngày thay vì 2 | MinIO (mọi bucket) (1030 %) | PostgreSQL · project (323 %) | Redis · reco (88.9 %) |
| Mỗi người tạo link có 100 lượt click / ngày thay vì 30 | MinIO (mọi bucket) (343 %) | PostgreSQL · project (108 %) | PostgreSQL · ledger (62.7 %) |

## 7. Phương án theo thứ tự chi phí

| Bước | Việc | Chi phí / đánh đổi |
|---|---|---|
| 1. Chỉ mục / kiểu cột / nén | Bỏ chỉ mục thừa, thu hẹp kiểu cột, nén cột chữ (ZSTD ở ClickHouse), bỏ cột không ai đọc | Không đổi kiến trúc; giảm 20–40 % dung lượng; làm trước tiên |
| 2. Hạn giữ (TTL) và dọn nền | Rút hạn giữ (thông báo 180 → 90 ngày, outbox 7 → 3 ngày, ClickHouse 30 → 14 ngày), thêm việc dọn cho bảng chưa có (bộ đệm ml, vector quality, phiên đăng nhập hết hạn) | Không tốn hạ tầng; mất khả năng tra lại dữ liệu cũ |
| 3. Chia phân vùng (partition) | Chia bảng tăng đều theo thời gian (outbox, processed_events, notifications) để xoá bằng DROP PARTITION; bảng có UNIQUE chống trùng (ledger.transfers) phải gom khoá phân vùng vào ràng buộc hoặc chuyển ràng buộc sang bảng tra riêng | Cần migration; giảm chi phí VACUUM / xoá lô |
| 4. Chuyển sang kho lạnh | Dữ liệu cũ ít đọc (transfers > 13 tháng, annotations của dự án đã đóng > 90 ngày) sang ClickHouse / MinIO dạng Parquet; Postgres chỉ giữ cửa sổ nóng | Thêm một đường đọc cho báo cáo / xuất kết quả |
| 5. Tách đọc khỏi ghi | Thêm bản đọc (replica) cho Postgres của project / ledger phục vụ báo cáo, xuất kết quả, đối soát; đường nóng vẫn ghi vào chính | Thêm máy; có độ trễ sao chép nên chỉ cho đọc chấp nhận trễ |
| 6. Mở rộng theo chiều ngang | Kafka thêm phân vùng + consumer; ClickHouse thêm shard / replica; Elasticsearch thêm nút; Redis chia cụm (Redis Cluster) theo khoá; MinIO thêm máy | Tốn hạ tầng + vận hành; làm khi các bước trên hết hiệu quả |
| 7. Chia khoá (shard) Postgres | Chia ledger / project theo khoá người dùng / dự án sang nhiều cụm Postgres | Đắt nhất: đổi cả cách truy vấn chéo, giao dịch phân tán; chỉ khi một cụm không còn gánh nổi |

## 8. Phạm vi và độ tin cậy

- Đây là ước tính từ bảng giả định, không phải đo; sai số lớn nhất nằm ở **kích thước thật của dòng lịch sử request** (thân request / response) và **tần suất hành vi**: đổi một giả định là chạy lại script.
- Chưa tính: sao chép (replica), bản sao lưu, bloat của Postgres giữa hai lần VACUUM, WAL, chỉ mục ClickHouse phụ, thuế (để hướng phát triển).
- Số đo byte / dòng lấy từ seed (dữ liệu công khai thật); bảng ít dòng dùng giá trị dự phòng (cột *Nguồn* ở mục 3).
