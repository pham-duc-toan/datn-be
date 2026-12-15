# Cơ sở dữ liệu, API và luồng giao tiếp của từng service

Tài liệu này **trích từ code** (model snapshot EF Core, migration SQL của Python, controller, `shared/contracts`, `ocelot.json`, `docker-compose.demo.yml`), không chép lại từ tài liệu thiết kế. Khi code và `kien-truc-backend.md` lệch nhau thì code là đúng. Lệch quan trọng nhất: thiết kế gốc có *lease 15 phút*, *duyệt từng nhãn*, *redundancy thích ứng*. Mục 3.18 đã thay hết bằng mô hình **dự án làm trung tâm** (làm cả bài, chấm một lần), nên `quality-svc` không còn vòng xin thêm người. Sau đó task-svc và annotation-svc được **gộp vào project-svc** (cùng vòng đời dự án → cùng database, bỏ các bảng bản sao).

---

## 1. Danh sách service và datastore

| Service | Port | Ngôn ngữ | Datastore (container riêng) | Ghi chú |
|---|---|---|---|---|
| gateway | 8080 | C# (Ocelot) | `redis-gateway` | Không có DB nghiệp vụ |
| identity | 8101 | C# | Postgres `db-identity` | Phát JWKS |
| project | 8102 (REST), 9102 (gRPC nội bộ) | C# | Postgres `db-project` | Gồm cả làm bài (`/tasks/*`) và nhãn (`/annotations/*`) — trước là task-svc :8103 và annotation-svc :8104 |
| ledger | 8105 (REST), 9105 (gRPC nội bộ) | C# | Postgres `db-ledger` + database **ClickHouse** `ledger` (trên `ch-gate`, user `ledger_ch`) | Chủ duy nhất của số dư. ClickHouse chỉ giữ bản sao lịch sử cho job đối soát (3.48) và số liệu tiền của trang tổng quan (3.56), không nằm trên đường chuyển tiền |
| payment | 8106 | C# | Postgres `db-payment` | |
| link | 8107 | C# | Postgres `db-link` | |
| gate | 8108 | C# | **ClickHouse** `ch-gate` + Redis `redis-gate` + Postgres `db-gate` | Đường nóng: Redis + ClickHouse |
| media | 8109 | Python (FastAPI) | **không có DB** | Bộ đệm file trong volume `media-cache` |
| notification | 8110 | C# | Postgres `db-notification` | |
| admin | 8111 | C# | Postgres `db-admin` + database **ClickHouse** `admin` (trên `ch-gate`, user `admin_ch` chỉ SELECT + INSERT) | Chủ của setting. ClickHouse giữ lịch sử request 30 ngày (admin đọc Kafka topic `request-log`, ghi lô) và thống kê ngày đã chốt — cả hai chỉ thêm (3.57) |
| quality | 8201 | Python (FastAPI) | Postgres `db-quality` | Migration SQL tay `001` (gộp). Đọc đề bài / bài nộp / nhãn của project qua **gRPC** (`project:9102`) |
| ml | 8202 | Python (FastAPI) | Postgres `db-ml` + **pgvector** | Chỉ 1 bảng. Mỗi đêm học mô hình gợi ý: đọc ClickHouse `reco` (user chỉ đọc `ml_reader`), ghi file mô hình lên MinIO `ml-models/reco/` |
| reco | 8112 | C# | Postgres `db-reco` + Redis `redis-reco` + database **ClickHouse** `reco` (trên `ch-gate`, user `reco_user`) | Feed chợ dự án cá nhân hoá (3.39). Dự án đọc view `v_reco_*` của project (role `reco_reader`) vào RAM |
| (hạ tầng) | | | RabbitMQ, **Kafka** (topic `request-log` cho lịch sử request — 3.56; `gate.click-validated`, `gate.solved` + `.dlt` cho event cổng link — 3.75), MinIO (bucket `datasets, media, exports, identity-docs, avatars, ml-models`), Mailpit | File kết quả xuất nằm trong `datasets` dưới `{projectId}/exports/` (không dùng bucket `exports`) để mọi đường dọn theo thư mục dự án áp luôn — 3.41 |

### Bảng có mặt ở hầu hết service (chỉ giải thích một lần)

| Bảng | Cột | Ý nghĩa |
|---|---|---|
| `outbox` | `id`, `event_type`, `version`, `correlation_id`, `occurred_at`, `envelope_json` (jsonb), `published_at`, `attempt_count`, `last_error`, `next_attempt_at`, `trace_parent` | Hộp thư đi. Event được ghi **cùng transaction** với nghiệp vụ. Worker nền đọc dòng `published_at IS NULL` và `next_attempt_at <= now`, gửi RabbitMQ, đánh dấu `published_at`. Lỗi thì tăng `attempt_count`, ghi `last_error`, dời `next_attempt_at` |
| `processed_events` | `(event_id, handler)` PK, `processed_at` | Chống xử lý trùng. Consumer chèn dòng này trong cùng transaction với xử lý. Chèn trùng khoá nghĩa là đã xử lý, bỏ qua |
| (không có bản sao setting) | | Từ kiến trúc 3.32 mọi service đọc thẳng view `v_settings` (`key`, `value`, `version`) của admin_db bằng role `settings_reader` vào bộ nhớ — warm-up lúc khởi động, đọc lại mỗi `settings.reload_interval`. Đã bỏ `settings_replica` |

`outbox`, `processed_events` có ở: admin, gate, identity, ledger, link, notification, payment, project, quality. `ml` và `media` không có.

Bảng `outbox` có thêm cột `trace_parent` (`varchar(55)`, null được): `traceparent` W3C của request / tin đã sinh ra event, chép lúc ghi dòng để span gửi + span nhận nối tiếp trace của request (kiến trúc 3.76). Migration `ThemTraceParentOutbox` (9 service C#), `quality/migrations/010_outbox_trace_parent.sql`.

Mọi service HTTP có thêm ba đường vận hành trên cổng REST của chính nó (gateway KHÔNG chuyển tiếp ra ngoài): `GET /health/live` (200 khi tiến trình còn chạy), `GET /health/ready` (200 / 503 + JSON ngắn), `GET /metrics` (định dạng Prometheus). Python giữ `/health` cũ.

**View cho service khác đọc (kiến trúc 3.32).** Chủ dữ liệu mở view và role chỉ `SELECT` được view đó (bảng thật → `permission denied`); bên đọc nối thẳng bằng role này, không có bảng bản sao:

| View | DB chủ | Role | Ai đọc |
|---|---|---|---|
| `v_settings` (`key`, `value`, `version`) | admin_db | `settings_reader` | mọi service, gateway, quality, media (bộ nhớ) |
| `v_gate_projects`, `v_gate_samples` (kèm `question` = câu riêng của mẫu, 3.34 / 3.35), `v_gate_gold` | project_db | `gate_reader` | gate (bộ nhớ) |
| `v_gate_budgets` (`project_id`, `cap_vnd`, `spent_vnd`) — trần ngân sách cổng và số ledger đã chi (3.54; trước là `remaining_vnd`) | ledger_db | `gate_reader` | gate (bộ nhớ) |
| `v_gate_links` | link_db | `gate_reader` | gate (bộ nhớ) |
| `v_contacts` (`user_id`, `email`, `display_name`, `roles`) | identity_db | `notification_reader` | notification (lúc gửi email / thông báo toàn hệ thống) |
| `v_reputations` (`labeler_id`, `reputation`) | quality_db | `identity_reader` | identity (tính cấp, tra cứu cho project) |
| `v_referrals` (`referred_id`, `referrer_id`, chỉ `active`) | link_db | `ledger_reader` | ledger (lúc chi hoa hồng) |
| `v_user_status` (`user_id`, `is_locked`, `lock_reason`, `locked_at`) — `is_locked` = `blocked_at IS NOT NULL` (3.67) | identity_db | `payment_reader` | payment (mỗi trang danh sách lệnh chi của admin; lọc "chỉ tài khoản bị khoá") |

---

## 2. Cơ sở dữ liệu từng service

Quy ước: `PK` là khoá chính. `?` là cột cho phép null. Cột `xmin` xuất hiện trong snapshot là cột hệ thống Postgres, dùng làm **token khoá lạc quan** (optimistic concurrency), không phải dữ liệu.

### 2.1 identity (`identity_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `users` | `id` PK; `email`, `username`, `display_name`, `password_hash`; `status`; `email_verified_at?`; `blocked_at?`, `blocked_reason?`; `avatar_key?` (khoá file MinIO), `bio?`; `created_at` | Tài khoản. `status` cho biết hoạt động hay bị khoá. Vai trò (Labeler/Business/Admin) nằm trong claim của token |
| `login_sessions` | `id`; `user_id`; `token_hash` (băm refresh token, không lưu token thô); `generation`; `last_rotated_at?`; `created_at`, `expires_at`, `revoked_at?` | Phiên đăng nhập. Mỗi lần `/auth/refresh` thì xoay token, tăng `generation`. Dùng lại token cũ bị coi là trộm token |
| `session_revocations` | `user_id` PK; `revoked_at` | Mốc "thu hồi mọi phiên trước thời điểm này". Gateway nạp bảng này qua `GET /internal/session-revocations` để từ chối access token cũ |
| `account_tokens` | `id`; `user_id`; `purpose` (xác thực email, đặt lại mật khẩu…); `token_hash`; `failed_attempts`; `expires_at`; `used_at?`; `created_at` | Token một lần. `failed_attempts` giới hạn số lần đoán |
| `two_factor` | `user_id` PK; `secret_cipher` (khoá TOTP đã mã hoá); `enabled_at?`; `last_used_step` (chống dùng lại cùng một mã TOTP); `created_at` | 2FA |
| `identity_verifications` | `user_id` PK; `full_name`, `date_of_birth`; `id_number_hash`, `id_number_last4` (không lưu số giấy tờ thô); `front_key?`, `back_key?` (ảnh trong bucket private `identity-docs`); `status`; `submitted_at?`, `reviewed_at?`, `reviewed_by?`, `reject_reason?` | Xác minh danh tính (CCCD) của mọi người dùng. Người thuê **phải** được duyệt mới publish được — claim `identity_verified` (bảng `business_profiles` / KYB đã bỏ, kiến trúc 3.50) |
| `labeler_stats` | `user_id` PK; `level`; `updated_at` | Cấp độ (identity quyết theo `identity.level_rules`). **Uy tín không lưu ở đây** — đọc view `v_reputations` của quality (3.32). **Số câu được chấp nhận cũng không lưu** — đọc qua gRPC `LabelerStatsData` từ `project.attempts` (kiến trúc 3.24) |
| `level_dirty` | `user_id` PK; `dirty_at`; `correlation_id?` | **Hàng chờ** tính lại cấp / huy hiệu (`project.grading_applied`, `reputation.changed`). `CapDoWorker` đọc theo lô (`FOR UPDATE SKIP LOCKED`), hỏi số câu qua gRPC, xoá dòng |
| `user_badges` | `(user_id, badge)` PK; `awarded_at` | Huy hiệu |

### 2.2 project (`project_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `projects` | `id` PK; `owner_id`; `name`, `description`, `modality` (image/text/audio/video…); `status` (`Draft, PendingEscrow, PendingApproval, Running, Paused, Grading, Completed, Cancelled`); `status_reason?`; `returned_by?` (`admin_rejected, owner_withdrew, approval_expired, escrow_rejected` — nguyên nhân về Nháp gần nhất, xoá khi publish lại); `submission_round` (lần gửi duyệt 1, 2, 3…; 0 = chưa publish); `visibility` (`Public, Private, Approval`) | Dự án. `status` đi theo máy trạng thái, mọi lần chuyển dùng `xmin` để chống ghi chồng. Từ chối / huỷ gửi duyệt / quá hạn chờ duyệt đưa dự án về `Draft` (3.71), không còn `Cancelled` |
| (tiếp) | `label_schema` jsonb: tập công cụ gán nhãn, mỗi công cụ một `tools[].question` (câu hỏi, bắt buộc trước khi publish — 3.35; câu hỏi chung và `hint` đã bỏ) | Cấu hình gán nhãn. Hướng dẫn Markdown (`guideline`) đã bỏ — kiến trúc 3.34 |
| (tiếp) | `slots` (số suất thưởng S); `reward_vnd` (thưởng mỗi suất R); `platform_fee_percent`; `question_count` (số câu của một bài) | Cấu hình kinh tế. Ký quỹ = `S × (R + phí) + ngân sách cổng link` |
| (tiếp) | **Thông số chấm đã chốt lúc đăng (3.70):** `pass_threshold_percent` (ngưỡng t), `fill_slots_min_percent?` (lấp suất trống, null = tắt), `number_tolerance_percent` (lệch công cụ số, % khoảng min–max), `match_thresholds` jsonb (`{"bbox":0.5,…}` ngưỡng khớp theo loại công cụ), `consensus_min_f1` (F1 gộp tối thiểu của công cụ nhiều đối tượng, 0–1, mặc định 0,8 — 3.74) | Setting chung của admin chụp vào dự án lúc `YeuCauPublish`, không đổi sau đó; người thuê không nhập. quality-svc đọc qua gRPC `QualityData.GetProject` (trường `consensus_min_f1` = 16, optional); gate đọc `match_thresholds` + `number_tolerance_percent` qua `v_gate_projects` (2 cột thêm ở cuối, 3.74) |
| (tiếp) | `allow_collaborative`, `allow_professional`, `allow_link_gateway`; `gate_unit_price_vnd?`, `gate_budget_vnd?` | Kênh làm việc: cộng đồng, chuyên nghiệp, cổng link (labeler chia sẻ link) và giá/ngân sách cổng |
| (tiếp) | `min_level?`, `min_reputation?`, `require_verified_identity`, `require_entrance_test`, `entrance_question_count`, `entrance_pass_percent` | Điều kiện tham gia |
| (tiếp) | `nda_required`, `nda_text?`, `nda_version`, `sensitive_content`, `content_warning?`, `delete_files_after_close`, `files_purged_at?`, `hidden_by_owner_at?` | Bảo vệ dữ liệu nhạy cảm, NDA, xoá file sau khi đóng; lúc người thuê "xoá" dự án đã kết thúc (chỉ ẩn với chủ dự án — kiến trúc 3.36) |
| (tiếp) | `deadline?`, `submitted_for_approval_at?`, `published_at?`, `finish_requested_at?`, `grading_started_at?`, `closed_at?`, `was_escrowed`, `created_at`, `updated_at` | Mốc thời gian vòng đời. `was_escrowed` = đang giữ ký quỹ, để biết có cần hoàn khi huỷ không (về Nháp thì ký quỹ đã hoàn → `false`) |
| `samples` | `(project_id, id)` PK; `modality`; `storage_key?` (file MinIO) hoặc `content?` (jsonb cho text/pair/list, nén lz4); `original_name`, `content_type?`, `size_bytes?`, `sha256?` (NULL tới khi đọc xong file); `metadata` jsonb (lz4; kích thước ảnh, thời lượng…); `ingest_state` (`queued`, `processing`, `ready`, `failed`), `ingest_error?`, `ingest_source?` (link tải của nhập nguồn ngoài, xoá khi xong); `ingest_attempts`, `ingest_next_at?` (lỗi hạ tầng lúc nạp → thử lại giãn dần, worker chỉ nhận mẫu đã tới hạn — 3.60), `ingest_started_at?` (lúc worker nhận mẫu = **hạn thuê** với `jobs.lease`, chỉ có khi `processing`; mẫu quá hạn thuê mới được nhận lại, bản chốt kết quả phải còn đúng giá trị này — 3.77); `excluded_at?`, `excluded_reason?` (`report_accepted`, `auto_reports`); `question?` (câu hỏi RIÊNG, ≤ 1000 ký tự — NULL = dùng câu hỏi chung của dự án, 3.34) | Một mẫu cần gán nhãn — cũng chính là **câu hỏi** của bài (không còn bảng `tasks` riêng). **Không có bảng "lô nạp" (`datasets`)**: tiến trình nạp nằm ngay trên từng mẫu (`ingest_state`); mọi truy vấn nghiệp vụ chỉ thấy mẫu `ready` (bộ lọc toàn cục của EF), chủ dự án xem cả mẫu đang chờ / lỗi. **Phân vùng HASH(`project_id`) 64 phần** (`samples_p00..p63`). UNIQUE `(project_id, sha256, question) NULLS NOT DISTINCT WHERE sha256 IS NOT NULL` chống trùng: cùng nội dung + cùng câu hỏi là trùng, cùng nội dung khác câu hỏi là hai mẫu |
| `jobs` | `id` PK; `kind` (`export`, `zip_import`); `project_id` (FK, cascade); `dedupe_key`; `state` (`queued, processing, done, failed`); `payload` jsonb; `result?` jsonb; `progress`; `requested_by?`; `attempts`; `next_attempt_at?`; `error?` (≤ 1000); `created_at`, `started_at?`, `finished_at?`, `expires_at?` | **Việc nền** của project-svc, mọi loại chung một bảng (kiến trúc 3.46). Bộ chạy dùng chung `JobWorker` nhận việc bằng `FOR UPDATE SKIP LOCKED`, thử lại lỗi kỹ thuật với giãn cách, quá `jobs.lease` thì lấy lại, hết `jobs.max_attempts` → `failed`. UNIQUE từng phần `ux_jobs_dang_chay (kind, project_id, dedupe_key) WHERE state IN ('queued','processing')`. **`export`** (tạo file kết quả): `dedupe_key` = định dạng; `payload {format}`; `result {storageKey, fileName, contentType, sizeBytes, fingerprint, sampleCount}` — file ở `{projectId}/exports/{id}{đuôi}`; lần `done` mới thay lần cũ, vân tay trùng thì dùng lại file; API đọc `done` là `ready`. **`zip_import`** (giải nén ZIP ảnh): `dedupe_key` = khoá file ZIP (`ux_jobs_zip_khoa` UNIQUE: mỗi file một lần); `payload {storageKey, originalName, sizeBytes}`; `progress` = số file đã đọc; `result {imageCount, skippedCount}`; ghi mọi mẫu + chốt việc trong một transaction, xoá file ZIP. Việc ZIP đang chờ / đang chạy → dự án chưa publish được |
| `gold_items` | `id`; `project_id`; `sample_id` (FK `samples (project_id, id)`); `purpose` (câu kiểm tra hoặc bài test đầu vào); `expected_payload` jsonb, `expected_task_type`, `expected_schema_version` | Câu vàng và đáp án đúng; chấm ngay lúc nộp bài |
| `project_members` | `(project_id, user_id)` PK; `role` (`Owner, Labeler, Reviewer`); `state` (`Active, Blocked`); `blocked_by_owner_list`; `joined_at`, `updated_at` | Thành viên. Là cơ sở của phân quyền ngang (chống BOLA) |
| `project_invitations` | `id`; `project_id`; `email`; `user_id?`; `by_email`; `role`; `status`; `invited_by`; `expires_at`; `decided_at?` | Lời mời. Có thể mời theo email chưa có tài khoản |
| `invite_codes` | `id`; `project_id`; `code`; `max_uses?`, `used_count`; `expires_at?`, `revoked_at?`; `note?`; `created_by` | Mã mời. `xmin` chống vượt `max_uses` khi nhiều người nhập cùng lúc |
| `join_requests` | `id`; `project_id`; `user_id`; `status`; `message?`; `entrance_attempt_id?`, `score_percent?`; `decided_by?`, `decided_at?`, `reject_reason?` | Đơn xin tham gia dự án chế độ duyệt |
| `entrance_attempts` | `id`; `project_id`; `user_id`; `started_at`, `expires_at`, `submitted_at?`; `score_percent?`, `passed?` | Lượt làm bài test đầu vào |
| `project_consents` | `(project_id, user_id)` PK; `nda_signed_at?`, `nda_signed_name?`, `nda_version?`, `nda_text_hash?`; `content_warning_accepted_at?`; `ip?`, `user_agent?` | Bằng chứng đã đồng ý NDA và cảnh báo nội dung |
| `owner_labeler_lists` | `(owner_id, labeler_id)` PK; `kind` (ưu tiên hoặc chặn); `note?` | Danh sách riêng của người thuê. Chặn thì `blocked_by_owner_list` được đặt ở `project_members` |
| `labeler_ratings` | `(project_id, labeler_id)` PK; `owner_id`; `stars` (1–5); `comment?` | Người thuê đánh giá labeler |

#### Phần làm bài và nhãn (trước là task-svc và annotation-svc, nay cùng `project_db`)

Bài làm, nhãn và mẫu có **cùng vòng đời với dự án** nên nằm chung database: không còn bản sao dự án / mẫu / câu vàng / thành viên ở service khác, mở bài đọc thẳng `projects`, `samples`, `gold_items`, `project_members`.

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `project_collections` | `project_id` PK (FK `projects`); `paused_at?`; `finish_reason?` (`het_han, ket_thuc_som` — không giới hạn người làm, 3.38); `graded_at?`, `settled_at?` (chấm xong là chốt ngay — hai mốc cách nhau mili giây, 3.63), `passed_count?`; `final_progress?` jsonb (ảnh chụp tiến độ lúc đóng); `data_purged_at?`; `created_at` | **Đợt thu bài** của dự án, mở lúc admin duyệt. Mọi thao tác đổi trạng thái thu bài (nộp, tạm dừng, kết thúc sớm, huỷ) khoá dòng này trước (`FOR UPDATE`) — thứ tự khoá cố định `project_collections → attempts → samples` |
| `attempts` | `id` PK; `project_id`; `labeler_id`; `state` (`InProgress, Submitted, Expired, Cancelled, VoidedByOwner` — `VoidedByOwner` = chủ dự án chặn labeler lúc dự án Đang chạy / Tạm dừng: cả bài đang làm lẫn bài đã nộp bị huỷ, không được tính, 3.68; cột chuỗi nên không cần migration); `started_at`, `expires_at` (hạn làm = min(+48h, hạn chót dự án)), `submitted_at?`, `ended_at?`; `question_order` uuid[] (thứ tự câu đã trộn); `answered_count?`; `gold_total`, `gold_correct`, `gold_answers?` jsonb (câu trả lời câu vàng, chấm lúc nộp), `gold_correct_samples?` uuid[] (câu vàng làm đúng — xem lại bài chỉ báo đúng / sai, 3.45); `client_ip?`, `device_id?`; `comparable_count?`, `matched_count?`, `agreement_percent?`, `passed?`, `rewarded?`, `graded_at?` (kết quả chấm do quality trả về — là kết quả cuối cùng, không còn khiếu nại; 6 cột `appeal_*` đã bỏ ở 3.63) | Một bài = mọi câu của dự án. UNIQUE có điều kiện `ux_attempts_project_labeler_active` (`state IN ('InProgress','Submitted')`): mỗi người một bài đang làm hoặc đã nộp mỗi dự án. `xmin` khoá lạc quan |
| `annotations` | `(project_id, attempt_id, sample_id)` PK; `labeler_id?` (null = khách cổng link); `source` (`Professional`, `LinkGateway`, `Collaborative`); `payload` jsonb (nén **lz4**, không GIN) — **chỉ 6 cột** | Câu trả lời đã nộp: người nào (`labeler_id`, bài `attempt_id`) chọn gì (`payload`) cho câu nào (`sample_id`) — **bảng lớn nhất** về lâu dài. **Phân vùng HASH(`project_id`) 64 phần**. Không lưu những gì suy ra được: `status` (Submitted / Accepted / Excluded) tính từ `attempts.graded_at`, `passed` (cổng link luôn Accepted); thời điểm nộp / chốt lấy từ `attempts`; `task_type` = `projects.modality`, `schema_version` = 1. Chấm bài chỉ sửa **một dòng `attempts`**, không UPDATE nhãn. Nhãn chỉ INSERT lúc nộp / `gate.solved` |
| `sample_results` | `(project_id, sample_id)` PK; `tools` jsonb (kết quả gộp từng công cụ: `method, final, agrees, disputed…`); `fingerprint` (băm đầu vào); `computed_at` | **Bộ nhớ đệm** kết quả gộp. `fingerprint` đổi thì mới tính lại — mẫu cần tính được gửi sang quality-svc gộp qua gRPC `LabelAggregation` (kiến trúc 3.24, thuật toán gộp chỉ còn ở Python) |
| `sample_overrides` | `(project_id, sample_id)` PK, FK `samples (project_id, id)` cascade; `tools` jsonb (`{công cụ: kết quả}` người thuê chọn, đã chuẩn hoá — chỉ công cụ đã sửa); `consensus_hash` (SHA-256 kết quả số đông của các công cụ đó lúc sửa); `note?` (≤ 500); `edited_by`; `created_at`, `edited_at` | **Người thuê sửa kết quả cuối** của mẫu sau khi dự án chấm xong. Tách khỏi `sample_results` vì đây là dữ liệu người nhập, còn kia là bộ nhớ đệm xoá / ghi đè được. Áp **sau** bộ nhớ đệm khi trả `results` và tạo file; chỉ đổi kết quả xuất, không đổi chấm bài / tiền thưởng. `consensus_hash` lệch với hiện tại → báo "số đông đã đổi, xem lại" |
| (không có bảng lịch sử bài) | | Lịch sử một bài (nộp, chấm đạt / trượt) dựng lại từ chính các cột của `attempts` (`GET /annotations/attempts/{id}/history`, kiến trúc 3.31). Đã bỏ `attempt_history` |
| `sample_reports` | `id`; `attempt_id`; `project_id`; `sample_id` (FK `samples (project_id, id)`); `labeler_id`; `reason`; `note?`; `state` (`open, dismissed, excluded`); `created_at`, `resolved_by?`, `resolved_at?` | Labeler báo câu lỗi. Chỉ chủ dự án quyết định: loại câu thì **câu** bị đánh dấu `samples.excluded_at`, bị bỏ khỏi chấm và khỏi file kết quả (kiến trúc 3.65). Chỉ mục `ix_sample_reports_mau (project_id, sample_id) INCLUDE (state, created_at, reason)` cho màn gộp theo câu |
| `ingest_duplicate_counters` | `project_id` (PK, FK `projects`); `skipped_count`; `updated_at` | Số file bị bỏ vì trùng nội dung (và câu hỏi) với câu đã có — câu trùng bị xoá hẳn, chỉ còn bộ đếm này (3.65) |
| `search_sync_queue` | `project_id` (PK, **không có FK**); `version` bigint; `changed_at`; `attempts` int; `next_attempt_at?` | Hàng đợi đồng bộ index tìm kiếm (3.62): mỗi lần dự án / đợt thu bài đổi, `ProjectDbContext.SaveChanges` upsert một dòng (`ON CONFLICT` tăng `version`, đặt lại `attempts`, `next_attempt_at`) cùng transaction; `DongBoTimKiemWorker` nhận ≤ 500 dòng đến hạn (`FOR UPDATE SKIP LOCKED`), ghi `_bulk` rồi xoá dòng nếu `version` không đổi. Chỉ mục biểu thức `ix_search_sync_queue_den_han (coalesce(next_attempt_at, '-infinity'), changed_at)`. Dự án bị xoá vẫn phải có dòng (xoá tài liệu khỏi index) nên không có khoá ngoại |

### 2.5 quality (`quality_db`, Python, migration `001`)

**Không có bản sao dữ liệu của project-svc** (kiến trúc 3.22). Đề bài, bài nộp, nhãn, IP / thiết bị lúc nộp là dữ liệu của project-svc; quality đọc thẳng qua gRPC `QualityData` (`contracts/grpc/project/v1/quality_data.proto`) lúc chấm, lúc tính uy tín và lúc xét gian lận. Ở đây chỉ còn kết quả quality tự tính ra và trạng thái công việc của chính nó.

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `pending_attempts` | `attempt_id` PK; `project_id`; `queued_at`; `fraud_checked_at?`; `freetext_done_at?` | **Hàng chờ** (không phải bản sao): `attempt.submitted` chỉ ghi một dòng, worker đọc bài qua gRPC để xét gian lận và nhúng câu trả lời mở. Xong cả hai thì xoá dòng |
| `project_gradings` | `project_id` PK; `requested_at`; `correlation_id`; `graded_at?`; `majority_used?` (false nếu < 3 bài); `freetext_state?` (`pending`/`done`), `freetext_method?`; `reputation_at?`; `params?` jsonb (ngưỡng gộp theo loại, lệch công cụ số `numberTolerancePercent`, F1, cách so câu mở dùng lúc chấm — 3.45, 3.70) | Chuỗi xử lý của dự án đã đóng thu bài: `requested_at` → `graded_at` → `reputation_at`. `graded_at` null = chưa chấm xong (project-svc tạm không trả lời, hoặc chờ ml-svc) → worker chấm lại. `reputation_at` = đã cập nhật uy tín theo từng bài của dự án (cùng transaction), **sau khi** project-svc ghi xong `project.graded` (gRPC thấy mọi bài `graded`) |
| `sample_majorities` | `(project_id, sample_id)` PK; `status`; `final` jsonb; `label_count` | Kết quả đa số của từng câu |
| `freetext_vectors` | `(attempt_id, sample_id, tool)` PK; `project_id`; `model?`; `vector?` real[]; `created_at` | Embedding câu trả lời mở lấy từ ml-svc |
| `reputations` | `labeler_id` PK; `reputation` (0–100, số nguyên công bố); `score` (số thực 0–100); `gold_total`, `gold_correct`; `agree_total`, `agree_count`; `updated_at` | Uy tín — quality là chủ. Cập nhật dần theo từng bài đã chấm: `score` mới = (1 − α) × `score` cũ + α × điểm bài, α theo số câu được tính của bài (3.43). Các cột tổng cộng dồn từng bài, chỉ để hiển thị. `reputation` đổi thì phát `reputation.changed` |
| `fraud_cases` | `id` PK; `type`; `case_key`; `project_id?`; `user_ids` uuid[]; `evidence` jsonb; `status`; `created_at`, `updated_at`; `resolved_at?`, `resolved_by?`; `note?`; `blocked`; `penalties?` jsonb | Hồ sơ nghi gian lận. Admin xác nhận thì phát `fraud.case_confirmed`; có trừ uy tín (3.44) thì `penalties` = `[{userId, points, before, after}]` và phát `reputation.penalized` cho từng người |
| `jobs` | Cùng khuôn với bảng `jobs` của project (3.46), không có khoá ngoại. `kind` = `review`; `dedupe_key` = mã dự án; `expires_at` = kết quả dùng tới (`quality.review_cache_ttl`) | Việc nền "xem lại bài theo từng câu" (3.45): lần đầu có người mở thì xếp, bộ chạy `viec_nen.py` tính cho cả dự án, ghi `review_results`, chốt `done`. Chỉ giữ việc mới nhất của dự án. API đọc `queued`/`processing` là `pending`, `done` là `ready` |
| `review_results` | `(project_id, attempt_id)` PK; `labeler_id`; `questions` jsonb (`{sampleId: match \| mismatch \| skipped \| notCounted}`) | Kết quả từng câu của mỗi bài, xoá khi hết hạn / lưu trữ dự án |
| `project_archives` | `project_id` PK; `closed_at` (nhận `project.completed` / `cancelled`); `archived_at?`; `purged_at?` | Đồng hồ lưu trữ của quality (không phải bản sao trạng thái dự án) |
| `project_reports` | `project_id` PK; `summary` jsonb; `labelers` jsonb; `created_at` | Báo cáo chốt khi lưu trữ dự án (sau đó xoá kết quả trung gian) |

Đã bỏ (3.22): `projects`, `attempts`, `labels` (bản sao từ `project.published` / `attempt.submitted` — bảng `labels` cùng cỡ với bảng lớn nhất hệ thống), `project_collections` (danh sách bài / câu bị loại chép từ event), `fraud_submissions` (thời gian, IP, thiết bị của từng bài), `reputation_baseline` (di sản mô hình cũ, rỗng trên dữ liệu seed), `attempt_grades` (chép lại số câu so được / giống / câu vàng đã có trên `project.attempts`).

### 2.6 ledger (`ledger_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `accounts` | `code` PK (vd `labeler:{id}:available`, `escrow:project:{id}`); `balance` (VND, số nguyên); `created_at` | Tài khoản sổ cái — **số dư hiện tại**. `balance` là bộ đệm (= Σ vào − Σ ra), nguồn sự thật là `transfers` |
| `transfers` | `id` PK (bigint identity, thứ tự ghi); `type`; `reference` (sự việc gốc, vd `attempt:{id}`); `from_account`, `to_account`; `amount` (> 0, CHECK; nguồn ≠ đích, CHECK); `created_at`. UNIQUE `(type, reference, from_account, to_account)`; index `(from_account, id)`, `(to_account, id)`, `(created_at, id)` (job chép sang ClickHouse đọc theo trang, 3.48) | **Lịch sử** — mỗi hàng một lần chuyển tiền. Một sự việc = một hoặc vài hàng chung `(type, reference)`. Trigger chặn `UPDATE/DELETE/TRUNCATE`. Mô tả sinh từ `type`, không lưu (kiến trúc 3.47) |
| `project_escrows` | `(project_id, submission_round)` PK; `owner_id`; `state` (`Active, Closing, Closed, Returned`); `slots`; `reward_vnd`; `platform_fee_vnd`; `reserved_vnd`, `reserved_at`; `allow_link_gateway`; `gate_budget_vnd`, `gate_spent_vnd`, `gate_budget_sequence`; `expected_paid_attempts?`; `closing_is_cancel`; `closed_at?` | Ký quỹ theo (dự án, lần gửi duyệt). Chỉ **một** ký quỹ hiệu lực mỗi dự án: chỉ mục duy nhất một phần `ux_project_escrows_dang_giu (project_id) WHERE state <> 'Returned'`. `Returned` = lần gửi đã rút về Nháp, tiền đã trả (kèm "bia mở" giữ 0đ khi `project.returned_to_draft` tới trước yêu cầu ký quỹ) — 3.71. Mã giao dịch `escrow|refund|release:{dự án}:{lần}`. `Closing` là trạng thái chờ trả nốt cho bài đạt rồi mới hoàn tiền dư. Tên dự án trên màn Thống kê chi tiêu hỏi project-svc qua gRPC `LedgerData` lúc xem (không chép vào đây — 3.24) |
| `earnings` | `id` PK; `kind` (`GateClick, Referral, ProjectReward`); `source_id` (id nguồn: bài làm với `ProjectReward`, ClickId với `GateClick` / `Referral` — UNIQUE cùng `kind`); `project_id`, `link_id?`, `labeler_id`; `amount_vnd`; `earned_at`. Index `(project_id, kind)` (đếm bài đã trả thưởng), `(labeler_id, earned_at)` (thống kê thu nhập) | Khoản thu đã vào **thẳng** ví khả dụng `labeler:{id}:available` — không treo, không trạng thái (kiến trúc 3.52). Dùng để chống trả trùng, đếm suất đã trả, xét điều kiện hoa hồng và thống kê thu nhập |
| `withdrawals` | `id`; `labeler_id`; `amount_vnd` (người nhận nhận đủ — không khấu trừ thuế, 3.50); `bank_account`; `state` (`Requested, PendingApproval, Completed, Failed, Rejected`); `idempotency_key`; `reviewed_by?`, `reviewed_at?`; `failure_reason?`; `completed_at?`; `payout_overdue_notified_at?` (đã phát `withdrawal.payout_overdue` lúc nào — mỗi lệnh một lần; chỉ mục lọc `ix_withdrawals_cho_bao_qua_han` chọn lệnh `Requested` chưa báo; 3.66) | Lệnh rút tiền |
| `reconcile_requests` | `kind` PK (`toan_bo`); `requested_at` | Yêu cầu "đối chiếu toàn bộ" của admin, lưu bền để bản ledger nào lấy được khoá job cũng thấy; xoá sau khi làm xong, chỉ xoá bản đã đọc (3.77) |
| `reconciliation_alerts` | `key` PK (`yyyy-MM-dd:loại`, vd `2026-12-10:so_du_lech`); `last_alert_at`; `alert_count` | Lần cảnh báo kỹ thuật cuối của từng lỗi đối soát sổ cái: chống gửi trùng bền, cùng một ngày lệch nhắc tối đa mỗi 24 giờ; sạch lỗi thì xoá dòng (3.66) |
| `gate_clicks` | `click_id` PK; `link_id`, `project_id`, `sharer_id`; `sharer_amount_vnd`, `platform_amount_vnd`; `state`; `batch_id?`; `received_at`, `validated_at?`, `settled_at?` | Lượt vượt link đã được gate xác nhận, chờ trả cho sharer |
| (không có bảng giới thiệu) | | Quan hệ giới thiệu đọc view `v_referrals` của link lúc chi hoa hồng (3.32). Đã bỏ `ledger.referrals` |
| (view) `v_chuyen_cong` | `id`, `type`, `reference`, `provider` (lấy từ `gateway:{provider}`), `amount`, `created_at` — chỉ `Deposit` / `WithdrawalComplete` | Cho payment-svc đối soát nạp / rút với sổ cái, đọc qua role chỉ đọc `payment_reader` (3.32, 3.48) |
| `business_spending_daily` | `(business_id, day, project_id)` PK — `day` là ngày **giờ Việt Nam**, `project_id = 00000000-…` cho khoản không thuộc dự án (nạp tiền); `deposited_vnd` (nạp), `reserved_vnd` (đưa vào ký quỹ, mỗi lần gửi duyệt một lần), `reward_paid_vnd` (thưởng người làm), `gate_paid_vnd` (trả cổng link), `platform_fee_vnd` (phí nền tảng: phần phí bài đạt + phần nền tảng của lượt cổng link), `refunded_vnd` (hoàn / trả ký quỹ về ví khả dụng). Index phụ `ix_business_spending_daily_du_an (business_id, project_id, day)` | **Bảng tổng hợp** cho màn Thống kê chi tiêu của người thuê (3.72). Cộng bằng upsert TRONG cùng giao dịch ghi sổ (`LedgerWriter.GhiAsync`, sau bước kiểm `(type, reference)` đã ghi chưa nên giao dịch lặp không cộng hai lần); đối chiếu lại với `transfers` bằng `ChiTieuDoiChieu` (seed / việc nền). Thay bảng `invoices` đã bỏ |

### 2.7 payment (`payment_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `payment_intents` | `id` PK; `business_id`; `amount_vnd`; `provider` (vnpay, momo, zalopay, manual_transfer); `status`; `idempotency_key`; `provider_txn_id?`; `checkout_url?`; `transfer_code?`, `transferred_at?`; `failure_code?`, `reject_reason?`; `reviewed_by?`; `last_checked_at?`; `created_at`, `completed_at?` | Ý định nạp tiền. Xong thì phát `deposit.confirmed` |
| `payouts` | `id` PK (= mã lệnh rút); `labeler_id`; `amount_vnd` (số phải chuyển = số xin rút); `bank_account`; `status` (`Requested, Succeeded, Failed`); `provider_txn_id?` (mã giao dịch ngân hàng admin nhập, UNIQUE khi có); `failure_reason?`; `reviewed_by?` (admin chốt); `created_at`, `completed_at?`; `xmin` (chốt đồng thời); index lọc `ix_payouts_cho_chi (created_at) WHERE status = 'Requested'`; `ix_payouts_nguoi_rut (labeler_id, status)` (lọc "chỉ tài khoản bị khoá", 3.67) | Lệnh chi tiền rút, **admin chi bằng tay**: chuyển khoản ở ngân hàng rồi bấm "Đã chuyển" (mã giao dịch) hoặc "Không chuyển được" (lý do → tiền về ví). Kiến trúc 3.49 |
| `gateway_reconcile_requests` | `day` PK; `requested_at` | Yêu cầu "đối soát lại ngày X" của admin, lưu bền; xoá sau khi ngày đó đối soát xong, chỉ xoá bản đã đọc (3.77) |
| `gateway_reconciliations` | PK `(day, provider)` (`provider = '*'` là dòng tổng ngày, cũng là dấu ngày đã đối soát); `ledger_status` (`khop, lech`); `system_count/total_vnd`, `ledger_count/total_vnd`; `mismatch_count`; `summary` (lời thường); `detail` jsonb (mã lệnh — cho đội kỹ thuật); `checked_at` | Kết quả đối soát lệnh nạp / rút của payment ↔ sổ cái theo ngày Việt Nam và kênh (3.48; bỏ phía cổng ở 3.49). Mỗi lệch còn là một việc tay `doi_soat_cong` ở admin |

### 2.8 link (`link_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `links` | `id`; `owner_id?` (null nếu tạo ẩn danh); `code` (mã rút gọn); `destination_url`, `domain`; `campaign_id?`; `password_hash?`; `expires_at?`; `status`, `status_reason?`; `creator_ip_hash?` | Link rút gọn |
| `campaigns` | `id`; `owner_id`; `name` | Chiến dịch gom link |
| `api_keys` | `user_id` PK; `prefix`, `key_hash` | Khoá gọi API rút gọn, chỉ lưu băm |
| `blocked_domains` | `domain` PK; `reason`; `created_by` | Tên miền cấm làm link đích |
| `referral_codes` | `user_id` PK; `code` | Mã giới thiệu |
| `referrals` | `referred_id` PK; `referrer_id`; `status`; `flag_reasons?`; `claim_ip_hash?`; `decided_by?`, `decided_at?` | Quan hệ giới thiệu. Nghi gian lận thì chờ admin duyệt. Ledger đọc qua view `v_referrals` (chỉ `active`) |

### 2.9 gate (Postgres `gate_db` + Redis + ClickHouse)

| Kho | Đối tượng | Ý nghĩa |
|---|---|---|
| ClickHouse | `click_events` (ReplacingMergeTree theo `click_id`, partition theo tháng, TTL 13 tháng): `click_id`, `event_time`, `kind`, `outcome`, `link_id`, `owner_id`, `campaign_id?`, `project_id?`, `label_count`, `revenue_vnd`, `ip_hash_day`, `referrer_host` | Mọi lượt truy cập. Truy vấn toàn là aggregate (thống kê sharer). `ReplacingMergeTree` làm bản giao trùng không đếm đôi |
| Redis (`redis-gate`, AOF `everysec`, `noeviction`) | `gate:session:{id}` phiên, `gate:jti:{jti}` token chưa dùng, `gate:ip:{link}:{ipNgày}` chống trùng IP, `gate:sample:{id}:n` số nhãn cổng của mẫu (trần cứng), `gate:issued:{dự án}` tổng tiền gate đã phát (chỉ tăng, dùng chung mọi pod), `gate:fail:*` / `gate:block:*` đếm trượt + chặn IP, `gate:failq:{ip}` id câu của phiên trượt gần nhất (phiên sau tránh phát lại, kiến trúc 3.69; khoá `gate:linklock:*` đã bỏ); stream `gate:events` (hai consumer group `outbox`, `clickhouse`) + `gate:events:dead` (mục lỗi để riêng) | Đường nóng, không chạm Postgres. Nộp bài = một script Lua nguyên tử (kiến trúc 3.54) |
| Postgres | chỉ `outbox`, `processed_events` | Không còn bản sao (kiến trúc 3.32): dự án, mẫu, câu vàng, ngân sách, link đọc thẳng view `v_gate_*` của project / ledger / link vào bộ nhớ `GateCatalog` — warm-up trước khi mở cổng HTTP, đọc lại mỗi `gate.cache_refresh_interval`; mẫu + câu vàng mỗi dự án đọc một lần |

### 2.10 notification (`notification_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `notifications` | `id`; `user_id`; `type`; `title`, `body`, `link?`; `amount_vnd?`; `merged_count` (gộp thông báo cùng loại); `read_at?`; `email_state`, `email_attempts`, `email_next_at?`, `email_sent_at?`, `email_error?`; `email_cursor?` | Thông báo trong ứng dụng, kèm trạng thái gửi email. **Thông báo toàn hệ thống** (kiến trúc 3.55) là **một** dòng, `user_id` = mã dành riêng `00000000-0000-0000-0000-000000000001` (mọi người) / `…0002` (labeler) / `…0003` (người thuê) / `…0004` (admin — việc vận hành cho cả nhóm admin, vd lệnh rút quá hạn chưa chuyển, id dòng = id lệnh rút, 3.66); đọc thì ghép theo vai trò trong JWT; `read_at` luôn trống (đã đọc tính từ `broadcast_cursors`); `email_cursor` = người nhận cuối của đợt email (duyệt `v_contacts` theo `user_id`) |
| `email_preferences` | `(user_id, type)` PK; `email_enabled` | Tuỳ chọn nhận email theo loại |
| `language_preferences` | `user_id` PK; `language` | Ngôn ngữ thông báo |
| `transactional_emails` | `id`; `user_id?`; `to_email`, `display_name`; `subject`, `body`; `state`; `attempts`; `next_at?`, `sent_at?`, `error?` | Email giao dịch (xác thực, đặt lại mật khẩu) có thử lại. `body` **giữ nguyên sau khi gửi** — bằng chứng nội dung đã gửi (3.56); mỗi lần gửi còn một bản ghi lịch sử request chiều "ra" |
| `broadcast_cursors` | `user_id` PK; `read_upto` | Con trỏ "đã đọc thông báo toàn hệ thống tới lúc nào" của từng người (3.55): tối đa một dòng mỗi người, chỉ khi đã đọc; xoá khi cũ hơn hạn giữ. Bảng `realtime_tickets` đã bỏ: vé WebSocket ký HMAC, không lưu |
| (không có bảng liên lạc) | | Địa chỉ liên lạc (email, tên, vai trò) đọc view `v_contacts` của identity lúc gửi (3.32) — luôn là giá trị mới nhất. Người nhận của từng event (chủ dự án, người rút) đi **trong payload** (`ownerId`, `labelerId`) |

### 2.11 admin (`admin_db`)

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `settings` | `key` PK; `value` jsonb; `version`; `updated_by`, `updated_at` | Setting hệ thống. Đổi thì `version` tăng và phát `setting.changed` |
| `dlq_alert_state` | `queue` PK (tên hàng chờ lỗi `.dlq`); `alerted_at`; `depth` | Trạng thái "đã báo" của cảnh báo hàng chờ lỗi: nhiều bản admin và pod mới sau cuốn chiếu không báo lại ngay; hàng về dưới ngưỡng thì xoá dòng (3.77) |
| `setting_history` | `id`; `key`; `old_value?`, `new_value`; `version`; `changed_by`, `changed_at`; `reason?` | Lịch sử đổi setting |
| `announcements` | `id`; `title`, `body`; `audience`; `send_email`; `created_by`, `created_at` | Thông báo toàn hệ thống |
| `workspace_templates` | `id`; `code`, `name`, `description`; `modality`; `label_schema` jsonb (kèm câu hỏi chung); `suggested_redundancy?`, `suggested_unit_price_vnd?`; `active`; `version`; `updated_by`, `updated_at` | Mẫu bài toán dựng sẵn để người thuê tạo dự án nhanh |
| `tags` | `id`; `code`, `name`; `kind` (lĩnh vực hoặc ngôn ngữ); `hidden`; `merged_into?` | Danh mục thẻ. Gộp thẻ thì phát `tag.merged` |
| ClickHouse `admin.request_log` | `id` (UUID v7); `time`; `direction` (`in` client → hệ thống, `out` hệ thống → bên thứ ba); `user_id`; `correlation_id`; `status` (0 = không có trả lời); **`request`** JSON `{protocol, from, to, service, client_ip, method, url, headers: [[tên, giá trị]…], content_type, body}`; **`response`** JSON `{status, duration_ms, error, headers, content_type, body}`; `body = {kind: none / text / file / text_large, size, sha256, text?}` | **Lịch sử request** (3.56, một bảng 3.57): giữ nguyên header (thứ tự, header lặp) + nội dung (không che) làm bằng chứng; file chỉ SHA-256 + kích thước. MergeTree, partition theo ngày giờ VN, `ORDER BY (time, id)`, bloom filter `id` / `correlation_id` / `user_id`, `CHECK isValidJSON`. TTL 30 ngày (`ttl_only_drop_parts`). Admin đọc Kafka, ghi lô có token chống trùng; message hỏng → log Error kèm message gốc. Chỉ thêm (`admin_ch` không có quyền sửa / xoá) |
| ClickHouse `admin.thong_ke_ngay` | `ngay` (Date, giờ VN); `new_users`, `identities_verified`, `accounts_blocked`, `projects_published`, `projects_graded`, `projects_completed`, `attempts_submitted`, `deposits_vnd`, `withdrawals_vnd`, `labeler_payouts_vnd`, `fraud_cases_confirmed` (Int64); `tong_hop_luc`; `tong_hop_boi` (`job` / mã admin); `lan_tong_hop` (UUID) | **Thống kê ngày đã chốt** (3.57): mỗi ngày đã qua một dòng, đủ bốn nguồn (identity, project, ledger — ngày đã khép đối soát, quality) qua gRPC `StatsSource`. Job 00:00 + nút "Tổng hợp ngay" thêm các ngày còn thiếu; không sửa, không xoá; đọc `LIMIT 1 BY ngay` |

Bảng `audit_events`, `audit_counted`, `stats_daily` **đã bỏ** (3.56); trang tổng quan đọc `admin.thong_ke_ngay` (3.57). Database ClickHouse cũ `request_log` (3.56) không còn dùng — `ch-init` không tự xoá, người vận hành xoá tay.

### 2.14 reco (Postgres `reco_db` + Redis `redis-reco` + ClickHouse database `reco`) — kiến trúc 3.39

| Kho | Đối tượng | Ý nghĩa |
|---|---|---|
| Postgres | `tag_dictionary` (`idx` int identity 1–65535 PK, `kind` domain\|language\|modality\|tool\|pass_tool, `code`, `merged_into` int null; unique (`kind`, `code`)) | Từ điển thẻ → số nhỏ dùng trong hồ sơ. Chỉ thêm; gộp thẻ = ghi `merged_into` |
| Postgres | `labeler_profile` (`user_id` PK, `counters` bytea, `updated_at`, `version`) | Bảng GỐC sở thích, MỘT dòng mỗi labeler (kiến trúc 3.61): mỗi thẻ 10 byte `[idx uint16][a float32][b float32]`; a, b đã quên tới `updated_at`; cộng mới = `a·0,5^(ngày / reco.affinity_half_life_days) + w`, khoá dòng `FOR UPDATE` |
| Postgres | `hidden_projects` (`user_id`, `project_id`, `created_at`) | Labeler bấm "Không quan tâm" |
| Postgres | `model_versions` (`version`, `slot` production\|candidate, `kind`, `file_key`, `loaded_at`) | Lịch sử mô hình reco-svc đã nạp |
| Postgres | `liked_projects` (`user_id`, `project_id`, `created_at`, `reminded_at`; PK 2 cột đầu, index lọc `reminded_at IS NULL`) | Dự án labeler đã thích (3.40), tối đa 200 / người; `reminded_at` = đã nhắc sắp hết hạn |
| Postgres | `outbox`, `processed_events` | Chống trùng consumer |
| Redis | `aff:{u}` (bytes hồ sơ: 8 byte mốc + `counters`, 30 phút), `ex:{u}` (tập loại trừ / thành viên / người thuê chặn, 7 ngày), `feed:{u}:{phiên}` (200 id + điểm, nhị phân, 15 phút, không bao giờ sửa), `served:{u}:{phiên}`, `seen:{p}` (HyperLogLog người đã thấy), `skip:{u}` (dự án đã lướt qua → "số lần:giây", 3 ngày — 3.40), `evd:{eventId}` (hành vi frontend đã nhận, 2 ngày), stream `reco:events`; `ex:{u}` thêm `l:{pid}` đã thích | `volatile-lru` — chỉ đẩy khoá có hạn (mọi khoá cache); stream `reco:events` và `seen:{p}` không có hạn nên không bị đẩy |
| ClickHouse | `reco_events` (`event_id`, `event_time`, `user_id`, `project_id`, `kind` impression\|open\|not_interested\|start\|submit\|pass\|fail\|abandon, `position`, `session_id`, `request_id`, `model_version`, `ab_group`; ReplacingMergeTree, TTL 90 ngày) | Hành vi |
| ClickHouse | `feed_served` (thẻ đã trả + `features` Array(Float64) theo `DacTrung.Ten`, `score`, `p_start`, `p_pass`, `explore`; TTL 90 ngày) | Dữ liệu học của ml-svc |
| ClickHouse | `reco_daily` (SummingMergeTree, materialized view từ `reco_events`) | Gộp theo ngày / nhóm A/B / mô hình |

View của project cho reco (role `reco_reader`, chỉ SELECT): `v_reco_projects` (dự án đã publish + đặc trưng: số bài nộp / đang làm / đã bắt đầu, trung vị giây mỗi câu, `accepting`, `tools` = công cụ của tập nhãn kèm câu hỏi / lớp), `v_reco_exclusions` (đã nộp / bị chặn / thành viên), `v_reco_owner_blocks`, `v_reco_preview_samples` (MỘT mẫu mỗi dự án, hệ thống tự lấy: mẫu thật tạo sớm nhất, chỉ dự án đang chạy, không NDA / nhạy cảm / riêng tư, không câu vàng). Không có công tắc bật / tắt: dự án nào được phép cũng luôn có 1 mẫu (cột `projects.preview_enabled` đã bỏ ở migration `BoCongTacXemTruoc`).

### 2.12 ml (`ml_db`, pgvector)

| Bảng | Cột | Ý nghĩa |
|---|---|---|
| `embedding_cache` | `model`; `content` (nguyên văn câu đã chuẩn hoá); `dim`; `embedding` vector; `created_at`; `last_used_at` (index); duy nhất `EXCLUDE USING hash ((model || E'\n' || content) WITH =)` | Cache embedding theo nguyên văn câu (3.58 — không băm, hai câu khác nhau không bao giờ chung vector), tránh nhúng lại cùng một câu |

### 2.13 media (không DB) và gateway

- **media**: không có bảng. Token xem file là chuỗi **ký bằng khoá `MEDIA_GRANT_KEY`** (đã mã hoá, tự hết hạn), nên không cần lưu. Từ C23 media-svc không còn watermark / bộ đệm đĩa / volume `media-cache`: phát một kiểu duy nhất là proxy file gốc từ MinIO (có `Range`); bản xem trước dùng chung ghi MinIO `_preview/v2/`.
- **gateway**: Redis `redis-gateway` chỉ chứa bộ đếm rate limit; mốc thu hồi phiên nạp từ identity lúc khởi động.

### 2.15 assistant (`assistant_db`) — kiến trúc 3.80

| Bảng | Cột chính | Ý nghĩa |
|---|---|---|
| `conversations` | `id` PK; `user_id`; `role` (`business` / `labeler` / `admin`, chốt lúc tạo); `title?` (câu hỏi đầu cắt 60 ký tự); `created_at`, `last_message_at`; `last_seq`; `busy_until?` (giữ lượt); `last_client_message_id?`, `last_question_seq?`, `last_reply_seq?` (chống gửi trùng; `last_reply_seq` trống = câu đó chưa có câu trả lời) | Một cuộc trò chuyện với trợ lý. Index `(user_id, last_message_at DESC, id DESC)` cho danh sách keyset, `(last_message_at)` cho worker dọn |
| `messages` | `id`, `created_at` (PK 2 cột); `conversation_id`; `seq`; `sender` (`user` / `assistant`); `text`; `page?` (trang FE lúc hỏi); `actions?` jsonb (thẻ `{label, href}`); `tools_used?` text[] | Tin nhắn. **Chia phân vùng RANGE theo ngày UTC** (`messages_pYYYYMMDD`), không FK, không phân vùng DEFAULT; index `(conversation_id, seq)` trên từng phân vùng. Không lưu dữ liệu công cụ trả về. Phân vùng quá `assistant.retention_days` bị bỏ nguyên (worker `PhanVungWorker`) |

Kiến thức nghiệp vụ theo vai + trang không nằm trong DB: file `KienThuc/{business,labeler,admin}.json` đóng trong image, nạp RAM lúc khởi động.

---

## 3. API HTTP

Mọi API client đi qua **gateway** (`:8080`, ở demo là `:18080`). Gateway kiểm JWT (Bearer) cho các route cần auth, rồi chuyển tiếp. `X-Internal-Key` bảo vệ `/internal/*`, và `/internal/*` **không** được gateway định tuyến ra ngoài.

### 3.1 Bảng định tuyến gateway

| Đường dẫn ngoài | Service | Auth ở gateway |
|---|---|---|
| `/auth/*` | identity | không |
| `/me`, `/me/*`, `/users/*` | identity | Bearer |
| `/projects/feed` (Priority 2) | **reco** | Bearer |
| `/reco/*` | reco | Bearer |
| `/projects`, `/projects/*` | project | Bearer |
| `/tasks/*` | project (phần làm bài) | Bearer |
| `/annotations/*` | project (phần nhãn) | Bearer |
| `/ledger/*` | ledger | Bearer |
| `/payments/webhooks/*` | payment | không (webhook ký HMAC của cổng) |
| `/payments/*` | payment | Bearer |
| `/links`, `/links/*` | link | không ở gateway (tạo ẩn danh được); từng action tự kiểm quyền |
| `/g/*`, `/go/*` | gate | không (trang vượt link công khai) |
| `/gate/*` | gate | Bearer |
| `/media/v/*` | media | không (token nằm trong URL, vì `<img>` không gửi được header; timeout 600 s) |
| `/notifications/realtime` | notification | không (xác thực bằng vé một lần) |
| `/notifications/*` | notification | Bearer |
| `/admin/*`, `/templates`, `/tags` | admin | Bearer |
| `/quality/*` | quality | Bearer |
| `/assistant/*` | assistant | Bearer (route `Timeout` 90 s) |

`ml` không có route ngoài. Nó chỉ nhận gọi nội bộ từ quality.

### 3.2 API theo service (đường dẫn trên gateway)

**identity** — đăng ký và phiên: `POST /auth/register`, `/auth/login`, `/auth/2fa/verify`, `/auth/refresh`, `/auth/logout`, `/auth/verify-email`, `/auth/forgot-password`, `/auth/reset-password`. Cá nhân: `GET /me`, `GET|PUT /me/profile` (; `PUT /me/skills` đã bỏ — sở thích chọn lúc đăng ký, 3.38), `POST /me/avatar/upload-url`, `PUT /me/avatar`, `POST /me/password`, `POST /me/logout-all`, `GET /me/level`, `GET|POST /me/2fa/*`, `GET|PUT /me/identity-verification` (+ `/upload-url`, `/submit`; người thuê cần được duyệt mới publish — KYB đã bỏ, 3.50). Người dùng: `GET /users/public`, `/users/suggest`, `/users/leaderboard`; admin `GET /users/admin`, `GET /users/admin/profiles?ids=` (cấp độ, uy tín, trạng thái — hồ sơ gian lận), `POST /users/admin/{id}/block|unblock`, `/2fa/reset`, duyệt `/identity-verifications/{id}/approve|reject`. Nội bộ: `GET /internal/session-revocations`, `POST /internal/users/lookup`, `GET /internal/users/{id}/invoice-buyer`. Khác: `GET /.well-known/openid-configuration`, `GET /.well-known/jwks.json`.

**project** — vòng đời: `POST /projects`, `GET /projects`, `GET /projects/{id}` (chủ dự án nhận thêm khối `can`: 20 cờ `{allowed, code, reason}` — `editInfo|editSchema|editPricing|editChannels|editEligibility|editProtection|upload|editGold|publish|editTags|editRetention|pause|resume|finishEarly|cancel|delete|addMembers|blockMember|withdrawSubmission` (`withdrawSubmission` = nút "Huỷ gửi duyệt": mở khi Chờ ký quỹ / Chờ duyệt, lúc đó `cancel` đóng với mã `dang_gui_duyet_dung_huy_gui_duyet` — 3.71; `blockMember` tắt khi dự án Đang chấm: `dang_cham_khong_chan_duoc`, 3.68) — tính từ đúng hàm chặn của domain, 3.59), `GET /projects/{id}/join-check` (labeler: `{allowed, code, reason}` tham gia được không), `GET /projects/{id}/readiness`, `PATCH /projects/{id}` (sửa cấu hình theo nhóm `info|labelSchema|pricing|channels|eligibility|protection|tags|retention`; câu hỏi chung nằm trong `labelSchema.question`; `pricing` chỉ còn `rewardVnd|slots|deadline` — ngưỡng đạt, lấp suất trống, ngưỡng khớp, lệch công cụ số là setting chung chốt lúc đăng, 3.70; tập nhãn khai công cụ `relation` → 400 `cong_cu_da_bo`), `POST .../publish|pause|resume|finish|cancel` (`cancel` = đóng hẳn, chỉ Nháp / Tạm dừng), `POST .../withdraw-submission` ("Huỷ gửi duyệt": Chờ ký quỹ / Chờ duyệt → Nháp, hoàn ký quỹ); phản hồi dự án cho chủ có thêm `statusReason`, `returnedBy`, `submissionRound`; admin `GET /projects/pending-approval`, `POST /projects/{id}/approve`, `POST /projects/{id}/reject {reason}` (bắt buộc lý do; dự án về **Nháp** để người thuê sửa, ký quỹ hoàn — không đóng hẳn). Dữ liệu: `POST .../uploads` (xin link upload thẳng MinIO), `POST .../samples` (dòng JSON / file đã upload), `POST .../samples/zip` (`{key, name}` của ZIP ảnh đã upload thẳng qua `/uploads` → 202 phiếu giải nén nền — 3.41), `POST .../samples/import` (nguồn ngoài), `GET .../samples` (+ `?state=ready|failed|processing|all`, mặc định `all`; `?trangThai=` là tên cũ; `?ids=`), `GET .../samples/status` (kèm `zipImports[]`, `skippedDuplicates`), `PUT .../samples/{sampleId}/question` (câu hỏi riêng của mẫu, chỉ khi nháp), `DELETE .../samples/failed`, `GET|POST|DELETE .../gold-items`. Thành viên: `GET|POST .../members`, `.../members/batch`, `POST .../members/{u}/block|unblock`, `DELETE .../members/{u}`, `POST .../join`, `.../leave`; mã mời: `POST|GET|DELETE .../invite-codes`, `POST /projects/join-by-code` (+ `/preview`); xin vào: `POST .../join-requests`, `GET .../join-requests`, `POST .../join-requests/{r}/approve|reject`; lời mời: `GET /projects/invitations/mine`, `POST .../invitations/{i}/accept|decline`; test đầu vào: `POST .../entrance-test/attempts` (+ `/{a}/submit`); NDA: `GET .../terms`, `POST .../consent`; danh sách riêng: `GET|PUT|DELETE /projects/labeler-lists/*`; đánh giá: `PUT .../ratings/{labelerId}`; chợ dự án DỰ PHÒNG của labeler: `GET /projects/market` (chỉ dự án làm được ngay: còn nhận bài, chưa quá hạn chót, chưa nộp, không bị chặn, đủ cấp độ / uy tín / xác minh; mới nhất trước — feed cá nhân hoá ở reco, `GET /projects/recommended` đã bỏ — 3.39). Xem như labeler (chủ dự án): mẫu xem trước luôn có, không còn API bật / tắt (hệ thống tự lấy 1 mẫu; `GET /projects/{id}` có `previewBlockedReason`), bài xem thử `GET /projects/{id}/trial` (kèm `previewSampleId`), `POST /projects/{id}/trial/check`. Nội bộ: gRPC `QualityData` ở cổng 9102 cho quality (mục 4.1).

**project — làm bài** (giữ tiền tố `/tasks` cũ) — `POST /tasks/projects/{p}/attempt` (bắt đầu bài), `GET /tasks/attempts/{a}`, `POST .../submit` (body `{answers:[{sampleId, data}]}` — cả bài một lần; **nháp nằm ở localStorage của frontend**, backend không lưu), `.../abandon`, `.../reports`; `GET /tasks/me/attempts` (mỗi bài kèm `projectName` + `projectAvailable`; dự án đã chặn người gọi → `null` / `false`, vẫn giữ dòng bài; tên lấy theo lô, 3.68), `GET /tasks/projects/{p}/slots|progress|attempts|reports` (`reports` gộp theo câu, không lộ người báo), `POST /tasks/projects/{p}/samples/{s}/reports/resolve` (`dismiss|exclude` cả câu). Admin: `GET /tasks/admin/attempts/{a}` (xem một bài bất kỳ — hồ sơ gian lận), `POST /tasks/admin/projects/{p}/purge` (xoá báo lỗi). Không còn `/internal/projects/{id}/close-check` (đóng dự án kiểm tại chỗ, cùng transaction).

**project — nhãn** (giữ tiền tố `/annotations` cũ) — `GET /annotations/mine`, `GET /annotations/projects/{p}`, `.../results` (kết quả gộp), `PUT` / `DELETE .../results/{sampleId}/override` (chủ dự án sửa kết quả cuối của mẫu sau khi chấm xong), `.../distribution`, tạo file kết quả **chạy nền** (3.41): `POST .../exports {format}` → 202, `GET .../exports`, `GET .../exports/{jobId}` (`queued → processing → ready | failed`), `GET .../exports/{jobId}/file` (tải, stream qua service) — `GET .../export?format=` đồng bộ đã bỏ, `GET /annotations/attempts/{attemptId}/history` (lịch sử theo bài — nhãn không có id riêng).

**quality** — `GET /quality/projects/{p}/summary`, `GET /quality/projects/{p}/labelers`, `GET /quality/me`, `GET /quality/projects/{p}/attempts/{a}/review` (labeler / admin — kết quả từng câu, 3.45); admin `POST /quality/admin/projects/{p}/archive`, `GET /quality/admin/fraud-cases[/{id}]`, `POST .../fraud-cases/{id}/resolve`.

**ledger** — `GET /ledger/me/balance|transactions|earnings` (`transactions`: chỉ lần chuyển chạm ví của chính người gọi, dòng có `description` kèm tên dự án, `projectId`, `projectName` — 3.59), `POST /ledger/withdrawals`, `GET /ledger/withdrawals/mine`, `GET /ledger/projects/{p}/cost`; **thống kê chi tiêu người thuê** `GET /ledger/me/spending/summary|projects|monthly` (số tổng, bảng theo dự án có lọc + phân trang, chuỗi theo tháng; tham số `from`, `to` = ngày giờ VN `yyyy-MM-dd`, `projectId`) và `GET /ledger/me/spending/statement` ("Xuất hoá đơn": file PDF `application/pdf` tải về, tối đa 12 tháng, gateway giới hạn `gateway.rate_limit_export_per_minute` lần / phút) — 3.72; hoá đơn `/ledger/invoices/*` đã bỏ; admin `GET /ledger/admin/reconciliation` (đọc kết quả job đối soát: từng ngày đã khép, lần đối chiếu toàn bộ, tiền nằm chờ quá lâu ở lệnh rút / ký quỹ — 3.48; **không còn màn admin dùng** từ 3.66, giữ cho đội kỹ thuật và E2E), `POST /ledger/admin/reconciliation/run[?full=true]` (202; `full=true` ghi yêu cầu bền vào `reconcile_requests` rồi mới đánh thức job — không mất khi bản khác đang giữ khoá, 3.77; E2E / hồi quy dùng), `/admin/withdrawals`, `POST .../withdrawals/{id}/approve|reject`.

**payment** — `GET /payments/deposits/providers`, `POST /payments/deposits` (+ `/manual`, `/{id}/transferred`, `/{id}/sync`), `GET /payments/deposits/{id}`; admin `GET /payments/admin/deposits`, `POST .../{id}/approve|reject`; chi tiền rút bằng tay `GET /payments/admin/payouts?status=requested|succeeded|failed&lockedOnly=true&id={maLenhRut}&page&pageSize` (`id` = đúng một lệnh theo khoá chính, bỏ qua status / lockedOnly; mỗi dòng kèm `accountLocked`, `accountLockReason` — trạng thái khoá tài khoản người rút đọc từ view `v_user_status`, `null` nếu identity không đọc được; `lockedOnly=true` chỉ lệnh của người đang bị khoá, xét tối đa 5000 tài khoản khoá gần nhất, 503 `du_lieu_tam_thoi_khong_doc_duoc` nếu không đọc được danh sách khoá; 3.67), `POST /payments/admin/payouts/{id}/paid {bankTxnRef}`, `POST /payments/admin/payouts/{id}/fail {reason}` (409 `lenh_chi_da_chot` / `ma_giao_dich_trung`); đối soát nạp / rút `GET /payments/admin/reconciliation?days=30`, `POST /payments/admin/reconciliation/run[?day=yyyy-MM-dd]` (202; có `day` = đối soát lại ngày đã xong, ghi yêu cầu bền vào `gateway_reconcile_requests` — 3.48, 3.77); webhook `POST /payments/webhooks/momo|zalopay`, `GET /payments/webhooks/vnpay`.

**link** — công khai: `POST /links`, `/links/bulk`, `GET /links/quick`, `/links/api-shorten`; labeler (chia sẻ link): `GET|PUT|DELETE /links[/{id}]`, `POST|GET /links/campaigns`, `POST|GET /links/api-key`; giới thiệu: `GET /links/referrals/me`, `POST /links/referrals/claim`; admin: `GET /links/admin/by-code/{code}` (tra link theo mã, 404 `khong_tim_thay`), `POST /links/admin/{id}/disable`, tên miền cấm `GET|POST|DELETE /links/admin/blocked-domains` (ô tên miền nhận cả link đầy đủ — tự tách `https://www.casino.com/abc` → `casino.com`; không ra tên miền hợp lệ → 400 `ten_mien_khong_hop_le`; 3.67), giới thiệu nghi ngờ `GET /links/admin/referrals/flagged`, `POST .../{id}/approve|reject`.

**gate** — công khai: `GET /g/{code}` (trang vượt link), `POST /g/{code}/sessions`, `POST /g/sessions/{id}/submit` (đạt: `redirectUrl`; trượt: `failCount`, `failLimit`, `attemptsLeft` — "làm bài khác" là mở phiên mới cùng link, không còn `nextLinkUrl` / `link_da_truot`, kiến trúc 3.69; đủ số lần trượt: `blocked`, `blockedUntil`), `GET /go/{code}`. Thống kê: `GET /gate/stats/me/daily|top-links|sources|outcomes`.

**notification** — `GET /notifications/me`, `/unread-count`, `POST /{id}/read`, `/read-all`, `GET|PUT /preferences`, `GET|PUT /language`, `POST /notifications/me/realtime-ticket`, `GET /notifications/realtime` (WebSocket).

**admin** — setting `GET|PUT /admin/settings[/{key}]`, `/{key}/history`; thẻ `GET|POST|PUT /admin/tags`, `/hide|show|merge`, `GET /tags`; mẫu `GET|POST|PUT /admin/templates` (tạo không nhận `code` — hệ thống sinh mã từ tên, trùng thì `-2`, `-3`…; sửa không đổi mã; 3.67), `/activate|deactivate`, `GET /templates[/{id}]`; vận hành `GET /admin/requests` (lịch sử request: lọc `direction`, `service`, `method`, `status` = `2xx|4xx|5xx|0`, `userId`, `correlationId`, `path`, `from`, `to`; con trỏ `before`, trả `items` + `nextCursor`), `GET /admin/requests/{id}` (header + nội dung hai chiều), `GET /admin/stats/overview?from&to` (tổng quan; `unavailable` liệt kê nguồn chưa trả lời, chỉ số của nguồn đó `null`); không còn `GET /admin/manual-actions`, `/{id}/resolve` và `GET /admin/system-health` (bỏ ở 3.74: ca dữ liệu hỏng / lỗi kỹ thuật đi qua email đội kỹ thuật); thông báo `POST|GET /admin/announcements`.

**reco — tìm kiếm** (3.62) — `GET /projects/search?q=&modality=&domain=&language=&tool=&minReward=&maxQuestions=&deadlineBefore=&noEntranceTest=&sort=relevance|reward|deadline|newest&cursor=&pageSize=` → `{ items: FeedCard[], nextCursor, total, facets: {modality, domains, languages, tools: [{key, count}]} | null, requestId, sessionId: "tim_…" }` (facets chỉ ở trang đầu; sort lạ / `minReward < 0` / `maxQuestions < 1` → 400; `maxQuestions` lọc `question_count <= maxQuestions`; dự án quá hạn chót không có trong kết quả; `es-search` sập → 503 `tim_kiem_tam_ngung`). `GET /projects/search/suggest?q=` → tối đa 8 `{id, name}`. Index Elasticsearch `projects` (alias của `projects_v2`) trên container `es-search` — **project-svc ghi** (từ `search_sync_queue`), reco-svc chỉ đọc; trường xem kiến trúc 3.62.

**reco** — `GET /projects/feed?cursor=&pageSize=&order=` (`for_you` mặc định = feed cá nhân hoá, gợi ý sập thì trả danh sách không cá nhân hoá thay vì 500 — 3.59; `newest` = tab Mới nhất cùng dạng thẻ; `liked` = dự án đã thích, sắp hết hạn trước; không có số người làm), `PUT|DELETE /reco/likes/{projectId}` (thích / bỏ thích, 3.40), nội bộ `POST /reco/internal/remind-liked` (chạy ngay một vòng nhắc), `POST /reco/events` (lượt hiện / mở / không quan tâm theo lô, ≤ 100). Nội bộ (`X-Internal-Key`): `GET /reco/internal/catalog`, `POST /reco/internal/refresh`.

**assistant** (3.80) — `POST /assistant/conversations` → 201; `GET /assistant/conversations?cursor=&limit=` (keyset, `nextCursor`); `GET /assistant/conversations/{id}/messages?beforeSeq=&limit=` (`hasMore`); `POST /assistant/conversations/{id}/messages {clientMessageId, text, page}` → `{question, reply}` (409 `dang_tra_loi`, 503 `tro_ly_ban`); `DELETE /assistant/conversations/{id}` → 204; `GET /assistant/suggestions?page=` (câu hỏi mẫu của trang). Cuộc trò chuyện của người khác → 404.

**media** — `GET /media/xt/{token}` (bản xem trước DÙNG CHUNG trên thẻ chợ — ảnh 1080 / clip 15 giây, `Cache-Control: public`, 3.40), `GET /media/v/{token}` (xem file gốc qua proxy, có `Range`; token hết hạn → 410 `link_het_han`; từ C23 không còn watermark / HLS / API giải mã), `GET /health`. **ml** (nội bộ) — `GET /internal/model`, `POST /internal/embeddings`, `POST /internal/reco/train` (chạy ngay một lần học mô hình gợi ý; bình thường chạy mỗi đêm; 409 `dang_hoc` nếu có lần học khác đang chạy — 3.77).

---

## 4. Giao tiếp giữa service

### 4.1 HTTP đồng bộ giữa service (rất ít)

| Người gọi | Người nhận | API | Mục đích |
|---|---|---|---|
| gateway | identity | `GET /internal/session-revocations` | Nạp mốc thu hồi phiên lúc khởi động (cộng thêm nghe `user.sessions_revoked`) |
| project | identity | **gRPC** `IdentityData.LookupUsers` (`identity:9101`, cùng khoá) | Tra username/email khi mời thành viên, kiểm điều kiện lúc vào dự án **và lúc mở bài** (khoá, cấp, uy tín — thay bảng `labeler_cache`, 3.24). Identity lỗi → 503, không cho vào / mở bài |
| project | quality | **gRPC** `LabelAggregation.AggregateSamples` (`quality:9201`, cùng khoá) | Gộp nhãn đã chốt cho kết quả / file xuất của người thuê — thuật toán gộp chỉ còn ở quality (3.24). Chỉ mẫu chưa có trong `sample_results`; quality lỗi → 503 |
| identity | project | **gRPC** `LabelerStatsData.GetApprovedCounts` / `GetLeaderboard` (`project:9102`) | Số câu được chấp nhận (tính cấp / huy hiệu, "cấp độ của tôi") và bảng xếp hạng — thay `approved_count` / `labeler_daily_stats` (3.24). Có cache trong identity (`identity.stats_cache_ttl`) |
| ledger | project | **gRPC** `LedgerData.GetProjectNames` (`project:9102`) | Tên dự án trên màn Thống kê chi tiêu và bản kê xuất file (thay `project_escrows.name`, 3.24; 3.72) |
| ledger | identity | `POST /internal/users/lookup` | Kiểm tài khoản bị khoá **ngay lúc rút tiền** (thay bảng `blocked_users`). Identity lỗi → 503, không cho rút |
| link | identity | `POST /internal/users/lookup` | Lấy `registeredAt` khi nhận mã giới thiệu (thay bảng `known_users`) |
| ledger | identity | `GET /internal/users/{id}/invoice-buyer` | Họ tên đã xác minh + email người thuê, in lên bản kê chi tiêu khi xuất (3.72) |
| quality | project | **gRPC** `QualityData` (`project:9102`, HTTP/2, metadata `x-internal-key`): `GetProject`, `ListSubmittedAttempts`, `StreamLabels` (stream), `FindSharedSubmitters`, `GetLabelerSubmissionStats` | Đọc đề bài, bài nộp, nhãn lúc chấm / áp dụng chấm (kết quả từng bài để cập nhật uy tín) / xét gian lận — thay các bảng bản sao (3.22). Chỉ worker và lần chấm gọi, không phải đường nóng; project-svc lỗi thì việc nằm trong hàng chờ, vòng sau làm tiếp. Báo cáo chất lượng gọi lúc chủ dự án mở (lỗi → 503) |
| gate | project, ledger, link | **đọc view** `v_gate_*` (role `gate_reader`) | Nạp bộ nhớ cổng link lúc khởi động (warm-up) và mỗi `gate.cache_refresh_interval` (3.32, thay gRPC `GateData`) |
| assistant | identity, project, ledger, payment, link, admin, reco | **API GET công khai** (không phải `/internal`) gọi thẳng dịch vụ, chuyển nguyên `Authorization` của người dùng | Công cụ đọc của trợ lý (3.80): chỉ GET, chỉ dữ liệu người dùng được xem; không phải đường nóng nghiệp vụ. Dịch vụ chủ lỗi → công cụ báo lỗi cho model, câu trả lời vẫn ra |
| quality | ml | `POST /internal/embeddings` | Nhúng câu trả lời mở để chấm theo nghĩa. Lỗi thì worker thử lại vòng sau, không làm hỏng việc chấm |
| admin | identity, project, ledger, quality | **gRPC** `StatsSource.GetCoverage` + `GetDailyStats` (`identity:9101`, `project:9102`, `ledger:9105`, `quality:9201`, cùng khoá) | Job 00:00 / nút "Tổng hợp ngay" (việc nền, không trên đường request): mỗi service đếm trên chỉ mục của mình các ngày **đã chốt** (`ready_through`; hỏi quá → `FAILED_PRECONDITION`), admin ghi vào `admin.thong_ke_ngay` (3.57) |
| gate, link | (ngoài) | Turnstile, kiểm URL | Chống bot và kiểm link đích. Mỗi lần gọi ra ngoài (cả cổng thanh toán, nhập nguồn ngoài, SMTP) là một bản ghi lịch sử request chiều "ra" (3.56) |
| payment | (ngoài) | MoMo, VNPay | Cổng thanh toán thật hoặc giả lập |

### 4.2 Event qua RabbitMQ

Exchange `datn.events` (topic). Mỗi consumer có queue riêng, tên dạng `<service>.<sự-kiện>`, vd `quality-svc.attempt-submitted`. Danh sách dưới trích tự động từ code (`IEventProcessor<T>`, `AddEventConsumer`, `Consumer(...)`, và lệnh phát event).

| Event | Phát | Nhận | Ý nghĩa |
|---|---|---|---|
| `user.registered` | identity | — | Đăng ký mới. notification không nghe nữa — đọc view `v_contacts` (3.32) |
| `user.email_verification_requested`, `user.password_reset_requested` | identity | notification | Gửi email xác thực / đặt lại mật khẩu |
| `user.email_verified` | identity | project | Cho phép tạo/ publish dự án |
| `user.blocked` | identity | notification, project | Khoá: project huỷ bài đang làm (mở bài mới thì project hỏi identity qua gRPC — 3.24; ledger hỏi identity lúc rút) |
| `user.unblocked` | identity | notification | Mở khoá |
| `user.sessions_revoked` | identity | (gateway nghe riêng) | Thu hồi phiên |
| `user.identity_verification_submitted`, `user.identity_verified`, `user.identity_rejected`, `user.two_factor_changed` | identity | notification | Xác minh danh tính, 2FA |
| `badge.awarded`, `level.changed` | identity | notification | Huy hiệu, cấp độ |
| `project.publish_requested` (v2, có `submissionRound`) | project | ledger, admin | Xin giữ ký quỹ lần gửi thứ `submissionRound`. `projectName` cho tiêu đề hàng chờ duyệt của admin; ledger không chép tên (hỏi qua gRPC lúc xuất hoá đơn) |
| `project.returned_to_draft` | project | ledger, notification | Dự án về Nháp: `{projectId, ownerId, submissionRound, by: admin_rejected\|owner_withdrew\|approval_expired, reason?}`. Ledger trả ký quỹ lần đó (idempotent, đúng ở mọi thứ tự — 3.71); notification báo khi bị từ chối / quá hạn. **Không phải** `project.cancelled` |
| `project.grading_applied` | project | identity | project-svc **đã ghi** kết quả chấm vào bài làm: identity xếp labeler có bài đạt vào `level_dirty` (3.24) |
| `escrow.reserved` (v2, có `submissionRound`) | ledger | project | Đủ tiền → `PendingApproval` (chỉ khi đúng lần đang chờ ký quỹ; lần cũ bị bỏ qua) |
| `escrow.rejected` (v3, có `ownerId`, `submissionRound`) | ledger | project, notification | Thiếu tiền → về `Draft` (cũng chỉ khi đúng lần) |
| `project.published` | project | ledger, notification | Dự án chạy: ledger chốt điều khoản tiền, notification báo (phần làm bài mở đợt thu bài ngay trong transaction duyệt). quality (3.22) và gate (3.32) không nghe nữa. reco nghe bằng queue riêng mỗi bản (`reco-svc.catalog-refresh.*`, 3.78) để nạp lại danh mục RAM — cùng với `project.cancelled` và `project.collection_finished` |
| ~~`export.requested`~~ | — | — | **Đã bỏ (3.46)**: tạo file kết quả là dòng `jobs` kind `export`, bộ chạy việc nền của project-svc làm |
| `member.added/blocked/unblocked/removed` | project | notification (`added`; `blocked` khi `via = project`, 3.68) | Thông báo / nhật ký (phần làm bài đọc thẳng `project_members`) |
| `join_request.submitted/decided`, `project.invitation_created` | project | notification | Xin vào / lời mời |
| `project.paused`, `project.resumed` | project | reco (queue riêng mỗi bản, 3.78) | Tạm dừng / tiếp tục. gate đọc trạng thái qua view (3.32); reco chỉ đánh dấu nạp lại danh mục RAM |
| `attempt.submitted` (v2) | project | quality | Nộp cả bài (nhãn đã ghi cùng transaction). v2 chỉ là **tín hiệu** — không mang câu trả lời; quality xếp bài vào hàng chờ, đọc nhãn qua gRPC |
| `project.collection_finished` | project | quality | Đóng thu bài → quality ghi yêu cầu chấm, đọc bài + nhãn qua gRPC (mọi bài đã commit trước event này) |
| `project.graded` (v2, có `ownerId`) | quality | project, ledger, notification | Kết quả chấm từng bài, ledger trả thưởng bài đạt (identity nghe `project.grading_applied` thay vì event này) |
| `reputation.changed` | quality | identity | Tín hiệu uy tín đổi: identity xếp labeler vào hàng tính lại cấp (điểm đọc view `v_reputations`, 3.32) |
| `fraud.case_confirmed` | quality | identity | Khoá/hạ uy tín do gian lận |
| ~~`attempt.appeal_opened`~~, ~~`attempt.appeal_resolved`~~ | — | — | **Đã bỏ 12/2026 (3.63)** — không còn khiếu nại kết quả bài |
| `project.completed`, `project.cancelled` | project | quality, ledger, notification | Đóng hẳn dự án (cancelled chỉ từ Nháp / Tạm dừng), ledger hoàn ký quỹ còn dư |
| `deposit.confirmed` | payment | ledger, notification | Nạp tiền thành công → cộng ví người thuê |
| `payout.requested` | ledger | payment | Lệnh chi sau khi duyệt rút |
| `payout.completed`, `payout.failed` (v2, có `labelerId`, `netAmountVnd`) | payment | ledger, notification | Chi xong / lỗi (lỗi thì ledger chuyển ngược, trả tiền về ví) |
| `withdrawal.review_requested`, `withdrawal.rejected` | ledger | notification | Rút tiền cần admin duyệt / bị từ chối |
| `withdrawal.payout_overdue` (`withdrawalId`, `userId`, `amountVnd`, `approvedAt`) | ledger | notification | Lệnh rút đã duyệt quá `ledger.stuck_payout_after` chưa chuyển — một lần mỗi lệnh; notification báo cả vai trò admin, link `/admin/chi-tien?id=` (3.66) |
| `funds.earned`, `refund.issued`, `escrow.released` | ledger | notification, admin (đếm) | Khoản thu vào ví khả dụng (thưởng / vượt link / hoa hồng), hoàn tiền, nhả ký quỹ |
| ~~`gate.budget_changed`~~ | — | — | **Đã bỏ (3.32)**: gate đọc view `v_gate_budgets` của ledger |
| `gate.solved` | gate | project | Khách vượt link đã gán nhãn. **Đi bằng Kafka (3.75)**: topic `gate.solved`, khoá `projectId`, lỗi → `gate.solved.dlt` |
| `click.validated` | gate | ledger | Lượt click hợp lệ → trả tiền sharer vào ví khả dụng. **Đi bằng Kafka (3.75)**: topic `gate.click-validated`, khoá `sharerId`, lỗi → `gate.click-validated.dlt` |
| `link.activated`, `link.disabled` | link | ledger (`disabled`) | Bật/tắt link. gate đọc link đang chạy qua view `v_gate_links` (3.32) |
| `referral.registered` | link | — | Quan hệ giới thiệu. ledger đọc view `v_referrals` lúc chi hoa hồng (3.32) |
| `referral.flagged/rejected` | link | — | Giới thiệu nghi gian lận |
| `setting.changed` | admin | — | Admin đổi setting. Không ai đồng bộ theo event nữa — mọi service đọc view `v_settings` (3.32) |
| ~~`settings.snapshot`, `settings.snapshot_requested`~~ | — | — | **Đã bỏ (3.32)** |
| `tag.merged` | admin | project, identity | Gộp thẻ |
| `system.announcement` | admin | notification | Thông báo toàn hệ thống |
| `ops.technical_alert` | EventConsumer dùng chung (ca dữ liệu hỏng / code lỗi), ledger (đối soát ký quỹ còn tiền), payment (đối soát cổng), gate (lượt vượt link không ghi được) | notification | Ca kỹ thuật theo từng ca → email `ops.alert_email`, mỗi ca một lần theo `caseKey` (3.74; thay `manual_action.required` / `.resolved`) |
| `ops.dlq_alert` | admin | notification | Lỗi kỹ thuật trong DLQ vượt ngưỡng → email đội kỹ thuật (3.29) |
| `sensitive_document.viewed` | identity | — | Admin xem giấy tờ nhạy cảm |

**Lưu ý:** từ 3.32 không service nào đồng bộ setting theo event (đọc view `v_settings`). Từ 3.56 admin không còn consumer bind `#` (nhật ký audit đã bỏ) — và từ 3.74 admin không nghe event nào (bỏ `manual_action.required`); event có cột "Nhận" là — vẫn phát để service sau này cần thì bind.

### 4.3 Bảo đảm của kênh event

- **Outbox**: ghi cùng transaction, nên không mất event dù broker đang lỗi.
- **At-least-once** nên có `processed_events` ở phía nhận để chống trùng.
- **Hợp đồng nghiêm ngặt**: trường lạ trong payload làm message vào DLQ. Message hỏng vào DLQ để lại log `Error` đi Elasticsearch (Kibana) — không còn màn hình / cảnh báo DLQ trên admin (3.27).
- Các event của cùng một dự án đi **nhiều queue khác nhau**, nên có thể đến lộn thứ tự. Vì vậy quality dùng `pg_advisory_xact_lock` theo `project_id` khi chấm, và các bản sao có cột `*_at` / `version` / `sequence` để bỏ qua dữ liệu cũ. Vòng đời thu bài (tạm dừng, kết thúc, huỷ, nộp) không còn qua event nữa — cùng database với dự án nên khoá dòng `project_collections` là đủ.

---

## 5. Luồng nghiệp vụ chính

### 5.1 Đăng ký và đăng nhập
```
Client → POST /auth/register ──► identity: tạo users, account_tokens, ghi outbox
         identity ──user.registered──► (không ai nghe); notification đọc view v_contacts lúc gửi (3.32)
         identity ──user.email_verification_requested──► notification: gửi email
Client → POST /auth/verify-email ──► identity: users.email_verified_at; ──user.email_verified──► project
Client → POST /auth/login ──► (2FA? POST /auth/2fa/verify) ──► trả access JWT 15 phút + refresh token
Gateway: kiểm chữ ký JWT bằng JWKS của identity; chặn token phát trước mốc trong session_revocations
Client → POST /auth/refresh: xoay refresh token (generation+1); dùng lại token cũ thì thu hồi phiên
```

### 5.2 Nạp tiền
```
Người thuê → POST /payments/deposits ──► payment: tạo payment_intents, trả checkout_url
→ thanh toán ở cổng (VNPay / MoMo / ZaloPay) → cổng gọi webhook /payments/webhooks/*
   (hoặc chuyển khoản thủ công: POST /payments/deposits/manual → /transferred → admin duyệt)
payment: xác minh HMAC, cập nhật intent ──deposit.confirmed──► ledger: gateway:… → business:{id}:available
                                                           └──► notification
```

### 5.3 Publish dự án (saga)
```
POST /projects → PATCH labelSchema (kèm câu hỏi chung) / pricing / channels / eligibility
→ /uploads → PUT MinIO → POST /samples (mỗi file một mẫu `queued`; worker xử lý → `ready`/`failed`)
  | /uploads (a.zip) → PUT MinIO → POST /samples/zip {key} (việc `jobs` kind `zip_import`; bộ chạy việc nền giải nén → mẫu `ready`) | /samples/import (nguồn ngoài)
→ (tuỳ chọn) dòng JSON kèm "question" hoặc PUT /projects/{id}/samples/{sampleId}/question: ngữ cảnh / câu hỏi riêng của mẫu, tuỳ chọn (3.34)
→ POST /projects/{id}/publish: Draft → PendingEscrow, submissionRound + 1, phát project.publish_requested
ledger: giữ ký quỹ S×(R+phí) + ngân sách cổng, idempotent theo (projectId, submissionRound)
   đủ tiền → escrow.reserved ──► project: PendingApproval
   thiếu   → escrow.rejected ──► project: về Draft, ghi status_reason; notification báo
admin → GET /projects/pending-approval → POST /projects/{id}/approve
project: Running + mở project_collections (cùng transaction)
         ──project.published──► ledger, notification   (gate đọc view v_gate_projects, 3.32)
admin POST /reject {reason} | người thuê POST /withdraw-submission | quá 72 giờ không duyệt
  → project: về Draft (statusReason, returnedBy) ──project.returned_to_draft──► ledger hoàn ký quỹ lần đó; notification báo (từ chối / quá hạn)
  → sửa xong publish lại = lần gửi mới, ký quỹ mới (3.71)
```

### 5.4 Labeler tham gia và làm bài
```
GET /projects/market (hoặc /projects/recommended) → chọn dự án
Điều kiện: cấp độ, uy tín, xác minh danh tính, NDA (POST .../consent), test đầu vào, vào theo chế độ:
   công khai: POST .../join         mã mời: POST /projects/join-by-code       cần duyệt: POST .../join-requests
   project ghi project_members (phát member.added cho notification)
POST /tasks/projects/{p}/attempt: project đọc projects + project_collections + project_members, hỏi identity qua gRPC
   (khoá / cấp / uy tín — cùng hàm điều kiện với lúc vào dự án; identity lỗi → 503),
   khoá project_collections, kiểm còn suất → tạo attempts (hạn 48h, question_order = mẫu chưa loại + câu vàng)
   trộn câu vàng lẫn câu thật, labeler không phân biệt được
Frontend lưu nháp từng câu vào localStorage (backend không biết, không gọi API)
POST /tasks/attempts/{a}/submit {answers:[{sampleId, data}]}: một transaction (khoá project_collections → attempts)
     ├ kiểm body: trùng câu / câu không thuộc bài / data không phải object → 400; vượt task.attempt_max_bytes → 400
     ├ chấm câu vàng ngay (gold_correct / gold_total, gold_answers)
     ├ INSERT annotations (project, bài, câu, labeler, source, payload) cho các câu thật
     ├ đánh dấu Submitted (xmin chống nộp đôi)
     └ outbox: attempt.submitted (tín hiệu) ──► quality (pending_attempts → worker xét gian lận qua gRPC)
POST /tasks/attempts/{a}/abandon: huỷ bài (bắt đầu lại được khi dự án còn nhận bài)
```

### 5.5 Đóng thu bài, chấm, trả thưởng
```
Điều kiện đóng: đủ S bài nộp (lúc nộp)  |  hết deadline (BaiLamWorker)  |  POST /projects/{id}/finish (đóng ngay)
project, MỘT transaction: các bài InProgress → Expired; Running → Grading;
   phát project.collection_finished {bài cần chấm, câu bị loại}
quality: ghi project_gradings rồi chấm ngay — đề bài, bài nộp, câu bị loại, nhãn đọc qua gRPC (khoá advisory theo dự án);
   project-svc không trả lời → yêu cầu nằm chờ, worker viec_cho chấm lại (không DLQ)
   cham_du_an: gộp đa số từng câu (xem phần thuật toán), tính matched/comparable → agreementPercent,
               đạt khi % ≥ pass_threshold_percent (đã chốt trong dự án, 3.70) VÀ đúng hết câu vàng (< 3 bài: chỉ xét câu vàng)
   có freetext: gọi ml-svc lấy embedding
   phát project.graded {từng bài: %, đạt/trượt}
   uy tín: worker thấy project-svc đã ghi kết quả (gRPC: mọi bài graded) → với TỪNG bài:
           score = (1 − α) × score cũ + α × điểm bài (α theo số câu của bài) → reputations,
           phát reputation.changed nếu điểm công bố đổi
       ├─► ledger: trả thưởng R cho bài đạt (kind ProjectReward, vào số dư khả dụng); chặn vượt S suất
       ├─► project: ghi attempts.passed, agreement_percent (nhãn tự thành Accepted / Excluded — suy ra từ bài)
       │            phát project.grading_applied ──► identity: level_dirty → CapDoWorker hỏi số câu qua gRPC
       │                                                  (LabelerStatsData) → cấp / huy hiệu
       │            CHỐT NGAY trong cùng transaction (mục 5.6)
       └─► notification
```

### 5.6 Chốt ngay sau khi chấm (không còn khiếu nại — 3.63)
```
Kết quả chấm là cuối cùng: labeler trượt không có đường khiếu nại; không còn hạn chờ (trước 12/2026: 3 ngày).
project-svc nhận project.graded → MỘT transaction (khoá đợt thu bài FOR UPDATE):
   project_collections.graded_at + settled_at + passed_count (= số bài ĐƯỢC THƯỞNG), Grading → Completed,
   phát project.completed {PassedAttemptCount}          (giao lại project.graded → dừng ở bước ghi mốc, không chốt hai lần)
ledger: đã trả đủ số bài được thưởng?  có → hoàn phần ký quỹ còn lại, escrow Closed
                                       chưa → escrow Closing, trả nốt khi project.graded tới rồi tự hoàn
        (hai event đi hai queue nên project.completed có thể tới trước project.graded — Closing xử lý, NC-B-01)
```

### 5.7 Rút tiền
```
Labeler → POST /ledger/withdrawals (Idempotency-Key): ledger hỏi identity (khoá?), kiểm số dư (không khấu trừ thuế, kiến trúc 3.50)
   Withdrawal luôn khởi tạo ở PendingApproval; ledger tự duyệt (Duyet(null) = hệ thống) hoặc phát
   withdrawal.review_requested để admin duyệt (POST /ledger/admin/withdrawals/{id}/approve|reject)
   khi duyệt: Requested, chuyển available → payout:in_flight (đủ số xin rút) ──payout.requested──► payment
payment: ghi payouts (Requested) vào hàng chờ chi; admin chuyển khoản ở ngân hàng rồi bấm
   "Đã chuyển"        : payout.completed ─► ledger: in_flight → gateway:manual_transfer;  notification
   "Không chuyển được": payout.failed    ─► ledger: chuyển NGƯỢC, trả lại toàn bộ
```

### 5.8 Cổng vượt link (labeler chia sẻ link)
```
Labeler → POST /links (hoặc /links/bulk) ──► link: kiểm domain bị cấm, quét URL; link Active ──► gate thấy qua view v_gate_links (≤ gate.cache_refresh_interval, 3.32)
Khách → GET /g/{code}: gate lấy link từ Redis, kiểm mật khẩu / hết hạn
Khách → POST /g/{code}/sessions: tạo phiên trong Redis (chống trùng IP trong ngày)
Khách gán một vài nhãn (câu thật + câu vàng) → POST /g/sessions/{id}/submit
gate: kiểm câu vàng, ghi click_events vào ClickHouse
   ├ trượt ─► đếm trượt theo IP (đủ N lần → chặn IP); khách "làm bài khác" = POST /g/{code}/sessions CÙNG link, bộ câu mới (3.69)
   ├ gate.solved ─► project (lưu annotations nguồn cổng link)
   └ click.validated ─► ledger: trả sharer vào ví khả dụng (GateClick), trừ ngân sách cổng (gate đọc view v_gate_budgets, 3.32)
Khách → GET /go/{code}: chuyển tới link đích
Labeler → GET /gate/stats/me/*: thống kê từ ClickHouse
Link vi phạm: link.disabled ─► gate dừng, ledger dừng trả
```

### 5.9 Xem file mẫu (một kiểu duy nhất, C23)
```
Frontend cần hiển thị ảnh / video / âm thanh của một mẫu
→ backend cấp URL dạng /media/v/{token} (token ký bằng MEDIA_GRANT_KEY, gắn người xem, hết hạn)
→ trình duyệt <img src=…> GET /media/v/{token} (qua gateway, không cần header Authorization)
media: kiểm token (sai → 403, hết hạn → 410), stream file GỐC từ MinIO qua proxy, hỗ trợ Range (tua video / âm thanh)
Video cắt đoạn: frontend phát đúng [segmentStart, segmentEnd] trong metadata; video nạp xong là sẵn sàng, không còn bước chờ media
Chống sao chép: chỉ ở frontend — che nội dung khi rời trang hoặc mở công cụ nhà phát triển (C24)
```

### 5.10 Cập nhật setting (đồng bộ cấu hình)
```
admin → PUT /admin/settings/{key}: ghi settings + setting_history, version+1, phát setting.changed
mọi service (kiến trúc 3.32): warm-up đọc view v_settings của admin_db (role settings_reader) vào bộ nhớ trước khi nhận việc,
  đọc lại mỗi settings.reload_interval — không bản sao, không event đồng bộ (setting.changed không còn service nào nghe — 3.56)
```
