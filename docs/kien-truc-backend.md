# Kiến trúc Backend — Hệ thống gán nhãn dữ liệu cộng đồng

**Phiên bản:** 1.0 · **Kiểu kiến trúc:** Microservices, event-driven
**Tài liệu nguồn:** [Đặc tả chức năng](../dac-ta-he-thong-gan-nhan-cong-dong.md)

---

## 1. Nguyên tắc thiết kế

| # | Nguyên tắc | Hệ quả cụ thể |
|---|---|---|
| 1 | Mỗi service một **datastore container riêng**, chọn theo access pattern | Service A không ghi được dữ liệu service B: khác tiến trình, khác credential. Đọc chéo chỉ qua **view do chủ dữ liệu mở**, bằng role chỉ `SELECT` được view đó (mục 3.32) |
| 2 | Không gọi HTTP đồng bộ giữa các service trong đường nóng | Giao tiếp qua event; dữ liệu chéo đọc qua view của chủ, đọc nhiều thì nạp vào bộ nhớ + warm-up (mục 3.32) — không giữ bảng bản sao |
| 3 | Tiền không bao giờ đi qua transaction phân tán | `ledger-svc` là service duy nhất ghi số dư; mọi thứ khác là saga |
| 4 | Đường ghi nóng phải mỏng | `task`/`annotation`/`gate`: validate → ghi → phát event. Tính toán nặng đẩy sang worker |
| 5 | ML chỉ gợi ý, không bao giờ ghi nhãn cuối | Ranh giới cứng ở mục 2.6 đặc tả |
| 6 | Outbox cho mọi event, idempotency cho mọi consumer | RabbitMQ là at-least-once |

**Chọn ngôn ngữ theo lực đẩy, không theo sở thích:**

- **C# (.NET 10 LTS)** — mặc định cho toàn bộ nghiệp vụ. Không dùng .NET 9: bản STS đã hết hỗ trợ từ 5/2026, sẽ bị Trivy báo CVE ở `NC-A-10`.
- **Python** — `quality`, `ml`, `fraud`: hình học gộp nhãn (numpy), nhúng câu trả lời mở, SAM đều nằm sẵn trong hệ sinh thái numpy/PyTorch. Viết lại bằng C# là lãng phí. (Dawid–Skene / Krippendorff alpha / STAPLE từng là lý do chọn Python — đã bỏ ở mục 3.42.)
- **Node.js/TypeScript** — `collab`: cần CRDT (Yjs) để merge thao tác đồng thời và hàng đợi offline (FR-03, FR-08). .NET không có thư viện tương đương ở mức production.

---

## 2. Bản đồ service

```
                                  ┌──────────────────┐
   Web app (Next.js) ────────────►│   api-gateway    │  :8080
   Trang vượt link   ────────────►│ Ocelot · authN   │
   API công khai (FS-05) ────────►│  rate limit      │
                                  └────────┬─────────┘
                                           │  định tuyến thẳng tới service (màn hình cần nhiều
                                           │  nguồn thì frontend gọi song song nhiều API — luật 3)
  ┌──────────┬───────────┬───────────┬─────┴─────┬───────────┬──────────┐
  ▼          ▼           ▼           ▼           ▼           ▼          ▼
identity  project    (làm bài)  (nhãn)       link        gate      media
 :8101     :8102     /tasks   /annotations   :8107       :8108      :8109
identity_db project_db ─── cùng project_db ── link_db   ClickHouse  (không DB)
  │          │           │           │           │           │          │
  └──────────┴───────────┴───────────┴───────────┴───────────┴──────────┤
                                                                        │
                              ┌─────────────────────┐                   │
                              │      RabbitMQ       │◄──────────────────┘
                              │  topic: datn.events │
                              └──────────┬──────────┘
                                         │
   ┌───────────┬──────────┬──────────────┼───────────┬───────────┬──────────┐
   ▼           ▼          ▼              ▼           ▼           ▼          ▼
 quality      ml       fraud          ledger      payment     collab      admin
  :8201     :8202     :8203           :8105       :8106       :8301      :8111
 Python     Python    Python            C#          C#        Node        C#
quality_db   ml_db   fraud_db        ledger_db  payment_db  collab_db  admin_db
                                                                        ▲
                                                    notification :8110 ─┘
                                                     notification_db
```

### 2.1. Bảng service

**14 service** (gateway + 13 service nghiệp vụ; `assistant-svc` thêm 15/12/2026, mục 3.80). `api-gateway` chỉ có Redis (rate limit). 15 service nghiệp vụ mỗi cái một datastore riêng — 4 trong số đó có thêm Redis riêng, và `gate-svc` dùng ClickHouse thay Postgres. Chi tiết ở mục 3.2.

| Service | Port | Database | Lang | Sở hữu (bảng gốc) | Lực đẩy tách |
|---|---|---|---|---|---|
| `api-gateway` | 8080 | redis-gateway | C# | — | Edge: authN, rate limit, Turnstile, correlationId |
| `identity-svc` | 8101 | identity_db | C# | users, credentials, sessions, roles, 2fa, profiles, reputation, badges | Bảo mật: DB chứa hash mật khẩu tách khỏi mọi thứ |
| `project-svc` | 8102 | project_db | C# | projects (tập nhãn, mỗi công cụ kèm câu hỏi — mục 3.34, 3.35), samples (kèm tiến trình nạp `ingest_state`, ngữ cảnh riêng `question`; không còn bảng `datasets`), gold_items, entrance_tests, **project_members**; làm bài: project_collections, attempts, sample_reports; nhãn: annotations (6 cột — mục 3.25), sample_results — bảng đệm kết quả gộp, quality-svc gộp qua gRPC (mục 3.21, 3.24) | State machine vòng đời dự án — bài làm và nhãn cùng vòng đời nên cùng database (trước là task-svc :8103 và annotation-svc :8104) |
| `ledger-svc` | 8105 | ledger_db | C# | accounts, transfers, earnings, escrows | **Nhất quán tuyệt đối** |
| `payment-svc` | 8106 | payment_db | C# | payment_intents, payouts, gateway_reconciliations | Tích hợp ngoài, webhook + retry, cô lập rủi ro |
| `link-svc` | 8107 | link_db | C# | links, campaigns, api_keys, referral_codes, referrals, blocked_domains | Bounded context của chức năng chia sẻ link (labeler) (**đã có**, mục 3.6) |
| `gate-svc` | 8108 | **ClickHouse** + redis-gate + Postgres gate_db (outbox) | C# | Redis: phiên, jti, chống trùng IP, stream; ClickHouse: click_events; Postgres: chỉ outbox, processed_events. Dự án / mẫu / câu vàng / ngân sách / link đọc thẳng view `v_gate_*` của project / ledger / link vào bộ nhớ (mục 3.32) | **Traffic ~100× phần còn lại**, sập độc lập (**đã có**, mục 3.6) |
| `media-svc` | 8109 | **không có** | **Python** | — (chữ watermark nằm trong token / event, setting giữ trong bộ nhớ) (**đã có**, mục 3.13, 3.37) | Phát file mẫu qua token: ảnh / video chữ nổi (video HLS theo đoạn mẫu), âm thanh watermark chìm (CPU); Python vì OpenCV / numpy / PyAV |
| `notification-svc` | 8110 | notification_db | C# | notifications, email_preferences (**đã có**, mục 3.11; người nhận từng event đi trong payload — mục 3.21; địa chỉ liên lạc đọc view `v_contacts` của identity — mục 3.32) | Fan-out chậm không được chặn ai |
| `assistant-svc` | 8113 | assistant_db | C# | conversations, messages (chia phân vùng theo ngày) (**đã có**, mục 3.80). Không sở hữu dữ liệu nghiệp vụ nào: đọc qua API GET của chủ dữ liệu bằng token người dùng | Trợ lý trò chuyện gọi mô hình ngôn ngữ (chậm 5–20 s / câu, tài nguyên GPU riêng) — tách để không chiếm luồng / kết nối của dịch vụ nghiệp vụ, sập không ảnh hưởng ai |
| `admin-svc` | 8111 | admin_db | C# | **settings, setting_history** (đã có); review_queues, disputes, audit_log, requests_readmodel (P6) | Chủ của setting hệ thống (mục 3.10). Quyền cao nhất — giới hạn blast radius |
| `quality-svc` | 8201 | quality_db | Python | sample_majorities, reputations, fraud_cases; hàng chờ pending_attempts, project_gradings. Đề bài / bài nộp / nhãn / kết quả chấm từng bài đọc qua gRPC từ project-svc (mục 3.22) | Ngôn ngữ khác + tính batch nặng |
| `ml-svc` | 8202 | ml_db (pgvector) | Python | embedding_cache (**đã có**, mục 3.19: nhúng câu trả lời mở); models, predictions, uncertainty_scores (sau) | Nặng CPU / GPU, scale độc lập, sập vẫn chạy được hệ thống |
| `fraud-svc` | 8203 | fraud_db | Python | signals, fingerprints, farm_clusters | Batch + ML |
| `collab-svc` | 8301 | collab_db + redis-collab | Node | rooms, yjs_snapshots, op_log, contributions | **Stateful WebSocket**, sticky session, CRDT |

### 2.2. Ánh xạ sang mã chức năng đặc tả

| Service | Mã chức năng |
|---|---|
| identity | FC-01→08, FB-01, FB-02, FM-01 (xác minh danh tính — cả người thuê trước khi publish, 3.50 —, khoá / mở tài khoản — mục 3.11), FL-01, FL-12 (cấp độ, huy hiệu, xếp hạng — mục 3.12) |
| project | FB-10→18, FB-24, FL-02, FL-03 |
| task | FL-05 (nháp), FL-06, FL-07 (báo lỗi task), FB-15, FB-20 (ETA), FQ-03 |
| annotation | FL-04, FL-08, FL-09, FB-21, FB-24 (cảnh báo lệch), FB-25 (COCO / YOLO / VOC) |
| ledger | FB-04, FB-05, FB-20 (chi phí), FL-10, FL-11 (thống kê thu nhập), FM-06 (tranh chấp — mục 3.12), mục 2.11 |
| payment | FB-03, FS-09, FM-05 |
| link | FS-01→08, mục "Kiểm duyệt link đích" |
| gate | Toàn bộ luồng "Trang vượt link", công thức CPM, chống lạm dụng |
| quality | FQ-01→04, FB-22, FA-04, FM-07 (chống gian lận — gộp thay fraud-svc, mục 3.12) |
| ml | FA-01→05 |
| collab | FR-01→09 |
| media | FP-02 (ảnh / video chữ nổi + HLS theo đoạn mẫu — 3.37; âm thanh watermark chìm — 3.17), FP-03 (chặn tải bản gốc) — mục 3.13. **Bỏ** FP-04 che PII (xung đột dự án gán nhãn mặt / biển số) và nhật ký từng lượt xem |
| notification | FC-06 (+ đẩy realtime qua WebSocket), FC-08 (ngôn ngữ thông báo / email) — mục 3.17 |
| admin | FM-03 (mẫu bài toán), FM-09 (báo cáo, thông báo toàn hệ thống), FP-06 (nhật ký sự kiện, chỉ-ghi-thêm ở mức CSDL), hàng đợi duyệt chung (read model), cảnh báo DLQ — mục 3.17. Duyệt FM-01/02/05/08 gọi API của service chủ |
| fraud | *(không tách — FM-07 nằm ở quality)*; chống lạm dụng referral để sau |

---

## 3. Mười quyết định kỹ thuật cốt lõi

### 3.1. Cô lập datastore ở mức tiến trình — *database server per service*

Mỗi service có **container datastore độc lập** của riêng nó — Postgres, ClickHouse hoặc Redis tùy access pattern (mục 3.2) — với cổng riêng, credential riêng, volume riêng. Đây là nấc phân tách cao nhất trong thang database-per-service:

```
1. Chung bảng, phân biệt bằng cột            ← không phải microservice
2. Chung database, mỗi service một schema    ← yếu, dễ vi phạm
3. Mỗi service một database, chung server    ← cô lập logic, không cô lập vận hành
4. Mỗi service một server riêng              ← ĐANG DÙNG
```

Ở nấc 4, `task-svc` không chạm được `ledger_db` vì **nó không có credential** — mỗi service chỉ được cấp đúng connection string của mình qua biến môi trường. Cô lập đồng thời ở 4 mức: dữ liệu, hiệu năng, sự cố, và tài nguyên.

**Giới hạn cần nói rõ — đã kiểm chứng bằng thực nghiệm:** mọi container nằm chung một Docker network, nên `db-ledger` vẫn **phân giải được tên và mở được cổng** từ container khác. Cô lập ở đây là **bằng credential, không phải bằng mạng**:

```
Trong container task, mở ledger_db            → FATAL: database "ledger_db" does not exist   ✓
Từ container task nối mạng sang db-ledger
  VỚI credential đúng của ledger              → kết nối thành công                            ✗
```

Đây là chuẩn mực công nghiệp và đủ cho môi trường phát triển — kẻ tấn công phải có sẵn mật khẩu thì mới khai thác được, mà mật khẩu thì chỉ nằm trong biến môi trường của đúng service sở hữu. Muốn đóng nốt đường mạng thì dùng NetworkPolicy của Kubernetes ở nhánh `NC-A`, chứ không phải bằng Docker Compose.

**Hệ quả kèm theo:** không thể có foreign key, transaction, hay `JOIN` xuyên service — kể cả trong lúc vá lỗi khẩn cấp. Mọi liên kết dữ liệu đi qua event, hoặc đọc **view** chủ dữ liệu mở cho đúng bên cần (role chỉ đọc view, mục 3.32 — trước đó là bản sao read-only).

**Lợi ích trực tiếp — tinh chỉnh riêng từng service.** Ba tier cấu hình:

| Tier | `shared_buffers` | `max_connections` | Service |
|---|---|---|---|
| hot | 192 MB | 50 | task, annotation |
| mid | 64 MB | 30 | ledger, quality, collab |
| lean | 32 MB | 20 | 9 service CRUD còn lại |

`annotation_db` ghi nặng nhất được cấp bộ đệm gấp 6 lần `notification_db` — điều không làm được khi dùng chung server.

**Chi phí RAM:**

| Nhóm | Ước tính |
|---|---|
| 14 PostgreSQL | ~1,2 GB |
| 1 ClickHouse (`gate`) | ~0,4 GB |
| 4 Redis | ~40 MB |
| Core (RabbitMQ, MinIO, Mailpit) | ~0,8 GB |
| **Tổng nếu bật hết** | **~2,4 GB** |
| **Chỉ P0** (4 PG + 2 Redis + core) | **~1,2 GB** |

Giảm bằng compose profile theo phase (mục 7): chỉ bật datastore của phase đang làm.

### 3.2. Chọn datastore theo access pattern

Không mặc định Postgres cho tất cả. Mỗi service chọn store hợp với hình dạng truy vấn của nó:

| Service | Store | Cổng host | Vì sao |
|---|---|---|---|
| identity | PostgreSQL | 5401 | Quan hệ, giao dịch |
| project | PostgreSQL (JSONB) | 5402 | `label_schema` mỗi dự án một hình dạng |
| task | PostgreSQL + **Redis riêng** | 5403 / 6380 | `SKIP LOCKED` cho hàng đợi; Redis giữ lease TTL |
| annotation | PostgreSQL (JSONB + GIN) | 5404 | Nhãn **đa hình** theo loại bài toán: cột `payload jsonb` + `task_type` + `schema_version` (định dạng ở `shared/labeling`), GIN `jsonb_path_ops` trên `payload`. Cùng cách lưu cho nhãn ở task-svc và đáp án câu vàng ở project/task |
| ledger | PostgreSQL | 5405 | ACID là toàn bộ lý do service này tồn tại |
| payment | PostgreSQL | 5406 | ACID |
| link | PostgreSQL | 5407 | CRUD quan hệ |
| **gate** | **ClickHouse** + **Redis riêng** + Postgres nhỏ | 8123 / 6381 / 5408 | `click_events` append-only hàng triệu dòng/ngày, truy vấn 100% là aggregate theo thời gian (FS-07). Postgres chỉ cho đường **nguội** (bản sao + outbox cần transaction) — đường nóng không chạm |
| quality | PostgreSQL | 5421 | Ma trận tin cậy, khối lượng nhỏ |
| ml | PostgreSQL + **pgvector** | 5422 | Embedding cho active learning; model artifact để MinIO |
| fraud | PostgreSQL (`WITH RECURSIVE`) | 5423 | Bài toán đồ thị nhưng nông (2–3 hop) |
| collab | PostgreSQL (`bytea`) + **Redis riêng** | 5431 / 6382 | Yjs update là blob append-only; Redis giữ presence |
| media | PostgreSQL (partition theo tháng) | 5409 | Audit append-only, truy vấn theo `sample_id` |
| notification | PostgreSQL | 5410 | CRUD |
| admin | PostgreSQL | 5411 | Setting hệ thống, mẫu bài toán, thẻ chủ đề, thông báo toàn hệ thống (bảng `manual_actions` đã bỏ ở 3.74). Chạy từ P0 (profile `p0`) vì mọi service đọc setting. Lịch sử request + thống kê ngày ở ClickHouse database `admin` (`request_log`, `thong_ke_ngay` — chỉ thêm, mục 3.57) |
| assistant | PostgreSQL (`messages` chia phân vùng theo ngày) | 5413 | Ghi nhỏ từng tin, đọc theo một cuộc trò chuyện, cần ghi có điều kiện (giữ lượt, chống gửi trùng); xoá cũ = bỏ nguyên phân vùng. Đã cân nhắc ClickHouse và bác (mục 3.80) |
| api-gateway | **Redis riêng** | 6379 | Rate limit, Turnstile nonce |

**Nguyên tắc:** thêm một loại database là thêm một bộ kỹ năng, một cách backup, một cách giám sát, một nguồn lỗi. Chỉ đổi khi access pattern thực sự không hợp Postgres — vốn đã cover JSONB + GIN, mảng, partition, full-text, pgvector.

**Ba lựa chọn đã cân nhắc rồi bác bỏ:**

| Cân nhắc | Quyết định | Lý do |
|---|---|---|
| MongoDB cho `annotation` | Không | JSONB cho cả tự do *và* validate theo `label_schema` *và* transaction với `reviews`/`appeals`. Với hệ thống mà chất lượng nhãn là sản phẩm, mất khả năng kiểm chứng là đánh đổi sai |
| Neo4j cho `fraud` | Không | Đồ thị nông; `WITH RECURSIVE` đủ ở quy mô này. Neo4j chỉ đáng khi truy vấn đồ thị là nghiệp vụ chính |
| MongoDB cho `notification` | Không | Không có lực đẩy nào |

**Redis phải tách như Postgres.** Bốn instance riêng cho gateway / task / gate / collab. Dùng chung một Redis thì `gate-svc` `FLUSHDB` nhầm sẽ xóa sạch lease của `task-svc` — đúng loại rò rỉ ranh giới mà kiến trúc này tồn tại để ngăn. Redis idle ~10 MB nên tách gần như miễn phí.

**Hai thứ dùng chung là có chủ ý:**

- **RabbitMQ** — bus tồn tại để nối các service; cách ly bằng vhost + user riêng từng service.
- **MinIO** — mỗi service một bucket + access key giới hạn đúng bucket đó. Cách ly tương đương mà không tốn 15 container.

**Tổng container hạ tầng:** 14 PostgreSQL + 1 ClickHouse + 4 Redis + RabbitMQ + MinIO + Mailpit.

### 3.3. Tiền: sổ cái ghi kép (double-entry)

`ledger-svc` là service duy nhất chạm số dư. **Nguồn sự thật là bảng `transfers`**: mỗi hàng là **một lần chuyển tiền** `from_account → to_account`, số tiền luôn dương. `accounts.balance` = Σ chuyển vào − Σ chuyển ra, là bộ nhớ đệm được cập nhật **trong cùng transaction** và đối soát lại được bất cứ lúc nào. Một sự việc nghiệp vụ (thưởng một bài, một lệnh rút) là một hoặc vài hàng chung `(type, reference)` (mục 3.47).

```
Tài khoản:
  business:{id}:available   escrow:project:{id}        ← ký quỹ tách THEO DỰ ÁN
  labeler:{id}:available                               ← mọi khoản thu vào thẳng đây, không treo (3.52)
  platform:fee
  payout:in_flight                                     ← tiền rút đang trên đường tới ngân hàng
  gateway:{provider}                                   ← đối ứng thế giới ngoài, DUY NHẤT được âm

Nạp tiền           gateway:{cổng}         → business:X:available   (cổng: vnpay, momo, zalopay, manual_transfer)
Publish dự án      business:X:available   → escrow:project:P   (số mẫu × redundancy × (đơn giá + phí))
Thưởng bài đạt     escrow:project:P       → labeler:Y:available  (thưởng một suất)
                   escrow:project:P       → platform:fee       (phí, VD-M-15)
Lượt vượt link     escrow:project:P       → labeler:S:available  (số nhãn × đơn giá) + phần phí → platform:fee
Hoa hồng giới thiệu platform:fee          → labeler:R:available
Xin rút            labeler:Y:available    → payout:in_flight   (đủ số xin rút — chưa khấu trừ thuế, 3.50)
Admin đã chuyển    payout:in_flight       → gateway:manual_transfer   (chi tiền rút bằng tay, 3.49)
Không chuyển được  chuyển NGƯỢC: payout:in_flight → labeler (trả toàn bộ)
Hủy / hoàn thành   escrow:project:P       → business:X:available   (toàn bộ số dư còn lại, VD-M-10)
```

**Vì sao ký quỹ tách theo dự án** (khác bản đầu `business:{id}:escrow`): số dư của `escrow:project:P` **chính là** phần chưa dùng của dự án đó — hoàn tiền lấy đúng con số này, không tính lại (VD-M-10); chi trả vượt ký quỹ của một dự án bị chặn ngay, không ăn sang tiền của dự án khác (VD-M-03).

**Các lớp bảo vệ:**

| Rủi ro | Chặn bằng |
|---|---|
| Double-spend (VD-M-01) | Mỗi lần ghi **khoá đúng các hàng `accounts`** nó chạm (`SELECT … FOR UPDATE`, theo thứ tự mã tài khoản); chỗ phải đọc trạng thái rồi quyết định thì khoá hàng ký quỹ / lệnh rút / ví trước. Trừ tiền bằng `UPDATE … WHERE balance + Δ >= 0`, 0 dòng = không đủ tiền. Không có khoá toàn cục (mục 3.47) |
| Trả trùng (VD-M-02) | `processed_events` **và** `UNIQUE(type, reference, from_account, to_account)` trên `transfers` (kiểm `(type, reference)` *sau* khi khoá tài khoản) **và** `UNIQUE(source_id, kind)` trên khoản thu (`earnings`) |
| Chi vượt số suất (VD-M-03) | Đếm khoản thu `ProjectReward` của dự án (`earnings`, index `ix_earnings_du_an`) **dưới khoá hàng ký quỹ** của dự án, so với số suất |
| Sửa sổ (VD-M-04) | Trigger chặn `UPDATE/DELETE/TRUNCATE` trên `transfers` (kể cả chủ DB; bảng `invoices` từng có đã bỏ ở mục 3.72); ghi sai thì ghi thêm lần chuyển ngược. Đã bỏ chuỗi băm (mục 3.47) |
| Số âm ở biên (VD-M-05) | Số tiền người dùng xin luôn > 0; mỗi hàng `transfers` có `CHECK (amount > 0)` và `CHECK (from_account <> to_account)` — ghi kép nằm ngay trong hình dạng của hàng, không cần kiểm "tổng = 0" |
| Gọi cổng trong transaction (VD-M-09) | payment-svc ba pha: ghi ý định → commit → gọi cổng → transaction mới ghi kết quả; lệnh kẹt thì **tra cứu ngược** cổng |

Đối soát (`GET /ledger/admin/reconciliation`, FM-05) kiểm trên một snapshot `REPEATABLE READ`: `balance = Σ vào − Σ ra` từng tài khoản, tổng số dư toàn hệ thống = 0, không tài khoản nào âm (trừ cổng).

Mọi API tiền nhận header `Idempotency-Key`. Webhook cổng thanh toán ký HMAC-SHA256, so sánh thời gian hằng số; đến 3 lần thì `UNIQUE(provider, provider_txn_id)` chặn ghi trùng.

### 3.4. Saga: publish dự án

```
project-svc                              ledger-svc
  [Nháp]
    │ project.publish_requested ──────────►  Reserve escrow (idempotent theo (projectId, submissionRound))
    │                                          ├─ đủ tiền  → escrow.reserved ────┐
    │                                          └─ thiếu    → escrow.rejected ────┤
    ▼                                                                            │
  [Chờ ký quỹ] ◄─────────────────────────────────────────────────────────────────┘
    │ escrow.reserved  → [Chờ duyệt] ──(admin.project_approved)──► [Đang chạy]
    └ escrow.rejected  → [Nháp] + lý do

Compensation: [Chờ duyệt] quá 72h không ai duyệt, admin từ chối, hoặc người thuê "Huỷ gửi duyệt"
              → [Nháp] + project.returned_to_draft → ledger hoàn escrow của đúng lần gửi (3.71).
              Không còn project.cancelled cho các đường này (project.cancelled = đóng hẳn).
```

**Danh sách saga đầy đủ:**

| Saga | Chuỗi | Compensation |
|---|---|---|
| Publish dự án | project → ledger → project | Timeout / admin từ chối / người thuê huỷ gửi duyệt → dự án về **Nháp** + `project.returned_to_draft` → ledger hoàn escrow lần gửi đó (3.71); sửa rồi publish lại là lần gửi mới, escrow mới |
| Thu bài → chấm → chốt → trả thưởng (3.18, chốt ngay ở 3.63) | project (đóng thu bài) → quality (`project.graded`) → ledger (trả bài được thưởng) **và** project (ghi kết quả + chốt NGAY cùng transaction, `project.completed`) → ledger (hoàn suất thừa) | Hai event `project.graded` / `project.completed` đi hai queue của ledger nên ký quỹ `Closing` chờ trả đủ số bài được thưởng. Không còn khiếu nại, không còn hạn chờ (3.63) |
| Huỷ dự án | project (đã **tạm dừng**, hỏi task: chưa có bài nộp) → `project.cancelled` → ledger hoàn toàn bộ | Có bài nộp → 409 `da_co_bai_nop`, dùng kết thúc sớm |
| Rút tiền | ledger (giữ) → payment (admin chuyển khoản rồi xác nhận, 3.49) → ledger (chốt hoặc hoàn) | `payout.failed` → trả về số dư khả dụng |
| Vượt link | gate → annotation (ghi nhãn) + ledger (CPM) | Không cần: at-least-once + consumer idempotent |
| Chốt phiên collab | collab → annotation (1 bản chung) → ledger (chia theo đóng góp) | Leader chỉnh ±20% → bút toán điều chỉnh, ghi log |

### 3.4.1. Đóng dự án: không để labeler làm không công

> **Đã thay bằng mục 3.18 và 3.21** (dự án làm trung tâm; task-svc / annotation-svc gộp vào project-svc nên không còn `close-check` qua HTTP — đếm bài nộp ngay trong transaction huỷ): không còn duyệt từng nhãn nên không còn "đóng sổ annotation". Huỷ chỉ khi chưa có bài nộp; dừng sớm dùng `POST /finish`; ý chính của bước 4 (ký quỹ `Closing`, NC-B-01) giữ nguyên với đơn vị là **bài đạt**. Phần dưới giữ lại để đối chiếu thiết kế cũ.

Hoàn thành hoặc hủy dự án **đã chạy** là lúc ledger trả ký quỹ còn lại về người thuê. Sau đó nhãn nào được duyệt cũng không còn tiền trả. Vì vậy chỉ đóng được khi **không còn việc nào có thể sinh tiền cho labeler**:

```
POST /projects/{id}/complete | /cancel   (Running → 409 can_tam_dung_truoc: phải Tạm dừng trước)
  1. task-svc        GET  /internal/projects/{id}/close-check
       đã nhận project.paused? còn lượt đang giữ? → bao nhiêu lượt nộp thật (không tính câu vàng)
  2. annotation-svc  POST /internal/projects/{id}/close {submittedCount}
       MỘT transaction, khoá project_terms FOR UPDATE:
         số nhãn chuyên nghiệp == submittedCount   (không nhãn nào đang trên đường)
         0 nhãn chờ duyệt, 0 khiếu nại đang mở
         0 nhãn bị từ chối còn trong hạn khiếu nại  (chống "từ chối hàng loạt rồi đóng ngay")
       đạt → closed_at = now (đóng sổ)
  3. đạt cả hai → Completed / Cancelled → project.completed / project.cancelled {ApprovedAnnotationCount}
  4. ledger: đã chi đủ số nhãn đã duyệt → hoàn ký quỹ còn lại, Closed
             chưa đủ (annotation.approved đi queue khác, còn đang trên đường) → Closing:
               vẫn chi cho nhãn đã duyệt, không chi cổng link; chi đủ thì tự hoàn + Closed
  chưa đạt → 409 chua_the_dong + closeCheck (lý do, số liệu, hạn khiếu nại cuối)
  gọi nội bộ lỗi → 503 (không kiểm được thì không đóng)
```

- **Bước 4 do TLA+ tìm ra** ([NC-B-01](thi-nghiem/nc-b-01-tla.md)): trước đó ledger hoàn ký quỹ ngay khi nhận `project.completed`; nếu `annotation.approved` của nhãn vừa duyệt tới sau, nó gặp ký quỹ đã đóng, vào DLQ, và labeler không được trả.
- **Đóng sổ** chặn mọi thao tác làm đổi tiền sau đó: duyệt, duyệt hàng loạt, từ chối, khiếu nại, phân xử (409 `du_an_da_ket_thuc`). Các thao tác này đọc `project_terms` bằng `FOR SHARE` trong cùng transaction, nên một khiếu nại chen vào lúc đang đóng sổ hoặc đã commit trước (đóng sổ thấy nó và từ chối đóng), hoặc phải chờ và thấy dự án đã đóng.
- Nhãn **nộp tới** khi đã đóng sổ nhưng dự án chưa kết thúc hẳn vẫn được ghi nhận. Người thuê có thể chạy tiếp sau một lần đóng sổ mà project-svc chưa chốt, và `project.resumed` đi queue khác với `assignment.submitted` (TLA+ tìm ra). Chỉ khi đã nhận `project.completed` / `cancelled` thì nhãn tới sau mới là lỗi (vào DLQ).
- Nhãn từ cổng link không gắn tiền (sharer đã được trả theo lượt), nên không chặn việc đóng.
- **Ngoại lệ có kiểm soát với luật 1 mục 4:** đây là lời gọi HTTP đồng bộ đầu tiên giữa hai service nghiệp vụ. Nó không nằm trên đường nóng (đóng dự án rất hiếm), và hỏi thẳng **chủ dữ liệu** đúng như luật "quyết định tiền bạc không đọc bản sao". Endpoint nằm dưới `/internal` (gateway không định tuyến) và cần header `X-Internal-Key` (`InternalApi:Key`, bộ lọc `[InternalApi]` trong `shared/auth`).

### 3.5. Lease task 15 phút (FL-06)

> **Đã thay bằng mục 3.18:** labeler làm cả bài (`Attempt`, hạn 48 giờ), không còn giữ từng task. Phần dưới giữ lại để đối chiếu thiết kế và số đo cũ (NC-B-06).

**Postgres là nguồn sự thật DUY NHẤT của lease** — mọi bước là một transaction có khóa dòng:

```
POST /tasks/projects/{projectId}/next
  1. Điều kiện: đọc bản sao trong task_db (project_snapshots, project_members_cache,
     labeler_cache) — thiếu dữ liệu thì TỪ CHỐI (VD-D-04)
  2. Chọn NGẪU NHIÊN trong N task còn chỗ cũ nhất rồi khoá một dòng   (VD-T-06)
       truy vấn con: N ứng viên đầu hàng theo chỉ mục, KHÔNG khoá (N = task.lease_candidate_window, 32)
       truy vấn ngoài: ORDER BY random() trên ≤ N dòng, LIMIT 1 FOR UPDATE SKIP LOCKED
     cả N dòng đang bị giữ → rơi về ORDER BY t.id LIMIT 1 FOR UPDATE SKIP LOCKED (FIFO)
     không khóa được mà vẫn còn ứng viên → thử lại vài lần, không báo "hết task" oan
  3. INSERT assignment(state=Leased, expires_at = now + 15m) + tăng active_lease_count
     UNIQUE (project, labeler) WHERE Leased: mỗi người giữ tối đa 1 task/dự án

POST /tasks/assignments/{id}/submit
  SELECT ... FOR UPDATE assignment → Leased và chưa hết hạn? → Submitted   (VD-T-01)
  → phát assignment.submitted (annotation-svc lưu nhãn)

Reaper (30s/lần): Leased quá hạn → Expired, trả chỗ về pool (SKIP LOCKED, chạy nhiều bản được)
```

**Đo dưới tải ([NC-B-06](thi-nghiem/nc-b-06-hieu-nang.md#2-phân-phối-task)):** 46.804 lượt nộp tới 400 labeler đồng thời, 0 cấp trùng, 0 vượt redundancy. Bản đầu dùng `ORDER BY random()`: Postgres đọc và sắp xếp mọi task ứng viên mỗi lần lấy (82 ms ở dự án 20.000 mẫu). Đổi sang `ORDER BY t.id` và thêm chỉ mục `ix_assignments_labeler_active (labeler_id, task_id)` cho `NOT EXISTS` (trước đó quét tuần tự cả bảng assignments) thì thông lượng tăng khoảng 2 lần, đạt ~120 lượt/giây trên một instance. Thuần FIFO thì labeler bấm cùng lúc dễ rơi vào cùng task (dễ thông đồng), nên bước 2 chọn ngẫu nhiên trong cửa sổ N task đầu hàng: chi phí bị chặn theo N chứ không theo cỡ dự án. **Không** dùng `OFFSET` ngẫu nhiên, vì Postgres khoá cả các dòng bị OFFSET bỏ qua. Đo: 4 labeler bấm liên tiếp, FIFO cho 2 task khác nhau, cửa sổ 32 cho 3–4 task; thông lượng ngang FIFO ở 10–100 labeler.

**Vì sao không dùng Redis cho lease (khác bản thiết kế đầu):** câu UPDATE có điều kiện trên dòng đã khóa đã nguyên tử sẵn. Thêm Redis tạo **hai** nguồn sự thật phải đồng bộ — VD-T-02 chính là lỗi hai nguồn đó lệch nhau. `redis-task` để dành cho cache eligibility khi hàng đợi lên hàng triệu task (VD-T-07, P2).

### 3.6. Cổng vượt link: đường nóng phải rỗng

**Đã có (P2).** `link-svc` giữ link của người chia sẻ; `gate-svc` phục vụ trang vượt link cho khách vãng lai. Các lựa chọn đã chốt:

| # | Câu hỏi | Chọn | Lý do |
|---|---|---|---|
| G1 | Câu hỏi lấy từ đâu | **Bản sao riêng trong gate** (dự án từ `project.published`; mẫu + câu vàng kéo **một lần** qua gRPC `GateData` sau publish — mục 3.23), nạp vào **bộ nhớ** (`GateCatalog`) | Đường nóng không gọi HTTP sang task-svc, không khoá dòng Postgres, khách bỏ ngang không để lại lease treo |
| G2 | Nhãn của khách đi đâu | `gate.solved` → annotation-svc, nguồn `linkGateway`, **không** thuộc task, **không** tính vào redundancy / đồng thuận | Kênh nhãn rẻ, luôn qua câu vàng; người thuê vẫn duyệt / loại để chọn lọc dữ liệu |
| G3 | Dự án nào lên cổng | Chỉ dự án **bật kênh cổng link**, mọi công cụ thuộc setting **`gate.allowed_tools`** (cùng luật project-svc kiểm lúc publish — mục 3.53), có câu vàng **QualityCheck** | Khách có ~10 giây và không được huấn luyện (VD-L-08). Câu vàng của bài test đầu vào không đưa lên trang công khai |
| G4 | Trả người chia sẻ khi nào | **Khi qua câu vàng**, tiền vào thẳng ví khả dụng (mục 3.52). Sharer = số nhãn thật × đơn giá (phí một đầu, mục 3.51); ký quỹ trừ số nhãn × (đơn giá + phí), nền tảng giữ phần phí | Không phải chờ ai duyệt; không treo — link vi phạm chỉ bị vô hiệu hoá, chốt chặn là duyệt lệnh rút lớn (3.52) |
| G5 | Ngân sách cổng (VD-L-03) | Cổng chỉ tiêu phần ký quỹ **vượt** mức tối thiểu cho labeler (số mẫu × trần redundancy × (đơn giá + phí)). Ledger phát `gate.budget_changed` sau mỗi lượt | Cổng link **không bao giờ** ăn vào tiền đã dành cho labeler chuyên nghiệp. Người thuê muốn chạy cổng thì đặt ngân sách cao hơn mức tối thiểu |
| G6 | Datastore | Redis (phiên, jti, chống trùng IP, bộ đếm tiền đã phát và nhãn mỗi mẫu dùng chung giữa các pod — mục 3.54, Redis Stream) + ClickHouse (`click_events`) + **Postgres nhỏ** cho outbox | Outbox và chống xử lý trùng cần transaction — Redis / ClickHouse không có. Postgres chỉ ở đường nguội |
| G7 | Ai được chia sẻ link | **Labeler** (chức năng của labeler; hệ thống chỉ có 3 vai trò `business` / `labeler` / `admin`, đã bỏ hẳn vai trò `sharer` — gửi `roles: ["sharer"]` lúc đăng ký bị từ chối 400). Người thuê / admin → 403 `khong_duoc_chia_se_link`. Gate **không phát câu của dự án do chính chủ link sở hữu** (tài khoản vừa người thuê vừa labeler). API token + `GET /links/api-shorten` theo hình dạng link4m | Người thuê nhận tiền vượt link từ chính ký quỹ mình nạp = biến tiền nạp (không rút được) thành thu nhập (rút được) chỉ qua một vòng traffic. Admin là bên kiểm duyệt link. Chặn ở bước chọn câu (đường nóng, đọc bộ nhớ) nên lượt vượt vẫn được phục vụ bằng dự án khác |

```
Bước 0  Turnstile (siteverify phía server, fail-closed)  → bot rẻ tiền chết ở đây, chưa tốn câu nào
Bước 1  GET  /g/{code}                → cần mật khẩu? đếm ngược bao lâu?  (bộ nhớ, không DB)
Bước 2  POST /g/{code}/sessions       → k câu vàng + m câu thật TRỘN LẪN, lưu phiên vào Redis
          (setting gate.gold_per_session / gate.real_per_session; mẫu đủ gate.max_labels_per_sample thì thôi phát)
Bước 3  POST /g/sessions/{id}/submit  → server kiểm đếm ngược; kiểm định dạng nhãn (Crowd.Labeling);
          chấm CHỈ câu vàng còn đáp án (câu vàng bị loại → 409 cau_hoi_doi, mục 3.54)
          → trượt: DEL phiên, tăng đếm trượt của IP (đủ N lần → chặn IP), nhớ các câu vừa trượt, không token;
                   khách vẫn ở CÙNG link, "làm bài khác" = mở phiên mới (mục 3.69)
          → đạt : MỘT script Lua (mục 3.54) — DEL phiên (một request thắng); chốt trần nhãn mỗi mẫu;
                  phân loại lượt  tự vượt (token chủ link / cùng IP lúc tạo link) → không tiền
                                  trùng IP trong 24 giờ (SET NX)                → không tiền
                                  trần ngân sách − gate:issued < chi phí         → không tiền
                                  còn lại → INCRBY gate:issued                  → tính tiền
                  XADD gate:events {mục nháp, kết cục, câu được ghi nhận}      (Redis Stream)
                  SET jti → JWT HS256 {jti, lnk, aud, exp}
Bước 4  GET  /go/{code}?t=JWT → kiểm chữ ký + đúng link → GETDEL jti (dùng một lần) → 302 link đích

Relay (mục 3.54): HAI consumer group độc lập trên gate:events
   outbox     → gate.solved + click.validated gửi THẲNG Kafka, Kafka xác nhận rồi mới ACK (3.75; trước đây: outbox Postgres)
   clickhouse → click_events → ACK
   chết giữa chừng: XAUTOCLAIM mục chờ quá gate.event_claim_idle; lỗi mãi → gate:events:dead
   trùng bị chặn ở bên nhận (ledger theo ClickId, annotation theo id tất định (phiên, mẫu),
   ClickHouse ReplacingMergeTree theo click_id)
```

Doanh thu cộng bởi consumer của ledger, không nằm trong request. Đúng như đặc tả: bot không giải được câu vàng thì không sinh lượt hợp lệ, nên doanh thu tự về 0.

**Ledger chi theo lượt hay theo lô (VD-M-08).** Setting `ledger.gate_payout_mode`:

- `perClick` (mặc định): mỗi `click.validated` là một lần ghi dưới khoá hàng ký quỹ của dự án (trước mục 3.47: khoá sổ cái toàn cục), tiền vào ví khả dụng ngay.
- `batched`: consumer chỉ INSERT một dòng `gate_clicks` (khoá chính `click_id`, chống trùng). Cứ `ledger.gate_batch_interval` (60 giây), `GateBatchWorker` gộp tối đa `ledger.gate_batch_size` lượt: mỗi dự án **một** bút toán `clickbatch:{lô}:{dự án}`, mỗi cặp (người chia sẻ, link) một khoản thu. Lượt vượt ngân sách bị từ chối, giống chế độ theo lượt.

Đo ([NC-B-06](thi-nghiem/nc-b-06-hieu-nang.md#1-chi-tiền-cổng-link-perclick-so-với-batched)): perClick dừng ở ~30 lượt/giây và **không tăng khi thêm instance**. batched đạt ~70/s trên một instance và ~170/s với ba instance, đổi lại độ trễ tiền vào ví bằng khoảng nửa chu kỳ.

**link-svc:**
- Link mới ở `pendingScan`. Worker quét (Google Safe Browsing khi có khoá; dev dùng danh sách tên miền giả lập) rồi `active` + `link.activated`, hoặc `blocked`.
- Tên miền bị chặn (admin) chặn cả tên miền con; chặn thêm thì link đang chạy tới tên miền đó bị vô hiệu hoá ngay.
- Không còn báo cáo từ khách và hàng đợi kiểm duyệt (đã bỏ ở mục 3.64). Admin tìm link theo mã (`GET /links/admin/by-code/{code}`) rồi vô hiệu hoá thì link ngừng phục vụ ngay; tiền đã trả cho người chia sẻ không thu hồi (mục 3.52, phương án A).
- API key (FS-05) và Quick Link (FS-02) cho công cụ tự động. Giới thiệu (FS-08): tài khoản mới nhập mã trong `link.referral_claim_window`; ledger trả 10% từ **phần nền tảng** khi người được mời đã tự kiếm ≥ `link.referral_min_earnings_vnd` (VD-L-05).

IP không lưu thô: `sha256(muối | ip)` (muối `Privacy:IpSalt` dùng chung giữa link và gate để so "người vượt có phải người tạo link"); bản chống trùng theo ngày còn trộn thêm ngày.

### 3.7. Redundancy thích ứng — vòng lặp event giữa hai service

> **Đã thay bằng mục 3.18:** số người làm do số suất quyết định, không còn xin thêm người; đồng thuận không còn chạy theo từng task mà chấm **một lần cả dự án** (vẫn dùng chung thuật toán gộp ở mục 3.15). Phần dưới giữ lại để đối chiếu thiết kế cũ và NC-D-01.

Đây là chỗ ranh giới service lộ ra rõ nhất: `task-svc` **sở hữu** số redundancy, `quality-svc` **quyết định** thay đổi nó.

```
annotation-svc ──annotation.submitted───► quality-svc
task-svc      ──task.redundancy_reached─►    │ đủ n bản? (hai event khác queue, cái nào tới trước cũng được)
                                             ├─ khớp / hết trần → consensus.reached ──► annotation-svc (cờ khớp/lệch — GỢI Ý)
                                             └─ tranh chấp, còn trần → redundancy.increase_requested
task-svc ◄───────────────────────────────────────┘   (+1 người, ≤ MaxRedundancy, mở lại task)
task-svc ──gold.answered─► quality-svc ──reputation.changed─► task-svc (lọc minReputation)
```

Các quyết định đã chốt khi làm P3:

| # | Câu hỏi | Chọn | Lý do |
|---|---|---|---|
| P3-1 | Ngôn ngữ | **Python** (FastAPI, aio-pika, SQLAlchemy; crowd-kit bỏ ở mục 3.42) | Dawid–Skene, Krippendorff alpha, (sau này) GLAD/MACE/ROVER/Bradley–Terry có sẵn. Envelope, outbox, consumer quorum + DLQ, `processed_events` viết lại cho khớp từng chi tiết với bản C# |
| P3-2 | Câu vàng kiểm tra | **task-svc trộn vào luồng task và tự chấm** (Crowd.Labeling), không trả tiền | Không nhân đôi luật chấm (IoU, CER…) sang Python. Response giống hệt task thật; chỉ trộn khi labeler còn task thật; mỗi câu một lần mỗi người (VD-Q-03) |
| P3-3 | Đồng thuận dùng làm gì | **Gợi ý, vẫn duyệt tay** + nút duyệt hàng loạt nhãn khớp | Tiền chỉ chi khi có người chịu trách nhiệm bấm — tránh nhiều tài khoản cùng nhãn sai tự rút tiền (VD-Q-02) |
| P3-4 | Redundancy thích ứng | **Có, ký quỹ tính theo trần** `maxRedundancy` | Lượt thêm luôn có tiền; ledger chặn chi theo trần mỗi task (VD-M-03); phần không dùng tự hoàn khi kết thúc. Trần chặn vòng lặp vô hạn (VD-Q-08) |
| P3-5 | Ai giữ điểm uy tín | **quality-svc** phát `reputation.changed` | identity-svc chưa lưu điểm này; quality có đủ bằng chứng (câu vàng + đồng thuận + DS) |

**Khi nào dừng mua thêm nhãn** (setting `quality.redundancy_policy`, hàm thuần trong `services/quality/app/redundancy.py`):

| Chính sách | Quyết định khi task đủ người |
|---|---|
| `majority` (mặc định) | Quy tắc P3: có đáp án quá bán thì chốt, không thì xin thêm một người tới trần |
| `posterior` | Tính hậu nghiệm từng đáp án, **có trọng số theo độ chính xác từng labeler** (mô hình một đồng xu; độ chính xác lấy từ Dawid–Skene nếu có, không thì từ câu vàng làm mượt). Chốt khi đáp án dẫn đầu ≥ `quality.posterior_target` (0,95) |
| `voi` | Dừng tối ưu: chỉ mua thêm nếu tồn tại m nhãn nữa (m ≤ 6 và ≤ phần còn lại tới trần) mà giá trị thông tin kỳ vọng × `quality.voi_value_ratio` vượt chi phí m nhãn |

Hai chính sách mới áp cho công cụ chọn một (phân loại một lớp, so sánh cặp); công cụ khác trong cùng tập nhãn vẫn gộp theo mục 3.15. Chạm trần mà chưa đủ tin cậy thì task là **tranh chấp**, để người duyệt xử lý. Thí nghiệm trên 5 bộ dữ liệu công khai và mô phỏng ([NC-D-01](thi-nghiem/nc-d-01-redundancy-thich-ung.md)): để đạt cùng độ chính xác với cố định n nhãn, `posterior` / `voi` cần ít hơn 29–76% nhãn. Mặc định vẫn là `majority`, vì khi mọi labeler đều mới (chưa có bằng chứng về độ chính xác) thì `posterior` đắt hơn.

**Đánh giá một task được xếp hàng theo task** (`pg_advisory_xact_lock`): hai nhãn cuối của cùng task xử lý song song thì mỗi transaction chỉ thấy nhãn của mình, cả hai đếm thiếu và task kẹt vĩnh viễn không có đồng thuận. Lỗi này lộ ra khi chạy E2E tổng thể. Sau khi sửa, khi nhiều task được quyết định song song lại lộ thêm **deadlock lúc cập nhật uy tín**: hai task của cùng hai labeler khoá dòng `reputations` theo thứ tự ngược nhau, giao lại vẫn đụng nhau, đủ 5 lần thì vào DLQ. Sửa bằng cách cập nhật theo `labeler_id` tăng dần. Phép thử ép race (`tests/e2e/ep_race_quality.py`, 40 task mỗi lần, hai người nộp đồng thời) cho 120/120 task có kết quả qua 3 lần chạy, và nằm trong bộ hồi quy của CI.

Đồng thuận tính trên **mọi công cụ** của tập nhãn trừ `freeText` (câu trả lời mở): phân loại và so sánh cặp theo đa số tuyệt đối; khung, đa giác, điểm mốc, đường, mặt nạ, đoạn thời gian, chuỗi khung theo ghép cụm; đoạn văn bản và quan hệ theo phần tử trùng hệt; bản chép, số, xếp hạng theo bản ở giữa / trung vị / Borda — xem mục 3.15. Tập nhãn chỉ có `freeText` thì task ở trạng thái `notApplicable`.

Dawid–Skene / Krippendorff alpha chạy **ngoài request** trên các công cụ một giá trị (phân loại một lớp, so sánh cặp); labeler cần ≥ 5 nhãn trong dự án mới được chấm DS (VD-Q-07). Thiết kế cũ ở mục này chạy theo lô 15 phút, tính lại dần mỗi khi có bài nộp mới (`ds_state.dirty_at`). Từ mục **3.30** DS chạy **một lần cho mỗi dự án, sau khi chấm** (`project_gradings.ds_at`); bảng `ds_state` và setting `quality.ds_interval` đã bỏ. Tính lại mọi dự án vẫn tốn ~1 giây / dự án (EM của crowd-kit) — `POST /quality/admin/dawid-skene/run?full=true` chỉ dùng sau khi đổi `quality.ds_min_labels`. **Mục 3.42 bỏ hẳn Dawid–Skene và các chỉ số độ tin cậy** (cùng bảng, setting, endpoint nói trên).

Đề bài, bài nộp và nhãn quality-svc **không giữ bản sao**: đọc qua gRPC từ project-svc lúc chấm / chạy lô (mục 3.22), nên không còn trường hợp "dự án publish trước khi quality-svc chạy thì thiếu bản sao".

### 3.8. Phân quyền hai chiều — chống BOLA

RBAC (FC-07) chỉ giải quyết **một nửa** bài toán:

```
CHIỀU DỌC  — "được làm LOẠI việc này?"        CHIỀU NGANG — "được đụng BẢN GHI này?"
   Labeler  → gán nhãn            ✅              Labeler A xem nhãn của mình   ✅
   Admin    → duyệt lệnh rút      ✅              Labeler A xem nhãn của B      ❌
   ↑ RBAC làm được                               ↑ RBAC KHÔNG diễn đạt được
```

Lấy đúng `userId` từ JWT `sub` là **cần nhưng không đủ** — nó xác định *bạn là ai*, không trả lời *bạn có quyền trên bản ghi này không*. Thiếu chiều ngang là lỗ hổng **BOLA**, hạng 1 trong OWASP API Security Top 10 (API1:2023). Xem `VD-S-14`.

Năm yêu cầu trong đặc tả **không thể** thỏa bằng RBAC thuần: FP-05 (private pool), FB-23 (chặn labeler khỏi dự án), FL-04 (chỉ thấy task của mình), FB-21 (chỉ duyệt nhãn dự án mình), FP-06 (audit ai xem mẫu nào).

**Một bảng giải cả năm:**

```sql
-- project_db, thuộc sở hữu của project-svc
CREATE TABLE project_members (
    project_id UUID NOT NULL,     -- UUIDv7, cung kieu voi userId trong JWT va voi moi id trong event
    user_id    UUID NOT NULL,
    role       TEXT   NOT NULL,   -- 'owner' | 'labeler' | 'reviewer'
    state      TEXT   NOT NULL DEFAULT 'active',   -- 'active' | 'blocked'
    joined_at  TIMESTAMPTZ NOT NULL,
    PRIMARY KEY (project_id, user_id)
);
CREATE INDEX idx_pm_user ON project_members (user_id, state);
```

Ai được thêm vào bảng này, bằng đường nào (mời, mã mời, đơn xin tham gia, bài test) và theo điều kiện gì: xem mục 3.16.

**Nhân bản sang các service thực thi** (theo luật 2, mục 4):

```
project_db.project_members            ← nguồn sự thật
   │ 📤 member.added | member.blocked | member.removed
   ├─► task_db.project_members_cache
   ├─► annotation_db.project_members_cache
   └─► media_db.project_members_cache
```

**Luật quan trọng nhất — một predicate dùng chung cho hai mục đích:**

```csharp
// trong shared/Platform.BuildingBlocks, áp lên bản sao cục bộ của từng service
private Expression<Func<Project, bool>> MemberOf(Guid userId) =>
    p => _db.ProjectMembersCache.Any(m =>
             m.ProjectId == p.Id && m.UserId == userId && m.State == "active");

Task<bool> CanAccessAsync(Guid userId, Guid labelId, CancellationToken ct);  // kiểm 1 bản ghi
IQueryable<Label> VisibleLabels(Guid userId);                                // lọc danh sách
//          ↑ cả hai PHẢI dựng từ cùng một predicate
```

Viết hai bản luật riêng thì chúng sẽ lệch nhau: danh sách hiện ra bản ghi mà bấm vào báo 403 — hoặc tệ hơn, chiều ngược lại. Đây là lỗi rất khó bắt bằng test vì mỗi bên nhìn riêng đều đúng.

### 3.9. Đa loại dữ liệu: tập nhãn là danh sách công cụ

Một nền tảng gán nhãn phải nhận được ảnh, văn bản, âm thanh, video, cặp câu trả lời (RLHF)… và mỗi loại có nhiều kiểu nhãn (phân loại, khung, đa giác, đoạn văn bản, chép lời, đoạn thời gian, so sánh cặp). Thiết kế chọn để **thêm kiểu nhãn mới không phải đổi bảng, không phải đổi hợp đồng event**:

| # | Câu hỏi | Chọn | Lý do |
|---|---|---|---|
| Q1 | Mô hình hóa "loại bài toán" | **Loại dữ liệu × công cụ**: dự án có một `modality`; tập nhãn là danh sách công cụ (ban đầu 7 loại: `classification`, `bbox`, `polygon`, `span`, `transcription`, `temporalSegment`, `pairwise`; nay 15 loại, mục 3.15) | Một màn hình thường cần nhiều công cụ cùng lúc (phân loại cảm xúc + gắn thực thể). Liệt kê từng "task type" ghép sẵn sẽ bùng nổ tổ hợp |
| Q2 | Kiểm nhãn ở đâu | **JSON Schema cho hình dạng** ([contracts/labeling](../contracts/labeling)) + **code C# cho ngữ nghĩa** (lớp có trong tập nhãn, khung nằm trong ảnh, đoạn nằm trong audio) | Schema dùng chung được cho frontend; luật phụ thuộc mẫu thì schema không diễn đạt được |
| Q3 | Nạp file lớn | **Upload thẳng lên MinIO bằng link ký sẵn + manifest + worker nền** (ffprobe đo thời lượng) | Video vài GB không đi qua service. ~~ZIP trong request chỉ giữ cho ảnh nhỏ~~ — từ mục 3.41 ZIP ảnh cũng upload thẳng, giải nén nền |
| Q4 | Lưu mẫu | `samples` thêm `modality`, `content jsonb` (text/pair), `metadata jsonb`; `storage_key` nullable; CHECK đúng một trong hai | Văn bản không cần file; metadata (kích thước, thời lượng, đoạn) là thứ server cần để kiểm nhãn |
| Q5 | Bản sao ở task / annotation | `label_schema jsonb` chép nguyên từ `project.published` | Kiểm nhãn lúc nộp và gộp kết quả không phải gọi HTTP sang project-svc (luật 1 mục 4) |
| Q6 | Media dài | **Cắt đoạn** theo `segmentSeconds`, mỗi đoạn một task, giá theo task | Labeler không phải nghe 1 giờ cho một task; tiền và redundancy giữ nguyên mô hình cũ |
| Q7 | Chấm câu vàng / gộp kết quả | Chấm trong C# theo từng công cụ: tập lớp bằng nhau, bbox IoU ≥ 0,5, polygon IoU, span F1, CER ≤ 0,1, IoU thời gian; ngưỡng theo loại công cụ là setting chung của admin chốt vào dự án lúc đăng (3.70), công cụ không tự khai ngưỡng (`matchThreshold` đã bỏ). Gộp: mọi công cụ trừ `freeText`, thuật toán ở mục 3.15 | Chấm và gộp dùng **chung một phép đo độ giống** cho từng công cụ, nên "khớp đáp án" và "hai người vẽ cùng một vật" là một định nghĩa |

```
project.published { modality, labelSchema }          ← tập nhãn dạng chuẩn
        │
        ├─► task-svc: project_snapshots.label_schema  → kiểm nhãn lúc nộp
        └─► annotation-svc: project_terms.label_schema → gộp kết quả, xuất COCO

assignments / annotations / gold_items:  task_type = modality,
  payload jsonb = {"<tên công cụ>": <kết quả theo kind>, ...}
```

Đánh đổi: nhãn có hình dạng do dữ liệu quyết định nên database không ràng buộc được bên trong `payload`. Bù lại, **mọi đường ghi nhãn** (nộp, câu vàng, bài test, seed) đều đi qua một cửa `LabelPayload.Tao(tậpNhãn, dữLiệu, metadataMẫu)`, và đọc lại từ DB dùng `TuLuuTru` không kiểm lại (tập nhãn không đổi sau publish).

### 3.10. Setting động: admin-svc là chủ, mọi service đọc view `v_settings` (từ 3.32)

**Bài toán.** Phí nền tảng 30 %, có tự duyệt dự án / rút tiền / nạp tiền / nhãn khớp đồng thuận hay không, hạn mức nạp – rút, thời hạn lease, kích thước file, chu kỳ worker… trước đây nằm rải rác trong hằng số C# và appsettings của 8 service. Đổi một con số là sửa code hoặc sửa file rồi khởi động lại. Yêu cầu: **tất cả lưu trong bảng setting, admin quản lý, đổi lúc đang chạy**.

| # | Câu hỏi | Chọn | Lý do |
|---|---|---|---|
| S1 | Lưu ở đâu | **Một bảng chung `settings` trong `admin_db`**, mỗi dòng một khóa (`key`, `value jsonb`, `version`, `updated_at`, `updated_by`) + `setting_history` (cũ → mới, ai, lý do) | Một chỗ cho admin xem và sửa; lịch sử để truy "ai hạ phí lúc nào" |
| S2 | Kiểu, mặc định, giới hạn khai ở đâu | **Catalog trong code** (`Crowd.BuildingBlocks.Settings.SettingCatalog`, 190 khóa): kiểu (`bool/int/long/double/durationSeconds/text`), mặc định, min/max, danh sách lựa chọn (`choices`, cho khoá text dạng enum), đơn vị, nhóm, mô tả, hiệu lực (`newOperations` / `restart`) | Kiểm giá trị trước khi lưu (phí 95 % → 400). Thêm khóa = thêm một dòng code + test, không cần migration. Python đọc bản xuất `shared/settings/catalog.json` (test C# canh file luôn khớp) |
| S3 | Service đọc thế nào | ~~Bản sao `settings_replica` + `setting.changed` / `settings.snapshot`~~ → **từ 3.32: đọc thẳng view `v_settings` của admin_db** (role `settings_reader`) vào bộ nhớ (`SettingsStore`). **Warm-up** (`SettingsWarmup`) chặn khởi động tới khi đọc được; `SettingsReloadWorker` đọc lại mỗi `settings.reload_interval` | Không gọi admin-svc trong đường nóng (đọc bộ nhớ). Không chạy bằng giá trị khởi tạo có thể sai (phí, ngưỡng). Đang chạy mà admin_db tắt thì giữ giá trị đã nạp |
| S4 | Đổi có hiệu lực khi nào | **Chỉ cho thao tác mới.** Chu kỳ worker (gộp lô cổng link, reaper, quét link…) đọc lại mỗi giây qua `ChoTheoSetting`, nên rút ngắn chu kỳ có hiệu lực ngay, không phải chờ hết chu kỳ cũ. Giá trị đọc lại mỗi lần dùng; thứ đã chốt thì giữ: dự án đã publish giữ phí lúc publish, lease đang chạy giữ hạn cũ, lệnh rút đã tạo giữ thuế đã tính | Không ai bị đổi luật giữa chừng. `consumers.prefetch_count` là ngoại lệ (`restart`) vì chỉ đặt được lúc mở kênh |
| S5 | Domain có đọc setting không | **Không.** Tầng Api đọc setting, dựng **đối tượng quy định** (`QuyDinhDuAn`, `QuyDinhDuLieu`, `QuyDinhBaiTest`, `QuyDinhDuyetNhan`, `QuyDinhRut`, `QuyDinhNap`, `NguongKhop`) truyền vào domain | Domain vẫn thuần, test không cần hạ tầng. Độ rộng cột DB (`CotDb.*`) vẫn là hằng số của schema — setting độ dài bị chặn trần ở đó |
| S6 | Tiến trình không có DB | Gateway, media-svc cũng đọc `v_settings` vào bộ nhớ như mọi service (3.32; trước là queue tạm) | Không cần database riêng, chỉ cần quyền đọc view |

```
admin  PUT /admin/settings/{key} {value, reason}
   │      kiểm theo catalog + ràng buộc cặp (min ≤ max) → settings (version+1) + setting_history
   │      outbox ──► setting.changed (chỉ còn để ghi nhật ký audit)
   ▼
 admin_db.v_settings (key, value, version) ── role settings_reader ──┐
                                                                     ▼
 mọi service, gateway, quality, media: warm-up đọc view → SettingsStore (bộ nhớ) → đọc mỗi thao tác
                                       đọc lại mỗi settings.reload_interval (mặc định 5 giây)
```

**Bốn luồng tự duyệt** đều đi qua **đúng cửa** của luồng duyệt tay, chỉ khác người bấm là hệ thống:

| Setting | Mặc định | Bật thì |
|---|---|---|
| `project.auto_approve` | tắt | Consumer `escrow.reserved` duyệt luôn dự án (Chờ duyệt → Đang chạy), phát `project.published` |
| `ledger.withdraw_auto_approve` + `ledger.withdraw_auto_approve_max_vnd` | bật, ≤ 2.000.000đ | Lệnh rút đi thẳng `payout.requested`. Vượt ngưỡng hoặc tắt → **`PendingApproval`**: tiền đã giữ (trừ khả dụng), admin duyệt (`payout.requested`) hoặc từ chối (bút toán đảo, tiền về ví) |
| `payment.manual_transfer_auto_approve_max_vnd` | 0 (luôn chờ admin) | Nạp bằng **chuyển khoản thủ công**: người thuê bấm "đã chuyển" → số tiền ≤ ngưỡng thì xác nhận luôn, không thì admin đối chiếu sao kê rồi duyệt (`deposit.confirmed`). Mặc định 0 vì tự duyệt tiền chưa thấy về là rủi ro |
| `annotation.auto_approve_agreed` | tắt | Consumer `consensus.reached` duyệt luôn các nhãn **chờ duyệt khớp đồng thuận** (task `agreed`), `reviewer_id` để trống, lịch sử `auto_approved`, phát `annotation.approved`. Theo **từng dự án**: cờ `requireReview` (chốt lúc publish, đi trong `project.published` → `project_terms.require_review`); `false` còn tự duyệt task `notApplicable`. Nhãn lệch / task `disputed` không bao giờ tự duyệt — không trả tiền cho nhãn sai số đông khi chưa ai xem |

**Cố ý KHÔNG đưa vào setting:** chuỗi kết nối, host/tài khoản RabbitMQ – MinIO, khóa bí mật, cổng, đường dẫn ffprobe (hạ tầng); `x-delivery-limit` (đổi phải xóa queue); `Saga:BoQuaKyQuy` (cờ dev — để trong bảng thì ai có quyền admin bật được "publish không cần tiền"); `ClockSkew` của JWT (bảo mật); độ rộng cột DB; giới hạn trong JSON Schema hợp đồng nhãn; dữ liệu kịch bản seed.

---

### 3.11. KYB, khoá tài khoản và thông báo

> **Đã đổi ở 3.50:** bỏ KYB — người thuê là cá nhân, điều kiện publish là xác minh danh tính (CCCD), claim `identity_verified` thay `kyb_verified`, bucket `identity-docs` thay `kyb-docs`. K1–K4 dưới đây giữ làm lịch sử; lý do dùng claim (K3) vẫn đúng.

| # | Quyết định | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| K1 | KYB nằm ở đâu | **identity-svc** (bảng `business_profiles`, 1–1 với user) | identity là chủ của "ai là ai, vai trò gì". Màn hình admin vẫn gọi API duyệt của identity (`/kyb/admin`); hàng đợi duyệt chung của admin-svc (3.17) chỉ là read model dựng từ `business.kyb_submitted` / `business.verified` / `business.kyb_rejected` |
| K2 | Chặn cái gì | **Chỉ publish** | Người thuê vẫn dựng dự án, nạp dữ liệu, nạp tiền trong lúc chờ duyệt — không chặn onboarding. Tiền chỉ rời ví khi publish (ký quỹ), nên chặn đúng chỗ rủi ro |
| K3 | project-svc biết "đã xác minh" thế nào | **Claim `kyb_verified` trong access token** (identity ghi lúc cấp token) — project-svc đọc claim của chính người gọi khi publish | Không gọi đồng bộ identity lúc publish (luật dữ liệu chéo, mục 4) **và** không cần bảng bản sao: `verified` là trạng thái cuối, không thu hồi, lại là sự thật về chính người đang gọi. Trước đây là bản sao `verified_businesses` (mỗi người thuê một dòng ở project-svc) — đã bỏ, xem mục 3.14 (L8). Đánh đổi: client phải **làm mới token** sau khi được duyệt (token cũ còn mang `false` tới khi hết hạn 15 phút). Admin publish hộ không kiểm claim |
| K4 | Giấy phép | Link ký `PUT` thẳng lên bucket riêng `kyb-docs` (không công khai); nộp thì kiểm file **thật sự tồn tại** + kích thước thật; admin xem bằng link ký 5 phút | Không đi qua service (file lớn). Xin link mà không tải lên → nộp 409 `thieu_giay_phep` |
| K4b | Phiên đăng nhập | Bảng `login_sessions`: **một dòng mỗi phiên** (một thiết bị / trình duyệt), giữ SHA-256 của refresh token hiện tại; làm mới = xoay tại chỗ (`generation + 1`, gia hạn trượt). Refresh token = `base64url(mã phiên)` + `.` + 32 byte ngẫu nhiên → tìm phiên bằng khoá chính, `SELECT … FOR UPDATE`. Hash khác token hiện tại = token **cũ** của phiên bị đem ra dùng → thu hồi cả phiên. `RefreshTokenCleanupWorker` mỗi `identity.refresh_token_cleanup_interval` (2 phút) xoá phiên hết hạn / đã thu hồi quá 1 giờ, lô 1.000 `FOR UPDATE SKIP LOCKED` | Trước đây mỗi lần làm mới **thêm một dòng** (giữ token cũ để phát hiện dùng lại): đo trên dev 32.564 dòng, 86 % là token đã xoay. Mã phiên nằm trong token nên vẫn phát hiện dùng lại mà không cần giữ token cũ. Đánh đổi: không còn biết token cũ thuộc "thế hệ" nào (chỉ cần biết nó không phải token hiện tại) |
| K5 | Khoá tài khoản | Đổi trạng thái + **thu hồi mọi refresh token** trong cùng transaction + outbox `user.blocked`; task-svc nghe event và chặn nhận task | Kèm mốc thu hồi phiên (mục 3.12, B1): gateway chặn access token đang sống ngay, không phải chờ hết 15 phút. task / ledger nghe `user.blocked` / `user.unblocked` để chặn / mở nhận task và rút tiền. Không khoá được admin (409) |
| K6 | Gửi email ở đâu | Consumer **chỉ ghi dòng** `notifications` (email `Pending`); `EmailWorker` gửi theo lô `FOR UPDATE SKIP LOCKED`, lỗi thì backoff 10 s × 2ⁿ (≤ 30 phút), tối đa `notification.email_max_attempts` lần | SMTP chậm / sập không làm nghẽn consumer, không đẩy message vào DLQ; chạy nhiều instance không gửi trùng. Thông báo trong ứng dụng luôn có, kể cả khi email hỏng |
| K7 | Biết gửi cho ai | **Bản sao** địa chỉ (`user.registered`), chủ dự án (`project.publish_requested`), chủ lệnh rút (`payout.requested`) | Event tiền / dự án không mang email hay chủ sở hữu; notification không gọi ngược service khác |
| K8 | Tuỳ chọn email | Theo **loại**; 3 loại **bắt buộc** (KYB, tài khoản, rút tiền — ảnh hưởng tài khoản hoặc tiền đã rời ví) không tắt được | Loại bán nhiều (`nhan_duyet`, `tien_kha_dung`) mặc định tắt email |
| K9 | Loại bán nhiều | **Gộp**: sự kiện mới cộng dồn vào dòng cùng loại (và cùng đường dẫn) còn chưa đọc, chưa gửi email, sự kiện gần nhất trong 24 giờ; khoá dòng `FOR UPDATE` | Với sharer, **mỗi lượt click** sinh một khoản thu → không gộp thì nghìn thông báo / ngày. Khoá dòng: hai instance không cộng mất nhau; `EmailWorker` đang gửi dòng đó thì consumer chờ, Postgres kiểm lại điều kiện → dòng đã gửi không còn khớp → mở dòng mới |
| K10 | Đẩy hay hỏi | **Đẩy** thông báo mới qua WebSocket (vé ký HMAC không lưu — mục 3.55, `pg_notify` sau commit — mục 3.17); frontend vẫn hỏi `unread-count` thưa làm dự phòng | Ban đầu chỉ hỏi mỗi 30 giây (truy vấn rẻ nhờ index một phần `read_at IS NULL`); đợt 10/2026 thêm WebSocket. Chưa có push lên thiết bị (Firebase / Web Push) |

### 3.12. Tài khoản, tranh chấp, chống gian lận, audit, bảo mật phiên

**Tài khoản (identity-svc).**

| # | Quyết định | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| T1 | Mã xác thực email / đặt lại mật khẩu | Bảng `account_tokens` (chỉ lưu **SHA-256** của mã, mục đích, hạn, `used_at`); hạn `identity.email_verify_ttl` (1 ngày) / `identity.password_reset_ttl` (30 phút); link `{identity.frontend_url}/xac-thuc-email?token=` | Lộ DB không lộ mã dùng được. Dùng một lần. Gửi lại email xác thực tối thiểu cách 60 giây (409 `gui_qua_nhanh`). Quên mật khẩu **luôn 202** — không cho dò email nào đã đăng ký |
| T2 | Chưa xác thực email thì chặn gì | **Chỉ rút tiền (ledger) và publish dự án (project)** — 409 `chua_xac_thuc_email` | Như KYB (K2): không chặn onboarding, chỉ chặn chỗ tiền rời hệ thống. ledger / project đọc claim **`email_verified`** trong access token của người gọi (trước đây giữ bản sao `email_status` — đã bỏ, mục 3.14 L8). Client làm mới token sau khi xác thực email. Tài khoản có trước tính năng được migration coi là đã xác thực |
| T3 | Đổi / đặt lại mật khẩu | Thu hồi **mọi phiên** (refresh token + mốc thu hồi access token, xem B1). Đổi mật khẩu trả cặp token mới cho chính thiết bị đang dùng; đặt lại mật khẩu qua email cũng xác thực luôn email | Chiếm tài khoản rồi giữ phiên cũ là kịch bản kinh điển |
| T4 | Ảnh đại diện | Bucket riêng `avatars`, link ký `PUT` (≤ `identity.avatar_max_bytes`), xác nhận thì kiểm object có thật + kích thước + loại ảnh | Giống KYB (K4): file không đi qua service |
| T5 | Kỹ năng (FL-01) | Ba mảng `text[]` trên `users` (lĩnh vực / ngôn ngữ / loại dữ liệu), giá trị trong danh sách đóng | Đủ cho lọc và hiển thị; chưa cần bảng quan hệ |
| T6 | Cấp độ, huy hiệu, xếp hạng (FL-12) | **Từ mục 3.24:** số câu được chấp nhận đọc qua gRPC từ `project.attempts` (không còn bộ đếm `approved_count` / `labeler_daily_stats`), uy tín từ `reputation.changed`; tính lại theo hàng chờ `level_dirty`. (Bản đầu: identity đếm nhãn **đã duyệt kênh chuyên nghiệp** (`annotation.approved`) + uy tín (`reputation.changed`) vào `labeler_stats` + `labeler_daily_stats` theo ngày giờ Việt Nam.) Luật cấp là setting `identity.level_rules` (`2=50/50;3=200/65;...` = cấp=số nhãn/uy tín tối thiểu). Lên / xuống cấp → `level.changed`; huy hiệu mới → `badge.awarded` | Cấp chỉ là hàm thuần của (số nhãn, uy tín) nên test không cần DB, đổi luật không cần migration. Bảng xếp hạng all / month / week đọc thẳng bảng thống kê. Tranh chấp xử cho người thuê → trừ 1 nhãn đã duyệt |

**Bảo mật phiên và tần suất (gateway).**

| # | Quyết định | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| B1 | Thu hồi access token (S-11) | **Mốc theo user** thay vì danh sách đen từng token: identity ghi `session_revocations(user_id, revoked_at)` (làm tròn xuống giây, vì `iat` của JWT tính bằng giây) + phát `user.sessions_revoked`. Gateway giữ mốc trong bộ nhớ (queue tạm), chặn token có `iat < mốc` → 401 `phien_da_bi_thu_hoi`. Gateway khởi động lại thì nạp toàn bộ mốc còn hiệu lực qua `GET /internal/session-revocations` (khoá `X-Internal-Key`), thử lại mỗi 10 giây tới khi được | Một dòng mỗi user thay vì một dòng mỗi token; không cần Redis. Mốc quá TTL access token (15 phút) thì vô nghĩa nên chỉ giữ chừng ấy. Đánh đổi: token **mới** cấp trong cùng giây với mốc vẫn bị chặn — client đăng nhập lại là xong. Gọi thẳng service (không qua gateway) thì không bị chặn — đã có S-06 (chỉ gateway public) |
| B2 | Rate limit (S-12) | `PartitionedRateLimiter` chuỗi ba tầng, cửa sổ cố định 1 phút: **chung** (`gateway.rate_limit_per_minute`, 600, theo user hoặc IP), **xác thực** (`..._auth_per_minute`, 20, theo IP: login / register / forgot / reset / verify), **tạo lệnh tiền** (`..._money_per_minute`, 30: nạp, rút). Vượt → 429 `qua_nhieu_yeu_cau` + `Retry-After` | Hạn mức là setting, đổi lúc chạy (khoá phân vùng có kèm hạn mức nên đổi là có bộ đếm mới). Giới hạn đã biết: tầng chung / tiền đọc `sub` của token **chưa kiểm chữ ký** (rate limit chạy trước xác thực) — giả `sub` lách được hạn mức chung, nhưng request đó vẫn bị 401 ở Ocelot. Đếm trong bộ nhớ từng instance gateway: chạy N instance thì hạn mức thực ≈ N lần |
| B3 | Secret (S-08) | Stack demo đọc mật khẩu DB / RabbitMQ / MinIO / khoá nội bộ từ `.env` (`deploy/tao_env.py` sinh ngẫu nhiên, không commit; thiếu biến thì compose báo lỗi). Khoá ký JWT identity tự sinh lần đầu, giữ trong volume | Không còn mật khẩu nào trong `docker-compose.demo.yml`. `appsettings.Development.json` vẫn giữ mật khẩu dev cho chế độ chạy service trên máy (`docker-compose.infra.yml`, cổng chỉ bind 127.0.0.1), nhưng ngoài Development service thấy mật khẩu / khoá dev thì **từ chối khởi động** (`ChanBiMatDev`, 3.17). Production cần secret manager (A-08) |

**Người thuê và labeler.**

| # | Quyết định | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| D1 | Chi phí / ETA (FB-20) | Chi phí: ledger tổng hợp dòng sổ cái theo loại cho tài khoản ký quỹ của dự án. ETA: task-svc lấy tốc độ nộp 24 giờ gần nhất, ngoại suy phần nhãn còn thiếu | Số tiền lấy từ sổ cái (nguồn sự thật), không tự tính lại. ETA là `null` khi 24 giờ qua không ai nộp |
| D2 | Cảnh báo lệch (FB-24) | Với mỗi công cụ phân loại có ≥ `annotation.imbalance_min_labels` (20) nhãn: lớp chiếm **>** `annotation.imbalance_threshold_percent` (80 %) → `lop_ap_dao`; lớp chưa có nhãn nào → `lop_chua_co_nhan`. Trả trong `imbalanceWarnings` của kết quả; `GET projects/{id}/distribution` cho biểu đồ | Cảnh báo, không chặn — dữ liệu có thể lệch thật |
| D3 | YOLO / Pascal VOC (FB-25) | Xuất zip từ nhãn **khung (bbox)** của dự án ảnh; dự án không phải ảnh → 400 `khung_chi_cho_anh` | Hai định dạng phổ biến nhất cho detection; polygon / segment để sau |
| D4 | Nháp (FL-05) | `assignments.draft_json` (≤ 256 KB), `PUT assignments/{id}/draft`, trả lại khi lease lại cùng assignment | Gắn với lượt lease nên tự hết khi lease hết; không cần bảng riêng |
| D5 | Báo lỗi task (FL-07) | `task_reports` (broken / inappropriate / unclear / other). Chỉ người thuê quyết định: xem các câu bị báo (gộp theo câu, không lộ người báo) rồi bỏ qua hoặc loại câu. Không còn tự loại khi đủ người báo (3.65) | Không phạt labeler vì gặp dữ liệu hỏng |
| D6 | Thu nhập (FL-11) | ledger tổng hợp khoản thu của labeler / sharer theo ngày (giờ Việt Nam) hoặc theo dự án, tách theo nguồn (thưởng bài / vượt link / hoa hồng) | Đọc thẳng `earnings` (index `ix_earnings_thu_nhap`) |

**Tranh chấp (FM-06, ledger-svc) — đã bỏ ở mục 3.18; khoản treo bỏ hẳn ở mục 3.52.** Mô tả cũ: người thuê mở tranh chấp cho **một nhãn đã duyệt** khi khoản treo của labeler **chưa giải phóng** (đã về ví khả dụng thì không đòi lại được). Mở → khoản treo `Disputed` (worker giải phóng bỏ qua), `dispute.opened`. Admin phân xử:
- `PayLabeler` → mở băng, khoản treo chạy tiếp như cũ;
- `RefundBusiness` → bút toán `DisputeRefund` đảo dòng pending của labeler **và** phí nền tảng (lấy đúng từ bút toán gốc, không tính lại theo phí hiện tại), tiền về ký quỹ nếu ký quỹ còn mở, không thì về ví người thuê. `dispute.resolved` → annotation đánh dấu nhãn bị loại (`LoaiDoTranhChap`), identity trừ 1 nhãn đã duyệt, notification báo hai bên.

Khoá `FOR UPDATE` trên khoản treo khi mở / phân xử: không chạy song song được với worker giải phóng.

**Chống gian lận (FM-07) — gộp vào quality-svc** (không tách fraud-svc: cùng đọc luồng nộp bài). Nghe `assignment.submitted` (thêm `ClientIp` / `DeviceId`, ngoại lệ hợp đồng thứ năm), ghi `fraud_submissions` (nay: `attempt.submitted` v2 → hàng chờ, dấu vết bài nộp đọc qua gRPC từ project-svc — mục 3.22), xét 3 tín hiệu — làm quá nhanh so với trung vị dự án, một nhãn liên tục khi người khác chọn đa dạng, nhiều tài khoản chung IP công khai / mã thiết bị — ngưỡng là setting `quality.fraud_*`. **Hệ thống không tự khoá ai:** mở / cập nhật hồ sơ (mỗi khoá tối đa một hồ sơ đang mở; vừa xử lý thì chờ `fraud_reopen_cooldown` mới mở lại); admin xem bằng chứng rồi bỏ qua hoặc xác nhận — xác nhận kèm khoá → `fraud.case_confirmed` → identity khoá tài khoản (`user.blocked`). IP lấy từ `X-Forwarded-For` mà task-svc chỉ tin khi đến từ mạng proxy (`ForwardedHeaders:TrustedNetworks`).

**Audit và báo cáo (FP-06 một phần, FM-09, admin-svc).** — **đã bỏ ở mục 3.56**: thay bằng lịch sử request (ClickHouse) và tổng quan đếm thẳng ở service chủ qua gRPC. Mô tả cũ: Queue quorum `admin-svc.audit` bind `#` nhận **mọi** event. Mỗi event được **đếm** vào `stats_daily(day, event_type, count, amount_vnd, fee_vnd)` (ngày theo giờ Việt Nam) — báo cáo tổng quan đọc bảng này, một dòng cho mỗi (ngày, loại) dù có bao nhiêu event. Chỉ event **không** nằm trong `admin.audit_excluded_types` mới lưu **chi tiết** vào `audit_events` (payload > 64 KB thì cắt, `ON CONFLICT DO NOTHING` theo `event_id`). Mặc định loại các event phát sinh theo từng lượt nộp / từng click (`assignment.submitted`, `annotation.submitted` / `approved` / `rejected`, `consensus.reached`, `gold.answered`, `funds.held`, `click.validated`…): chúng đã có lịch sử ở service chủ (annotation `annotation_history`, sổ cái ledger). Thao tác quản trị, tài khoản, dự án, nạp / rút, tranh chấp vẫn lưu đủ. Event bị loại ghi `audit_counted(event_id)` trong 1 giờ để RabbitMQ giao lại không đếm hai lần. Worker xoá bản ghi quá `admin.audit_retention_days`. Tra cứu theo loại / user / khoảng thời gian. Thông báo toàn hệ thống: admin tạo → `system.announcement` → notification ghi hàng loạt theo vai trò (bản sao `contacts.roles`). **Chưa có**: chống admin sửa bảng audit (append-only ở mức quyền DB).

### 3.13. Bảo vệ dữ liệu: chặn tải bản gốc, watermark chìm

> **Đã bỏ phần watermark (12/2026, C23) — thay bằng mục 3.73.** Chỉ còn nguyên tắc chặn tải bản gốc (client không thấy khoá / host MinIO, token mã hoá hết hạn ngắn, M2 + M3). Mọi dòng bên dưới về watermark chìm, chế độ `watermarked`, `POST /media/admin/watermark/decode`, `MEDIA_WATERMARK_KEY` là **mô tả cũ**.

**Bài toán.** Trước đây 5 chỗ (lease của labeler, bài test đầu vào, màn duyệt nhãn, danh sách mẫu, trang vượt link) trả **link MinIO ký sẵn của bản gốc**: ai cầm link là tải được ảnh gốc của người thuê; ảnh bị lộ ra ngoài thì không biết ai làm lộ.

```
 task / annotation / gate / project ──(tự ký, không gọi HTTP)──► fileUrl = {gateway}/media/v/{token}
     token = AES-256-GCM({mẫu, khoá MinIO, người xem, chế độ, hết hạn})   ← khoá dùng chung (MediaLinks:GrantKey)

 trình duyệt <img src=fileUrl> ──► gateway ──► media-svc: giải mã token (sai 1 ký tự → 403), hết hạn? (410)
     ├── original    (chủ dự án / admin)              : bản gốc
     └── watermarked (labeler / reviewer / khách)     : ảnh mang watermark chìm = userId (hoặc mã phiên khách)
                                                        [11/2026: ảnh / video chữ nổi, video HLS — mục 3.37]

 ảnh bị lộ ──► admin POST /media/admin/watermark/decode ──► đọc ngược userId từ ảnh (không tra bảng nào)
                                                        [11/2026: chỉ còn âm thanh — mục 3.37]
```

| # | Quyết định | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| M1 | Ngôn ngữ, trạng thái | **Python** (FastAPI), **không database**: setting nghe qua queue tạm và giữ trong bộ nhớ (như gateway) | numpy / OpenCV cho DCT và đọc / ghi ảnh. Không có gì cần lưu (xem M5) nên chạy nhiều bản sao tuỳ ý. Đánh đổi: phần đọc hợp đồng event / setting đang **chép** từ quality-svc thay vì dùng chung một gói |
| M2 | Link xem | **Token mã hoá AES-256-GCM trong URL**, sống `storage.view_link_ttl` (5 phút); service phát link tự ký bằng khoá dùng chung | Thẻ `<img>` không gửi được header `Authorization`, nên quyền xem phải nằm trong URL. Mã hoá (không chỉ ký) vì token chứa khoá MinIO. Không gọi HTTP sang media-svc lúc phát link (luật dữ liệu chéo, mục 4). Test vector cố định giữa C# (`MediaGrantTests`) và Python (`test_grant.py`) giữ hai bên khớp định dạng |
| M3 | Chặn tải bản gốc (FP-03) | Client không bao giờ thấy khoá / host MinIO; labeler, reviewer, khách chỉ nhận bản có watermark; header `Cache-Control: no-store`, `Content-Disposition: inline`, `nosniff` | **Không chặn được chụp màn hình** — không hệ thống web nào chặn được. Watermark để **truy ra** người làm lộ, không phải để ngăn |
| M4 | Watermark (FP-02) — **ảnh thay bằng chữ nổi ở 3.37**, phần QIM còn dùng cho âm thanh | QIM trên 5 hệ số DCT tần số trung bình của khối 8×8 kênh độ sáng; mỗi bit lặp lại trên nhiều khối theo hoán vị bí mật (`MEDIA_WATERMARK_KEY`); giải mã bỏ phiếu mềm + **CRC-32** | Đo bước 24 (mặc định), ảnh 512×512 và 300×200: PSNR ~42,5 dB (không nhìn ra), giải đúng sau nén JPEG chất lượng 50, thu nhỏ 60 % rồi phóng lại, tăng độ sáng; khoá khác / ảnh sạch → không ra ai. Nhúng ~17 ms (ảnh 512×512), ~0,8 s (12 MP). **Không chịu được cắt xén**; ảnh bị thu nhỏ phải phóng lại đúng kích thước gốc (API giải mã nhận `width` / `height`); ảnh nhỏ hơn ~130×130 không nhúng |
| M5 | Nhúng gì | **Nhúng thẳng người xem**: 1 byte loại (tài khoản / khách cổng link) + UUID 16 byte (userId / mã phiên vượt link) + CRC-32 = 168 bit. Không bảng tra | Đo cho thấy 168 bit bền **ngang** mã ngắn 48 bit + bảng tra (cùng 20/20 lần giải đúng mọi biến đổi kể cả ảnh 300×200), nên bảng tra là thừa. CRC-32: xác suất đọc nhầm ra một người ~2⁻³². Bước QIM là số nguyên 6–80: bộ giải tính DCT một lần rồi thử mọi bước (bước hiện tại trước) — đổi `media.watermark_strength` thì ảnh cũ vẫn giải được. Ảnh không có watermark phải thử hết 75 bước: ~9 giây với ảnh 12 MP (API admin, hiếm dùng) |
| M6 | Âm thanh / video | Đi qua proxy (giấu khoá, hỗ trợ `Range` để tua), **không** watermark | Watermark âm thanh / từng khung video cần pipeline riêng — để sau. **Đã làm:** âm thanh ở 3.17; video ở 3.17, thay bằng HLS + chữ nổi ở 3.37 |
| M7 | Đã cân nhắc và **bỏ** | Che PII tự động (mặt / biển số / số CCCD) và nhật ký từng lượt xem | Che PII xung đột với dự án gán nhãn chính khuôn mặt / biển số. Nhật ký mỗi lượt xem phình theo lưu lượng (cổng link ~100× phần còn lại) mà không đủ giá trị so với watermark |

### 3.14. Lưu trữ: cái gì lớn theo người dùng, và dọn thế nào

**Bài toán.** Đo 11 database dev sau các đợt E2E (757 MB): hơn một nửa là dữ liệu **hạ tầng không ai đọc lại** — `outbox` đã gửi (task 177 MB, annotation 78 MB, quality 46 MB), `processed_events`, nhật ký audit của event tần suất cao; `refresh_tokens` 47 MB mà 86 % là token đã xoay; gate giữ mẫu của 336 dự án trong khi chỉ 27 dự án bật cổng link; mỗi nhãn chép lại nguyên nội dung mẫu. Tất cả tăng theo **số lượt nộp**, không theo lượng dữ liệu có ích.

Ba nguyên tắc:

1. Thứ gì chỉ có giá trị trong một cửa sổ thời gian thì có **hạn giữ là setting**, worker xoá **theo lô** (`DELETE … WHERE id IN (SELECT … LIMIT n FOR UPDATE SKIP LOCKED)`): không giữ khoá lâu, không tranh với đường nóng, chạy nhiều bản sao không xoá trùng.
2. Một sự thật chỉ lưu **một nơi**. Bản sao (mục 4, luật 2) chỉ giữ khi đường nóng phải **lọc bằng SQL** trên nó; sự thật một chiều về chính người gọi thì đi theo **token**.
3. Trước khi xoá dữ liệu mà màn hình còn đọc thì **chụp lại con số tổng hợp** — xoá dữ liệu thô, giữ báo cáo.

| # | Chỗ phình | Trước | Sau | Đánh đổi |
|---|---|---|---|---|
| L1 | `outbox` + `processed_events` (mọi service) | Giữ mãi | `EventStoreCleanupWorker<TDbContext>` (đăng ký sẵn trong `AddOutbox`; quality: `cleanup.py`) mỗi `outbox.cleanup_interval` (5 phút) xoá event **đã gửi** quá `outbox.retention` (7 ngày) và dấu vết chống trùng quá `consumers.processed_retention` (14 ngày), lô 2.000 × 25 | Event **chưa gửi** không bao giờ xoá. `processed_retention` phải dài hơn thời gian một message còn có thể bị giao lại: RabbitMQ giao lại trong vài giây, nhưng message nằm DLQ rồi được **đưa lại bằng tay sau hơn 14 ngày** có thể bị xử lý lần hai — vì vậy tối thiểu 1 ngày và mặc định gấp đôi `outbox.retention`. Mất khả năng soi lại event cũ trong outbox (audit giữ những event quan trọng) |
| L2 | Event `task.leased` | Mỗi lần nhận task một event, **không service nào nghe** | Bỏ (record `TaskLeased` xoá khỏi hợp đồng). Chống gian lận đo tốc độ bằng `LeasedAt` trong `assignment.submitted` | — |
| L3 | Nhật ký audit | Lưu chi tiết mọi event | ~~Đếm mọi event vào `stats_daily`, chỉ lưu chi tiết event không bị loại (mục 3.12)~~ — **đã bỏ ở mục 3.56** (lịch sử request ở ClickHouse, xoá cả partition quá hạn) | Không tra được từng lượt nộp / từng nhãn trong audit — tra ở service chủ |
| L4 | gate `gate_samples` | Giữ mẫu của mọi dự án | `project.completed` / `cancelled` → xoá mẫu của dự án. Từ mục 3.23 gate **chỉ** kéo mẫu của dự án publish bật cổng link (gRPC), không còn chép tạm mẫu mọi dự án từ `dataset.ingested` | — |
| L5 | ClickHouse `click_events` | Giữ mãi | `TTL event_date + INTERVAL 13 MONTH` | Đủ so sánh cùng kỳ năm trước |
| L6 | quality `fraud_submissions` | Giữ mãi | ~~Xoá quá `quality.fraud_submission_retention`~~ — **bảng đã bỏ (mục 3.22)**: dấu vết bài nộp đọc từ `project.attempts` qua gRPC | Bằng chứng đã tổng hợp nằm trong `fraud_cases` nên không mất |
| L7 | Refresh token | Mỗi lần làm mới thêm một dòng | `login_sessions`: một dòng mỗi phiên, xoay tại chỗ (mục 3.11, K4b) | Triển khai: bảng cũ bị bỏ → **mọi người đăng nhập lại một lần** |
| L8 | Bản sao email / KYB | ledger `email_status`; project `email_status` + `verified_businesses` — mỗi user một dòng ở mỗi service, kèm 4 consumer | Claim `email_verified`, `kyb_verified` trong access token | Chỉ hợp với sự thật **một chiều** (đã xác thực thì không thu hồi) về **chính người gọi**. Thứ có thể đảo chiều (bị khoá) vẫn phải là bản sao + mốc thu hồi phiên (B1). Client làm mới token sau khi xác thực |
| L9 | Nội dung mẫu trong từng nhãn | `annotations` chép `storage_key`, `sample_content`, `sample_metadata` cho mỗi nhãn | `annotation_samples(sample_id PK, project_id, storage_key, content, metadata)` ghi **một lần** (`ON CONFLICT DO NOTHING`); nhãn chỉ giữ `sample_id` | Dev: 68.317 nhãn → 29.181 mẫu. Event `assignment.submitted` **vẫn mang** nội dung mẫu (annotation không gọi ngược project-svc; nằm trong outbox ≤ 7 ngày) |
| L10 | Dữ liệu vận hành của dự án đã đóng | Giữ mãi | Sau `project.closed_data_retention` (90 ngày; 0 = không xoá): **task-svc** chụp tiến độ cuối vào `project_snapshots.final_progress` rồi xoá `tasks`, `assignments`, `task_reports`, `gold_samples`; **quality-svc** chụp báo cáo vào `project_reports` rồi xoá `labels`, `consensus_rounds`, `task_targets` (bảng `ds_state` cũ đã bỏ ở 3.30) | Xem dưới |

**L10 — xoá gì, giữ gì.** Dự án đóng là điểm cuối (không mở lại, không cấp task nữa), còn `tasks` + `assignments` là hai bảng lớn nhất hệ thống (mỗi mẫu × redundancy lượt, kèm bản nháp và nhãn) và chỉ phục vụ việc cấp task.

```
 dự án đóng ──► task:    project_snapshots.status = Closed (status_changed_at)
            └─► quality: projects.closed_at            (nghe project.completed / project.cancelled)

 sau project.closed_data_retention, mỗi service tự làm ba bước (dừng giữa chừng thì vòng sau làm tiếp):
   1. chụp con số tổng hợp (một transaction, khoá dòng dự án)   → API đọc bản chụp từ đây
   2. xoá theo lô
   3. đánh dấu đã dọn (data_purged_at / purged_at)
```

- **Giữ nguyên:** nhãn đã nộp / đã duyệt và kết quả (annotation-svc), sổ cái (ledger-svc), mẫu và file (project-svc, MinIO), và ở quality-svc là `label_agreements`, `gold_answers`, `ds_skills` — **uy tín labeler tính toàn cục từ ba bảng này**, xoá theo dự án là đổi điểm của người ta.
- **Sau khi dọn:** `GET /tasks/projects/{id}/progress` trả bản chụp (`frozenAt` có giá trị); `GET /quality/projects/{id}/summary` trả bản chụp (`archivedAt`), `…/labelers` giữ số của dự án còn uy tín lấy giá trị hiện tại; danh sách báo lỗi task và lượt giữ của dự án trống. Nhãn / mục tiêu đến trễ của dự án đã lưu trữ bị quality-svc bỏ qua.
- **Dọn ngay một dự án** (không đợi hết hạn): admin gọi `POST /tasks/admin/projects/{id}/purge` và `POST /quality/admin/projects/{id}/archive` — 409 `du_an_chua_dong` nếu dự án chưa đóng; gọi lại lần hai không làm gì (`purgedNow: false`).
- Chỉ mục mới `ix_assignments_task` (đầy đủ theo `task_id`): các chỉ mục cũ của `assignments` đều lọc theo `state`, xoá task theo dự án mà thiếu nó thì mỗi task là một lần quét cả bảng (khoá ngoại).

**Đo trên database dev** (11 Postgres; trước = ngay trước khi triển khai; sau = đã chạy migration + `deploy/don_du_lieu_cu.py`, hạ `outbox.retention` xuống 1 giờ cho worker dọn hết event cũ, rồi `VACUUM FULL` các bảng vừa dọn để Postgres trả chỗ):

| | Trước | Sau |
|---|---|---|
| Tổng 11 database | 757 MB | **384 MB** (−49 %) |
| `outbox` của task / annotation / quality | 154.531 / 68.646 / 49.749 dòng (169 + 75 + 44 MB) | vài trăm dòng, dưới 1 MB mỗi bảng |
| identity | 57,8 MB — `refresh_tokens` 32.564 dòng | 11,0 MB — `login_sessions` 95 dòng |
| gate | 26,9 MB — `gate_samples` 100.046 dòng | 8,7 MB — 218 dòng (chỉ dự án bật cổng link) |
| annotation | 155 MB — `annotations` 36 MB | 72 MB — `annotations` 26 MB + `annotation_samples` 5 MB |
| task | 289 MB | 122 MB (còn lại là `tasks` 72 MB + `assignments` 34 MB của dự án đang sống) |

Đọc con số cho đúng: (1) với hạn mặc định 7 ngày, `outbox` chỉ nhỏ lại khi event đủ 7 ngày tuổi — số "sau" ở trên là trạng thái với hạn 1 giờ; (2) `processed_events` (14 ngày) và `tasks` / `assignments` (dự án đóng quá 90 ngày) chưa giảm trên dev vì dữ liệu dev còn mới; (3) `DELETE` không làm file database nhỏ lại — chỗ trống được dùng lại cho dòng mới, muốn trả cho hệ điều hành phải `VACUUM FULL` (khoá bảng). Ý nghĩa thực của đợt này là các bảng đó **ngừng lớn không giới hạn**, không phải con số một lần.

**Chưa làm (ghi lại để biết giới hạn):** partition `outbox` / `assignments` theo thời gian (xoá bằng `DROP PARTITION` thay vì `DELETE`); gộp `label_agreements` + `gold_answers` thành bộ đếm theo labeler; hạn giữ cho `annotation_history`, `notifications`; xoá file MinIO của dự án đã đóng (cần người thuê đồng ý); sổ cái **không bao giờ** xoá (kiểm toán). Dự án đóng **trước** khi quality-svc có consumer `project.completed` không có `closed_at` — đã điền một lần bằng tay từ `task_db` trên dev / demo.

### 3.15. Thêm công cụ gán nhãn, và gộp nhãn cho mọi công cụ

**Bài toán.** Mục 3.9 dựng khung "loại dữ liệu × công cụ" với 7 công cụ, nhưng (1) thiếu nhiều dạng nhãn phổ biến — điểm mốc, đường, mặt nạ tô cọ, theo dõi đối tượng trong video, OCR, quan hệ giữa thực thể, xếp hạng nhiều mục, thang điểm, câu trả lời mở — và (2) chỉ phân loại / so sánh cặp được gộp tự động; với khung, đa giác… task ở trạng thái `notApplicable`: không có đồng thuận, không xin thêm người, không có bằng chứng cho uy tín, và file xuất ra là **khung của từng người chồng lên nhau**.

Sau thay đổi: 6 loại dữ liệu, 15 công cụ, mọi công cụ trừ câu trả lời mở đều chấm và gộp được.

| Công cụ | Dữ liệu | Kết quả | Độ giống hai kết quả (chấm câu vàng **và** ghép khi gộp) | Ngưỡng mặc định |
|---|---|---|---|---|
| `classification` | mọi loại | `{labelIds}` | tập lớp bằng nhau | — |
| `pairwise` | pair | `{choice}` | cùng lựa chọn | — |
| `freeText` ★ | mọi loại | `{text}` | không chấm | — |
| `number` ★ | mọi loại | `{value}` | lệch ≤ `labeling.number_tolerance_percent` % khoảng `min`–`max` của công cụ (3.70; trước là `tolerance` người thuê nhập) | 0 |
| `transcription` | audio, video, **image** ★ | `{text}` | tỉ lệ lỗi ký tự (CER) | ≤ 0,1 |
| `bbox` | image | `[{labelId,x,y,w,h}]` | IoU | 0,5 |
| `polygon` | image | `[{labelId,points}]` | IoU ước lượng trên lưới 100 × 100 | 0,5 |
| `keypoint` ★ | image | `[{labelId,x,y}]` | 1 − khoảng cách / đường chéo ảnh | 0,98 |
| `polyline` ★ | image | `[{labelId,points}]` | 1 − độ lệch trung bình / đường chéo ảnh | 0,97 |
| `mask` ★ | image | `[{labelId,rle}]` | IoU trên RLE | 0,5 |
| `span` | text | `[{labelId,start,end}]` | trùng hệt; chấm bằng F1 | F1 1,0 |
| `temporalSegment` | audio, video | `[{labelId,start,end}]` | IoU thời gian | 0,5 |
| `track` ★ | video | `[{labelId,keyframes}]` | IoU không-thời gian | 0,5 |
| `ranking` ★ | **list** ★ | `{order}` | tỉ lệ cặp mục xếp cùng chiều (Kendall) | 0,8 |

★ = thêm ở mục này. Công cụ dạng danh sách còn cho mỗi đối tượng mang **thuộc tính** riêng (`attributes`: `choice` / `boolean` / `text` / `number`).

**Thêm công cụ: không đổi bảng, không đổi event.** Đúng như Q1–Q5 dự tính, mỗi công cụ mới là một file JSON Schema ([contracts/labeling/tools](../contracts/labeling/tools)) + một lớp `IToolKind` trong `shared/labeling/Tools` + một dòng trong bảng `ToolKinds`. Không có migration nào ở C#. Thay đổi hợp đồng duy nhất là `annotation.submitted` thêm `sampleMetadata` (quyết định C7).

| # | Câu hỏi | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| C1 | Ô nhập chữ cho ảnh / văn bản / cặp | Tách **`freeText`** (câu trả lời mở: không chấm, không gộp) khỏi **`transcription`** (chép nội dung có sẵn: chấm bằng CER, gộp được; mở thêm cho ảnh) | Cùng hình dạng `{text}` nhưng khác bản chất. Dùng chung một công cụ thì mô tả ảnh sẽ bị đem ra "đồng thuận" — không bao giờ khớp, đốt hết trần redundancy |
| C2 | OCR, "xe + bị che khuất" | **Thuộc tính khai trên công cụ**, mang theo từng đối tượng; không tạo công cụ `ocr` riêng | Một cơ chế phủ OCR (khung + `text`), phân loại phụ (`choice`), cờ (`boolean`) cho cả 8 công cụ dạng danh sách. Đánh đổi: kiểu của giá trị phụ thuộc tập nhãn nên JSON Schema chỉ kiểm được "là chuỗi / số / true-false", phần còn lại kiểm trong code |
| ~~C3~~ | ~~Quan hệ trỏ tới đoạn nào~~ (công cụ `relation` đã bỏ ở 3.70) | Bằng **vị trí** `[start, end)` của đoạn trong công cụ `span` mà `spanTool` chỉ tới; kiểm chéo giữa hai công cụ sau khi chuẩn hoá từng công cụ | Tham chiếu bằng số thứ tự sẽ lệch: danh sách đoạn được **sắp xếp lại** khi chuẩn hoá (để hai nhãn giống nhau ra cùng chuỗi JSON). Cái giá: `LabelPayload.Tao` có thêm một bước luật **giữa** các công cụ |
| C4 | Xếp hạng nhiều mục | Loại dữ liệu mới **`list`** (`content = {items[]}` — câu hỏi ở `samples.question` từ 3.34, trước là `content.prompt`; `metadata.itemCount`); kết quả là hoán vị các **chỉ số** mục | `pair` cố định hai mục `a` / `b`. Chỉ số gọn và kiểm được ngay bằng `itemCount`; đánh đổi: thứ tự `items` trở thành định danh, không sửa được sau khi nạp (mẫu vốn bất biến) |
| C5 | Lưu mặt nạ | **RLE không nén kiểu COCO** ngay trong `payload jsonb` (đoạn 0 / 1 xen kẽ, duyệt theo cột), bắt buộc ở dạng chuẩn; mọi phép tính (IoU, bỏ phiếu từng pixel, hình bao) đi trên **đoạn**, không bung ra pixel | Không cần kho file riêng, không đổi bảng, xuất COCO không phải chuyển đổi. Mặt nạ ảnh 4K vẫn chỉ vài nghìn đoạn. Chặn kích thước: ≤ 100.000 đoạn mỗi mặt nạ, tổng ≤ 200.000 đoạn mỗi công cụ (nhãn đi qua 3 event). Không dùng PNG / RLE nén: phải giải mã mới tính được |
| C6 | Theo dõi đối tượng | Mỗi đối tượng = chuỗi **keyframe** `{t, x, y, w, h}`, giữa hai keyframe **nội suy tuyến tính**; độ giống = IoU không-thời gian lấy mẫu 50 thời điểm trên khoảng hợp của hai chuỗi | Người gán chỉ vẽ ở vài thời điểm thay vì từng khung hình; phép đo phạt cả lệch vị trí lẫn lệch thời điểm bắt đầu / kết thúc. Chưa có ẩn / hiện lại trong một chuỗi |
| C7 | Thước đo cho điểm mốc và đường | Chuẩn hoá độ lệch theo **đường chéo ảnh** → cần kích thước ảnh ở mọi nơi chấm: `KhopDapAn(..., metadata mẫu)` (task-svc, project-svc) và `annotation.submitted.sampleMetadata` → `labels.sample_metadata` (quality-svc) | Ngưỡng theo pixel sẽ sai giữa ảnh 4K và ảnh thu nhỏ. Thêm vài chục byte vào một event, đổi lại quality-svc không phải gọi đồng bộ sang service khác (luật 1 mục 4). Mẫu cũ không có kích thước: dùng hình bao của chính các điểm đang so |
| C8 | Gộp ở đâu | **Hai nơi, một thuật toán**: `Crowd.Labeling` (C#) gộp nhãn **đã duyệt** → kết quả giao người thuê, file xuất; `quality-svc/app/gop.py` (Python) gộp nhãn **vừa nộp** → đồng thuận, xin thêm người, chấm khớp / lệch | Hai câu hỏi khác nhau trên hai tập nhãn khác nhau, ở hai service khác ngôn ngữ; gọi đồng bộ sang nhau vi phạm luật 1. Cái giá là **hai bản cài đặt** — xem "Giữ hai bản không lệch nhau" |
| C9 | Khi nào một task tranh chấp | Công cụ dạng danh sách: một người **khớp** khi F1 giữa đối tượng của họ và đối tượng đã gộp ≥ `quality.consensus_min_f1` (0,8); công cụ tranh chấp khi **không quá một nửa** số người khớp. Một nhãn khớp khi khớp mọi công cụ đã có kết quả | Đòi "ai cũng vẽ đủ mọi vật" thì một khung thừa của một người làm cả mẫu tranh chấp; F1 cho phép sót / thừa một vài trong nhiều vật. Ngưỡng là setting vì tuỳ độ khó dữ liệu |
| C10 | File xuất | COCO / YOLO / VOC / CSV ghi **đối tượng đã gộp** (kèm `support` = số người vẽ); COCO thêm `mask` | Dữ liệu huấn luyện cần một khung cho một vật. Mẫu tranh chấp không có đối tượng và được đánh dấu — cùng nguyên tắc với phân loại (FB-22) |

> **Từ mục 3.24:** thuật toán gộp chỉ còn ở quality-svc (`app/gop.py`); project-svc gọi gRPC `LabelAggregation`. Phần dưới mô tả thuật toán (bản C# `DanhSachToolBase.Gop` đã bỏ).

**Thuật toán ghép cụm** (dùng cho mọi công cụ dạng danh sách):

```text
1. GHÉP   Duyệt lần lượt từng người. Với mỗi người, ghép đối tượng của họ vào các cụm ĐÃ CÓ (do người trước
          tạo): cùng lớp, độ giống với đối tượng MỞ ĐẦU cụm ≥ ngưỡng; ưu tiên cặp giống nhất; mỗi cụm nhận
          tối đa một đối tượng của một người. Đối tượng không ghép được mở cụm mới.
2. CHỐT   Giữ cụm có HƠN MỘT NỬA số người. Mỗi cụm ra một đối tượng đại diện + thuộc tính gộp.
3. ĐỒNG Ý Mỗi người: F1 giữa đối tượng của họ và kết quả chốt ≥ ngưỡng thì khớp.
          Không quá một nửa số người khớp → tranh chấp, không có kết quả.
```

| Công cụ | Đối tượng đại diện của cụm |
|---|---|
| `bbox`, `keypoint`, `temporalSegment` | **Trung vị** từng toạ độ (không bị một người vẽ lệch kéo đi như trung bình) |
| `polygon`, `polyline`, `track` | Thành viên **"ở giữa"** — tổng độ giống tới các thành viên khác lớn nhất (số đỉnh / số keyframe mỗi người một khác, không lấy trung bình từng toạ độ được) |
| `mask` | **Bỏ phiếu từng pixel** trong cụm |
| `span` | Ngưỡng ghép cố định "trùng hệt" → cụm = các bản y hệt nhau |
| Thuộc tính | `choice` / `boolean`: giá trị quá bán trong số người có ghi; `number`: trung vị; `text`: bản ở giữa |

Công cụ cho cả mẫu: `transcription` lấy bản chép **ở giữa** (kết quả luôn là một bản do người thật gõ, không trộn chữ của nhiều bản như ROVER); `number` lấy trung vị; `ranking` cộng điểm Borda. Cả ba dùng chung luật "không quá một nửa số người khớp kết quả gộp → tranh chấp".

Thuật toán **tất định và không có trọng số**: cùng dữ liệu cùng thứ tự luôn ra cùng kết quả (mọi chỗ hoà đều có luật phá hoà), và giải thích được cho người thuê bằng một câu. Chưa dùng độ tin cậy từng labeler làm trọng số (kiểu WBF / Dawid–Skene cho khung): cần đủ dữ liệu mới ước lượng được, và sẽ làm kết quả của cùng một mẫu thay đổi theo thời gian.

**Giữ hai bản không lệch nhau** (trước mục 3.24 — nay chỉ còn bản Python, bộ ví dụ là test hồi quy của nó; phép đo độ giống vẫn hai bản cho việc chấm câu vàng). Ba lớp:

1. Bộ ví dụ chung [contracts/labeling/testdata/gop.vectors.json](../contracts/labeling/testdata/gop.vectors.json) — 31 ví dụ phủ mọi công cụ, kèm ca tranh chấp, thuộc tính, ảnh không có kích thước, tiếng Việt có dấu. Phần `expected` do C# sinh (`UPDATE_GOP_VECTORS=1 dotnet test shared/test/labeling-tests`); `GopVectorTests.cs` và `tests/test_gop_vectors.py` cùng chạy bộ này, lệch là test của bên đó đỏ.
2. Những chỗ hai ngôn ngữ dễ khác nhau được viết **cùng một công thức**: làm tròn (`floor(v × 1000 + 0,5) / 1000`), khoảng cách sửa trên **đơn vị UTF-16** (chuỗi Python được đổi sang UTF-16 trước khi đo), khoá sắp xếp so theo đơn vị UTF-16, thứ tự phá hoà khi ghép cặp.
3. IoU đa giác: C# quét từng hàng lưới (tính giao điểm với cạnh một lần mỗi hàng), Python tính cả lưới bằng numpy — hai cách cài đặt nhưng **cùng phép so sánh** trên cùng lưới điểm, nên ra cùng số điểm.

**Chi phí tính toán.** Ghép cụm so từng cặp đối tượng cùng lớp nên tăng theo bình phương số đối tượng; phép đo đắt nhất là IoU đa giác (lưới 100 × 100) và mặt nạ (đi trên đoạn). Trong một lần gộp, mỗi đối tượng chỉ được đọc từ JSON một lần và mỗi cặp chỉ so một lần (`BoSoSanh` / `_nho_do_giong`); đa giác và mặt nạ có bước lọc nhanh bằng hình bao / khoảng pixel trước khi tính IoU; một người gán thì không so cặp. Đo trên máy dev (một lần gộp một mẫu ảnh 1920 × 1080, 5 người, dữ liệu sinh ngẫu nhiên; hai bên cho kết quả **giống hệt** trên cả 6 trường hợp):

| Mẫu | C# (annotation-svc, kết quả / file xuất) | Python (quality-svc, đồng thuận) |
|---|---|---|
| 50 khung mỗi người | 16 ms | 65 ms |
| 300 khung mỗi người | 0,8 giây | 3,7 giây |
| 20 đa giác 12 đỉnh mỗi người | 0,15 giây | 0,5 giây |
| 100 đa giác 12 đỉnh mỗi người | 0,8 giây | 7,7 giây |
| 10 mặt nạ ~1.000 đoạn mỗi người | 45 ms | 0,5 giây |
| 40 mặt nạ ~1.000 đoạn mỗi người | 0,3 giây | 1,3 giây |

Trước khi đọc sẵn và nhớ theo cặp, C# mất 7,8 giây cho trường hợp 40 mặt nạ (đọc lại 1.000 số của mặt nạ ở mỗi lần so). quality-svc tính đồng thuận trong consumer, mỗi task một lần nên vài giây cho mẫu cực dày là chấp nhận được. `GET /annotations/projects/{id}/results` thì gộp **lại mọi mẫu ở mỗi lần gọi**: dự án hàng nghìn mẫu dày đa giác / mặt nạ sẽ chậm — chưa có cache kết quả gộp (xem Giới hạn).

**Hành vi thay đổi với dự án đang có.** (1) Dự án dùng khung / đa giác / đoạn / chép lời trước đây không có đồng thuận, nay có: task có thể được xin thêm người tới `maxRedundancy` — không vượt ngân sách, vì ký quỹ luôn tính theo trần (mục 3.7). (2) File COCO / YOLO / VOC đổi từ "mỗi khung của mỗi người" sang "khung đã gộp"; với một nhãn đã duyệt mỗi mẫu thì kết quả như cũ. (3) Nhãn nhận trước bản này không có `sample_metadata`: vẫn gộp được, điểm mốc / đường dùng thước đo dự phòng.

**Kiểm chứng.** `shared/test/labeling-tests`: 59 test (định dạng, chuẩn hoá, chấm đáp án từng công cụ + bộ ví dụ chung). `services/quality/tests`: 111 test (62 từ bộ ví dụ chung: từng công cụ và cả task). `services/annotation`: COCO / CSV / YOLO chạy từ nhãn đã duyệt tới file. E2E [e2e_cong_cu.py](../tests/e2e/e2e_cong_cu.py) (81 ca, qua API thật): nộp sai bị từ chối đúng lý do, đồng thuận ở quality-svc, tranh chấp → xin thêm người → người thứ ba phá thế hoà, kết quả gộp và file xuất, bài test đầu vào và câu vàng bằng điểm mốc, đổi ngưỡng bằng setting lúc đang chạy.

**Giới hạn.**

- IoU đa giác là ước lượng trên lưới (sai số ~1%), đủ cho ngưỡng 0,5 nhưng không dùng làm số đo chính xác.
- Trang kết quả / file xuất gộp lại toàn bộ dự án ở mỗi lần gọi (bảng chi phí ở trên). Dự án lớn với đối tượng dày cần cache kết quả gộp theo mẫu (tính lại khi mẫu có nhãn được duyệt / bị loại) — chưa làm.
- `track`: đối tượng biến mất rồi xuất hiện lại phải tách thành hai chuỗi (mất định danh); chưa có khung xoay.
- Chưa xuất định dạng riêng cho `keypoint` (COCO keypoints cần bộ khung xương cố định), `track` (MOT): lấy qua JSON / CSV.
- Dawid–Skene / Krippendorff alpha (mục 3.7) vẫn chỉ tính cho công cụ một giá trị rời rạc (đã bỏ hẳn ở mục 3.42); chính sách `posterior` / `voi` cũng vậy.
- Cổng vượt link (mục 3.6) vẫn chỉ nhận phân loại một lớp và so sánh cặp.
- Dữ liệu seed chưa có dự án mẫu cho công cụ mới; frontend chưa có màn hình vẽ cho các công cụ này ([hợp đồng](tich-hop-frontend.md) mục 6.3, 6.6 ví dụ 11–18).

### 3.16. Vào dự án: ba chế độ, mời nhiều người, mã mời, đơn xin tham gia

Trước bản này chỉ có hai đường: dự án **công khai** thì labeler tự `join`, dự án **riêng tư** thì chủ dự án thêm **từng `userId`**. Người thuê không biết `userId` của người ta thì gần như không dùng được chế độ riêng tư. `join` cũng không kiểm cấp độ / uy tín: người chưa đủ điều kiện vẫn vào được, rồi lần nhận task nào cũng bị task-svc từ chối `chua_du_cap_do`.

**Ba chế độ hiển thị** (`visibility`, chỉ đổi được khi còn Nháp):

| Chế độ | Labeler thấy dự án? | Tự vào bằng cách nào | Chủ dự án mời / mã mời |
|---|---|---|---|
| `public` | Có | `POST /join`, hoặc làm đạt bài test đầu vào | Có |
| `approval` *(mới)* | Có | Gửi **đơn** (`POST /join-requests`) → chủ dự án duyệt. Có bài test thì làm đạt mới thành đơn, kèm điểm | Có |
| `private` | Không (404) | Không | Có — đường duy nhất |

**Bốn đường vào, một luật điều kiện.** Mọi đường đều kiểm hồ sơ labeler lấy **ngay lúc vào** từ identity-svc, cùng luật và cùng mã lỗi với task-svc khi cấp task (`EligibilityPolicy`): `tai_khoan_bi_khoa`, `khong_phai_labeler`, `chua_du_cap_do`, `chua_du_uy_tin`.

| Đường vào | Ai bấm | Kiểm điều kiện | `member.added.via` | Thông báo |
|---|---|---|---|---|
| `POST /members`, `POST /members/batch` (theo email hoặc userId) | Chủ dự án | Có, với vai trò labeler; reviewer chỉ kiểm khoá | `owner_invite` | Người được mời |
| `POST /projects/join-by-code` | Labeler | Có | `invite_code` | — |
| `POST /join`, bài test đầu vào | Labeler | Có, **trước khi** làm bài | `join`, `entrance_test` | — |
| Duyệt đơn | Chủ dự án | Có, kiểm **lại** lúc duyệt (uy tín có thể đã tụt) | `join_request` | Labeler (duyệt / từ chối + lý do); chủ dự án khi có đơn mới |

**Tra cứu người dùng: hỏi chủ dữ liệu, không giữ bản sao.** (Từ mục 3.24 qua gRPC `IdentityData.LookupUsers`, dùng cả lúc mở bài.) project-svc gọi `POST /internal/users/lookup` của identity-svc (khoá `X-Internal-Key`, gateway không định tuyến `/internal`) để đổi email → userId và lấy vai trò, khoá, cấp độ, uy tín. Đây là cùng kiểu với lúc đóng dự án (`DongSoClient`): thao tác hiếm, không nằm trên đường nóng, nên hỏi chủ dữ liệu tại chỗ, không nhân bản email sang project_db — trước đó hệ thống đã chủ động bỏ bản sao email KYB. identity không trả lời thì **từ chối** (503 `dich_vu_khong_san_sang`), giống task-svc "thiếu dữ liệu thì không cho qua". Riêng màn hàng đợi đơn vẫn hiện được khi identity tắt, chỉ thiếu tên / cấp độ / uy tín.

**Mời nhiều người.** `POST /members/batch` nhận `userIds` và `emails` (tổng tối đa `project.member_batch_max`, mặc định 100). Mỗi đầu vào trả một dòng kết quả theo đúng thứ tự gửi. Theo userId: `added`, `khong_tim_thay`, `trung_lap`, `da_la_thanh_vien`, `bi_chan` hoặc mã điều kiện — chủ dự án vốn đã biết người đó. Theo email: luôn `invited` (xem "Ô mời không dò được tài khoản" bên dưới). Người hợp lệ được thêm hết trong **một** transaction cùng các event `member.added`. Hai lần mời trùng người chạy cùng lúc thì khoá chính `(project_id, user_id)` chọn một, lần kia làm lại và thấy `da_la_thanh_vien`. `POST /members` (một người) dùng chung logic, nhận `userId` **hoặc** `email`, lỗi trả đúng mã như trên. Trước đây nó thêm cả `userId` không tồn tại; nay trả 404.

**Ô mời không dò được tài khoản (VD-S-16).** Nếu mời theo email trả `added` / `khong_tim_thay` / `chua_du_cap_do`, người thuê dán 100 email mỗi lần là biết email nào có tài khoản, thậm chí cấp độ của người đó. Nên mọi email đúng dạng đều ra **cùng** một dòng `invited` + `invitationId`, không `userId` / tên, và luôn tạo một dòng `project_invitations`:

| Email là của | Lời mời | Người đó thấy |
|---|---|---|
| Chưa có tài khoản | `user_id` null | Thư mời đăng ký |
| Tài khoản bình thường (kể cả chưa đủ cấp) | gắn `user_id` | Lời mời trong ứng dụng, **tự chấp nhận** (điều kiện kiểm lúc đó) |
| Thành viên / bị chặn ở dự án / bị người thuê chặn | **câm**: `user_id` null, không phát event | Không gì cả |

Đánh đổi: mời theo email không còn thêm thẳng người có tài khoản — họ phải bấm chấp nhận. Đó cũng là chỗ người dùng tự quyết có lộ mình cho người thuê hay không: chủ dự án chỉ thấy `userId` của lời mời theo email khi nó `accepted`; ngược lại lời mời theo userId không hiện email (`by_email` quyết định phía nào bị ẩn). Lời mời theo email và theo userId của cùng người là **hai dòng** (chỉ mục duy nhất `(project_id, email, by_email)`), vì dùng chung một dòng thì trùng `invitationId` sẽ nối email với tài khoản. Hạn mức riêng: `project.email_invite_daily_max` email / người / 24 giờ, đếm từ chính bảng lời mời (chỉ mục `(invited_by, created_at) WHERE by_email`) → 429 kèm `Retry-After`; vì mọi email đều tạo dòng nên đếm được cả lần dò email không tồn tại. Còn lại: thời gian phản hồi gần như không đổi (cùng một lần hỏi identity cho cả lô, cùng một lần ghi), chỉ lời mời câm bớt một dòng outbox; đăng ký tài khoản vẫn báo email đã dùng (giới hạn bằng rate limit gateway).

**Mã mời** (bảng `invite_codes`). 16 ký tự từ bảng 32 ký tự dễ đọc (bỏ I, O, 0, 1), tức 80 bit ngẫu nhiên: không dò được trong giới hạn tần suất của gateway. Mã luôn có hạn (mặc định 7 ngày, tối đa `project.invite_code_max_ttl`), có thể giới hạn số lượt và thu hồi được. Mã được lưu nguyên văn để chủ dự án xem lại và chia sẻ lại; nó chỉ mở cửa một dự án, không phải mật khẩu. Người dùng gõ chữ thường, có gạch hay khoảng trắng đều được. Mã mời là **lời mời của chủ dự án**, nên bỏ qua chế độ hiển thị (vào được dự án riêng tư, kể cả khi dự án còn Nháp) và bỏ qua bài test, nhưng **không** bỏ qua cấp độ / uy tín. Thứ tự kiểm tra: mã tồn tại → dự án chưa kết thúc → chưa là thành viên → đủ điều kiện → mã còn dùng được → ghi lượt và thêm thành viên trong một transaction. Người bị từ chối vì vậy không làm tốn lượt. Hai người dùng **lượt cuối** cùng lúc: cột `xmin` chọn một, người kia đọc lại và nhận `ma_moi_het_luot` (E2E: 6 người tranh 3 lượt → đúng 3 người vào).

**Đơn xin tham gia** (bảng `join_requests`). Mỗi người có tối đa **một** đơn `pending` trong một dự án, đảm bảo bằng chỉ mục duy nhất có điều kiện `WHERE status = 'Pending'`, nên hai request gửi cùng lúc thì DB chọn một. Đơn bị từ chối thì phải chờ `project.join_request_cooldown` (mặc định 24 giờ) mới gửi lại được: chống spam hàng đợi của chủ dự án. Nếu dự án có bài test, không gửi đơn tay được (`can_lam_test`); làm đạt bài test thì đơn tự tạo, kèm `scorePercent` và `entranceAttemptId`, và trong lúc đơn đang chờ không làm lại test được. Người đang có đơn mà vào bằng đường khác thì đơn tự đóng: chủ dự án mời thẳng → `approved`, labeler nhập mã mời → `cancelled`. Nhờ vậy hàng đợi không còn đơn thừa.

**Sửa lệch giữa hai service.** identity coi labeler chưa có thống kê là **cấp 1**. task-svc trước đây lại từ chối người chưa từng nhận `level.changed`, kể cả khi dự án chỉ đòi cấp 1. Nay task-svc cũng coi là cấp 1. Thay đổi này vẫn an toàn theo hướng từ chối: `level.changed` đến trễ chỉ làm labeler cấp cao tạm bị coi là cấp 1, không bao giờ cho người không đủ cấp vượt qua.

**Event mới.** `join_request.submitted` (→ notification: báo chủ dự án) và `join_request.decided` (→ notification: báo labeler). `member.added` thêm hai trường **không bắt buộc**: `via` và `projectName`. Bản tin cũ không có hai trường này vẫn đọc được; các service nhân bản bảng thành viên bỏ qua chúng. Hai loại thông báo mới: `thanh_vien` (mặc định có email) và `don_tham_gia` (mặc định **không** email, vì chủ dự án có thể nhận rất nhiều đơn).

**Kiểm chứng.** `Crowd.Project.Tests/ThanhVienTests.cs` (13 test thuần: chế độ, điều kiện, mã mời, đơn). E2E [e2e_thanh_vien.py](../tests/e2e/e2e_thanh_vien.py) (86 ca qua API thật): mời theo email / userId, một và nhiều người, giới hạn lô; mã mời (hết lượt, hết hạn, thu hồi, 6 người tranh 3 lượt); kiểm cấp độ / uy tín ở `join`, lúc mời, mã mời, bài test; chế độ approval (gửi, trùng, từ chối + chờ, rút, duyệt, uy tín tụt lúc duyệt, đơn tự đóng) và approval kèm bài test; thông báo cho cả hai phía; nhận task thật sau khi vào.

**Giới hạn.**

- Mời theo email chỉ áp dụng cho người **đã có tài khoản**. Chưa có lời mời chờ đăng ký (gửi email mời người chưa có tài khoản, tự vào khi đăng ký bằng email đó).
- Chủ dự án mời theo email thì biết được email đó có tài khoản hay không (`khong_tim_thay`). Rủi ro này chấp nhận được, vì chủ dự án là người thuê đã KYB; có thể giảm bằng giới hạn tần suất riêng nếu cần.
- Danh sách thành viên chưa kèm tên / email: frontend ghép bằng `GET /users/public?ids=`.
- Chưa có hạn tự đóng cho đơn `pending` mà chủ dự án bỏ quên; labeler tự rút được.

### 3.17. Đợt hoàn thiện 10/2026: những quyết định đáng nói

Đợt này lấp các chức năng đặc tả còn thiếu (trừ ml-svc, collab-svc và nhánh DevOps). Chỉ ghi những chỗ có lựa chọn thiết kế; API chi tiết ở [tích hợp frontend mục 17](tich-hop-frontend.md#17-bổ-sung-đợt-hoàn-thiện-102026).

**Xác thực hai lớp (FC-04) và xác minh danh tính (FP-05) — identity.** TOTP RFC 6238 tự viết (HMAC-SHA1, ±1 bước 30 giây), chống dùng lại mã bằng `LastUsedStep`; bí mật TOTP và số giấy tờ mã hoá AES-GCM, khoá dẫn xuất HKDF từ `IdentityData:Key` (không nằm trong DB). Đăng nhập hai bước: bước 1 trả `challengeToken` ngắn hạn thay vì token, sai mã quá `identity.two_factor_max_attempts` thì huỷ thử thách. Số giấy tờ lưu **băm có khoá** + index duy nhất có điều kiện (`WHERE status = 'Verified'`): một giấy tờ chỉ xác minh cho một tài khoản (VD-T-04) mà không lưu số rõ để so. Kết quả xác minh đi theo claim `identity_verified` / `adult` của access token — project-svc không gọi identity khi kiểm điều kiện dự án.

**Rate limit dùng chung (S-12) — gateway.** Đếm cửa sổ cố định bằng script Lua `INCR` + `PEXPIRE` trên Redis riêng của gateway (một round-trip, nguyên tử); Redis lỗi thì rơi về bộ đếm trong bộ nhớ thay vì chặn hay thả hết — thà hạn mức tạm thời lỏng hơn còn hơn sập đăng nhập.

**Cổng VNPay / MoMo (FB-03) — payment.** Mỗi cổng là một `ICongNap` (tạo URL / gọi API tạo đơn, kiểm chữ ký IPN, tra cứu). Tiền chỉ ghi từ **IPN đã kiểm chữ ký** hoặc từ **API tra cứu server-to-server** (`sync`, worker đối soát) — Return URL chỉ để biết người dùng đã quay về (S-01). Chốt lệnh bằng cập nhật có điều kiện trạng thái, IPN đến hai lần không cộng hai lần. Cổng chỉ mở khi `.env` có khoá; dev / CI không có khoá thì nạp bằng chuyển khoản thủ công (cổng giả lập đã bỏ ở 3.49).

**Hoá đơn VAT (FB-05) — ledger.** *(Đã bỏ phần thuế ở 3.50; hoá đơn tự xuất đã bỏ hẳn ở 3.72: nay là màn Thống kê chi tiêu + bản kê xuất khi bấm.)* Phí nền tảng đã thu là giá gồm thuế, hoá đơn tách ngược `tiền hàng = round(phí / (1 + VAT))`. Số hoá đơn cấp từ bảng đếm theo ký hiệu + năm trong cùng transaction (không nhảy số, không trùng). Bảng `invoices` có trigger cấm `UPDATE` / `DELETE` / `TRUNCATE` như sổ cái. Xuất hai dạng: HTML in được và XML theo cấu trúc Thông tư 78 (chưa ký số, chưa gửi cơ quan thuế).

**Dự án (mục 2.9, FB-11, FB-23, FL-02) — project / task.** Đồng ý điều khoản / NDA là bản ghi riêng (`project_consents`) gắn phiên bản văn bản; đổi văn bản khi đang chạy không được (chỉ khi nháp). Ép nghỉ giải lao tính ở task-svc từ các lượt giữ của chính labeler (`PhienLamViec`), trả `429 can_nghi_giai_lao` + `Retry-After`. Mời email chưa có tài khoản tạo `project_invitations` chờ, gắn tài khoản khi `user.email_verified` (không cần identity tra ngược). Nhập nguồn ngoài (S3 / URL / Google Drive): tải qua `HttpClient` với `ConnectCallback` kiểm **IP thật sau phân giải DNS** (chặn SSRF kể cả DNS rebinding), khoá S3 lưu mã hoá và xoá sau khi nhập.

**Định dạng nhãn và xuất (FB-25) — annotation / labeling.** Khung xoay chỉ cho `bbox` có `rotatable`; IoU giữa hai khung xoay tính bằng giao đa giác (dùng chung với đa giác), gộp góc bằng trung vị. `track` thêm `visible` ở keyframe thay vì tách chuỗi. Kết quả gộp từng mẫu được **đệm** (`sample_results`) theo dấu vân tay = tập nhãn + mọi ngưỡng + danh sách nhãn đã duyệt: đổi bất cứ thứ gì thì dấu khác và tính lại, không cần xoá đệm thủ công. Vector gộp dùng chung C# / Python (`gop.vectors.json`) mở rộng cho hai dạng mới.

**Chỉ số chất lượng (FQ-02) — quality.** *(Đã bỏ ở mục 3.42.)* Krippendorff alpha viết lại tổng quát theo hàm khoảng cách (đã khớp số liệu tham chiếu của Krippendorff và crowd-kit) thay vì chỉ dùng cho dữ liệu rời rạc; với công cụ dạng danh sách, khoảng cách = 1 − F1 giữa hai bộ đối tượng, **cùng phép ghép và ngưỡng** với gộp nhãn. STAPLE chạy trên cả ảnh nhưng gom pixel theo "kiểu phiếu" (tối đa 2ⁿ kiểu cho n người) nên nhanh như chỉ xét vùng tranh cãi mà vẫn tính đúng độ đặc hiệu — bản đầu chỉ xét vùng có người tô cho độ đặc hiệu sai bằng 0, E2E bắt được. STAPLE không vào uy tín: mặt nạ ít mẫu, ước lượng EM dao động. quality-svc đọc đề bài và nhãn qua gRPC từ project-svc (mục 3.22) nên không có trường hợp thiếu bản sao dự án.

**Watermark âm thanh / video (FP-02) — media.** *(Phần video dưới đây đã thay bằng HLS theo đoạn mẫu + chữ nổi — mục 3.37; phần âm thanh vẫn đúng.)* Âm thanh: QIM trên hệ số DCT khung 2048 mẫu, dải 1–5 kHz, cùng 168 bit + CRC-32 như ảnh, xuất FLAC (không mất thông tin). **Chỉ đoạn đầu và đoạn cuối** mang watermark (mỗi đoạn gấp đôi số khung tối thiểu cho 168 bit, ~1 giây ở 44,1 kHz); PCM chảy qua pipe từ bộ giải mã sang bộ mã hoá FLAC, phần giữa không xử lý và không nạp cả file vào RAM. Giải: đoạn đầu → đoạn cuối → cả file. Cắt bỏ cả hai đầu là mất watermark — cùng đánh đổi với video. Video (sửa 10/2026): **chỉ nhúng khung đầu tiên và khung cuối cùng**. Bản cũ nhúng mọi khung rồi mã hoá lại cả file cho từng người xem: đo trong container, 74 ms / khung 720p, video 10 giây mất 25 giây trước khi phát được byte đầu, video dài phải chờ hàng chục phút. Bản mới:
  1. **Bản chuẩn — một lần mỗi video, dùng chung mọi người xem**: H.264 CRF 18, không B-frame, keyframe mỗi giây, và **ép keyframe ngay sau khung đầu và ngay trước khung cuối**. Tạo **sẵn lúc nạp dữ liệu**: media-svc nghe `samples.ingested` (queue `media-svc.samples-ingested`), mỗi FILE video → một việc trong queue bền `media-svc.chuan-hoa` (`x-consumer-timeout` 4 giờ, khởi động lại không mất); worker làm lần lượt (prefetch 1): chuẩn hoá, ghi lên MinIO `<projectId>/_wm/chuan-v2/<phần còn lại>.mp4` (xoá dự án theo tiền tố `<projectId>/` là xoá luôn), rồi phát **`video.prepared`** (`succeeded`, `error` khi file hỏng). Lúc phát: bộ đệm đĩa → MinIO → chưa có (video nạp trước bản này) thì chuẩn hoá tại chỗ. Không có DB: việc giao lại thấy đã có trên MinIO thì chỉ phát lại `video.prepared`. Đo: video 8 phút 720p chuẩn hoá 32 s — trước đây người mở đầu tiên phải chờ chừng đó.
     - **Chặn publish / duyệt**: project-svc ghi `samples.media_state` (`preparing` khi nạp video → `ready` / `failed` khi nhận `video.prepared`, theo file — các đoạn cắt dùng chung file cùng cập nhật). Còn video `preparing` → checklist thiếu `video_dang_chuan_bi` (không publish được) và `POST /projects/{id}/approve` trả 409 `video_dang_chuan_bi`. Video `failed` chỉ là cảnh báo `video_khong_xu_ly_duoc` (chưa có cách xoá từng mẫu, chặn thì người thuê kẹt — admin xem rồi quyết). Mẫu nạp trước migration `VideoChuanBi` có `media_state = null` → coi như sẵn sàng.
  2. **Mỗi người xem**: cắt bản chuẩn thành [khung đầu | phần giữa | khung cuối] bằng `-c copy`, chỉ giải mã + nhúng + mã hoá lại **2 khung**, phần giữa copy nguyên từng byte, ghép lại (`concat`, ghi rõ `duration` từng đoạn). Hai khung nhúng mã hoá CRF 8 (bản chuẩn CRF 18); x264 `stitchable=1` để PPS không phụ thuộc CRF nên vẫn ghép được.
  - Đo trong container: video 10 giây 720p 2,0 s / người xem (cũ 14–25 s); 2 phút 1080p 4,4–5,1 s / người xem (phần lớn là ghi lại file 135 MB), bản chuẩn 20 s một lần cho cả video.
  - Áp dụng cho **mọi video**, không phân biệt kích thước / độ dài; nhờ CRF 8 ở khung nhúng, video 320×240 vẫn giải được, và cắt một đầu rồi nén lại một lần (CRF 18) vẫn ra từ đầu còn lại.
  - **Giới hạn có chủ đích** (đổi lấy tốc độ): cắt bỏ cả khung đầu lẫn khung cuối, hoặc quay màn hình từ giữa video, là mất watermark. Chống được "tải file về gửi nguyên" và cắt bớt một đầu; không chống người cố tình xoá.
  - Giải: đọc khung đầu, rồi khung cuối; không ra thì lấy mẫu đều cả video (bản nhúng mọi khung kiểu cũ vẫn giải được).
  - Bộ đệm hai tầng (bản chuẩn theo file, bản đã nhúng theo người xem) nằm trên volume `media-cache` — tạo lại container không mất. Gateway đặt `Timeout` 600 giây riêng cho route xem file.

**Hàng đợi duyệt chung (mục 5) — admin.** ~~Read model `approval_requests` gom đơn chờ duyệt của 8 luồng từ event~~ — **đã bỏ ở mục 3.33**: mỗi loại đơn duyệt ở trang riêng, đọc thẳng API của service chủ; việc cần xử lý tay sang bảng riêng `manual_actions`.

**Mẫu bài toán (FM-03) — admin.** Mẫu = modality + tập nhãn + hướng dẫn + giá gợi ý; tập nhãn kiểm bằng **chính bộ đọc `LabelSchema`** của project-svc. Dự án không tham chiếu mẫu (frontend chép sang) — sửa mẫu không âm thầm đổi dự án đang chạy.

**Audit chỉ-ghi-thêm ở mức CSDL (P-03).** — **đã bỏ ở mục 3.56** cùng bảng `audit_events` (bản ghi lịch sử request nằm ở ClickHouse, người dùng service không có quyền xoá dòng; chỉ job giữ hạn xoá cả ngày). Mô tả cũ: Trigger trên `audit_events` chặn `UPDATE` / `TRUNCATE` và chỉ cho `DELETE` dòng cũ hơn 7 ngày (cận dưới của `admin.audit_retention_days`) — kể cả tài khoản của chính admin-svc không xoá được dấu vết mới. Cảnh báo DLQ (D-06 / D-12): chỉ lỗi kỹ thuật mới vào DLQ (3.29); `DlqMonitorWorker` đếm → email đội kỹ thuật + thẻ "Tình trạng hệ thống" bằng lời cho admin; chi tiết lỗi dev tra ở Kibana.

**Thông báo realtime và ngôn ngữ (FC-06, FC-08) — notification.** WebSocket qua gateway, xác thực bằng **vé** (trình duyệt không gửi được header khi mở WebSocket). ~~Vé dùng một lần, lưu băm trong DB~~ — **từ mục 3.55 vé ký HMAC, không lưu**: instance nào cũng kiểm được bằng khoá chung, đổi lại vé dùng lại được trong 30 giây. Nhiều instance không cần Redis: `ThongBaoWriter` gọi `pg_notify` **trong transaction của consumer** — Postgres chỉ phát khi commit, nên không đẩy thông báo bị rollback; mỗi instance `LISTEN` và chỉ đẩy cho kết nối của mình. Vé sai → mở rồi đóng ngay với mã 4401 (từ chối lúc bắt tay thì Ocelot đổi thành 500). Ngôn ngữ chọn **lúc ghi**: mỗi nội dung có bản Việt + Anh, thông báo và email cùng một ngôn ngữ.

**Chống lạm dụng giới thiệu — link.** Không chặn người dùng (NAT, wifi chung báo nhầm): dấu hiệu nghi ngờ chỉ **hoãn** `referral.registered` — ledger chưa tính hoa hồng tới khi admin chấp nhận.

**Cổng link chỉ cho công cụ làm nhanh — project.** Khách vãng lai có vài giây, không hướng dẫn, không uy tín: vẽ đa giác / mặt nạ / chuỗi khung gần như chắc sai mà vẫn tốn ngân sách. Danh sách công cụ cho phép là setting `gate.allowed_tools`, kiểm ở checklist và lúc publish.

**Phân vùng `tasks` (T-07) — task.** `HASH(project_id)` 16 phần: câu lấy task luôn lọc theo dự án nên chỉ đụng một phân vùng. Bảng phân vùng bắt buộc khoá chính chứa cột phân vùng → `(project_id, id)` và khoá ngoại từ `assignments` thành `(project_id, task_id)`; tra theo `id` đơn lẻ (ít gặp) đi qua `ix_tasks_id`. EF không tạo partition nên migration viết SQL tay (đổi tên bảng cũ → tạo bảng phân vùng → chép dữ liệu → bỏ bảng cũ); model EF khai đúng khoá ghép để migration sau không sinh lệch. **Không** phân vùng `outbox` theo thời gian (xem VD-O-08).

**Bí mật dev (S-08).** Mật khẩu dev vẫn ở `appsettings.Development.json` cho chế độ chạy service trên máy, nhưng hệ thống **fail closed**: ngoài môi trường Development, service còn thấy mật khẩu / khoá dev trong cấu hình thì từ chối khởi động (C#: `ChanBiMatDev` đăng ký trong `AddCrowdJwtAuthentication`; Python: `config.settings()`).

### 3.18. Dự án làm trung tâm: làm cả bài, chấm một lần, trả thưởng theo bài

Thiết kế cũ xoay quanh **từng nhãn**: labeler giữ một task 15 phút, nộp từng câu, người thuê duyệt từng nhãn, ledger chi đơn giá cho mỗi nhãn được duyệt. Yêu cầu mới lấy **dự án làm đơn vị**:

- Tiền đặt cho **cả dự án**: mỗi *suất* có một khoản thưởng `R`, dự án có `S` suất. Không còn đơn giá mỗi nhãn.
- Labeler làm như **bài kiểm tra**: mỗi người một bài gồm mọi câu của dự án (kèm câu vàng trộn lẫn, không phân biệt được), lưu nháp từng câu, quay lại sửa, bỏ qua câu khó, cuối cùng **nộp cả bài một lần**.
- **Không duyệt từng nhãn** (bắt buộc). Bài được chấm một lần khi dự án đóng thu bài và chỉ trả thưởng **sau khi** dự án kết thúc thu bài.
- **Đạt** khi tỉ lệ câu giống đa số ≥ `t` **và** không sai câu vàng. `t` là setting chung của admin `project.pass_threshold_percent` (mặc định 80), chốt vào dự án lúc người thuê đăng dự án; người thuê không chọn (3.70; trước đây chọn trong `[x, y]` = `project.pass_threshold_min` / `_max`, hai setting này đã bỏ).

#### Vòng đời và các event

```
                 project-svc                    task-svc                       quality-svc            ledger-svc
publish ───► PendingEscrow ─ ký quỹ = S × (R + phí) + ngân sách cổng link ──────────────────────────► giữ ký quỹ
admin duyệt ► Running ── project.published ──► mở thu bài
                          labeler: POST attempt → (nháp ở localStorage, 3.25) → POST submit {answers}
                                               attempt.submitted (cả bài) ──► lưu bài + xét gian lận
                                                                         └──► annotation-svc: nhãn "Submitted"
  đủ S bài nộp │ hết hạn chót │ POST /finish (project.finish_requested)
               ▼                               đóng thu bài: bài đang làm → Expired
           Grading ◄─ project.collection_finished {danh sách bài, câu bị loại} ──► chấm MỘT lần
                                                                                   project.graded ──► trả thưởng bài đạt
                                                                                   (annotation: Accepted / Excluded;      (vào ví ngay,
                                                                                    identity: cấp độ; notification)        ledger.reward_hold = 0)
                          (12/2026, mục 3.63: chấm xong là CHỐT NGAY — không còn hạn khiếu nại, không còn
                           attempt.appeal_*, không còn project.settled; project-svc ghi kết quả + chốt trong cùng bước)
           Completed ◄─────┘
           project.completed {PassedAttemptCount} ───────────────────────────────────────────────────► đã trả đủ? hoàn phần
                                                                                                        còn lại → Closed
                                                                                                        chưa đủ → Closing
```

| Event | Ai phát → ai nghe | Mang gì |
|---|---|---|
| `project.published` **v2** | project → task, annotation, quality, ledger, gate, notification | thưởng / phí mỗi suất, số suất, `t`, số câu, kênh, đơn giá + ngân sách cổng link |
| `attempt.submitted` | task → annotation, quality | mọi câu THẬT của bài (câu bỏ trống: `labelPayload = null`), số câu vàng đúng / tổng, IP, thiết bị |
| `project.finish_requested` | project → task | người thuê kết thúc sớm |
| `project.collection_finished` | task → quality, project | lý do (`du_suat` / `het_han` / `ket_thuc_som`), danh sách bài phải chấm, câu bị loại (báo lỗi được chấp nhận) |
| `project.graded` | quality → task, annotation, ledger, identity, notification | kết quả từng bài: số câu so được, số câu giống, %, câu vàng, đạt / trượt |
| ~~`attempt.appeal_opened` / `attempt.appeal_resolved`~~ | — | **Đã bỏ 12/2026 (3.63)** — không còn khiếu nại kết quả bài |
| ~~`project.settled`~~ | — | Đã bỏ khi gộp service (3.21); từ 12/2026 project-svc chốt ngay khi nhận `project.graded` (3.63) |
| `project.completed` **v2** / `project.cancelled` **v2** | project → mọi service | `PassedAttemptCount` (huỷ: không còn số nhãn đã duyệt) |

Bỏ hẳn: `assignment.submitted`, `task.redundancy_reached`, `redundancy.increase_requested`, `consensus.reached`, `gold.answered`, `annotation.submitted / approved / rejected`, `appeal.*` (theo nhãn), `dispute.*`. Mọi consumer nghe các event này được gỡ, contract snapshot sinh lại; vì hợp đồng payload nghiêm ngặt (VD-D-12), **toàn bộ service phải deploy cùng lúc**.

#### Luật chấm (`services/quality/app/cham.py`, hàm thuần, có test)

1. Với từng câu thật (không phải câu vàng, không bị loại): gộp câu trả lời của **mọi bài đã nộp** theo từng công cụ bằng đúng thuật toán gộp nhãn của mục 3.15 (`consensus.danh_gia`, đa số quá bán). Câu **có đa số** khi có ≥ 2 người trả lời và ít nhất một công cụ ra kết quả được quá nửa số người ủng hộ. Câu hoà phiếu / chỉ có `freeText` không tính cho ai.
2. Một bài: *số câu so được* = các câu có đa số mà bài có trong đề; *số câu giống* = câu mà nhãn khớp kết quả gộp ở **mọi** công cụ đã có kết quả mà người đó làm. **Câu bỏ trống vẫn so được nhưng không giống.** Tỉ lệ = ⌊100 × giống / so được⌋; không câu nào so được → 100.
3. **Đạt** = tỉ lệ ≥ `t` **và** câu vàng đúng = câu vàng tổng. Dự án không có câu vàng kiểm tra thì luật thứ hai luôn đúng — checklist chỉ **cảnh báo** (`khong_co_cau_vang_kiem_tra`), không chặn publish.
4. **Ít hơn 3 bài nộp** thì "đa số" không có nghĩa thống kê: chỉ xét câu vàng (`majorityUsed = false`). 0 bài → vẫn phát `project.graded` với danh sách rỗng để dự án đi tiếp tới hoàn ký quỹ.

Câu vàng được **task-svc chấm ngay lúc nộp** (`KhopDapAn` của Crowd.Labeling, cùng luật với bài test đầu vào) và chỉ gửi đi *số đúng / tổng*: quality-svc và annotation-svc không bao giờ biết câu nào là vàng, nên không lộ qua kết quả hay file xuất.

#### Các quyết định và đánh đổi

| # | Câu hỏi | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| 18-1 | Bài làm nằm ở đâu | **task-svc** (aggregate `Attempt` + bảng `attempt_answers`) | task-svc đã giữ câu hỏi, điều kiện tham gia, câu vàng, báo lỗi. Nháp lưu ở đây (tối đa 256 KB / câu, `task.attempt_max_bytes` = 8 MB / bài); annotation-svc chỉ nhận **một** event khi nộp — không có nhãn "nửa vời" ngoài task-svc |
| 18-2 | Một người mấy bài | **Một bài / dự án** (`UNIQUE` có điều kiện trên bài đang làm / đã nộp) | Số suất là số người được thưởng; bỏ bài (`abandon`) trả suất lại và được làm lại |
| 18-3 | Hạn làm bài | `min(now + task.attempt_duration (48 giờ), hạn chót dự án)` | Bài quá hạn → `Expired` bởi worker; labeler bắt đầu lại thì nhận bộ câu mới (theo mẫu hiện tại của dự án). Không giữ chỗ của ai (3.38) |
| 18-4 | Khi nào chấm | Khi có **đủ hai điều kiện**: đã đóng thu bài **và** đã nhận mọi `attempt.submitted` trong danh sách | Hai event đi hai queue, cái nào tới trước cũng được; khoá `pg_advisory_xact_lock` theo dự án để hai transaction không cùng thấy thiếu (đúng lỗi từng gặp ở đồng thuận theo task, mục 3.7) |
| 18-5 | Trả thưởng lúc nào | **Ngay khi chấm**, vào số dư khả dụng (`ledger.reward_hold` = 0) | Đúng yêu cầu "trả sau khi dự án kết thúc" (kết thúc thu bài). Hoàn ký quỹ thì chờ tới khi **chốt** — từ 12/2026 chốt **ngay khi chấm xong** (3.63); trước đó chờ hết hạn khiếu nại |
| 18-6 | ~~Khiếu nại~~ | ~~**Cả bài**, một lần, trong `task.appeal_window` (3 ngày), admin phân xử~~ — **ĐÃ BỎ 12/2026 (3.63)** | Không còn duyệt từng nhãn nên không còn tranh chấp từng nhãn (FM-06 cũ bị bỏ). Khiếu nại cả bài cũng bỏ: kết quả chấm là cuối cùng |
| 18-7 | Kết thúc sớm / huỷ | **Huỷ chỉ khi chưa có bài nộp** (phải tạm dừng trước). Có bài rồi thì dùng `POST /projects/{id}/finish` | Huỷ là hoàn **toàn bộ** ký quỹ; đã có người làm xong bài thì phải chấm và trả cho người đạt |
| 18-8 | Ký quỹ | `S × (R + phí%) + ngân sách cổng link` | Ledger chặn trả vượt `S` bài (VD-M-03 theo suất thay cho theo redundancy). Cổng link giữ **đơn giá riêng mỗi nhãn khách gán** và ngân sách riêng — không bao giờ ăn vào tiền thưởng labeler (VD-L-03) |
| 18-9 | Đóng sổ không mất tiền (NC-B-01) | Giữ trạng thái `Closing` của ký quỹ, đổi đơn vị: `project.completed` mang **số bài đạt cuối cùng** | `project.graded` và `project.completed` đi các queue khác nhau; tới trễ vẫn được trả, trả đủ thì tự hoàn phần còn lại (từ 12/2026 hai event cách nhau chỉ vài mili giây nên tình huống "completed tới trước" thành chuyện thường — vẫn đúng nhờ `Closing`) |
| 18-10 | Nhãn ở annotation-svc | Trạng thái `Submitted` → `Accepted` (bài đạt) / `Excluded` (bài trượt) | Kết quả gộp và file xuất chỉ dùng `Accepted`. Migration chuyển dữ liệu cũ: `Approved → Accepted`, `PendingReview → Submitted`, `Rejected / Appealed → Excluded`; bảng `task_consensus` bị bỏ |
| 18-11 | Uy tín, cấp độ | Uy tín = câu vàng + (câu giống / câu so được) cộng dồn qua các bài đã chấm; cấp độ cộng **số câu đã trả lời của bài đạt** | Bằng chứng cũ (`label_agreements`, `gold_answers`) vẫn được tính — xoá là đổi điểm của người ta |
| 18-12 | Chống gian lận (FM-07) | Xét theo **bài**: số giây trung bình mỗi câu so với trung vị các bài khác; chuỗi chọn cùng một lớp dài nhất trong bài (bỏ ở 3.45); chung IP / thiết bị như cũ | Một người chỉ có một bài / dự án nên "cửa sổ N lượt gần nhất" cũ không còn nghĩa |

#### Những gì bị bỏ, và ảnh hưởng tới các nghiên cứu

- **Lease 15 phút** (mục 3.5), **redundancy thích ứng** (mục 3.7), **duyệt / từ chối / khiếu nại / tranh chấp từng nhãn**, **tỉ lệ câu vàng chèn vào luồng task**, **ép nghỉ giải lao** — gỡ khỏi code, setting (`task.lease_*`, `project.redundancy_max`, `project.gold_check_percent_*`, `annotation.appeal_window`, `annotation.bulk_approve_max`, `annotation.auto_approve_agreed`, `welfare.*`, `quality.redundancy_policy`, `quality.posterior_target`, `quality.voi_value_ratio`…) và catalog.
- [NC-D-01](thi-nghiem/nc-d-01-redundancy-thich-ung.md) (khi nào dừng mua nhãn) không còn được dùng trong hệ thống: số người làm giờ do người thuê chọn bằng số suất. Kết quả thí nghiệm vẫn đúng như một nghiên cứu độc lập; hàm `redundancy.py` giữ lại cùng test.
- [NC-B-06](thi-nghiem/nc-b-06-hieu-nang.md#2-phân-phối-task) đo phân phối task theo lease — đường nóng đó không còn; đường nóng lưu nháp sau đó cũng bỏ khỏi backend (mục 3.25: nháp ở localStorage, chỉ còn một lần nộp cả bài).
- [NC-B-01](thi-nghiem/nc-b-01-tla.md) mô hình hoá luồng cũ; tính chất được chứng minh ("labeler đủ điều kiện được trả không bị mất tiền khi đóng dự án") vẫn giữ nhờ quyết định 18-9.
- Kiểm thử: `tests/e2e/e2e_du_an_trung_tam.py` phủ luồng chính (51 kiểm tra: ngưỡng ngoài khoảng, ký quỹ theo suất, lưu nháp / quay lại / bỏ trống / câu sai định dạng, hết suất, kết thúc sớm, chấm đa số + câu vàng, trả thưởng, loại nhãn bài trượt, chốt và hoàn suất thừa, < 3 bài, huỷ; phần khiếu nại đã bỏ ở 3.63). Luật chấm có unit test thuần ở `services/quality/tests/test_cham.py`.

### 3.19. Câu trả lời mở: chấm theo nghĩa qua ml-svc

Chấm cả dự án (mục 3.18) so từng câu với **đa số**. Mỗi loại công cụ đo độ giống theo cách riêng: khung / đa giác / mặt nạ ghép theo IoU rồi F1, chép chữ dùng CER, số dùng trung vị… Riêng **câu trả lời mở (`freeText`)** trước đây không có cách so: "Con mèo đang ngủ trên ghế sofa" và "Một chú mèo nằm ngủ trên ghế" là một ý nhưng khác hẳn chữ. Câu chỉ có freeText vì thế không tính cho ai, và **dự án chỉ toàn freeText thì bài nào cũng đạt** (kể cả bài bỏ trống). Khi tiền đã bắt buộc trả theo kết quả chấm và không còn duyệt tay, đó là lỗ hổng tiền.

**Quyết định:** so **nghĩa** bằng vector nhúng câu do `ml-svc` tính.

| # | Câu hỏi | Quyết định | Lý do |
|---|---|---|---|
| 19-1 | Đáp án đa số của câu mở | Câu **ở giữa** (medoid): câu có tổng cosine với các câu khác lớn nhất (hoà thì câu nộp trước) | Không "trung bình" được chữ; medoid luôn là một câu thật của labeler, giải thích được khi khiếu nại |
| 19-2 | Thế nào là giống | cosine(câu, medoid) ≥ `quality.freetext_similarity` (mặc định **0,6**) | Đo trên mô hình đang dùng: câu cùng nghĩa khác chữ 0,62–0,91, câu lạc đề / gõ bừa ≈ 0 – 0,3 |
| 19-3 | Câu có đa số khi nào | Quá nửa số người làm công cụ đó giống medoid; không thì tranh chấp, không tính cho ai (như mọi loại khác) | Giữ đúng luật chấm 3.18; câu bỏ trống tính vào mẫu số và không bao giờ giống |
| 19-4 | Mô hình | `paraphrase-multilingual-MiniLM-L12-v2` (384 chiều, ~0,22 GB, có tiếng Việt) chạy ONNX trên **CPU** qua fastembed, tải sẵn vào image | VD-A-05: không cần GPU / torch; nhúng 8 câu ≈ 0,05 s; nạp mô hình ~20 s lúc khởi động |
| 19-5 | Khi nào nhúng | Worker `phan_tich_mo` của quality-svc nhúng **ngay khi bài nộp tới** (chu kỳ `quality.freetext_analysis_interval`, mặc định 5 s), không đợi đóng thu bài | Lúc dự án kết thúc gần như đã có đủ vector; chấm chỉ chờ phần đuôi |
| 19-6 | Chấm khi chưa đủ vector | `thu_cham` không chấm, đặt `project_collections.freetext_state = pending`; worker gọi lại `thu_cham` (cùng khoá theo dự án 7004) khi đủ | Không giữ transaction / khoá trong lúc gọi mạng; chấm vẫn đúng **một lần** |
| 19-7 | ml-svc sập (VD-A-04) | Quá `quality.freetext_analysis_timeout` (mặc định 1 giờ) kể từ lúc đóng thu bài → chấm bằng **so chữ** (cosine n-gram 3 ký tự, ngưỡng `quality.freetext_lexical_similarity` = 0,38); không cấu hình `QUALITY_ML_URL` thì so chữ luôn | Không được giữ tiền của labeler vô thời hạn vì một service phụ. So chữ yếu hơn (câu cùng nghĩa khác chữ chỉ 0,4–0,5) nên chỉ là dự phòng; `/quality/projects/{id}/summary` → `freeTextAnalysis.method` ghi rõ `semantic` / `lexical` |
| 19-8 | Dữ liệu ở ml-svc | ~~`ml_db.embedding_cache`: khoá SHA-256(mô hình + câu đã chuẩn hoá) → vector (pgvector). **Không lưu chữ**~~ — **thay ở 3.58**: khoá là nguyên văn (mô hình, câu đã chuẩn hoá), bảng giữ chữ | Câu trả lời chỉ nằm ở quality-svc và bị dọn theo hạn lưu trữ dự án (`freetext_vectors` nằm trong danh sách xoá của archive). Cùng một câu chỉ nhúng một lần |
| 19-9 | Ranh giới | ml-svc chỉ có API nội bộ `POST /internal/embeddings` (X-Internal-Key, sai khoá → 404), không qua gateway, không nhận / phát event | ML không bao giờ quyết định kết quả: quality-svc chấm, ml-svc chỉ tính vector |
| 19-10 | Báo trước cho người dùng | project-svc thêm cảnh báo readiness `cham_cau_tra_loi_mo_lau`; frontend báo ở trình sửa tập nhãn, thẻ chợ dự án, trang dự án, hộp nộp bài, trang kết quả bài; giai đoạn "đã đóng thu bài" của dự án có câu mở hiện là **"Đang phân tích câu trả lời mở"** | Labeler và người thuê biết trước kết quả / tiền công có muộn hơn các dạng khác |

Giới hạn hiện tại: **câu vàng** vẫn chấm ngay lúc nộp ở task-svc (Crowd.Labeling) nên phần freeText của câu vàng không được chấm. Dự án mô tả / dịch thuần chỉ dựa vào đa số theo nghĩa; ít hơn 3 bài thì không có đa số (luật 3.18), bài nào cũng đạt nếu không sai câu vàng.

Kiểm thử: `services/quality/tests/test_cau_mo.py` (medoid, tranh chấp, câu trống, so chữ dự phòng, tích hợp `cham_du_an`), `services/ml/tests/test_api.py` (khoá nội bộ, bộ đệm, kiểm đầu vào, một test nạp mô hình thật bật bằng `ML_TEST_MO_HINH_THAT=1`), `tests/e2e/e2e_cau_tra_loi_mo.py` (chấm theo nghĩa thật; dừng container ml → pending → quá hạn → so chữ).


### 3.20. Đợt góp ý 10/2026

- **Username** (identity): cột `users.username` UNIQUE (`ux_users_username`), quy tắc ở `User.LoiUsername`; đăng nhập bằng email hoặc username; `internal/users/lookup` nhận `usernames` để project-svc mời theo username. Migration `Username` sinh username cho tài khoản cũ từ email (trùng thì thêm số).
- **Suất thưởng** (task, quality, ledger, notification): `Slots` = số người **được thưởng**; trần người làm `MaxParticipants = Slots × project.participant_multiplier`, chụp vào `project_snapshots` lúc publish — đủ trần thì đóng thu bài. quality-svc chấm đa số trên mọi bài rồi đánh dấu `rewarded` cho n bài đạt nộp sớm nhất (`attempt_grades.rewarded`, `GradedAttempt.Rewarded`); ledger chỉ trả bài `Rewarded`; (khiếu nại — đã bỏ ở 3.63). `PassedAttemptCount` của `project.completed` nay là số bài **được thưởng**. Dữ liệu cũ: mọi bài đạt coi như được thưởng, trần = số suất.
- **Mã mời + điều khoản** (project): `join-by-code/preview` cho người cầm mã đọc điều khoản dự án riêng tư; `join-by-code` nhận `consent` và ghi đồng ý trước khi kiểm điều kiện. Thêm thành viên / tạo mã chỉ khi dự án đã được duyệt (`KiemTraChoThemThanhVien`).
- **Sửa lỗi “hết suất” giả**: hai request “bắt đầu” cùng lúc của MỘT labeler — đếm suất bỏ qua bài của chính người đó, request sau gặp UNIQUE và nhận lại đúng bài.
- **Setting**: vẫn lưu trong bảng `settings` của admin-svc (seed khoá còn thiếu từ `SettingCatalog` lúc khởi động — không phải RAM; service khác giữ bản sao đồng bộ qua event). Thêm `TenSetting` (tên hiển thị), mô tả / nhóm / đơn vị có dấu, `catalog.json` có `name`.
- **Thông báo lỗi có dấu**: mọi câu lỗi trả cho người dùng (C# + Python, ~600 chỗ) chuyển sang tiếng Việt có dấu; log, comment và exception hệ thống giữ không dấu.
- **Cổng thanh toán thử nghiệm**: `TrangGiaLap` sinh trang HTML cho GET `checkout/{id}`, `vnpay/pay` (khi trình duyệt gửi `Accept: text/html`), `momo/pay/{orderId}`.

### 3.21. Gộp task-svc + annotation-svc vào project-svc, bỏ bản sao thừa (11/2026)

**Vấn đề.** Sau mục 3.18, bài làm, câu hỏi, câu vàng, thành viên và nhãn có **cùng vòng đời với dự án**: mở thu bài lúc duyệt, đóng khi đủ suất / hết hạn / kết thúc sớm, chấm một lần, chốt khi hết hạn khiếu nại. Tách ba service khiến mỗi bước vòng đời phải đi qua event và bản sao:

- task-svc giữ `project_snapshots`, `tasks` (bản sao `samples`), `gold_samples`, `project_members_cache`; annotation-svc giữ `project_terms`, `annotation_samples`, `project_members_cache` — cùng một dữ liệu nằm ba nơi.
- Tạm dừng / chạy tiếp / kết thúc sớm là event (`project.paused`, `project.finish_requested`), nên huỷ dự án phải gọi HTTP `close-check` và trả 409 `chua_dong_bo_tam_dung` khi event chưa tới; chốt dự án cần thêm `project.settled` chạy ngược về project-svc (bỏ khi gộp service, 3.21).
- Lỗi lộn thứ tự giữa các queue (mục 4.3 tài liệu CSDL) phải xử lý bằng advisory lock và cột `*_at` ở mọi bản sao.

**Quyết định.** Gộp phần làm bài và phần nhãn vào **project-svc, cùng `project_db`** (giữ nguyên đường dẫn `/tasks/*`, `/annotations/*` — gateway trỏ về :8102, frontend không đổi URL). Bỏ cùng lúc các bản sao nhỏ ở đường lạnh:

| Bản sao bỏ | Thay bằng |
|---|---|
| task / annotation: `project_snapshots`, `project_terms`, `tasks`, `gold_samples`, `annotation_samples`, `*_members_cache` | Đọc thẳng `projects`, `samples`, `gold_items`, `project_members` (cùng database) |
| ledger `blocked_users` | `POST /internal/users/lookup` của identity **ngay lúc rút tiền** (quyết định tiền hỏi chủ dữ liệu; lỗi → 503) |
| link `known_users` | Cùng endpoint, lấy `registeredAt` lúc nhận mã giới thiệu |
| notification `project_owners`, `withdrawal_owners` | Người nhận đi trong payload: `escrow.rejected` v2 / `project.graded` v2 có `ownerId`, `payout.completed|failed` v2 có `labelerId`, `netAmountVnd` |
| event `project.finish_requested`, `project.settled` | Kết thúc sớm / chốt ghi ngay trong project-svc, phát thẳng `project.collection_finished` / `project.completed` |

Giữ lại có chủ đích: `labeler_cache` (dữ liệu của identity/quality, đọc ở đường nóng mở bài — **đã bỏ ở mục 3.24**), `notification.contacts` (lọc thông báo toàn hệ thống theo vai trò), (các bảng bản sao của quality — `projects`, `attempts`, `labels` — đã bỏ tiếp ở mục 3.22), `ledger.referrals` (đọc dưới khoá sổ cái), `member.*` vẫn phát để audit.

**Thiết kế bảng cho tải lớn** (chi tiết cột ở `docs/co-so-du-lieu-va-api.md` mục 2.2):

| Quyết định | Lý do |
|---|---|
| ~~Nháp và nhãn hai bảng (`attempt_drafts` + `annotations`)~~ → **đã bỏ `attempt_drafts` (mục 3.25)** | Nháp nằm ở localStorage của frontend, nộp gửi cả bài; backend chỉ còn `annotations` và bảng này chỉ INSERT |
| `annotations`, `samples` phân vùng **HASH(`project_id`) × 64** | Mọi truy vấn (nộp, chấm, kết quả, xuất) đều theo dự án → chỉ chạm một phân vùng (đã kiểm `EXPLAIN`); chỉ mục mỗi phân vùng nhỏ, VACUUM song song. Khoá chính `(project_id, id)` vì PK của bảng phân vùng phải chứa cột phân vùng |
| jsonb nén **lz4**, **không GIN** trên `payload` | lz4 nén/giải nén nhanh hơn pglz nhiều lần; không truy vấn nào lọc bên trong JSON nên GIN chỉ tốn ghi và dung lượng |
| ~~`attempt_history` theo bài~~ → **đã bỏ (mục 3.31)** | Lịch sử bài dựng lại từ các cột của `attempts`; không còn bảng chép lại |
| "Nhãn của tôi" đi qua `attempts` | Lọc theo `labeler_id` trên `attempts` (nhỏ) rồi lấy nhãn theo `(project_id, attempt_id)` — không cần chỉ mục `labeler_id` trên bảng lớn nhất |
| Khoá theo thứ tự cố định `project_collections → attempts → samples` | Nộp bài, tạm dừng, kết thúc sớm, huỷ, chấm đều khoá dòng đợt thu bài trước → không deadlock, không cần event để đồng bộ |
| `annotations` **không** dùng `xmin` làm khoá lạc quan | Postgres không cho `INSERT … RETURNING xmin` trên bảng phân vùng ("cannot retrieve a system column in this context"); mọi thay đổi trạng thái nhãn đã nằm dưới khoá `project_collections`. Có test chặn tái phát (`PhanVungModelTests`) |

**Đánh đổi.** project-svc lớn hơn (thêm hai bounded context) và scale chung một tiến trình; đổi lại bỏ được ba lớp bản sao, hai event, một lời gọi HTTP đồng bộ và cả loại lỗi "chưa đồng bộ". Nếu sau này đường làm bài cần scale riêng, tách lại theo **đọc/ghi** (replica đọc cho kết quả / xuất file) trước khi tách service.

### 3.22. quality-svc đọc dữ liệu làm bài qua gRPC, không giữ bản sao (11/2026)

**Vấn đề.** Sau mục 3.21 vẫn còn một cụm bản sao lớn: quality-svc chép `projects` (từ `project.published`), `attempts` và `labels` (từ `attempt.submitted`, kèm cả nội dung mẫu), `project_collections.attempt_ids` (từ `collection_finished`), `fraud_submissions` (thời gian, IP, thiết bị). `labels` cùng cỡ với `annotations` — bảng lớn nhất hệ thống — nên mỗi câu trả lời nằm ở hai database suốt đời dự án (+ thời gian lưu trữ). Kèm theo là lớp code đồng bộ: chờ đủ `attempt.submitted` mới chấm (hai queue lộn thứ tự), tự bù bản sao khi lỡ `project.published`, dọn bản sao theo `project.closed_data_retention`. Theo luật mục 4 thì bản sao chỉ có lý do khi **đường nóng** phải lọc SQL trên nó — chấm, Dawid–Skene, xét gian lận đều là việc nền, không phải đường nóng.

**Quyết định.** project-svc mở service gRPC nội bộ `QualityData` (`contracts/grpc/project/v1/quality_data.proto`, cổng riêng 9102 HTTP/2, metadata `x-internal-key` cùng khoá `InternalApi:Key`). quality-svc đọc thẳng từ nguồn khi cần, chỉ giữ **kết quả của chính nó**:

| RPC | Thay cho | Ai gọi |
|---|---|---|
| `GetProject` (tập nhãn, ngưỡng, số suất, lý do / lúc đóng thu bài, câu bị loại) | `quality.projects`, `project_collections.excluded_sample_ids` | chấm, DS sau khi chấm (bỏ câu bị loại), xét gian lận, kiểm chủ dự án ở API báo cáo |
| `ListSubmittedAttempts` (câu thật theo thứ tự bài, câu vàng, thời điểm, IP / thiết bị, **kết quả cuối** — chấm xong là cuối cùng, 3.63) | `quality.attempts`, `project_collections.attempt_ids` | chấm, xét gian lận, báo cáo |
| `StreamLabels` (server stream, nối `annotations` × `samples` cùng phân vùng) | `quality.labels` | chấm, DS sau khi chấm, nhúng câu trả lời mở, xét "một nhãn liên tục" |
| `FindSharedSubmitters`, `GetLabelerSubmissionStats` | `fraud_submissions` | xét chung IP / thiết bị, hồ sơ gian lận của admin |

| Quyết định | Lý do |
|---|---|
| gRPC thay REST nội bộ | Hợp đồng có kiểu sinh cho cả C# (Grpc.Tools lúc build) và Python (stub commit ở `app/grpc_gen`, `sinh_grpc.py`); nhãn đi theo **stream** nên dự án lớn không phải nạp một cục JSON; HTTP/2 multiplex trên một kết nối |
| Consumer **không** gọi gRPC | `attempt.submitted` chỉ ghi `pending_attempts` (từ 3.30 không còn `ds_state.dirty_at`); `collection_finished` ghi `project_gradings` rồi thử chấm, gRPC lỗi thì bỏ qua. project-svc sập vài phút không đẩy message vào DLQ (consumer nack tức thì, quá 5 lần là DLQ); worker `viec_cho.py` làm lại theo `quality.pending_work_interval` |
| `attempt.submitted` **v2** chỉ là tín hiệu | Bỏ `Answers` (câu trả lời + nội dung mẫu): event nhỏ đi một bậc, không còn chở dữ liệu mà không ai lưu |
| Chấm ngay khi nhận `collection_finished` | Đóng thu bài và outbox cùng transaction ở project-svc ⇒ mọi bài đã commit trước event; bỏ được cơ chế "chờ đủ bài" |
| Kết quả của bài ở **một chỗ** | Số câu so được / giống đa số / câu vàng, đạt / được thưởng đều nằm trên `project.attempts` (project-svc ghi khi nhận `project.graded`); báo cáo đọc qua gRPC. Bảng `attempt_grades` (chép lại 4 con số làm bằng chứng uy tín) cũng đã bỏ — xem "Uy tín" dưới đây |
| **Uy tín** tính SAU khi project-svc ghi xong kết quả | *(Mục 3.43 thay cách tính: cập nhật dần theo từng bài, bỏ `GetLabelerEvidence` / `reputation_dirty`.)* Bằng chứng cộng dồn mọi dự án đọc qua `GetLabelerEvidence` (SUM trên `attempts`, chỉ mục `ix_attempts_labeler`). Chấm xong chưa tính ngay: lúc đó project-svc chưa nhận `project.graded`, tổng còn thiếu đúng dự án vừa chấm. Worker thấy mọi bài của dự án `graded` qua gRPC → xếp labeler vào `reputation_dirty` (`project_gradings.reputation_at`) → tính theo lô. Từ 3.30 tới 3.41 việc áp dụng còn chờ DS của dự án chạy xong (`ds_at`); mục 3.42 bỏ DS nên áp dụng ngay khi project-svc ghi xong. Mỗi labeler chỉ một worker tính một lúc (`FOR UPDATE SKIP LOCKED`), nên bỏ được khoá advisory theo labeler |
| Câu thật của bài tính lại từ `question_order` trừ câu vàng | Câu vàng khoá từ lúc rời Draft (`KiemTraCoTheSuaCauHoiVang`) nên kết quả luôn bằng lúc nộp — không cần lưu danh sách |
| Index `attempts (client_ip, submitted_at)`, `(device_id, submitted_at)` ở project_db | Xét chung IP / thiết bị chạy trên nguồn thay cho index của `fraud_submissions` |

**Bỏ:** `quality.projects`, `attempts`, `labels`, `project_collections`, `fraud_submissions`, `reputation_baseline` (di sản, rỗng trên dữ liệu seed), `attempt_grades`; queue `quality-svc.project-published`; endpoint REST `GET /internal/projects/{id}/published-terms`; setting `quality.fraud_submission_retention`. 13 migration SQL của quality gộp thành một (dữ liệu chỉ là seed).

**Giữ lại có chủ đích** (vẫn là bản sao / dữ liệu dẫn xuất, có lý do): `settings_replica`; `project.labeler_cache` (đường nóng mở bài — bỏ ở mục 3.24); bản sao của gate (traffic gấp ~100 lần, phải sập độc lập — mục 3.6; từ mục 3.23 chỉ còn dự án bật cổng link); `ledger.project_escrows` (điều khoản tiền **chốt** lúc ký quỹ), `ledger.referrals` / `gate_clicks` (đọc–ghi dưới khoá sổ cái), hoá đơn (ảnh chụp pháp lý); `notification.contacts`; `identity.labeler_stats.reputation` (tính cấp độ); read model của admin; `project.attempts` giữ kết quả chấm (aggregate bài làm đổi được khi phân xử khiếu nại); `quality.reputations` (cache tổng của `attempt_grades` + DS).

**Đánh đổi.** Chấm / lô DS / báo cáo chất lượng phụ thuộc project-svc đang sống. Việc nền thì chỉ chậm lại (hàng chờ, thử lại); API báo cáo trả 503 `du_lieu_du_an_tam_thoi_khong_doc_duoc` khi project-svc không trả lời. Mỗi lần chấm đọc lại toàn bộ nhãn của dự án qua mạng (một phân vùng, stream) thay vì đọc bảng cục bộ — chấp nhận được vì mỗi dự án chỉ chấm một lần và chạy DS một lần (3.30). Uy tín đổi chậm hơn một nhịp worker (`quality.pending_work_interval`, mặc định 5 giây) so với lúc chấm.

### 3.23. gate-svc kéo mẫu của dự án bật cổng link qua gRPC lúc publish (11/2026)

**Vấn đề.** gate giữ bản sao mẫu + câu vàng là đúng (đường nóng gấp ~100 lần, phải sống khi project-svc sập — mục 3.6, luật 1). Nhưng bản sao được lấp **sai thời điểm**: `dataset.ingested` tới lúc nạp dữ liệu, khi chưa biết dự án có bật cổng link không, nên gate chép mẫu của **mọi** dự án; câu vàng cũng chép từ `gold_set.updated` của mọi dự án. Chỉ khi `project.published` không bật cổng thì mới xoá. Dự án nháp, hoặc không bao giờ publish, nằm mãi trong gate_db; hai queue `dataset.ingested` / `project.published` lại tới lộn thứ tự.

**Quyết định.** project-svc mở thêm service gRPC `GateData` (`contracts/grpc/project/v1/gate_data.proto`, cùng cổng 9102, cùng `x-internal-key`): `StreamGateContent` trả câu vàng **QualityCheck** rồi stream từng mẫu của dự án đã publish bật cổng link (khác → `NOT_FOUND`).

| Bước | Ai làm |
|---|---|
| `project.published` bật cổng → thêm `gate_projects` với `content_loaded_at = NULL` (không gọi gRPC trong consumer — project-svc sập thì message không rơi vào DLQ) | consumer gate |
| Kéo toàn bộ mẫu + câu vàng qua stream (ngoài transaction), rồi ghi **một** transaction: khoá dòng `gate_projects FOR UPDATE`, dự án đã đóng thì bỏ, xoá bản cũ, chèn mới, đặt `content_loaded_at` | `ContentLoadWorker` → `GateContentLoader`, chu kỳ `gate.content_load_interval` (mặc định 5 giây); `UNAVAILABLE` → thử lại vòng sau |
| Chỉ phục vụ dự án đã nạp xong (`content_loaded_at IS NOT NULL`) | `GateCatalog` |
| `project.cancelled` / `completed` → xoá mẫu (cùng khoá dòng với worker nên không sót mẫu của dự án vừa đóng) | consumer gate |

Một lần là đủ: sau publish mẫu không thêm, câu vàng khoá từ lúc rời Draft (`KiemTraCoTheSuaCauHoiVang`), video phải chuẩn bị xong trước publish.

**Bỏ:** consumer `gate-svc.dataset-ingested`, `gate-svc.gold-set-updated`; event `gold_set.updated` (không còn ai nghe — record `GoldSetUpdated`, `GoldSetItem`, enum hợp đồng `GoldPurpose`). `dataset.ingested` vẫn phát cho media-svc (chuẩn hoá sẵn video).

**Đánh đổi.** Dự án vừa duyệt lên cổng chậm thêm tối đa một chu kỳ worker. Nếu project-svc sập đúng lúc đó, dự án chưa lên cổng tới khi project-svc trả lời; các dự án đã nạp vẫn chạy bình thường. Kéo cả dự án vào bộ nhớ của worker một lần (chục nghìn mẫu: vài MB), chấp nhận được vì chỉ xảy ra một lần mỗi dự án.

### 3.24. Bỏ ba bản sao / thuật toán viết hai lần: đọc chủ dữ liệu qua gRPC, cache khi đọc nhiều (11/2026)

**Vấn đề.** Rà lại toàn hệ thống sau 3.22–3.23, còn bốn chỗ dư thừa mà lý do giữ yếu:

| # | Dư thừa | Vì sao từng giữ | Rủi ro khi giữ |
|---|---|---|---|
| A1 | Thuật toán **gộp nhãn** viết hai lần: Python (`quality app/gop.py`, chấm) và C# (`Crowd.Labeling` + `ResultAggregator`, kết quả giao người thuê), giữ khớp bằng 33 ví dụ `gop.vectors.json` | annotation-svc từng là service riêng, viết C# | Sửa luật gộp phải sửa hai nơi; ca lạ ngoài bộ ví dụ thì file người thuê tải về và kết quả chấm (trả tiền) có thể lệch nhau, không gì phát hiện lúc chạy |
| A2 | `identity.labeler_stats.approved_count` + `labeler_daily_stats` — bộ đếm cộng dồn từ `project.graded` / `attempt.appeal_resolved` | Bảng xếp hạng JOIN thẳng `users` một câu SQL | Đúng mẫu hình `attempt_grades` (3.22): lệch một event là lệch mãi, không đối soát được |
| A3 | `project.labeler_cache` (cấp, uy tín, khoá) từ `level.changed` / `reputation.changed` / `user.blocked` / `user.unblocked` | "Đường nóng mở bài" | Chỉ đọc 1 dòng theo khoá chính lúc **bắt đầu** bài (mỗi labeler một lần mỗi dự án — không phải đường nóng), trong khi lúc mời / xin vào dự án project-svc **đã** hỏi identity cùng ba trường đó. Người vừa bị khoá / tụt uy tín vẫn mở được bài tới khi event tới |
| A4 | Cột / code chết: `ledger.holds.task_id` (luôn rỗng), `holds.annotation_id` (thực ra là id nguồn), `project_escrows.name` (chép tên dự án chỉ để in hoá đơn), chính sách posterior / voi + "xin thêm người" trong `consensus.py` / `redundancy.py` (chấm luôn gọi majority) | Di sản mô hình cũ | Đọc nhầm nghĩa, code không ai gọi |

**Nguyên tắc chọn (người dùng chốt):** dữ liệu của service khác thì **đọc chủ dữ liệu qua gRPC**; chỗ nào đọc nhiều, ít đổi thì thêm **lớp cache trong bộ nhớ** (giống settings) thay vì bảng bản sao.

**Quyết định.**

| | Làm gì | gRPC |
|---|---|---|
| A1 | Gộp **chỉ còn ở Python**. project-svc gửi nhãn đã chốt (bài đạt + khách cổng link) của các mẫu cần tính, quality trả kết quả từng công cụ — đúng hình dạng JSON cũ (`method`, `final`, `votes` / `supports` / `scores`, `agrees`, `disputed`, `kind`). Ngưỡng do project-svc đưa (cũng là thành phần dấu vân tay của bảng đệm `sample_results`), nên cùng đầu vào luôn ra cùng kết quả; quality không lưu gì. Bỏ `LabelAggregator`, `IToolKind.Gop`, mọi `DaiDien` / `CachGop` / `ThuocTinh.Gop` / `Rle.DaSo` / `HinhHoc.TrungVi`... và `GopVectorTests.cs` | `quality.v1.LabelAggregation.AggregateSamples` (cổng **9201**, quality phục vụ) |
| A2 | Bỏ `approved_count`, `labeler_daily_stats`. Số câu được chấp nhận = tổng `answered_count` trên `project.attempts` của bài `passed` (tính từ `graded_at`), chỉ mục lọc `ix_attempts_chap_nhan` (`passed = true`; trước 12/2026 còn thêm "hoặc khiếu nại được chấp nhận"). identity xếp labeler vào hàng chờ `level_dirty` khi nhận **`project.grading_applied`** (event mới — project-svc phát **sau khi** đã ghi kết quả chấm, nên tổng đọc về không thiếu dự án vừa chấm), `reputation.changed`; `CapDoWorker` (setting `identity.level_recalc_interval`) tính cấp / huy hiệu theo lô 200. Bảng xếp hạng + "cấp độ của tôi" đọc qua gRPC, **cache trong identity** (`identity.stats_cache_ttl`, mặc định 60 giây; worker ghi đè cache của người vừa tính). Seed: labeler seed được xếp sẵn vào hàng chờ (bài đạt của project seed có ngay cấp tương ứng) | `project.v1.LabelerStatsData.GetApprovedCounts` / `GetLeaderboard` (9102) |
| A3 | Bỏ `labeler_cache` và consumer `level.changed` / `reputation.changed` / `user.unblocked` của project-svc (`user.blocked` vẫn nghe để huỷ bài đang làm). Mở bài hỏi identity qua gRPC, dùng **chung hàm** điều kiện với lúc mời / vào dự án (`LabelingProject.LyDoLabelerKhongDuDieuKien`). Không cache ở đây: mỗi labeler mở bài một lần mỗi dự án (cache ít trúng) và trạng thái khoá phải mới | `identity.v1.IdentityData.LookupUsers` (cổng **9101**, identity phục vụ) — project-svc dùng cho cả mời / vào dự án (thay `POST /internal/users/lookup`; ledger, link vẫn gọi REST cũ) |
| A4 | Migration ledger: đổi tên `annotation_id` → `source_id` (giữ dữ liệu), bỏ `task_id` + `ix_holds_task`, bỏ `project_escrows.name`; hoá đơn VAT hỏi tên dự án lúc xuất rồi chụp vào dòng hoá đơn (`project.publish_requested` vẫn mang `projectName` — read model hàng chờ duyệt của admin dùng làm tiêu đề). Xoá posterior / voi, `xin_them`, `redundancy.py` | `project.v1.LedgerData.GetProjectNames` (9102) |

Khoá nội bộ gRPC dùng chung một interceptor (`shared/auth/Internal/InternalGrpc.cs`, metadata `x-internal-key`); lỗi tạm thời (UNAVAILABLE / DEADLINE_EXCEEDED...) → 503 `dich_vu_khong_san_sang` ở API, thử lại vòng sau ở worker.

**Đánh đổi.**

- Xem / xuất kết quả dự án phụ thuộc quality-svc **cho các mẫu chưa có trong bảng đệm** (mẫu nào đã tính rồi vẫn xem được khi quality tắt). Gộp chạy trong thread riêng của quality, không chặn consumer / worker.
- Mở bài phụ thuộc identity-svc: identity tắt → 503, không cho mở bài mới (bài đang làm và nộp bài không ảnh hưởng — nộp không kiểm điều kiện lại). Bù lại: khoá tài khoản / tụt uy tín có hiệu lực **ngay**.
- Cấp độ đổi chậm hơn một nhịp worker; bảng xếp hạng có thể cũ tối đa `identity.stats_cache_ttl`; project-svc tắt khi cache đã hết hạn → bảng xếp hạng / "cấp độ của tôi" trả 503, tính cấp chờ vòng sau.
- **Phép đo độ giống** (IoU, CER, Kendall...) vẫn có ở cả C# (`HinhHoc.cs` — chấm câu vàng **ngay lúc nộp**, bài test đầu vào, câu vàng ở đường nóng của gate: không được gọi service khác) và Python (ghép cụm khi gộp). Đây là phần duy nhất còn viết hai lần; bộ ví dụ `gop.vectors.json` nay là test hồi quy của `app/gop.py`.

**Còn giữ (vẫn đúng sau khi rà):** bản sao của gate (đường nóng ~100 lần), `ledger.project_escrows` điều khoản tiền chốt lúc ký quỹ, `ledger.referrals` (đọc dưới khoá sổ cái mỗi lượt click), `notification.contacts` (gửi thông báo cho toàn hệ thống), `settings_replica`, read model của admin, `identity.labeler_stats.reputation` (bản sao uy tín để tính cấp — quality chưa phục vụ gRPC uy tín), `quality.project_reports` (ảnh chụp trước khi dọn).

### 3.25. Nháp ở frontend, nhãn chỉ lưu thứ người dùng chọn (11/2026)

**Vấn đề.** Backend lưu câu trả lời ở hai chỗ: `attempt_drafts` (mỗi lần labeler sửa một câu là một `PUT /tasks/attempts/{a}/answers/{sample}` → một `UPDATE`) và `annotations` (12 cột: `id`, `task_type`, `schema_version`, `status`, `submitted_at`, `decided_at`… bên cạnh câu trả lời). Phần lớn các cột đó **suy ra được** từ chỗ khác, còn nháp thì chỉ người đang làm cần.

**Quyết định (người dùng chốt).**

1. **Bỏ `attempt_drafts` và API lưu nháp.** Frontend giữ nháp trong `localStorage` (`crowd:attempt-draft:{attemptId}` — `src/lib/attempt-draft.ts` của frontend), mở lại bài thì khôi phục từ đó. Nộp bài gửi **cả bài trong một request**: `POST /tasks/attempts/{a}/submit {"answers":[{"sampleId","data"}]}`. Server kiểm body trước khi khoá (trùng câu → `cau_tra_loi_trung`, câu không thuộc bài → `cau_khong_thuoc_bai`, không phải object → `cau_tra_loi_sai_dinh_dang`, quá `task.attempt_max_bytes` → `bai_qua_lon`) rồi kiểm từng câu theo tập nhãn như trước.
2. **`annotations` chỉ còn 6 cột:** `project_id` (khoá phân vùng), `attempt_id`, `sample_id`, `labeler_id` (null = khách cổng link), `source`, `payload`. Khoá chính `(project_id, attempt_id, sample_id)` — chính là UNIQUE cũ, bỏ cột `id`.

| Cột bỏ | Suy ra từ |
|---|---|
| `id` | Khoá ghép (một bài một nhãn mỗi câu). Lịch sử: `GET /annotations/attempts/{attemptId}/history` (theo bài — vốn ghi theo bài) thay cho `/annotations/{id}/history` |
| `task_type`, `schema_version` | `projects.modality` + `LabelPayload.PhienBanHienTai`: tập nhãn chỉ đổi được khi Nháp (`DatLabelSchema` → `ChiKhiNhap`), nên mọi nhãn của một dự án cùng một định dạng |
| `status` | `LabelAnnotation.TrangThai`: cổng link → Accepted; bài chưa chấm → Submitted; `passed` → Accepted; còn lại Excluded. Truy vấn viết lại cùng luật bằng `LEFT JOIN attempts` + `CASE` (`AnnotationService.KemBai`) |
| `submitted_at`, `decided_at` | `attempts.submitted_at`, `graded_at` |

**Hệ quả.** Chấm bài (`project.graded`) chỉ sửa **một dòng `attempts`**, không còn `UPDATE` hàng loạt nhãn — `annotations` thành bảng chỉ INSERT. Bỏ chỉ mục `ix_annotations_project_status` / `ix_annotations_project_sample` (truy vấn theo dự án dùng tiền tố khoá chính). Dấu vân tay `sample_results` tính theo `attempt_id` thay cho id nhãn. gRPC `StreamLabels` lấy `submitted_at` từ bài, hợp đồng proto không đổi (quality-svc không phải sửa).

**Đánh đổi.**

- Nháp mất khi đổi máy / xoá dữ liệu trình duyệt; trình duyệt chặn lưu trữ thì frontend báo "đừng tải lại trang trước khi nộp". Bài hết hạn vốn không tự nộp nháp, nên không mất hành vi nào ở backend.
- Chủ dự án không còn thấy "đang làm x/N câu" của bài chưa nộp (`answeredCount` của bài đang làm = 0); bài đã nộp vẫn có số chụp lúc nộp.
- Đọc danh sách nhãn / kết quả phải JOIN thêm `attempts` theo khoá chính — rẻ, đổi lấy việc không phải giữ hai bản trạng thái khớp nhau.
- Kích thước: nhãn là JSON gọn (mặt nạ nén RLE), một bài vài trăm câu dưới 1 MB — xa giới hạn localStorage (~5 MB) và `task.attempt_max_bytes` (mặc định 8 MB).

Migration `NhanToiGian` (project-svc): Postgres cho `DROP COLUMN` / đổi khoá chính trên bảng cha phân vùng vì khoá mới vẫn chứa `project_id`.

### 3.26. Bỏ bảng `datasets`: tiến trình nạp nằm trên từng mẫu (11/2026)

**Vấn đề.** `datasets` ghi lại "mỗi lần nạp" (tên lô, số mẫu, số bỏ qua, lỗi) nhưng **không ai thống kê hay đọc lại**. Nó chỉ còn hai việc thật: (1) làm *phiếu việc* cho worker (`Pending → Ingesting → Ready/Failed`, `FOR UPDATE SKIP LOCKED`) và (2) giữ `import_spec` của nhập nguồn ngoài (kèm khoá S3 mã hoá) cho tới khi tải xong. Giao diện lại chỉ tick "đã upload", người dùng không biết file đang được xử lý hay đã hỏng.

**Quyết định (người dùng chốt: bỏ `datasets`, hiển thị upload → đang xử lý → đã xử lý).**

1. **Tiến trình nạp là thuộc tính của từng mẫu**, không phải của một "lô": `samples.ingest_state` = `queued` → `processing` → `ready` | `failed`, kèm `ingest_error` (lý do) và `ingest_source` (link tải của nguồn ngoài, xoá khi xong). `sha256` cho phép NULL tới khi đọc xong file (UNIQUE `(project_id, sha256)` vẫn chặn trùng vì NULL không đụng nhau). Bỏ `samples.dataset_id`.
2. **Chỉ mẫu `ready` là câu hỏi.** `SampleConfiguration.HasQueryFilter(IngestState == ready)`: mọi truy vấn nghiệp vụ (dựng đề, nộp bài, xuất file, đếm sẵn sàng publish, gate gRPC, câu vàng…) tự không thấy mẫu đang chờ / lỗi; chỉ `GET /samples`, `GET /samples/status`, worker và readiness ("còn file đang xử lý" → chưa publish) dùng `IgnoreQueryFilters()`.
3. **Worker quét `samples` thay vì `datasets`.** `SampleIngestWorker` → `SampleIngestor.XuLyMotMauAsync`: khoá một mẫu `queued` (`SKIP LOCKED`), đặt `processing`, commit ngay (đọc file vài GB không giữ khoá), rồi: tải file về nếu là nguồn ngoài → đọc / kiểm loại thật / ffprobe / cắt đoạn / bỏ trùng → `ready` hoặc `failed`. Mẫu gốc giữ đoạn cắt đầu, các đoạn sau thêm mới. Khởi động lại giữa chừng: `processing` → `queued` (làm lại không trùng vì sha256 chỉ chốt ở bước cuối).
4. **Nguồn ngoài (S3 / Drive / URL) liệt kê ngay trong request**, mỗi file thành một mẫu `queued` kèm link tải. S3: liệt kê bucket rồi **ký link GET** (hết hạn 6 ngày) cho từng file — khoá bí mật chỉ sống trong đúng request này, **không còn lưu mã hoá** (`BiMatNguon` bỏ). Liệt kê hỏng (sai khoá, endpoint nội bộ, link Drive lạ) → 400 ngay, không tạo mẫu nào.
5. **API mới** (thay `/datasets*`): `POST /samples` (dòng JSON; file đã upload → `queued`, văn bản / cặp / danh sách → `ready` ngay), `POST /samples/zip` (ZIP ảnh, xử lý trong request — **đổi ở 3.41**: nhận `{key}` của ZIP đã upload thẳng, giải nén nền), `POST /samples/import` (nguồn ngoài), `GET /samples/status` (đếm theo trạng thái), `GET /samples?ids=…|trangThai=…`, `DELETE /samples/failed` (xoá mẫu lỗi để nạp lại; chỉ khi Nháp). Response mỗi lần gửi trả `accepted[{index, sampleId, name}]` để giao diện theo dõi **từng file**.
6. **Bỏ file manifest `.jsonl`** (`manifestKey`) và `dataset.manifest_file_max_rows`: nhiều dòng thì frontend chia nhiều lần gửi (≤ 1.000 dòng mỗi lần). Bỏ thêm `dataset.event_batch_size`, `dataset.name_max_length` (không còn lô / tên lô).
7. **Event `dataset.ingested` → `samples.ingested`** (bỏ `DatasetId`, `BatchIndex`, `BatchCount`): chỉ phát cho **video** (media-svc là consumer duy nhất), mỗi event là một file + các đoạn cắt của nó. Queue media đổi `media-svc.samples-ingested`.

**Hệ quả.** Một bảng ít hơn, một khái niệm ít hơn ("lô") và khoá bí mật của người thuê không bao giờ vào database. Giao diện cho từng file: **đang upload (%) → đã upload, chờ xử lý → đang xử lý file → đã xử lý** (hoặc lỗi + lý do), tổng hợp `GET /samples/status`, mở lại trang vẫn thấy.

**Đánh đổi.**

- Mất "lịch sử các lần nạp" (tên lô, thời điểm) — vốn không ai dùng; thời điểm nạp vẫn có ở `samples.created_at`.
- Mỗi file nạp lỗi là một dòng `failed` tồn tại cho tới khi chủ dự án xoá (`DELETE /samples/failed`); mẫu lỗi không vào bài nên không ảnh hưởng chấm.
- Nhập nguồn ngoài mất khoảng ngắn "đang liệt kê" ngay trong request (S3 vài nghìn đối tượng vẫn là vài giây) đổi lấy việc không phải cất khoá bí mật.
- Hai worker cùng một sha256 có thể đụng UNIQUE ở bước lưu cuối: mẫu về sau thành `failed` "trùng nội dung" (bắt `DbUpdateException`).

Migration `BoDataset` (project-svc): `DROP TABLE datasets`, bỏ `samples.dataset_id` (+ FK, chỉ mục), thêm `ingest_state` (mặc định `ready` — mẫu cũ đều đã xử lý xong), `ingest_error`, `ingest_source`, đổi `sha256` thành NULL được, chỉ mục từng phần `ix_samples_dang_nap`.

### 3.27. Duyệt dự án đầy đủ, log tập trung thay màn hình DLQ, đơn giá cổng link do admin đặt, trượt cổng chuyển link khác (11/2026)

Bảy thay đổi cùng đợt, đều theo yêu cầu của người dùng. Phần nào đã có mục riêng thì chỉ trỏ tới.

**1. Admin duyệt dự án có đủ thông tin.** Trang `/admin/du-an/{id}` (frontend) ghép các API đã có (admin đều đọc được qua `LayDeQuanLyAsync`): thông tin + mốc thời gian, cấu hình tài chính (thưởng, suất, phí nền tảng, ký quỹ, đơn giá + ngân sách cổng link), kênh và điều kiện tham gia, bảo vệ dữ liệu, tập nhãn từng công cụ, hướng dẫn kèm ví dụ, **dữ liệu thật** (mẫu bản gốc + tiến trình nạp), câu vàng kèm đáp án, thành viên. Đầu trang có dải tóm tắt "đủ điều kiện / còn thiếu / dữ liệu còn đang xử lý" để admin không duyệt dự án chưa xử lý xong file. Không thêm endpoint mới.

**2. Checklist publish tự cập nhật khi file xử lý xong.** Polling (không dùng WebSocket — số thay đổi nhỏ, dữ liệu theo từng dự án): `readiness` hỏi lại mỗi 2,5 giây khi `missing` còn `du_lieu_dang_xu_ly` / `video_dang_chuan_bi`; checklist hiện vòng quay ở các mục đó và báo toast "Dữ liệu đã xử lý xong — dự án đủ điều kiện publish" khi chuyển từ đang xử lý sang xong. Dùng lại tiến trình nạp trên từng mẫu (3.26).

**3. Bỏ màn hình DLQ, log đi Elasticsearch.** Người dùng admin không cần biết DLQ là gì; việc đó là của dev. Gỡ: `DlqMonitorWorker` + `TrangThaiDlq`, `GET /admin/ops/queues`, sự kiện `ops.dlq_alert` (+ consumer và email ở notification-svc), 4 setting `ops.*`, thẻ DLQ ở trang tổng quan admin, **cả trang "Vận hành"** (chạy tay Dawid–Skene, dọn dự án đã đóng — hệ thống vẫn tự chạy nền theo lịch; API vẫn còn để gọi khi cần), và nút "Dựng lại" hàng đợi duyệt (`POST /admin/approvals/rebuild`, `HangDoiDuyet.DungLaiAsync`). Giữ: hàng DLQ trong RabbitMQ (cơ chế thử lại / cô lập message hỏng) và nhật ký audit nghiệp vụ.
   - Log: mỗi service ghi **một dòng JSON mỗi bản ghi** ra stdout — .NET bằng `Logging__Console__FormatterName=json` (không đổi code), python bằng `LOG_FORMAT=json` (`app/log_json.py`, cùng tên trường `Timestamp, LogLevel, Category, Message, Exception`). **Filebeat** (autodiscover Docker, chỉ gom container có nhãn `co.elastic.logs/enabled=true`) giải mã vào trường `app.*` rồi đẩy vào Elasticsearch **data stream `crowd-logs`** (xoay vòng mỗi ngày / 2 GB, giữ 7 ngày). **Kibana** `http://localhost:15601` có sẵn data view "Crowd logs"; dev lọc theo `container.name`, `app.LogLevel`, `app.Message`.
   - Message hỏng rơi vào DLQ để lại log mức `Error` ("…DLQ") của consumer — tra được ở Kibana (`app.LogLevel : Error and app.Message : DLQ`). *Sửa ở 3.29:* lúc viết mục này điều đó chỉ đúng với message sai hợp đồng; nay lần thử cuối của mọi event lỗi đều log Error.
   - Hạ tầng chỉ có trong `docker-compose.demo.yml` (`elasticsearch` 8.15 một nút, tắt xpack security, heap 512 MB; `kibana`; `kibana-init`; `filebeat`). Dev chạy service ngoài Docker xem log ở terminal như cũ.

**4. Văn bản / cặp / danh sách có form nhập tay.** Tab "Nhập tay" là mặc định (dán JSONL chuyển thành tab "hàng loạt"): văn bản có "dán nhiều mẫu, mỗi dòng một mẫu"; cặp có ô câu hỏi, A, B; danh sách có ô câu hỏi và các mục thêm / bớt (2–50 mục). Form sinh đúng dòng JSON của `POST /projects/{id}/samples`, kiểm trước (thiếu A/B, mục trống...) rồi mới gửi.

**5. Xoá dự án.** `DELETE /projects/{id}` (204): dự án **Nháp**, hoặc đã **huỷ mà chưa từng publish / ký quỹ** (`LabelingProject.XoaHanDuoc`) bị xoá hẳn — xoá dòng `projects` (khoá ngoại CASCADE dọn mẫu, câu vàng, thành viên, lời mời…) rồi xoá file trong kho theo tiền tố `{projectId}/`. Dự án đã publish có ký quỹ, bài làm, nhãn nên không xoá hẳn: **đã kết thúc** thì chỉ ẩn với chủ dự án (mục 3.36), **chưa kết thúc** → 409 `khong_the_xoa_du_an`. Giao diện: nút ở danh sách (nháp + đã kết thúc) và ở tab Tổng quan.

**6. Đơn giá nhãn khách vãng lai do admin đặt.** Setting mới `gate.unit_price_vnd` (mặc định 1.000 đ/nhãn). Người thuê không còn gửi `gateUnitPriceVnd` trong nhóm `channels` của `PATCH /projects/{id}` (bị bỏ khỏi DTO, giá trị gửi lên bị bỏ qua) — chỉ đặt **ngân sách cổng**; giá hiện hành trả ở `readiness.gateUnitPriceVnd` để giao diện **thông báo** (ô chỉ đọc). Giá được chốt vào dự án lúc bật kênh và **chốt lại lúc publish** (`GhimGiaCongLink`, như phí nền tảng); admin đổi sau đó chỉ ảnh hưởng dự án chưa publish.

**7. Trượt cổng: khoá link cũ, chuyển link khác, chặn IP.** *(Cập nhật 3.69: phần khoá link và chuyển link khác đã bỏ — trượt thì khách ở lại cùng link, làm bài khác; phần đếm trượt theo IP và chặn IP giữ nguyên. Các dòng "link đó bị khoá", `link_da_truot`, `nextLinkUrl` dưới đây chỉ còn là lịch sử.)* Trước đây trượt câu kiểm tra thì khách ở lại **cùng link** và nhận bộ câu mới. Nay (`GateService.XuLyTruotAsync`, Redis):
   - Trượt → link đó bị khoá với IP (`gate:linklock:{link}:{ip}`, `gate.block_duration`); không còn `newSession`. Phản hồi có `failCount / failLimit`, `nextLinkUrl` = **một link khác** đang phục vụ (không mật khẩu, IP chưa trượt; ưu tiên link của chủ khác). Mở lại link cũ → `403 link_da_truot`.
   - Đếm số lần trượt theo IP (`gate:fail:{ip}`, cửa sổ `gate.block_duration` = 24 giờ). Đủ `gate.max_fails_before_block` (mặc định 3) → chặn IP (`gate:block:{ip}`, 24 giờ): mọi link → `403 ip_bi_chan` kèm `retryAfterSeconds`, `blockedUntil`. "Quá 3 lần" hiểu là **trượt đủ 3 lần thì chặn**; muốn thoáng hơn thì admin nâng setting.
   - Giao diện: cảnh báo cố định trước khi làm ("trượt N lần thì IP bị chặn …"), sau khi trượt hiện "đã trượt n/N, còn m lần nữa bị chặn", tự chuyển sang link khác sau 5 giây (có nút bấm ngay), màn hình riêng khi bị chặn / link đã khoá. `GET /g/{code}` trả `maxFailsBeforeBlock`, `blockSeconds` để cảnh báo đúng số.

**Đánh đổi.** Khách trượt bị chuyển sang link của người chia sẻ khác nên không tới được đích của link gốc — đúng ý "không bắt làm lại link cũ" nhưng người chia sẻ có thể mất khách trượt; admin chỉnh bằng hai setting. Admin không còn thấy độ sâu DLQ trên giao diện — dev phải dùng Kibana (cần máy chạy stack demo có ELK). *Cập nhật 3.29:* phần theo dõi DLQ được khôi phục dưới dạng thẻ "Tình trạng hệ thống" viết bằng lời + email đội kỹ thuật, sau khi tách ca nghiệp vụ ra khỏi DLQ. Lúc mới chạy Filebeat có thể chưa gom kịp vài giây đầu log.

### 3.28. Giao diện admin nói bằng lời của người vận hành (11/2026)

Admin là **người quản trị nghiệp vụ** của nền tảng (duyệt, tiền, cài đặt, gian lận), không phải dev — không biết DLQ, worker, outbox, gRPC là gì. Nguyên tắc: mọi chữ admin đọc được viết bằng lời thường; thông tin kỹ thuật vẫn giữ nhưng nằm ở chỗ gập lại, ghi rõ "dành cho đội kỹ thuật".

- **Cài đặt.** Setting vẫn ở một bảng, một API. Nhóm `Kỹ thuật` (67 mục sau 3.29: chu kỳ xử lý nền, outbox, kết nối, hạn link ký sẵn, giới hạn tần suất…) hiện thành mục **"Nâng cao — dành cho đội kỹ thuật"** ở cuối trang, mặc định gập, có cảnh báo "chỉ đổi khi đội kỹ thuật yêu cầu"; chỉ mục này hiện mã khoá. Chuyển thêm vào nhóm này các mục trước nằm lẫn trong nhóm nghiệp vụ: chu kỳ Dawid-Skene, bỏ qua IP nội bộ, chu kỳ nạp bộ đệm cổng, hạn token mở link đích, hạn link upload / xem file, giới hạn tên mẫu và lý do lỗi, hạn access token, địa chỉ frontend. Tên và mô tả các mục nghiệp vụ viết lại không còn tên service, tên bảng, mã yêu cầu (FB-xx, VD-xx), đơn vị thuật toán (IoU / F1 / CER / cosine → "độ chồng / độ khớp / tỉ lệ lỗi / độ giống (0–1)"). Giao diện đổi số giây / byte sang ngày giờ / MB.
- **Nhật ký hoạt động** (trước là "Nhật ký audit") — **đã thay bằng trang "Lịch sử request" ở mục 3.56**. Mỗi loại sự kiện có tên tiếng Việt và nhóm (Tài khoản, Người thuê, Dự án, Tiền…); dòng có tóm tắt (tên dự án, số tiền, cài đặt → giá trị mới); chi tiết hiện các trường đã đặt tên (người dùng theo tên, dự án thành link, tiền, ngày giờ). Lọc theo loại hoạt động, theo người thực hiện bằng username / email; "Xem các việc liên quan" thay cho lọc `correlationId`. Mã sự kiện, service phát, JSON gốc nằm trong "Dữ liệu gốc (dành cho đội kỹ thuật)". Chỉ đổi frontend (`src/lib/audit-events.ts`), API giữ nguyên.
- **Hồ sơ gian lận.** Bằng chứng hiện bằng lời ("trung bình mỗi câu 1,2 giây", "cùng địa chỉ IP"), JSON gốc gập lại. Từ 3.45 kèm từng câu trả lời của bài bị nghi và thẻ thông tin người làm.
- **Thêm thuật ngữ mới vào giao diện admin** thì theo đúng nguyên tắc trên; setting kỹ thuật mới đặt nhóm `Kỹ thuật`.

### 3.29. Ba loại kết quả xử lý event: bỏ qua, việc cần xử lý tay, lỗi kỹ thuật (11/2026)

> **Cập nhật 3.74:** loại 2 không còn dẫn tới trang "Việc cần xử lý tay" của admin (đã bỏ cùng bảng `manual_actions`, event `manual_action.*`, `CanXuLyTayException`). Nay là `CaKyThuatException` → log Error + `ops.technical_alert` → email đội kỹ thuật, mỗi ca một lần; thẻ "Tình trạng hệ thống" và `GET /admin/system-health` cũng bỏ (đội kỹ thuật xem hàng lỗi ở RabbitMQ, log ở Kibana). Phần dưới giữ nguyên làm lịch sử.

> **Cập nhật 3.75:** hai event của cổng link (`click.validated`, `gate.solved`) không còn đi bằng RabbitMQ — consumer Kafka giữ nguyên ngữ nghĩa ba loại kết quả nhưng "lỗi kỹ thuật" thử lại tối đa 5 lần rồi chép sang topic `.dlt` (+ email `ops.technical_alert`), CSDL sập thì dừng đọc chứ không vào hàng lỗi.

**Vấn đề.** Trước đây consumer chỉ có hai kết cục: xử lý xong, hoặc ném lỗi → thử lại 5 lần → DLQ. Nhiều "lỗi" thật ra là **ca nghiệp vụ bình thường** (event đến sau khi dự án đã xoá / đã đổi trạng thái) hoặc **ca cần người** (tiền thưởng không chi được vì ký quỹ đã hoàn) — chúng vẫn quay vòng rồi nằm chung DLQ với lỗi kỹ thuật thật. Mỗi handler lại tự xử một kiểu (có chỗ ghi Warning rồi bỏ qua, có chỗ ném lỗi). Hệ quả: đếm DLQ để báo động thì báo nhầm; bỏ qua thì sót ca tiền kẹt; và 3.27 nói "message vào DLQ để lại log Error" chỉ đúng với message sai hợp đồng — message lỗi khi xử lý bị broker chuyển vào DLQ **không có dòng log nào nói vậy** (chỉ 5 dòng Warning).

**Ba loại** (`Crowd.BuildingBlocks.Persistence.Consumers`, dùng chung mọi service .NET; Python có bản tương đương `app/messaging/thu_lai.py`):

| Loại | Handler làm gì | EventConsumer làm gì | Ai thấy |
|---|---|---|---|
| **1. Bỏ qua** — ca bình thường | `throw new BoQuaEventException(lyDo)` | Quay lui thay đổi, **ack**, log Information. Không thử lại, không DLQ | Không ai cần thấy |
| **2. Cần xử lý tay** — không phải lỗi hệ thống nhưng để lại hậu quả nghiệp vụ | `throw new CanXuLyTayException(new ViecCanXuLyTay { Loai, TieuDe, MoTa, ProjectId?, UserId?, AmountVnd? })` — tiêu đề / mô tả viết bằng lời cho admin | Quay lui thay đổi; trong transaction mới (cùng dấu vết `processed_events` → mỗi event đúng một lần) phát `manual_action.required`, rồi **ack** | **Admin**: mục "Việc cần xử lý tay" trong hàng đợi duyệt (kind `manual`), bấm "Đã xử lý" kèm ghi chú bắt buộc → `manual_action.resolved` (nhật ký ghi ai xử lý) |
| **3. Lỗi kỹ thuật** — lỗi code, sai bất biến, CSDL lỗi kéo dài | ném lỗi bất kỳ khác | Chờ giãn cách **1 s, 3 s, 9 s, 27 s…** (trần `consumers.retry_max_delay`, mặc định 30 s) rồi nack + requeue; lần cuối (header `x-delivery-count` ≥ `x-delivery-limit`) log **Error** "…thất bại N lần — chuyển vào DLQ"; broker chuyển vào DLQ | **Dev**: log Error trên Kibana + email tới `ops.alert_email`. **Admin**: thẻ "Tình trạng hệ thống" ("Có N việc hệ thống không tự xử lý được — đội kỹ thuật đã được báo"), không có nút, không lộ tên hàng đợi |

Message sai hợp đồng vẫn vào DLQ ngay (loại 3, không thử lại vô ích).

**Phân loại các handler hiện có.**
- Loại 1: `video.prepared` cho dự án / mẫu đã xoá; `escrow.rejected` cho dự án không còn chờ ký quỹ hoặc đang chờ ký quỹ lần gửi khác; `escrow.reserved` cho dự án đã qua bước chờ ký quỹ (đã về Nháp, đã huỷ, đã duyệt) hoặc của lần gửi cũ — ledger tự hoàn qua `project.returned_to_draft` (3.71); media: file không còn (đã có từ trước).
- Loại 2: `escrow.reserved` cho dự án đã bị xoá khỏi hệ thống ("Kiểm tra tiền ký quỹ của dự án đã huỷ" — ledger có thể đã giữ tiền; dự án còn tồn tại nhưng đã huỷ thì là loại 1, 3.71); ledger không trả được thưởng bài đạt vì `chua_ky_quy` / `ky_quy_da_dong` / `vuot_so_suat`; tiền lượt vượt link cho dự án không có ký quỹ; cổng thanh toán báo kết quả cho lệnh rút không có trong hệ thống (`khong_co_lenh_rut`). Mã còn lại vẫn là loại 3 — vd `chua_co_dieu_khoan` = `project.published` chưa tới (queue khác), thử lại là đúng.
- Loại 3 (giữ nguyên): `project.graded` cho dự án chưa có đợt thu bài (sai bất biến), gate thiếu đơn giá cổng, quality không lấy được điều khoản dự án đã đóng.
- Thêm ca mới: chọn loại theo câu hỏi "thử lại có ích không?" (không → 1 hoặc 2) và "có hậu quả cần người không?" (có → 2).

**Theo dõi loại 3** (khôi phục phần đã gỡ ở 3.27, nay chỉ còn lỗi thật nên cảnh báo đáng tin): `DlqMonitorWorker` (admin-svc) đọc số message các hàng `.dlq` qua RabbitMQ management API mỗi `ops.dlq_check_interval`; vượt `ops.dlq_alert_threshold` → phát `ops.dlq_alert` → notification-svc gửi email tới `ops.alert_email` (nhắc lại sau `ops.alert_repeat`). `GET /admin/system-health` trả `{ status: ok | co_loi | khong_ro, failedCount, affectedAreas, checkedAt, techTeamNotified }` cho thẻ trên trang Tổng quan. Bốn setting `ops.*` và `consumers.retry_max_delay` nằm ở nhóm Kỹ thuật (mục "Nâng cao").

**Đánh đổi.**
- Giãn cách thử lại chạy **trong** consumer (`Task.Delay` trước khi nack): trong lúc chờ, hàng đợi đó tạm dừng nhận event khác (consumer xử lý tuần tự). Tổng chờ tối đa ≈ 1 + 3 + 9 + 27 + 30 ≈ 70 giây cho một event hỏng — chấp nhận được với khối lượng hiện tại; muốn không chặn thì phải dựng hàng chờ thử lại riêng (TTL + dead-letter quay về), phức tạp hơn nhiều. `consumers.retry_max_delay = 0` trở về thử lại ngay như cũ.
- Loại 2 **không tự làm lại** việc đó: event đã đánh dấu xử lý; admin xử lý ngoài hệ thống (chuyển tay, đối soát) rồi ghi chú. Mô tả nêu rõ cần làm gì.
- Cột mới `approval_requests.project_id` (link "Xem dự án") và `detail` (mô tả việc, không bị ghi chú xử lý ghi đè). Từ 3.33 việc cần xử lý tay nằm ở bảng riêng `manual_actions`, giữ đủ các cột này.
- Persistence nay tham chiếu `Crowd.Contracts` (để phát `manual_action.required`).

### 3.30. Dawid–Skene chạy một lần sau khi chấm, không tính dần lúc thu bài (11/2026)

> **Đã thay bằng mục 3.42**: Dawid–Skene và các chỉ số độ tin cậy bị bỏ hẳn; `ds_at` không còn.

**Vấn đề.** Mục 3.18 đã chuyển sang "chấm **một lần** cả dự án", nhưng lô Dawid–Skene vẫn giữ kiểu tính dần của mô hình theo task cũ (mục 3.7): mỗi `attempt.submitted` đặt `ds_state.dirty_at`, cứ 15 phút lô tính lại dự án có bài mới **trong lúc vẫn đang thu bài**, ghi `ds_skills` rồi xếp tính lại uy tín. Lúc đó chưa có đủ bài của mọi labeler nên độ tin cậy dao động theo ai nộp trước. Ví dụ dự án 10 câu, 6 người (A…F) nộp lần lượt — độ tin cậy DS của B qua từng lô:

| Sau khi nộp | 2 bài (A, B) | 3 bài | 4 bài | 5 bài | 6 bài (đủ) |
|---|---|---|---|---|---|
| DS của B | **0,933** | 0,889 | 0,889 | 0,889 | 0,889 |

Hai người bất đồng ở một câu thì thuật toán không biết ai đúng, nên B được 0,933. Số sai đó đi tiếp: `reputation_dirty` → `reputations` → `reputation.changed` → identity `labeler_stats` — tức **uy tín đổi giữa chừng theo dữ liệu dở dang, bài chưa chấm**, trong khi uy tín đang dùng để lọc `min_reputation` ở dự án khác và xếp hạng. Lô cuối cùng thì đúng, nhưng các giá trị trung gian đã được công bố. Thêm một lỗi: lô DS không bỏ câu bị loại (`samples.excluded_at`) như lúc chấm.

**Quyết định.** DS là **một bước trong chuỗi xử lý của dự án** sau khi chấm, ghi mốc vào chính dòng `project_gradings`:

```
collection_finished → requested_at → graded_at → ds_at → reputation_at
                      (yêu cầu chấm)  (chấm xong)  (DS xong)  (đã xếp tính uy tín)
```

- `attempt.submitted` chỉ còn ghi `pending_attempts` (không đụng DS).
- Worker `viec_cho` chạy theo thứ tự: xét gian lận → chấm lại → **DS** (`graded_at` có, `ds_at` null; `FOR UPDATE SKIP LOCKED` mỗi dự án) → áp dụng chấm (cần `ds_at`) → tính uy tín. Mỗi labeler chỉ tính lại uy tín **một lần** cho mỗi dự án, với đủ cả bằng chứng chấm lẫn `ds_skills` mới.
- DS đọc nhãn qua `StreamLabels`, **bỏ câu bị loại** (`GetProject.excluded_sample_ids`) như lúc chấm. Kết quả của dự án được thay toàn bộ (xoá rồi ghi `project_metrics`, `staple_skills`, `ds_skills`) trong cùng transaction đặt `ds_at`.
- project-svc không trả lời → để `ds_at` null, vòng sau làm lại. Dữ liệu làm thuật toán lỗi → ghi log, **vẫn đặt `ds_at`**: uy tín không bị chặn mãi, chỉ thiếu độ tin cậy DS của dự án đó.
- Admin `POST /quality/admin/dawid-skene/run[?full=true]`: chạy ngay phần còn chờ; `full=true` đặt lại `ds_at = null` cho mọi dự án đã chấm, chưa lưu trữ (dùng sau khi đổi `quality.ds_min_labels`). Dự án đã có `reputation_at` thì bước DS tự xếp labeler bị ảnh hưởng vào `reputation_dirty`.

**Thay đổi CSDL.** Bỏ bảng `ds_state` (và chỉ mục `ix_ds_state_can_tinh`); thêm `project_gradings.ds_at` với chỉ mục riêng phần `WHERE graded_at IS NOT NULL AND ds_at IS NULL`; chỉ mục "chờ áp dụng" thêm điều kiện `ds_at IS NOT NULL`. Lưu trữ dự án không còn bảng `ds_state` để xoá. Bỏ setting `quality.ds_interval` (DS chạy theo nhịp worker `quality.pending_work_interval`, mặc định 5 giây).

**Được gì.**
- Uy tín chỉ đổi khi dự án đã chấm — cùng lúc với bằng chứng câu vàng / đa số.
- Đường nộp bài bớt một lần ghi: trước đây mọi bài nộp vào cùng dự án upsert **cùng một dòng** `ds_state` → các consumer xếp hàng chờ khoá dòng đó và để lại bản ghi chết; nay mỗi bài chỉ một dòng `pending_attempts` riêng.
- Bớt việc nền: không còn lô DS lặp lại trong lúc thu bài, không còn đợt `GetLabelerEvidence` / `reputation.changed` trung gian.
- Uy tín sau khi chấm có sớm hơn (nhịp worker 5 giây thay vì chờ lô tới 15 phút).

**Đánh đổi.** Trong lúc thu bài, tab Chất lượng của chủ dự án chưa có alpha / kappa / STAPLE / DS — hiển thị "Có sau khi dự án đóng thu bài và chấm xong". Alpha giữa chừng vốn cũng dễ gây hiểu nhầm vì phụ thuộc thứ tự nộp.

### 3.31. Bỏ bảng `attempt_history` — lịch sử bài dựng lại từ `attempts` (11/2026)

**Vấn đề.** `attempt_history` ghi một dòng cho mỗi sự kiện của bài (nộp, chấm đạt / trượt, khiếu nại, phân xử — hai sự kiện khiếu nại đã bỏ ở 3.63). Nhưng trên một bài mỗi sự kiện xảy ra **tối đa một lần** (nộp một lần; `GhiKetQua` giao lại không đổi; "mỗi bài chỉ khiếu nại một lần"; phân xử một lần) và mốc thời gian, người làm, ghi chú của nó **đã nằm trên `attempts`**:

| Sự kiện | Cột của `attempts` |
|---|---|
| submitted | `submitted_at`, `labeler_id` |
| accepted / excluded | `graded_at`, `passed` (phân xử không sửa `passed` → luôn là kết quả chấm gốc), ghi chú từ `agreement_percent`, `gold_correct / gold_total` |
| ~~appeal_opened~~ | ~~`appealed_at`, `appeal_message`~~ — cột đã bỏ 12/2026 (3.63) |
| ~~appeal_accepted / rejected~~ | ~~`appeal_state`, `appeal_resolved_at`, `appeal_resolved_by`, `appeal_note`~~ — cột đã bỏ 12/2026 (3.63) |

Bảng riêng chỉ là bản chép lại: mỗi thao tác ghi đôi, có thể lệch với `attempts`, và còn một worker (`HistoryRetentionWorker`) xoá dòng cũ — lịch sử có thể mất trong khi `attempts` vẫn còn đủ.

**Quyết định.** Bỏ bảng; `LichSuBai.Tu(attempt)` (domain) dựng danh sách sự kiện từ các cột trên. API `GET /annotations/attempts/{id}/history` giữ nguyên dạng trả về. Nhật ký đầy đủ, chỉ ghi thêm, vẫn có ở `admin_db.audit_events`.

**Thay đổi CSDL.** Migration `BoAttemptHistory` (DROP TABLE `attempt_history`). Bỏ `HistoryRetentionWorker` và hai setting `annotation.history_retention`, `annotation.history_cleanup_interval` (catalog còn 192 khoá).

**Đánh đổi.** Nếu sau này cho chấm lại **nhiều lần** trên một bài thì `attempts` chỉ giữ lần cuối — khi đó mới cần lại bảng sự kiện. `sample_results` vẫn giữ bảng riêng: đó là bộ nhớ đệm theo **từng mẫu**, ghi / xoá lẻ từng dòng; gộp vào một cột jsonb của `projects` sẽ phải ghi lại cả khối mỗi lần một mẫu đổi và làm đổi `xmin` của dự án (chủ dự án gặp 409 vô cớ).

### 3.32. Bỏ bản sao dữ liệu chéo: chủ dữ liệu mở view, bên đọc nạp thẳng vào bộ nhớ (11/2026)

**Vấn đề.** Sau 3.21–3.31 vẫn còn năm cụm bảng bản sao cập nhật bằng event:

| Bản sao | Cập nhật bằng | Ai dùng |
|---|---|---|
| gate: `gate_projects`, `gate_samples`, `gate_gold_items`, `gate_budgets`, `gate_links` | `project.published / paused / resumed / completed / cancelled`, gRPC `GateData`, `gate.budget_changed`, `link.activated / disabled` | nạp bộ nhớ `GateCatalog` của gate |
| `settings_replica` ở 7 service C# + quality; gateway, media nghe queue tạm | `setting.changed`, `settings.snapshot`, `settings.snapshot_requested` | mọi service |
| `notification.contacts` | `user.registered` | gửi email, thông báo toàn hệ thống |
| `identity.labeler_stats.reputation` | `reputation.changed` | tính cấp, tra cứu cho project |
| `ledger.referrals` | `referral.registered` | chi hoa hồng giới thiệu |

Mỗi cụm kéo theo consumer, chống event lộn thứ tự (`sequence`, `version`, mốc thời gian), cơ chế xin phát lại, và có thể lệch nguồn (`contacts` chỉ cập nhật lúc đăng ký — đổi email / vai trò không theo). Nhận xét then chốt: ở gate, request **không đọc bảng bản sao** — chỉ đọc bộ nhớ; bảng chỉ là nguồn để nạp lại bộ nhớ. Các chỗ còn lại đều là việc nền.

**Quyết định (người dùng chốt: ưu tiên tối giản, chấp nhận đọc chéo DB).**

- Service **chủ** tạo **view** (luật lọc nằm ở chủ) và role `<bên đọc>_reader` chỉ `SELECT` được view đó. Migration tạo role `NOLOGIN` + `GRANT`; lúc khởi động service chủ bật `LOGIN` và đặt mật khẩu từ cấu hình `ReadAccess:Readers:{role}` (`ReaderRoles`; quality: `QUALITY_READ_ACCESS_READERS`). Mật khẩu không nằm trong repo: `deploy/tao_env.py` sinh `DB_READER_*_PASSWORD`.
- Bên đọc nối thẳng DB của chủ bằng role đó (`ConnectionStrings:*Read`), không qua gRPC. Đọc bảng thật → `permission denied`.
- Đọc nhiều (gate, setting): nạp vào **bộ nhớ**, **warm-up** trước khi nhận việc (hosted service chạy trước Kestrel), đọc lại định kỳ. Việc nền (notification, identity, ledger): truy vấn view lúc cần, không cache.

| View | DB chủ | Role | Bên đọc | Thay cho |
|---|---|---|---|---|
| `v_gate_projects`, `v_gate_samples`, `v_gate_gold` | project_db | `gate_reader` | gate (bộ nhớ) | 3 bảng bản sao + gRPC `GateData` + consumer `project.*` của gate |
| `v_gate_budgets` | ledger_db | `gate_reader` | gate (bộ nhớ) | `gate_budgets` + event `gate.budget_changed` + cột `gate_budget_sequence`. Từ 3.54 trả `cap_vnd` (trần) + `spent_vnd` (đã chi) thay `remaining_vnd` |
| `v_gate_links` | link_db | `gate_reader` | gate (bộ nhớ) | `gate_links` + consumer `link.activated / disabled` |
| `v_settings` | admin_db | `settings_reader` | mọi service, gateway, quality, media (bộ nhớ) | `settings_replica` × 8 + `settings.snapshot(_requested)` + `SnapshotWorker` + queue tạm |
| `v_contacts` | identity_db | `notification_reader` | notification (lúc gửi) | `contacts` + consumer `user.registered` |
| `v_reputations` | quality_db | `identity_reader` | identity (lúc tính cấp / tra cứu) | `labeler_stats.reputation`, `reputation_at` |
| `v_referrals` | link_db | `ledger_reader` | ledger (lúc chi hoa hồng) | `ledger.referrals` + consumer `referral.registered` |
| `v_user_status` | identity_db | `payment_reader` | payment (mỗi trang màn chi tiền của admin) | không có bản sao — trước đó chưa hiện trạng thái khoá (3.67) |

**Gate.** `GateCatalog` đọc danh sách dự án + ngân sách + link mỗi `gate.cache_refresh_interval` (mặc định 60 → **5 giây**); mẫu + câu vàng mỗi dự án đọc **một lần** (không đổi sau publish). Dự án rời view (huỷ / hoàn thành) → bỏ khỏi bộ nhớ. Warm-up hai lớp: `CatalogWarmup` chạy trước Kestrel, và middleware trả 503 (`Retry-After`) nếu request tới khi bộ nhớ chưa nạp. Thêm `/health/live`, `/health/ready` (503 khi đang warm-up hoặc — từ 3.54 — dữ liệu cũ quá `gate.catalog_max_age`; readinessProbe của K8s), `/internal/catalog` (khoá nội bộ, tóm tắt không có đáp án vàng). Bỏ setting `gate.content_load_interval`. Đang dự án `Grading` vẫn lên cổng như trước (view giữ đúng hành vi cũ).

**Setting.** `SettingsWarmup` chặn khởi động tới khi đọc được `v_settings` — không chạy bằng giá trị khởi tạo có thể sai (phí, ngưỡng); `SettingsReloadWorker` đọc lại mỗi `settings.reload_interval`. Bỏ setting `settings.snapshot_interval` (catalog còn **190 khoá**). `setting.changed` vẫn phát (nhật ký audit).

**Identity.** `reputation.changed` vẫn nghe nhưng chỉ xếp labeler vào hàng chờ tính lại cấp. Tra cứu người dùng (project / ledger / link gọi): quality không trả lời → uy tín rỗng — điều kiện "uy tín tối thiểu" của dự án vẫn **từ chối**, tra cứu khác vẫn chạy. Worker tính cấp: quality lỗi → rollback, vòng sau.

**Ledger.** Chi hoa hồng đọc `v_referrals` — chỉ quan hệ `active` (duyệt nghi gian lận là luật của link). DB link lỗi → cả lượt rollback và thử lại, không trả thiếu hoa hồng im lặng.

**Còn giữ** (không phải bản sao thuần — người dùng chốt giữ): `ledger.project_escrows` (điều khoản tiền chốt lúc ký quỹ, ghi một lần, không bao giờ lệch vì dự án rời Draft là khoá các trường này; `v_gate_budgets` tính trên chính các cột đó), `admin.approval_requests` (bỏ cả tính năng ở mục 3.33), `audit_events` / `stats_daily` (nhật ký, thống kê), hoá đơn (ảnh chụp pháp lý — đã bỏ ở mục 3.72), `quality.project_reports` (ảnh chụp trước khi dọn).

**Thay đổi CSDL.** Migration project `ViewChoCongLink`; ledger `ViewNganSachCong`, `BoBanSaoGioiThieu`; link `ViewLinkChoCong`, `ViewGioiThieuChoLedger`; gate `BoBanSaoCongLink`; admin `ViewSettingChoServiceKhac`; identity `ViewLienHeVaBoUyTinSaoChep`; notification `BoBanSaoLienHe`; `BoBanSaoSetting` ở 7 service C#; quality `002_bo_settings_replica.sql`, `003_view_cho_service_khac.sql`. Bỏ event `gate.budget_changed`, `settings.snapshot`, `settings.snapshot_requested`; bỏ `contracts/grpc/project/v1/gate_data.proto`.

**Đánh đổi.**

- Nới cô lập credential của 3.1 có kiểm soát: bên đọc chỉ thấy đúng view, không thấy bảng. Hợp đồng giữa service chuyển một phần từ event sang **view** — chủ đổi bảng thì sửa view của mình; đổi cột của view là đổi hợp đồng.
- Khởi động phụ thuộc DB chủ: admin_db chưa sẵn sàng thì service chưa nhận việc (warm-up chờ); gate mới khởi động cần project / ledger / link DB. Đang chạy thì gate vẫn phục vụ từ bộ nhớ khi DB chủ tắt (e2e: tắt `db-project`, gate vẫn trả lời).
- Độ trễ: đổi setting, tạm dừng dự án, khoá link, hết ngân sách có hiệu lực sau tối đa một chu kỳ (5 giây) thay vì gần như tức thì qua event. Ledger vẫn là bên chặn cuối khi chi tiền cổng.
- Tải đọc nhỏ: mỗi instance đọc `v_settings` (190 dòng; 187 sau 3.34) mỗi 5 giây; mỗi gate đọc danh sách dự án / link / ngân sách mỗi 5 giây.

### 3.33. Bỏ hàng đợi duyệt chung — mỗi loại đơn duyệt ở trang riêng (11/2026)

**Vấn đề.** `admin.approval_requests` là read model gom đơn chờ duyệt của 8 luồng (KYB, xác minh danh tính, dự án, rút tiền, khiếu nại bài làm, link bị báo cáo, giới thiệu nghi lạm dụng, việc cần xử lý tay) từ ~20 loại event mở / đóng đơn. Để giữ nó đúng phải xử lý event lộn thứ tự (`last_event_at`), đơn "đóng trước khi mở", dự án "chờ ký quỹ → chờ duyệt"... — trong khi admin đã có **trang duyệt riêng** cho từng loại, đọc thẳng API của service chủ. Người dùng chốt: chi phí lớn cho một tính năng không quan trọng.

**Quyết định.**

| | Làm gì |
|---|---|
| Bỏ | bảng `approval_requests`, `HangDoiDuyet` (phân loại event), `GET /admin/approvals`, `GET /admin/approvals/summary`; FE: trang `/admin/duyet`, thẻ đếm "Chờ duyệt" ở trang tổng quan |
| ~~Giữ (bảng riêng)~~ **đã bỏ ở 3.74** | **Việc cần xử lý tay** (3.29) — KHÔNG phải bản sao mà là dữ liệu riêng của admin dựng từ `manual_action.required` (thường liên quan tiền): bảng `manual_actions` (`action_id` PK, `kind`, `title`, `detail`, `project_id`, `user_id`, `amount_vnd`, `status` pending/resolved, `note`, `opened_at`, `resolved_at`, `resolved_by`). API `GET /admin/manual-actions?status=pending|resolved|all`, `POST /admin/manual-actions/{actionId}/resolve { note }`. FE: trang `/admin/viec-tay` |
| Thay | Trang tổng quan admin: khối "Việc cần duyệt" gồm lối tắt tới từng trang duyệt (không con số — đếm thì phải gọi API của 6 service) |

Các event mở / đóng đơn (`business.kyb_submitted`, `withdrawal.review_requested`, `referral.flagged`...; `link.review_requested` đã bỏ ở 3.64) vẫn phát — notification và nhật ký audit vẫn dùng.

**Thay đổi CSDL.** Migration admin `BoHangDoiDuyetChung` (DROP `approval_requests`, CREATE `manual_actions`).

**Đánh đổi.** Admin không còn một màn hình "mọi thứ đang chờ" và không thấy tổng số đơn chờ trên trang tổng quan — phải mở từng trang. Bù lại bỏ được một read model dễ lệch và toàn bộ logic dựng nó.

### 3.34. Câu hỏi của mẫu thay hướng dẫn Markdown của dự án (11/2026)

**Vấn đề.** Mẫu (= một câu trong bài) chỉ có nội dung: ảnh, âm thanh, video, văn bản không có chỗ ghi *hỏi gì*. Labeler phải tự hiểu từ hướng dẫn Markdown của dự án (`projects.guideline`: markdown + ví dụ đúng / sai). Chỉ mẫu dạng cặp / danh sách có `content.prompt` tuỳ chọn. Trong khi đó frontend đã có hướng dẫn kiểu game (màn luyện tập từng loại công cụ + tour trang làm bài), nên hướng dẫn Markdown vừa trùng vừa hay bị bỏ qua.

**Quyết định (người dùng chọn "chung + ghi đè").**

| | Làm gì |
|---|---|
| Câu hỏi chung | `label_schema.question` (1–1000 ký tự, cắt khoảng trắng) — **bắt buộc trước khi publish** (`readiness.missing` có `chua_co_cau_hoi`, thay `chua_co_huong_dan`). Nằm trong tập nhãn nên đi cùng mọi nơi đã có tập nhãn (bài làm, test đầu vào, mẫu bài toán của admin, view `v_gate_projects`) |
| Dòng nhắc công cụ | `label_schema.tools[].hint` (tuỳ chọn, ≤ 300 ký tự) — hiện dưới tên công cụ |
| Câu hỏi riêng | `samples.question` (nullable, ≤ 1000) — chủ dự án điền khi thêm mẫu (`"question"` trong dòng JSON, mọi loại dữ liệu) hoặc sửa từng mẫu `PUT /projects/{id}/samples/{sampleId}/question` (chỉ khi `draft`; rỗng = bỏ). Đoạn cắt từ file dài kế thừa câu của file gốc. **Không** chép câu chung vào từng mẫu — NULL nghĩa là dùng câu chung |
| Câu hiển thị | `Sample.CauHoiHienThi(tapNhan)` = câu riêng, không có thì câu chung. Trả sẵn trong `questions[].question` (bài làm, test đầu vào), `sampleQuestion` (nhãn, kết quả gộp); view `v_gate_samples` thêm cột `question = COALESCE(s.question, label_schema->>'question')` cho gate |
| Bỏ | `projects.guideline`, nhóm `guideline` của `PATCH /projects/{id}`, domain `Guideline`, 3 setting `guideline.*` (catalog còn 187 khoá), `workspace_templates.guideline_markdown`, `content.prompt` của mẫu cặp / danh sách (chuyển thành `samples.question`) |

**Chống trùng mẫu** tính theo *(nội dung, câu hỏi riêng)*: cùng một ảnh hỏi hai câu khác nhau là hai mẫu (hỏi đáp về ảnh); cùng ảnh cùng câu (hoặc cùng dùng câu chung) vẫn là trùng. Chỉ mục `ux_samples_project_sha256_question (project_id, sha256, question) NULLS NOT DISTINCT WHERE sha256 IS NOT NULL` thay `ux_samples_project_sha256` (Postgres 16 cho phép trên bảng phân vùng vì có cột phân vùng). Sửa câu riêng trùng với mẫu khác → `409 noi_dung_trung`.

**Đã có câu vàng** vẫn sửa được câu hỏi chung / dòng nhắc (so tập nhãn sau khi bỏ `question` và `hint`); đổi công cụ / lớp thì vẫn `409 da_co_cau_hoi_vang` như trước.

**Hướng dẫn cho người tạo dự án (frontend, người dùng chọn "tour + ⓘ + xem trước").** Tour làm nổi từng vùng ở tab Cấu hình (tự mở lần đầu, nút "Xem lại hướng dẫn"; trạng thái nhớ trên trình duyệt như tour của labeler); biểu tượng ⓘ cạnh mỗi thông số giải thích *tác dụng với dự án* và *labeler thấy ở đâu*; nút "Xem như labeler" dựng thẻ dự án ở chợ + một câu trong bài (câu ví dụ, gán thử được) từ cấu hình đang soạn. Màn luyện tập của labeler thêm bước "đọc câu hỏi"; tour trang làm bài thay điểm dừng "Hướng dẫn của dự án" bằng "Câu hỏi của câu". *(11/2026: bỏ màn luyện tập — labeler chỉ còn tour trang làm bài, tự mở lần đầu, nút "Xem lại hướng dẫn" mở lại.)*

**Thay đổi CSDL.** Migration project `CauHoiThayHuongDan` (DROP `projects.guideline`; ADD `samples.question`; đổi chỉ mục chống trùng; `CREATE OR REPLACE VIEW v_gate_samples` thêm cột `question` ở cuối). Migration admin `BoHuongDanMauBaiToan` (DROP `workspace_templates.guideline_markdown`). Dữ liệu seed: tập nhãn của mọi dự án / mẫu bài toán seed có `question`; mẫu cặp seed chuyển `prompt` sang `question` — demo phải seed lại (`down -v`).

**Đánh đổi.** Mất chỗ viết luật dài và ví dụ đúng / sai theo dự án: luật ngắn đưa vào câu hỏi / dòng nhắc, cách dùng công cụ do tour trang làm bài giới thiệu (màn luyện tập đã bỏ 11/2026). Đổi câu hỏi chỉ được khi còn nháp (như tập nhãn) — trước đây hướng dẫn sửa được cả khi tạm dừng.

### 3.35. Câu hỏi theo từng công cụ thay câu hỏi chung (11/2026)

**Vấn đề.** Sau 3.34 tập nhãn có MỘT câu hỏi chung (`label_schema.question`, bắt buộc) và mỗi công cụ một dòng nhắc tuỳ chọn (`tools[].hint`). Dự án nhiều công cụ (vd cảm xúc + bôi đen thực thể) phải nhồi mọi yêu cầu vào một câu chung ("Câu này cảm xúc gì, và có tên người, địa điểm nào?"), còn công cụ cụ thể thì labeler phải tự đoán phần nào của câu chung ứng với nó; dòng nhắc lại tuỳ chọn nên hay bị bỏ trống.

**Quyết định (người dùng chọn).** Bỏ câu hỏi chung; dòng nhắc của công cụ trở thành **câu hỏi của công cụ** và **bắt buộc**.

| | Làm gì |
|---|---|
| Câu hỏi công cụ | `label_schema.tools[].question` (≤ 300 ký tự, cắt khoảng trắng; toàn khoảng trắng = chưa có) — thay `tools[].hint`. Hiện ngay trên công cụ |
| Kiểm ở đâu | Lưu nháp tập nhãn còn công cụ thiếu câu hỏi **được** (soạn dần trên frontend); **chặn publish**: `readiness.missing` có `chua_co_cau_hoi`, tên công cụ thiếu ở `readiness.toolsMissingQuestion` (`LabelSchema.CongCuThieuCauHoi()`) |
| Bỏ | `label_schema.question` (câu hỏi chung) và `tools[].hint` — JSON Schema `additionalProperties: false` nên gửi lên là `400 tap_nhan_sai_dinh_dang`; `Sample.CauHoiHienThi` (không còn gì để gộp) |
| Câu riêng của mẫu | `samples.question` **giữ**, đổi vai: ngữ cảnh / câu hỏi tuỳ chọn hiện ở đầu câu (câu hỏi gốc của cặp trả lời LLM, câu hỏi về từng ảnh), **không** thay câu hỏi công cụ. API trả thẳng cột này (`questions[].question`, `sampleQuestion`), không còn gộp với câu chung. Chống trùng theo (nội dung, câu riêng) giữ nguyên |
| Gate | Migration project `ViewGateBoCauHoiChung`: `v_gate_samples.question = s.question` (bỏ `COALESCE` với `label_schema->>'question'`, giữ tên / thứ tự cột nên `CREATE OR REPLACE`, grant còn nguyên). Câu hỏi công cụ đi cùng tập nhãn trong `v_gate_projects` |
| Câu vàng | Đã có câu vàng vẫn sửa được câu hỏi công cụ (so tập nhãn sau khi bỏ `tools[].question`); đổi công cụ / lớp vẫn `409 da_co_cau_hoi_vang` |

**Dữ liệu seed.** Mọi tập nhãn seed (dự án + 4 mẫu bài toán của admin) chuyển câu chung / dòng nhắc thành câu hỏi của từng công cụ; test seed kiểm mọi công cụ đều có câu hỏi. Tập nhãn cũ trong DB mang `question` / `hint` không còn đọc được — demo phải seed lại (`down -v`).

**Đánh đổi.** Dự án một công cụ thì như cũ (câu chung = câu của công cụ đó). Dự án nhiều công cụ phải viết nhiều câu hơn, đổi lại labeler biết rõ từng công cụ để làm gì. Mất chỗ viết một câu bao quát cả mẫu — nếu cần thì dùng ngữ cảnh riêng của mẫu.

### 3.36. Người thuê xoá dự án đã kết thúc = ẩn với chủ dự án (11/2026)

**Vấn đề.** `DELETE /projects/{id}` chỉ cho dự án nháp (hoặc huỷ khi chưa từng publish). Dự án đã hoàn thành nằm mãi trong "Dự án của tôi", người thuê không dọn được. Nhưng xoá hẳn thì không được: dự án đã publish có ký quỹ, tiền công đã trả, hoá đơn VAT, bài làm / nhãn / khiếu nại và uy tín của labeler — dữ liệu của nhiều bên, xoá dòng `projects` (CASCADE) làm mất gốc đối soát.

**Quyết định (người dùng chọn).** Phía người thuê vẫn là "Xoá dự án" như dự án nháp; bản chất chỉ **ẩn với chủ dự án**.

| | Làm gì |
|---|---|
| Cột mới | `projects.hidden_by_owner_at` (migration `AnDuAnVoiChu`); null = chưa ẩn |
| `DELETE /projects/{id}` | Một API, người thuê nhận **204** như nhau: `LabelingProject.XoaHanDuoc()` (Nháp / huỷ chưa từng ký quỹ, publish) → xoá hẳn như cũ; dự án **đã kết thúc** (Hoàn thành / Đã huỷ sau publish) → `AnVoiChu(luc)` ghi `hidden_by_owner_at`, không đụng dữ liệu nào. Chưa kết thúc (chờ ký quỹ / chờ duyệt / đang chạy / tạm dừng / đang chấm) → `409 khong_the_xoa_du_an` "hãy huỷ hoặc kết thúc trước". Xoá lần 2 → 404 |
| Ai còn thấy | Một predicate `ProjectAccessService.XemDuoc` (dùng cho cả danh sách lẫn mở theo id) thêm điều kiện: dự án đã ẩn **không** hiện với chính chủ dự án — danh sách bỏ, mở / thao tác theo id → 404. Labeler / reviewer của dự án vẫn thấy (lịch sử bài làm của họ); admin thấy hết, `ProjectResponse.hiddenByOwnerAt` chỉ trả cho admin |
| Giữ nguyên | Ký quỹ, sổ cái (bảng tổng hợp chi tiêu giữ nguyên số liệu), bài làm, nhãn, uy tín; dọn dữ liệu vận hành và xoá file sau khi đóng vẫn theo mục 3.14 (L10) |
| Frontend | Nút xoá ở danh sách và tab Tổng quan cho dự án Nháp, Hoàn thành, Đã huỷ. Dự án đã kết thúc: hộp thoại "Xoá dự án?" — "bị xoá khỏi tài khoản của bạn và không mở lại được; lịch sử thanh toán vẫn được giữ". Trang admin hiện nhãn "Người thuê đã xoá khỏi tài khoản — dữ liệu vẫn giữ" |

**Đánh đổi.** Không có "khôi phục" phía người thuê (muốn mở lại phải nhờ admin đặt `hidden_by_owner_at = null`). Các API ngoài project-svc nhận `projectId` (vd thống kê chất lượng hỏi chủ dự án qua gRPC) vẫn trả cho chủ dự án nếu họ còn giữ id — giao diện không còn đường dẫn tới, nên chấp nhận.

### 3.37. Ảnh / video: watermark nổi + video phát HLS theo đoạn mẫu; âm thanh giữ watermark chìm (11/2026)

> **Đã bỏ (12/2026, C23) — thay bằng mục 3.73.** Không còn chữ nổi do server vẽ, không còn HLS / cắt đoạn, không còn watermark chìm âm thanh; truy vết nay bằng "mã người xem" do frontend vẽ. Phần dưới là **mô tả cũ**.

**Vấn đề.** Video (3.17) chép **nguyên file cho từng người xem** (cắt bản chuẩn → nhúng 2 khung → ghép lại): 1000 người xem một video 1 giờ (~1,8 GB) là 1,8 TB ghi đĩa, bộ đệm 5 GB chỉ chứa 2 bản nên tạo / xoá liên tục. Watermark chìm chỉ ở khung đầu + cuối nên cắt 2 khung là mất, quay màn hình phần giữa không có gì; người làm mẫu 2 phút vẫn nhận bản cả video.

**Quyết định (người dùng chọn).**

| Loại | Watermark | Phát |
|---|---|---|
| Ảnh | **Chữ nổi** mờ góc dưới phải: `nguồn: <userId người xem, hoặc mã phiên khách> - <tên người thuê> - <domain của trang>` | Vẽ mỗi lần phát (vài ms, `chu_noi.py`) |
| Video | Chữ nổi như ảnh. Phần giữa in chữ **dùng chung** `nguồn: <người thuê> - <domain>`; mảnh đầu + mảnh cuối của **đoạn mẫu** in chữ **của người xem**; frontend vẽ thêm chữ của người xem đè lên trình phát (quay màn hình vẫn thấy) | **HLS theo đoạn mẫu** (`hls.py`) — mỗi người chỉ tải đúng đoạn của mẫu |
| Âm thanh | **Giữ watermark chìm** mang mã người nghe ở đoạn đầu + đoạn cuối (3.17) | Như cũ (FLAC, bộ đệm đĩa) |

Admin không còn giải mã ảnh / video (đọc mã trên hình); `POST /media/admin/watermark/decode` chỉ nhận âm thanh. Bỏ setting `media.watermark_strength` (chỉ ảnh / video dùng); `media.watermark_enabled` vẫn bật / tắt cả ba loại.

```
 nạp video ─► project SampleIngestor: cắt đoạn mẫu (segmentSeconds) ─► samples.ingested v2 {samples, watermarkText}
                (watermarkText = "nguồn: <người thuê> - <domain>", tên người thuê hỏi identity qua gRPC)
          ─► media ban_chuan.py: mỗi FILE một việc (queue media-svc.chuan-hoa), MỖI ĐOẠN MẪU [a, b]:
                ffmpeg -ss a -t (b-a) … overlay chữ dùng chung CHỈ phần giữa, -f segment tại các mốc
                     [0,2] [2,8] [8,14] … [dai-2, dai]   (mảnh đầu / cuối 2 s để SẠCH, mảnh giữa 6 s có chữ)
                ghi MinIO <projectId>/_wm/hls-v1/<file>/<a ms>-<b ms>/c00000.ts… + index.json  ─► video.prepared

 mở bài ─► project / gate: fileUrl = {gateway}/media/v/{token}/index.m3u8, token thêm wt / ws / a / b (tuỳ chọn)
          + AttemptQuestion.watermarkText (frontend vẽ đè)
 trình duyệt (hls.js; Safari phát gốc) ─► media:
     index.m3u8        token còn hạn → danh sách VOD: p/dau.ts, c/00001.ts … c/0000n.ts, p/cuoi.ts (#EXT-X-DISCONTINUITY quanh mảnh riêng)
     c/{so}.ts         mảnh giữa dùng chung — stream thẳng từ MinIO qua media-svc (M3 giữ nguyên: client không thấy MinIO)
     p/dau|cuoi|ca.ts  mảnh sạch (đệm đĩa, dùng chung) + chữ của người xem → PyAV mã hoá lại TRONG tiến trình, giữ mốc
                       thời gian, âm thanh chép nguyên gói; đệm đĩa theo (mảnh, chữ)
```

| # | Quyết định | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| H1 | Watermark ảnh / video | Chữ **nổi** thay watermark chìm | Truy vết bằng mắt, không cần API giải mã; quay / chụp màn hình vẫn mang chữ. Đánh đổi: che / cắt chữ là mất (để lại dấu vết thấy rõ); chữ đè một góc nhỏ của mẫu — người thuê vẫn nhận bản gốc nên dữ liệu giao không bị ảnh hưởng |
| H2 | Phát video | **HLS VOD theo đoạn mẫu**, mảnh giữa dùng chung | 1000 người xem cùng đoạn: 1000 × 2 mảnh riêng (~vài trăm KB) thay vì 1000 bản cả file. Mẫu 2 phút chỉ tải ~22 mảnh của đúng đoạn đó. Mốc 0 của danh sách phát = đầu mẫu (frontend nhận ra `.m3u8` thì không cộng `segmentStart`) |
| H3 | Chữ người xem trên video | Mảnh đầu + cuối (2 s) **in vào file** + lớp chữ frontend đè suốt video | Lấy thẳng file qua công cụ trình duyệt → mảnh đầu / cuối mang mã người xem; quay màn hình → lớp frontend mang mã. Phần giữa file chỉ có người thuê + domain. Đánh đổi: cắt bỏ 2 mảnh đầu / cuối của file tải lậu thì phần còn lại không có mã người xem |
| H4 | Mã hoá mảnh riêng | **PyAV** (libav trong tiến trình, bánh xe có sẵn FFmpeg + libx264) | Không khởi động tiến trình ffmpeg mỗi lần; mảnh 2 s 720p (50 khung) ~0,5–0,9 s, làm một lần cho mỗi (người, mẫu) rồi đệm đĩa. Mảnh riêng mã hoá khác lần với mảnh chung → `#EXT-X-DISCONTINUITY` để trình phát khởi tạo lại bộ giải mã |
| H5 | Hạn link | Danh sách phát cần token còn hạn (`storage.view_link_ttl`); mảnh `c/`, `p/` tải thêm được `MEDIA_HLS_GRACE_SECONDS` (6 giờ) sau hạn | Labeler tạm dừng rồi xem tiếp không lỗi giữa chừng; link mới vẫn phải lấy qua API có kiểm quyền |
| H6 | Nội dung chữ | C# dựng (`ChuWatermark`, domain = host của `identity.frontend_url`); media-svc chỉ vẽ chữ nhận trong token / event | Một chỗ định dạng. Tên người thuê: project hỏi identity qua gRPC `IdentityData` (trường mới `company_name`) và giữ RAM 10 phút; gate hỏi lúc nạp bộ nhớ (không trên đường nóng). identity không trả lời → chữ bỏ phần người thuê, không chặn việc xem |
| H7 | Font | DejaVu Sans (`fonts-dejavu-core` trong image), Arial trên Windows dev; `MEDIA_FONT_PATH` ghi đè | Cần đủ dấu tiếng Việt; `cv2.putText` không vẽ được Unicode nên dùng Pillow, tính lớp chữ một lần rồi trộn numpy cho mọi khung |

**Video nạp trước bản này** (chưa có HLS): lần mở đầu tiên media cắt tại chỗ đoạn đó (`hls.dam_bao_doan`, chữ dùng chung lấy từ token `ws`). Dữ liệu demo là seed nên reseed là đủ.

### 3.38. Không giới hạn người làm, giấu số người làm, suất thưởng theo độ giống đa số; sở thích chọn lúc đăng ký (11/2026)

Kế hoạch đầy đủ (gồm phần feed và gợi ý làm sau): [ke-hoach-cho-du-an-va-goi-y.md](ke-hoach-cho-du-an-va-goi-y.md). Mục này ghi phần **đã làm**: giai đoạn 1 và 2.1 của kế hoạch.

**Vấn đề.**
- Labeler thấy "còn x / y chỗ, z đã nộp" nên thấy đông người là bỏ, không cố nữa.
- Trần người làm (`slots × project.participant_multiplier`) cắt bớt người làm, nhưng chính trần này lại làm đa số kém chắc.
- Đủ trần thì dự án tự đóng thu bài, và suất thưởng trao cho **bài đạt nộp sớm nhất** — khuyến khích làm nhanh, ẩu.

**Quyết định (người dùng chốt theo khuyến nghị).**

| # | Câu hỏi | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| U1 | Trần người làm | **Không giới hạn.** Bỏ cột `project_collections.max_participants`, setting `project.participant_multiplier`, lý do đóng `du_suat`, điều kiện "còn chỗ" khi bắt đầu bài và ở chợ. Thu bài chỉ đóng khi **hết hạn chót** hoặc **người thuê kết thúc sớm** | Càng nhiều người làm thì đa số càng chắc. Ký quỹ vẫn = suất × (thưởng + phí), người làm thêm không tốn thêm tiền |
| U2 | Ai nhận suất thưởng | **R2:** n bài ĐẠT có `agreement_percent` **cao nhất**; bằng nhau thì bài nộp sớm hơn (`cham.chon_duoc_thuong`). "Lấp suất trống" giữ nguyên thứ tự này | Mọi bài đều chấm cùng lúc khi đóng thu bài nên "nộp sớm" không giúp gì cho người thuê. Người đến muộn vẫn có cơ hội nếu làm tốt hơn. Luật cũ khi số người bị giấu thì người đến muộn làm không công mà không biết |
| U3 | Hạn chót | **Bắt buộc** (đã bắt buộc từ trước), thêm trần **`project.max_duration_days`** (mặc định 30, 0 = không giới hạn). Kiểm lúc đặt giá (`han_chot_qua_xa` 400) và lại lúc publish (checklist `han_chot_qua_xa`) | Không giới hạn người làm thì hạn chót là điều kiện đóng duy nhất ngoài kết thúc sớm, không có trần thì dự án treo mãi |
| U4 | Labeler thấy gì | **Số suất thưởng, tiền thưởng, hạn chót.** `GET /tasks/projects/{id}/slots` bỏ `maxParticipants`, `inProgress`, `submitted`, `available`. Trang chợ bỏ dòng "Chỗ làm bài", bỏ nút "Đã đủ người làm" | Người thuê vẫn xem đủ số liệu qua `GET /tasks/projects/{id}/progress`; `estimatedCompletionAt` giờ là hạn chót (đã đóng thì là lúc đóng). Thanh tiến độ ở tab Tổng quan đổi sang "% thời gian thu bài đã trôi" |
| U5 | Sở thích labeler | **Chọn MỘT LẦN lúc đăng ký** (`RegisterRequest.skills`: tối đa 5 lĩnh vực, 3 ngôn ngữ, loại dữ liệu tuỳ ý; chỉ khi có vai trò labeler). Bỏ `PUT /me/skills`, bỏ `skills` khỏi `GET /me/profile`, bỏ mục "Hồ sơ kỹ năng" ở frontend | Gợi ý sẽ học từ hành vi (kế hoạch giai đoạn 2–3). Cột `users.skill_*` chỉ ghi lúc đăng ký và vẫn dùng cho gợi ý hiện tại (`GoiYService`) tới khi có `reco-svc` |
| U6 | Danh mục thẻ khi chưa đăng nhập | `GET /tags` **công khai** (`[AllowAnonymous]`, route gateway bỏ `AuthenticationOptions`) | Ô chọn sở thích ở trang đăng ký cần danh mục; danh mục không chứa dữ liệu người dùng |

**Thay đổi CSDL / hợp đồng.**
- Migration project `BoTranNguoiLam` (xoá cột `max_participants`). Dữ liệu chỉ là seed nên xoá DB rồi seed lại; dự án seed đã chấm có lý do đóng `ket_thuc_som` (hạn chót của seed còn ở tương lai).
- `project.collection_finished.Reason` chỉ còn `het_han | ket_thuc_som`. Payload không đổi nên không tăng version.
- `SubmitAttemptResponse.collectionFinished` luôn `false`, giữ trường cho client cũ.
- Setting: bỏ `project.participant_multiplier`, thêm `project.max_duration_days`. `catalog.json` sinh lại; admin tự xoá khoá không còn trong catalog.
- Câu chữ thông báo đổi theo luật mới: "Bài làm đạt nhưng chưa lọt vào suất thưởng", "… bài giống đa số nhất được trả thưởng".

**E2E.** Các bộ viết trước 3.38 theo kịch bản "số bài nộp = số suất thì đóng thu bài". `tro_giup.py` bọc `requests.post` để **mô phỏng** kịch bản đó: nhớ token chủ dự án lúc publish; nộp bài xong mà số bài đã nộp ≥ số suất thì chủ dự án gọi `POST /projects/{id}/finish` (API thật, server không có đường tắt nào). Bộ kiểm hành vi mới gọi `khong_tu_dong(pid)`. Hạn chót mặc định của E2E là `HAN_CHOT` (hôm nay + 20 ngày).

[e2e_suat_thuong.py](../tests/e2e/e2e_suat_thuong.py) viết lại, kiểm:
- hạn chót quá xa → 400;
- labeler không thấy số người làm;
- 5 bài vào dự án 3 suất vẫn mở;
- bài nộp cuối nhưng giống đa số 100 % được thưởng, bài nộp sớm hơn mà chỉ 80 % thì không.

**Rủi ro còn lại** (ghi ở `van-de-can-giai-quyet.md`, Q-11):
- Bỏ trần làm dễ dồn nhiều tài khoản vào kéo đa số. Đang có tín hiệu chung IP / thiết bị; về sau cân nhắc tính đa số có trọng số theo uy tín.
- Nhiều người làm mà không lọt suất thì không được trả tiền, nhưng vẫn được cộng uy tín.

### 3.39. reco-svc: feed chợ dự án cá nhân hoá theo khả năng kiếm tiền, mẫu xem trước, "xem như labeler" bằng dữ liệu thật, học máy cho gợi ý (11/2026)

Kế hoạch và các quyết định đã chốt: [ke-hoach-cho-du-an-va-goi-y.md](ke-hoach-cho-du-an-va-goi-y.md), giai đoạn 2–6. Mục này ghi phần **đã làm**.

**Vấn đề.**
- Gợi ý cũ (`GoiYService.GoiYAsync`) chạy một câu SQL nặng cho **mỗi** lượt mở chợ và hỏi identity qua gRPC mỗi request. Tải lên project_db tăng theo số người lướt.
- Điểm gợi ý chỉ là "thẻ trùng + đơn giá", không theo khả năng kiếm tiền, không học từ hành vi.
- Chợ là lưới thẻ ít thông tin. "Xem như labeler" chỉ là mẫu minh hoạ.

**Kiến trúc.**

```
gateway ── GET /projects/feed, /reco/* ──► reco-svc (C#, nhiều instance, không trạng thái riêng)
   project_db ── v_reco_projects / v_reco_exclusions / v_reco_owner_blocks / v_reco_preview_samples
                 (role reco_reader, pool ≤ 3) ──► RAM mỗi instance (30 s + ngay khi có event mở / đóng dự án)
   RabbitMQ   ── user.registered v2, attempt.started / submitted / abandoned, project.graded, member.*,
                 owner_blocklist.changed, project.published / paused / resumed / cancelled / collection_finished
   reco_db    ── labeler_profile (một dòng sở thích mỗi labeler, 3.61), tag_dictionary, hidden_projects, model_versions
   Redis-reco ── aff:{u}, ex:{u}, feed:{u}:{phiên}, served:{u}:{phiên}, seen:{p} (HLL), stream reco:events
   ClickHouse ── database reco (user reco_user): reco_events, feed_served (kèm vector đặc trưng), reco_daily
   MinIO      ── ml-models/reco/manifest.json + file mô hình (ml-svc ghi, reco-svc đọc)
ml-svc (mỗi đêm) ── ClickHouse reco (user ml_reader, chỉ SELECT) ──► học ──► MinIO
```

**Quyết định.**

| # | Câu hỏi | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| R1 | Gợi ý đặt ở đâu | **`reco-svc` riêng** (`services/reco`, DDD: Domain thuần / Infrastructure / Api). project-svc bỏ `GET /projects/recommended`; `GET /projects/market` giữ làm danh sách **dự phòng** (frontend chuyển sang khi feed lỗi) | Tải lên project_db không tăng theo số lượt xem (1 truy vấn / 30 s / instance). Cô lập CPU / pool: feed đông không làm chậm nộp bài, chấm, tiền |
| R2 | Dữ liệu dự án | **View của chủ** (3.32), không bản sao. Số bài nộp / đang làm / đã bắt đầu, trung vị giây mỗi câu tính sẵn trong view, **chỉ dùng trong server**, không bao giờ trả cho labeler | Luật lọc (NDA, nhạy cảm, câu vàng) nằm ở phía project; reco chỉ SELECT |
| R3 | Điều kiện của labeler trên đường nóng | Claim **`level`, `reputation`** thêm vào access token (identity tính lúc phát token). Xác minh / đủ tuổi đã có trong token | Không hỏi identity mỗi request. Claim có thể cũ tối đa một đời token — **chỉ để lọc gợi ý**; bắt đầu làm bài vẫn hỏi identity (3.24) |
| R4 | Tập loại trừ (đã nộp, bị chặn, không quan tâm, thành viên dự án riêng tư, người thuê chặn) | Redis `ex:{u}` cập nhật bằng event (đặt / xoá chỉ khi đã nạp — idempotent); thiếu thì dựng lại MỘT lần từ view + `hidden_projects`. Thêm event **`owner_blocklist.changed`** (chặn cấp người thuê áp cả dự án labeler chưa tham gia) | Không truy vấn DB theo từng người trên đường nóng |
| R5 | Sở thích | Bộ đếm Beta (a, b) theo thẻ (lĩnh vực, ngôn ngữ, loại dữ liệu, loại công cụ) + bộ đếm đạt / trượt theo công cụ. Quên dần `a·0,5^(ngày/90) + w` **trong SQL** (một câu `INSERT … ON CONFLICT` cho cả lô). Thẻ chọn lúc đăng ký = a 2, b 0 (mức hợp 0,75, có tiên nghiệm Beta(1, 1)). Redis `aff:{u}` chỉ là cache (xoá sau mỗi lần cộng, sống 30 phút) | Nhiều instance cùng cộng không mất lần nào. Lịch sử dài ra không làm request chậm: mỗi người chỉ ~20–30 cặp số |
| R6 | Hành vi | Event backend (bắt đầu / nộp / đạt / trượt / bỏ dở) cộng bộ đếm **trong transaction của consumer**. Frontend gửi theo lô lượt hiện (IntersectionObserver ≥ 60 %, một lần mỗi dự án mỗi phiên), mở, "không quan tâm" → Redis Stream → relay cộng bộ đếm theo lô + ghi ClickHouse | Đường request không ghi Postgres (trừ "không quan tâm" — ít, cần bền) |
| R7 | Điểm | `điểm = P(bắt đầu) × thưởng × P(đạt) × P(lọt suất) / phút ước tính × hệ số mới`. P(lọt suất) = min(1, suất / (1 + đối thủ × 0,6)); phút = số câu × trung vị giây mỗi câu (thiếu thì trung vị theo loại công cụ, rồi 20 s); hệ số mới 1,5 khi dự án chưa đủ `reco.new_project_exposure` người **thật sự thấy** (HyperLogLog), sau đó theo tỉ lệ "thấy → bắt đầu" so với trung bình chợ, chặn [0,6; 1,4] | "Khả năng kiếm tiền" là phép ghép, không phải đầu ra mô hình |
| R8 | Xếp lại | Tối đa `reco.max_per_business_top` dự án cùng người thuê mỗi khung 10 thẻ; không 3 thẻ liền cùng loại dữ liệu; cứ `reco.explore_every` thẻ có 1 **thẻ khám phá** (dự án mới hoặc loại việc chưa từng làm, chọn ngẫu nhiên có trọng số, hạt cố định theo phiên) | Dự án mới không bị chìm; người dùng được thử loại việc mới |
| R9 | Phiên lướt | Trang đầu: lọc → chấm → xếp → lưu **200 id + điểm** (nhị phân, `feed:{u}:{phiên}`, 15 phút). **Danh sách không bao giờ sửa**, con trỏ chỉ đi tới, `served:{u}:{phiên}` chặn trùng. Dự án **mở sau** lúc tạo danh sách được trộn lúc ghép trang: tối đa `reco.new_inserts_per_page` dự án lên đầu trang kế tiếp; thẻ bị đẩy ra hiện ở trang sau. Không có thông báo "có dự án mới" ở đầu trang (người dùng chốt: tự nhiên như TikTok). Thẻ đã hiện mà dự án vừa đóng: giữ nguyên, bấm vào mới báo đã ngừng nhận bài; thẻ chưa trả thì lọc bỏ lúc ghép trang | Không lặp, không mất thẻ kể cả khi có dự án chen vào |
| R10 | Học máy | **Hai câu hỏi:** P(bắt đầu \| thấy thẻ), P(đạt \| đã bắt đầu). **Chọn theo lượng dữ liệu:** hồi quy logistic khi < 200.000 lượt hiện hoặc < 5.000 lượt bắt đầu; trên ngưỡng học thêm LightGBM, lấy bản tốt hơn trên 20 % dữ liệu kiểm (chia theo thời gian). Bỏ mạng nơ-ron. File mô hình là **JSON** (trọng số logistic, hoặc cây `dump_model()` của LightGBM) — C# tự duyệt cây, **không dùng ONNX** (khỏi thư viện native trong container) | Đặc trưng ghi **lúc trả feed** vào `feed_served` (cùng thứ tự `DacTrung.Ten` ở C# và `DAC_TRUNG` ở Python); vị trí thẻ là đặc trưng lúc học, lúc xếp đặt 0 |
| R11 | Đưa mô hình vào chạy | Bản mới phải hơn bản đang chạy trên dữ liệu kiểm (AUC + 0,005) mới thành **candidate** (manifest). A/B: `băm(userId) % 100 < reco.ab_treatment_percent` dùng candidate. Mỗi đêm ml-svc so tỉ lệ "thấy → bắt đầu trong 24 giờ" hai nhóm (kiểm định hai tỉ lệ): thắng có ý nghĩa sau ≥ 14 ngày → **production**; thua có ý nghĩa → bỏ ngay; quá 28 ngày không phân thắng thua → bỏ. Không thay candidate đang chạy thử | Không bật cách gợi ý mới cho mọi người chỉ vì nó đẹp trên dữ liệu cũ |
| R12 | Mẫu xem trước (P1) + câu hỏi trên thẻ | Hệ thống **tự lấy 1 mẫu** mỗi dự án (mẫu thật đã nạp xong, không phải câu vàng, tạo sớm nhất — `v_reco_preview_samples` dùng `DISTINCT ON`); **không có công tắc**: dự án nào được phép cũng luôn có 1 mẫu (cột `projects.preview_enabled` bỏ ở migration `BoCongTacXemTruoc`, view `v_reco_preview_samples` không còn lọc theo nó — mục 3.79). Không hiện khi NDA / nhạy cảm / riêng tư (domain chặn bật, view lọc lại). Thẻ luôn có **toàn bộ câu hỏi + công cụ + lớp** (`v_reco_projects.tools` = `label_schema.tools`) vì trang chi tiết dự án vốn công khai. Link file reco tự ký (`MediaLinks`, watermark mang mã người xem) | Labeler biết việc trước khi bấm vào; người thuê không phải chọn mẫu tay |
| R13 | Xem như labeler (Q2) | `GET /projects/{id}/trial` dựng bài xem thử từ **mẫu thật** (≤ 5 câu thật + ≤ 2 câu kiểm tra, xáo), `POST /projects/{id}/trial/check` chấm ngay câu kiểm tra **cùng luật nộp bài thật**. Không ghi DB, không tính người làm. Chỉ chủ dự án / admin | Người thuê thấy đúng bài labeler nhận, kể cả lúc còn nháp |

**Hợp đồng mới.**
- `user.registered` **v2**: thêm `domains`, `languages`, `modalities` (đã chuẩn hoá). Người nghe mới: reco-svc.
- `attempt.started` v1, `attempt.abandoned` v1 (`tu_bo` | `het_gio`; bài huỷ vì dự án đóng / bị chặn không phát).
- `owner_blocklist.changed` v1.
- API: `GET /projects/feed` (`order=newest` = tab "Mới nhất": cùng dạng thẻ, dự án làm được ngay theo publish mới nhất, con trỏ (publish, id), không ghi dữ liệu học, hành vi gắn phiên bản `moi_nhat` nên không tính vào A/B), `POST /reco/events`, `GET /projects/{id}/trial`, `POST /projects/{id}/trial/check`, nội bộ `GET /reco/internal/catalog`, `POST /reco/internal/refresh`, ml-svc `POST /internal/reco/train`. Bỏ `GET /projects/recommended`.
- Setting mới (nhóm "Gợi ý dự án" + "Kỹ thuật"): `reco.cache_refresh_interval`, `reco.feed_snapshot_ttl`, `reco.affinity_cache_ttl`, `reco.affinity_half_life_days`, `reco.new_project_exposure`, `reco.explore_every`, `reco.max_per_business_top`, `reco.new_inserts_per_page`, `reco.ab_treatment_percent`, `reco.event_flush_interval`, `reco.event_batch_size`, `reco.model_check_interval`.

**Hạ tầng.** Compose demo / dev thêm `reco`, `db-reco`, `redis-reco` (`allkeys-lru`), `ch-init` (tạo database `reco`, user `reco_user` và `ml_reader` trên ClickHouse của gate — chạy lại mỗi lần `up`). `.env` thêm `DB_RECO_PASSWORD`, `DB_READER_RECO_PASSWORD`, `CH_RECO_PASSWORD`, `CH_ML_READER_PASSWORD`. Seed: hạn chót seed 20 ngày (≤ `project.max_duration_days` tính từ lúc tạo — có test chặn).

**Kiểm thử.** Unit: reco 24 test (bộ đếm, điều kiện, điểm, xếp lại, khám phá, ghép trang không lặp / không mất, mô hình JSON logistic + cây, A/B, con trỏ); ml 9 test (chọn mô hình, cây xuất ra khớp LightGBM, A/B); project thêm luật mẫu xem trước. E2E [e2e_goi_y.py](../tests/e2e/e2e_goi_y.py).

**Còn lại.** Chart Helm + HPA cho reco-svc làm cùng nhánh DevOps (NC-A) khi dựng K8s cho cả hệ thống. Load test k6 đo p95 `/projects/feed` và bộ nhớ thật (mục 5.5 kế hoạch) làm cùng A-12.

### 3.40. Bản xem trước dùng chung, thích dự án + nhắc hạn, phạt mềm dự án đã lướt qua, hàng đợi hành vi ở trình duyệt (11/2026)

**Vấn đề.**
- Feed hiện mẫu xem trước cho rất nhiều người lướt, nhưng media-svc vẽ watermark riêng cho TỪNG lượt xem: ảnh giải mã + vẽ chữ + mã hoá lại mỗi lần (không cache), video mã hoá 2 mảnh riêng bằng PyAV (~1–2 giây CPU mỗi người mới), âm thanh nhúng watermark chìm riêng. Ước lượng 1000 người lướt (~250 thẻ/giây) cần hàng chục nhân CPU chỉ cho video.
- Labeler không lưu được dự án để làm sau; dự án sắp hết hạn trôi mất.
- Làm mới feed là thấy lại đúng những dự án vừa lướt qua (bộ gợi ý không nhớ dự án đã lướt).
- Mỗi lần gửi hành vi là một request; tắt tab đột ngột thì mất lô đang chờ, gửi lại thì không chống được đếm đôi.

**Quyết định (người dùng chốt 21/11).**

| # | Câu hỏi | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| X1 | Watermark bản xem trước trên feed | **Một bản DÙNG CHUNG mỗi dự án**, tạo lúc dự án bắt đầu chạy (duyệt / tự duyệt) — project-svc phát `project.preview_requested`, media-svc tạo rồi lưu MinIO `<projectId>/_preview/v1/<sampleId>/…`. Chữ in vào: `nguồn: <người thuê> - <domain>`; **không** vẽ thêm chữ của người xem (người dùng chốt 21/11 — mẫu xem trước vốn công khai cho mọi labeler) | CPU không tăng theo số người lướt; link `/media/xt/{token}` không gắn người xem, sống tròn ngày UTC → `Cache-Control: public, max-age=86400` (trình duyệt / CDN giữ). Đánh đổi: bản xem trước (file hay chụp / quay màn hình) không truy được người xem, chỉ biết người thuê + domain; mẫu này vốn công khai cho mọi labeler, bài làm thật vẫn watermark riêng từng người (kể cả lớp chữ đè trên video) |
| X2 | Nội dung bản xem trước | Ảnh thu nhỏ cạnh dài **1080 px**; video / âm thanh **clip 15 giây** đầu đoạn mẫu (video tối đa 720p, MP4 faststart; âm thanh FLAC, watermark chìm mang MÃ DỰ ÁN) | Feed không cần bản gốc; nhẹ băng thông |
| X3 | Chưa có bản xem trước (dự án chạy trước bản này, event chưa tới) | media-svc **tạo tại chỗ** lần phát đầu, mỗi khoá một luồng tạo | Không cần backfill / event mới |
| X4 | Thích dự án | Lưu ở **reco-svc** (`liked_projects`, tối đa 200 / người). `PUT` / `DELETE /reco/likes/{projectId}`; danh sách = `GET /projects/feed?order=liked` (cùng dạng thẻ, chỉ dự án còn làm được, **sắp hết hạn trước**). Frontend: mục menu **"Dự án đã thích"** lướt như feed, bỏ thích thì thẻ biến mất | Thích là hành vi gợi ý; reco đã có thẻ dự án trong RAM |
| X5 | Nhắc hạn | Worker reco 15 phút / lần: dự án đã thích có hạn chót trong `reco.liked_reminder_hours` (mặc định **24**) mà labeler chưa nộp → `liked_project.deadline_soon` (outbox) → notification-svc loại `du_an_da_thich` (link `/cho/{id}`). **Mỗi (người, dự án) một lần**: `UPDATE … SET reminded_at WHERE reminded_at IS NULL` cùng transaction với outbox — nhiều instance cùng quét chỉ một thắng | Không nhắc trùng, không cần khoá phân tán |
| X6 | Thích trong học máy | Hành vi `like` (a + 0,3), `unlike` (b + 0,3) vào ClickHouse; ml-svc tính nhãn "quan tâm" = **bắt đầu HOẶC thích** trong 24 giờ sau lượt trả thẻ | Tín hiệu quan tâm rõ, dày hơn "bắt đầu" |
| X7 | Dự án đã lướt qua | **Phạt mềm** chỉ ở "Dành cho bạn": lướt qua 1 lần → điểm × 0,5, từ 2 lần → × 0,25, hồi phục tuyến tính, hết sau **3 ngày**. Mở / thích / bắt đầu / nộp → xoá phạt. Lượt hiện ở "Mới nhất" / "Đã thích" không tính. Redis `skip:{u}` (relay cập nhật, feed đọc một khoá) | Làm mới không thấy lại đúng top cũ; dự án không bị ẩn — hết dự án khác thì vẫn hiện |
| X8 | Gửi hành vi | Frontend lưu hàng đợi trong **localStorage** (mỗi tài khoản một khoá), mỗi lượt kèm **mã sự kiện (UUID) + thời điểm**; gửi **mỗi 1 phút** (100 lượt / request), khi đủ 100 lượt, khi rời trang (fetch keepalive), trước khi xếp lượt lướt mới; "Không quan tâm" gửi ngay. Server: bỏ trùng theo mã (`evd:{id}` SET NX, 2 ngày), thời điểm client chỉ nhận trong [24 giờ trước, 2 phút sau]; chỉ đẩy vào Redis Stream rồi trả — relay ghi ClickHouse / cộng sở thích **bất đồng bộ** | ~1 request / người / phút; không mất lượt khi tắt tab; gửi lại không đếm đôi |

```
 duyệt / tự duyệt / bật lại xem trước ─► project: chọn mẫu (thật, nạp sớm nhất, không phải câu vàng)
        ─► project.preview_requested {sampleId, storageKey, đoạn ms, chữ dùng chung} ─► media xem_truoc.py
        ─► MinIO <projectId>/_preview/v1/<sampleId>/anh.jpg | video.mp4 | am.flac
 feed (reco) ─► fileUrl = /media/xt/{token ngày} (giữ theo (mẫu, ngày)), watermarkText = null
 trình duyệt ─► GET /media/xt/{token} ─► media: có sẵn → stream MinIO, Cache-Control public; chưa có → tạo tại chỗ
```

**Hợp đồng.** `project.preview_requested` v1 (project → media), `liked_project.deadline_soon` v1 (reco → notification). `RecoEventItem` thêm `eventId`, `at`. `FeedCard` thêm `liked`. Token media thêm cờ `xt` (chỉ nhận ở `/media/xt`, `/media/v` từ chối). Setting mới `reco.liked_reminder_hours`.

**Kiểm thử.** Unit: reco +3 (phạt lướt qua, điểm bị đẩy xuống nhưng không ẩn, trọng số thích / phiên nào tính lướt qua); media +7 (ảnh 1080 + chữ, kích thước video, đoạn clip, khoá MinIO, token `xt`, `/media/v` từ chối token xem trước); notification thêm loại `du_an_da_thich`; project test xem trước. E2E [e2e_goi_y.py](../tests/e2e/e2e_goi_y.py) mục 7b–7e.

### 3.41. Xuất kết quả và giải nén ZIP ảnh chạy nền — không việc nặng nào nằm trong request (11/2026)

**Vấn đề.** Ba chỗ vẫn làm hết việc trong một request:
- **Xuất kết quả** `GET /annotations/projects/{id}/export?format=`: gộp toàn bộ nhãn đã chốt (gọi quality-svc qua gRPC), dựng cả file (COCO / YOLO ZIP…) thành `byte[]` rồi trả. Thời gian tăng theo số mẫu × số bài × độ phức tạp công cụ — không ai đảm bảo xong trước timeout của gateway / trình duyệt, mỗi lần bấm tải lại tính lại từ đầu.
- **ZIP ảnh** `POST /samples/zip` (multipart): giải nén, kiểm từng ảnh, đẩy lên MinIO ngay trong request; gateway và project-svc phải nâng trần body riêng cho đường này (`UploadLimitMiddleware`, `GioiHanZipFilter`).
- Dòng JSON văn bản / cặp / danh sách cũng ghi ngay — nhưng chỉ là insert, có trần `dataset.manifest_inline_max_rows` dòng, không đọc file: **giữ đồng bộ** (người dùng chốt).

**Quyết định (người dùng chốt 26/11).**

| # | Câu hỏi | Chọn | Lý do / đánh đổi |
|---|---|---|---|
| N1 | Xuất kết quả chạy nền bằng gì | *(Đã thay bởi 3.46: dòng `jobs` + bộ chạy việc dùng chung, bỏ `export.requested`.)* **Outbox + RabbitMQ**: `POST .../exports {format}` ghi dòng `export_jobs` "queued" + event `export.requested` CÙNG transaction → 202. project-svc **tự nghe** queue `project-svc.export-requested`: gộp kết quả → dựng file → lưu MinIO `{projectId}/exports/{jobId}{đuôi}` → `ready` / `failed` | Dùng đúng hạ tầng sẵn có: retry giãn cách, DLQ, `processed_events` chống làm hai lần, log tập trung — không thêm thư viện job. Đánh đổi: đi vòng qua broker dù người làm là chính service phát; vẫn cần bảng trạng thái cho giao diện. (Đã cân: bảng + worker `SKIP LOCKED` riêng; Hangfire / Quartz) |
| N2 | Consumer chạy trong transaction của `IdempotencyGuard` — việc dài có sao không | Handler chỉ **đọc** cho tới bước cuối (không giữ khoá dòng); trạng thái `processing` ghi bằng **kết nối riêng tự commit** để giao diện thấy ngay; kết quả job + `processed_events` commit một lần | Giao lại giữa chừng thì làm lại từ đầu, file ghi đè cùng khoá — vô hại |
| N3 | Định dạng sai / không hợp dự án | Kiểm **ngay lúc yêu cầu** (400) bằng cách chạy chính exporter trên kết quả rỗng (`XuatKetQua.KiemHopDuAn`) | Không chép luật "coco cần bbox / polygon / mask" ra chỗ thứ hai; người thuê không phải chờ mới biết sai |
| N4 | Bấm nhiều lần / tạo lại | Mỗi (dự án, định dạng) **một lần đang tạo** (UNIQUE từng phần `state IN ('queued','processing')`) — bấm lại trả lần đang chạy. Lần `ready` mới thay lần cũ (xoá dòng + file không còn ai dùng); lần hỏng cũ bị bỏ khi tạo lại. **Dấu vân tay kết quả** (SHA-256 JSON kết quả, không phải của file — ZIP mang mốc thời gian) trùng lần trước thì **dùng lại file**, không lưu bản mới | Bảng chỉ giữ thứ có người đọc (tinh thần 3.26) |
| N5 | Consumer bỏ cuộc (DLQ) / chết mà không ai làm lại | *(Đã thay bởi 3.46: `jobs.lease` + `jobs.max_attempts`, bỏ `export.job_timeout`.)* Không có worker dọn: API báo `failed` khi job đang chờ quá setting **`export.job_timeout`** (mặc định 30 phút) — người thuê bấm tạo lại | Đọc là đủ, không ghi; message cũ tới sau thấy job không còn → bỏ qua (loại 1, 3.29) |
| N6 | Tải file | `GET .../exports/{id}/file` **stream qua project-svc** (chỉ chủ dự án / admin), không phát link MinIO | Giữ nguyên tắc không lộ khoá kho (3.13). File nằm dưới `{projectId}/` nên xoá dự án / dọn file sau khi đóng (3.36) xoá luôn; file đã dọn → 409 `file_khong_con`, bấm tạo lại |
| N7 | ZIP ảnh | **Upload thẳng + phiếu giải nén**: `POST /uploads` nhận `.zip` (dự án ảnh, trần `dataset.zip_max_bytes`) → khoá `{projectId}/zip/{guid}.zip` → client PUT lên MinIO → `POST /samples/zip {key, name}` tạo dòng `zip_imports` "queued" → 202 *(3.46: thành dòng `jobs` kind `zip_import`, `ZipImportWorker` thay bằng `JobWorker`)*. `ZipImportWorker` (SKIP LOCKED như `SampleIngestWorker`) tải ZIP ra **tệp tạm có trần** (ZipArchive cần luồng tua được — đọc thẳng luồng MinIO thì nó chép cả file vào RAM), duyệt bằng `ZipImageReader` cũ, đẩy từng ảnh, ghi mọi mẫu + chốt phiếu trong **một** SaveChanges, xoá file ZIP | ZIP hỏng giữa chừng → không mẫu nào được ghi (như lúc còn trong request), ảnh đã đẩy bị dọn. Mã mẫu **cố định theo (phiếu, vị trí ảnh)** (UUID v8 từ SHA-256) nên làm lại sau khởi động lại ghi đè đúng khoá cũ, không để file mồ côi. Bỏ `UploadLimitMiddleware` (gateway) và `GioiHanZipFilter` — không còn endpoint nào nhận body lớn |
| N8 | Tiến độ ZIP / chặn publish | `GET /samples/status` thêm `zipImports[]` (`queued → processing (processed) → done (ready, skipped) / failed (error)`); 50 ảnh ghi `processed_count` một lần (UPDATE nhỏ tự commit). ZIP đang chờ / đang giải nén tính là "còn dữ liệu đang xử lý" → chưa publish được. `DELETE /samples/failed` xoá luôn phiếu ZIP lỗi | Mở lại trang vẫn thấy ZIP đang giải nén |

```
 Xuất kết quả
 POST .../exports {format} ─► kiểm quyền + định dạng (400) ─► export_jobs queued + outbox export.requested ─► 202
 OutboxDispatcher ─► RabbitMQ ─► project-svc.export-requested ─► processing (kết nối riêng)
     ─► KetQuaCuaDuAnAsync (gộp qua quality gRPC) ─► XuatKetQua.Dung ─► MinIO {p}/exports/{job}{đuôi} ─► ready
 GET .../exports/{id} (2 s/lần)  ─► GET .../exports/{id}/file (stream)

 ZIP ảnh
 POST /uploads {a.zip} ─► link PUT {p}/zip/{guid}.zip ─► trình duyệt PUT thẳng MinIO
 POST /samples/zip {key} ─► zip_imports queued ─► 202
 ZipImportWorker ─► tệp tạm ─► ZipImageReader ─► ảnh {p}/{sampleId}.png ─► samples ready + phiếu done ─► xoá ZIP
```

**Hợp đồng.** Event mới `export.requested` v1 (`jobId`, `projectId`, `format`; project → chính project). API: thêm `POST /annotations/projects/{id}/exports`, `GET .../exports`, `GET .../exports/{jobId}`, `GET .../exports/{jobId}/file`; **bỏ** `GET .../export?format=`. `POST /projects/{id}/samples/zip` đổi từ multipart sang JSON `{key, name}` (202, trả phiếu). `GET /samples/status` thêm `zipImports`. Bảng mới `export_jobs`, `zip_imports` (migration `ViecNenZipVaFileXuat`). Setting mới `export.job_timeout`. Bucket `exports` khai trong hạ tầng vẫn không dùng: file kết quả nằm trong bucket `datasets` dưới thư mục dự án để mọi đường dọn theo tiền tố `{projectId}/` áp luôn.

**Kiểm thử.** Unit project +17 (`ViecNenTests`: vòng đời phiếu ZIP, mã mẫu cố định, vòng đời lần xuất + quá hạn, chuẩn hoá / kiểm định dạng bằng exporter thật). E2E mới [e2e_viec_nen.py](../tests/e2e/e2e_viec_nen.py) (ZIP: 202 ngay, trùng ảnh, không phải ZIP, key dự án khác, đăng ký lặp, xoá phiếu lỗi, file ZIP xoá khỏi kho; xuất: 400 ngay, 409 khi chưa xong, tải đúng dung lượng, file nằm dưới `exports/`). Các bộ cũ chuyển sang helper `xuat_file` / `nap_zip` ([tro_giup.py](../tests/e2e/tro_giup.py)).

### 3.42. Bỏ Dawid–Skene và các chỉ số độ tin cậy (Krippendorff alpha, Fleiss kappa, STAPLE) (12/2026)

**Vấn đề.** Sau 3.30, quality chạy thêm một bước riêng sau khi chấm (`ds_batch.py`, `chi_so.py`): Krippendorff alpha + Fleiss kappa theo công cụ, STAPLE cho mặt nạ, Dawid–Skene cho công cụ một giá trị. Bước này:
- **không ảnh hưởng chấm điểm hay tiền thưởng** — chỉ hiện ở tab Chất lượng và thay "tỉ lệ giống đa số" bằng độ tin cậy DS trong uy tín;
- tốn một bước worker, ba bảng (`ds_skills`, `project_metrics`, `staple_skills`), cột `project_gradings.ds_at`, setting `quality.ds_min_labels`, endpoint admin chạy tay, thư viện crowd-kit (kéo theo pandas / scipy), và làm uy tín phải chờ thêm một nhịp;
- khó giải thích với người thuê / labeler (hai con số alpha, kappa từ âm tới 1; "độ tin cậy DS" không đối chiếu được với bài làm);
- có lỗi: người **không bao giờ chọn** một lớp bị bỏ qua ô đó trong ma trận nhầm lẫn thay vì tính 0, nên người spam một đáp án nhận độ tin cậy 1,0 — đúng loại người DS lẽ ra phải bắt.

**Quyết định (người dùng chốt 02/12 — phương án A trong ba phương án: bỏ hết / giữ STAPLE / giữ alpha).** Bỏ **toàn bộ** bước này.

| | Trước | Sau |
|---|---|---|
| Worker `viec_cho` | xét gian lận → chấm lại → **DS** → áp dụng chấm (cần `ds_at`) → tính uy tín | xét gian lận → chấm lại → áp dụng chấm → tính uy tín |
| Uy tín — phần đồng thuận | độ tin cậy DS (trung bình theo số nhãn) nếu có, không thì tỉ lệ giống đa số làm mượt | **luôn** tỉ lệ giống đa số làm mượt (`(giống + 0,7×2) / (so được + 2)`) — mục 3.43 đổi tiếp sang trung bình trượt theo từng bài |
| `GET /quality/projects/{id}/summary` | có mảng `tools` (alpha, kappa, thang đo) | bỏ `tools` |
| `GET /quality/projects/{id}/labelers` | có `dawidSkeneSkill`, `stapleMask` | bỏ hai trường |
| Admin | `POST /quality/admin/dawid-skene/run[?full=true]` | bỏ |

Thứ thay thế trong báo cáo đã có sẵn: số câu **có đa số / hoà phiếu**, tỉ lệ đúng **câu vàng**, % giống đa số của từng bài.

**Thay đổi CSDL.** Migration `004_bo_dawid_skene.sql`: bỏ `ds_skills`, `project_metrics`, `staple_skills`, cột `reputations.ds_skill`, cột `project_gradings.ds_at` (kéo theo chỉ mục `ix_project_gradings_ds`); dựng lại `ix_project_gradings_uy_tin` với điều kiện `graded_at IS NOT NULL AND reputation_at IS NULL`. Bỏ setting `quality.ds_min_labels` (catalog C# + `catalog.json`). `requirements.txt` bỏ `crowd-kit` (numpy vẫn giữ cho `gop.py`). Báo cáo đã chụp lúc lưu trữ (`project_reports`) của dữ liệu cũ có thể còn `tools` — DB chỉ chứa seed nên xoá và seed lại. Seed quality (`seeding.py`) trước ghi sẵn `reputation_at` và dựa vào lần chạy DS đầu tiên để xếp labeler vào hàng tính uy tín; nay để `reputation_at` trống, worker "áp dụng chấm" tính uy tín cho dự án seed như dự án thật.

**Đánh đổi.** Mất câu trả lời bằng số cho "dữ liệu của dự án đáng tin tới đâu" (alpha) và "labeler giỏi tới đâu khi đã trừ may rủi" (DS); phiếu của mọi người vẫn nặng như nhau. Thí nghiệm NC-D-01 (`experiments/redundancy`) vẫn dùng crowd-kit làm công cụ đo — đó là mã thí nghiệm, không chạy trong hệ thống.

**Kiểm thử.** Unit quality: bỏ `test_chi_so.py`, `test_reputation_ds.py` → `test_reputation.py` (uy tín không còn tham số DS), `test_settings_store.py` dùng `quality.fraud_fast_window` làm ví dụ. E2E `e2e_chi_so_chat_luong.py` → [e2e_cham_va_uy_tin.py](../tests/e2e/e2e_cham_va_uy_tin.py): dự án nhiều loại công cụ chấm xong thì uy tín tính ngay (`reputation_at >= graded_at`), báo cáo không còn `tools` / `dawidSkeneSkill` / `stapleMask`, ba bảng đã bỏ; phần "không bản sao, project-svc tắt lúc đóng thu bài" giữ nguyên. [e2e_luu_tru.py](../tests/e2e/e2e_luu_tru.py) chờ `reputation_at` thay vì `ds_at`.

### 3.43. Uy tín cập nhật dần theo từng bài (trung bình trượt, hệ số theo số câu) (12/2026)

**Vấn đề.** Tới 3.42, mỗi lần một dự án chấm xong, quality hỏi project-svc **tổng bằng chứng của labeler trên mọi dự án** (`GetLabelerEvidence` — SUM trên `attempts`) rồi tính lại từ đầu bằng làm mượt Bayes. Người dùng thấy hai chỗ không ổn:
- mỗi lần tính lại phải quét toàn bộ lịch sử bài làm của labeler — càng làm lâu càng nặng;
- muốn điểm phản ánh **từng bài** theo kiểu "điểm cũ + điểm bài này, có hệ số", bài nhiều câu thì nặng ký hơn bài ít câu.

Câu hỏi "câu bỏ qua thì sao" đã được xử lý từ lúc chấm (3.18): câu có đa số tính "so được" cho mọi bài có câu đó trong đề, bài bỏ trống thì không khớp → bị tính sai, không được lợi.

**Quyết định (người dùng chốt 03/12 — phương án B trong ba phương án: hệ số theo lượng câu cộng dồn / hệ số cố định / lai; B kèm hệ số theo khoảng số câu).**

```
điểm_bài = 100 × (w × vàng + (1 − w) × đồng_thuận)      tính trên RIÊNG bài vừa chấm (w = 0,6)
điểm_mới = (1 − α) × điểm_cũ + α × điểm_bài
α        = 0,1 nếu số câu được tính < 10;  0,2 nếu từ 10;  0,3 nếu từ 50
           (số câu được tính = câu vàng + câu so được với đa số của bài)
người mới: điểm_cũ = 70 (quality.reputation_prior × 100)
```

Thiếu một nguồn (bài không có câu vàng, hoặc dự án < 3 bài nên không có đa số) thì lấy nguồn còn lại; bài không có câu nào được tính thì không đổi điểm.

| | Trước (3.42) | Sau |
|---|---|---|
| Công thức | làm mượt Bayes trên tổng mọi bài | trung bình trượt theo từng bài, α theo khoảng số câu |
| Dữ liệu đọc | `GetLabelerEvidence` (SUM toàn bộ lịch sử) | 4 con số của từng bài trong `ListSubmittedAttempts` mà bước áp dụng chấm vốn đã gọi |
| Worker `viec_cho` | … → áp dụng chấm (xếp `reputation_dirty`) → tính uy tín | … → áp dụng chấm (cập nhật uy tín ngay, cùng transaction đặt `reputation_at`) |
| Setting | `quality.reputation_prior_strength` | bỏ; thêm `quality.reputation_alpha_small` (0,1), `_alpha_medium` (0,2), `_alpha_large` (0,3), `quality.reputation_medium_from` (10 câu), `quality.reputation_large_from` (50 câu) |

**Chi tiết.**
- Mỗi dự án **một transaction** (`project_gradings FOR UPDATE SKIP LOCKED` → cập nhật từng bài → `reputation_at`): mỗi bài chỉ cộng **một lần**, không cần bảng đánh dấu bài đã cộng. Trong dự án, bài xếp theo labeler nên hai worker áp dụng hai dự án chung labeler khoá dòng `reputations` cùng thứ tự, không khoá chéo; `FOR UPDATE` trên `reputations` xếp hàng hai lần cập nhật cùng một người.
- `reputations.score` (số thực) giữ điểm để tính tiếp; `reputation` là bản làm tròn công bố (`reputation.changed`, view `v_reputations`). Làm tròn mỗi lần thì α nhỏ làm điểm kẹt (α 0,1, chênh 4 điểm → mỗi lần nhích 0,4, làm tròn mất hết).
- Bốn cột `gold_total`, `gold_correct`, `agree_total`, `agree_count` giờ **cộng dồn** từng bài, chỉ để hiển thị (`GET /quality/me` → `agreementPercent`).

**Thay đổi CSDL / hợp đồng.** Migration `005_uy_tin_trung_binh_truot.sql`: thêm `reputations.score`, bỏ bảng `reputation_dirty`. Bỏ RPC `GetLabelerEvidence` khỏi `quality_data.proto` (project-svc + stub Python).

**Đánh đổi.**
- Điểm **phụ thuộc thứ tự** các dự án được chấm, và **không tính lại được** khi admin đổi setting (setting mới chỉ áp cho các bài chấm sau) — chấp nhận, vì đổi lại không phải đọc lại lịch sử.
- Bài gần đây nặng hơn bài cũ: người đang làm tệ đi bị phạt nhanh, người tiến bộ lên điểm nhanh — đúng ý đồ.
- α nhỏ cho bài ít câu nên người mới làm vài dự án nhỏ vẫn quanh 70; dự án đặt `min_reputation` cao thì người mới cần vài bài lớn mới vào được.

**Kiểm thử.** Unit [test_reputation.py](../services/quality/tests/test_reputation.py): điểm bài, α theo khoảng, người mới từ 70, bài nhiều câu kéo mạnh hơn, câu bỏ trống tính sai, giữ số thực không kẹt. E2E [e2e_cham_va_uy_tin.py](../tests/e2e/e2e_cham_va_uy_tin.py) so điểm thật với công thức; [ep_race_uy_tin.py](../tests/e2e/ep_race_uy_tin.py) vẫn kiểm 8 dự án áp dụng song song không mất lần cộng nào (`agree_total` = 8).

### 3.44. Admin trừ uy tín khi xác nhận gian lận (12/2026)

**Vấn đề.** Xử lý hồ sơ nghi gian lận chỉ có hai mức: **bỏ qua** hoặc **xác nhận** (kèm khoá tài khoản hay không). Xác nhận mà không khoá thì không có hậu quả gì; khoá thì quá nặng cho vi phạm nhẹ hoặc lần đầu.

**Quyết định (người dùng chốt 03/12 — phương án A trong ba phương án: admin tự nhập số điểm / ba mức chọn sẵn qua setting / trừ theo tỉ lệ).** Khi **xác nhận**, admin có thể nhập số điểm trừ (1–100) và bỏ chọn từng người trong hồ sơ nhiều tài khoản (có thể có người vô tội dùng chung mạng). Khoá và trừ độc lập nhau.

- Trừ thẳng vào `reputations.score` (thấp nhất 0); người chưa có uy tín tính từ điểm khởi đầu. Sau đó điểm tăng dần lại theo trung bình trượt (mục 3.43) — không có "án treo" riêng.
- Cùng transaction với cập nhật hồ sơ: ghi `fraud_cases.penalties` = `[{userId, points, before, after}]`, outbox `reputation.changed` (identity tính lại cấp) và `reputation.penalized` (mới — notification báo người bị trừ, loại `tai_khoan` bắt buộc, kèm ghi chú của admin). Người bị trừ khoá dòng `reputations` theo thứ tự id, cùng thứ tự với worker áp dụng chấm.
- Kiểm tra: chỉ trừ khi `confirm`; điểm 1–100; người bị trừ phải thuộc hồ sơ và không rỗng.

**Thay đổi CSDL / hợp đồng.** Migration quality `006_tru_uy_tin_khi_gian_lan.sql` (`fraud_cases.penalties`). Event mới `reputation.penalized` v1 (`shared/contracts/Quality/FraudEvents.cs`, `app/contracts.py`, ảnh chụp `payloads.snapshot.txt`). Màn hình admin "Hồ sơ nghi gian lận": hộp xác nhận có ô "Trừ uy tín (số điểm)" và ô chọn từng người; chi tiết hồ sơ hiện số điểm đã trừ.

**Đánh đổi.** Admin nhập tự do nên hai admin có thể phạt cùng lỗi khác nhau — đổi lại linh hoạt theo mức độ vi phạm; số điểm, người trừ và lý do đều lưu trong hồ sơ để đối chiếu. Không hoàn tác tự động: trừ nhầm thì chỉ hồi lại được qua các bài làm sau.

**Kiểm thử.** E2E [e2e_hoan_thien.py](../tests/e2e/e2e_hoan_thien.py) mục [8]: bỏ qua kèm trừ → 400; trừ 0 điểm / người ngoài hồ sơ / không chọn ai → 400; xác nhận trừ 15 điểm chỉ một trong hai người, không khoá → điểm số thực giảm đúng 15, người kia giữ nguyên, người bị trừ nhận thông báo kèm lý do, chi tiết hồ sơ hiện điểm đã trừ.

### 3.45. Xem lại bài theo từng câu sau khi chấm; hồ sơ gian lận kèm bài làm; bỏ luật "chọn cùng một đáp án liên tiếp" (12/2026)

**Vấn đề.**
- Sau khi chấm, labeler chỉ thấy tổng của cả bài: giống đa số X/Y câu và câu kiểm tra đúng A/B. Họ không biết mình sai câu nào nên không rút kinh nghiệm được.
- Hồ sơ nghi gian lận chỉ có con số (giây mỗi câu, số tài khoản chung IP). Admin không xem được bài làm thật nên khó phán quyết.
- Luật `mot_nhan_lien_tuc` (chọn cùng một lớp 30 câu liên tiếp, trong khi người khác chọn đa dạng) dễ nghi oan. Dữ liệu thật có thể dồn một lớp liền nhau, người làm đúng vẫn bị mở hồ sơ.

**Quyết định (người dùng chốt 04/12).**

1. **Xem lại theo từng câu: phương án C, tính theo yêu cầu bằng việc nền.** Phương án A (lưu kết quả từng câu ngay lúc chấm) và B (tính đồng bộ trong request) bị loại.
   - Lúc chấm không lưu gì thêm, chỉ ghi lại tham số gộp đã dùng (`project_gradings.params`: ngưỡng từng loại công cụ, F1 tối thiểu, cách so câu trả lời mở).
   - Muốn biết một câu giống hay khác đa số thì phải gộp cả dự án. Vì vậy lần đầu có người mở trang xem lại, quality xếp **một việc cho cả dự án** (`review_jobs`, khoá chính `project_id`, nên nhiều người mở cùng lúc vẫn chỉ có một việc — 3.46: thành dòng `jobs` kind `review`, chạy bằng bộ chạy việc dùng chung).
   - Worker `viec_cho` đọc bài và nhãn qua gRPC (như lúc chấm), chạy lại `cham.cham_du_an` **với tham số lúc chấm**, rồi ghi kết quả từng câu của mọi bài vào `review_results`.
   - Kết quả giữ đến hết `quality.review_cache_ttl` (mặc định 6 giờ). Người mở sau xem ngay; hết hạn thì lần mở kế tiếp tính lại.
   - Lưu trữ dự án (`archive.py`) xoá cả hai bảng; API khi đó trả `archived`.
2. **Câu kiểm tra (câu vàng): chỉ báo đúng / sai, không lộ đáp án chuẩn.**
   - project-svc chấm câu vàng ngay lúc nộp. Từ nay lưu luôn những câu vàng làm đúng (`attempts.gold_correct_samples uuid[]`).
   - Sau khi bài được chấm, `GET /tasks/attempts/{id}` trả `goldCorrect` cho từng câu vàng. Trước khi chấm vẫn không ai biết câu nào là vàng.
   - Bài nộp trước khi có cột này: chấm lại câu vàng theo ngưỡng hiện tại khi đọc.
3. **Admin xem bài trong hồ sơ.**
   - API mới `GET /tasks/admin/attempts/{id}` trả câu hỏi, đáp án người đó chọn và tóm tắt kết quả chấm.
   - Hồ sơ "quá nhanh" hiện ngay bài bị nghi. Đã chấm thì kèm giống / khác đa số và đáp án đa số của từng câu (dùng chung API xem lại).
   - Hồ sơ "chung IP / thiết bị" liệt kê các bài nộp từ IP / thiết bị đó (gRPC `FindSharedSubmitters` thêm `include_attempts`). Kèm **tỉ lệ trùng y hệt đáp án** giữa từng cặp bài của hai tài khoản khác nhau trong cùng dự án, tính trên các câu cả hai cùng trả lời.
   - Mỗi người trong hồ sơ có thẻ thông tin: cấp độ, uy tín hiện tại, trạng thái tài khoản, email, ngày đăng ký, xác minh danh tính (API mới `GET /users/admin/profiles?ids=` ở identity). Kèm tỉ lệ câu kiểm tra đúng và giống đa số tích luỹ (quality), số bài đã nộp và trung vị giây mỗi câu (project).
   - Giới hạn: hệ thống chỉ biết thời gian của cả bài (bắt đầu → nộp), không biết thời gian từng câu.
4. **Bỏ luật `mot_nhan_lien_tuc`.** Bỏ khỏi `fraud.py` và bỏ setting `quality.fraud_same_label_streak`. Migration xoá các hồ sơ **đang mở** của luật này; hồ sơ đã xử lý giữ làm lịch sử. Chống gian lận còn hai loại tín hiệu: làm quá nhanh, và nhiều tài khoản chung IP / thiết bị.

**Kết quả từng câu thường.**

| Kết quả | Ý nghĩa |
|---|---|
| `match` | Câu có đa số; nhãn giống đa số |
| `mismatch` | Câu có đa số; nhãn khác đa số |
| `skipped` | Câu có đa số; bỏ trống (tính là khác) |
| `notCounted` | Câu không có đa số (hoà phiếu, quá ít người trả lời, dự án ít hơn 3 bài) hoặc đã bị loại — không tính cho ai |

Số `match` đúng bằng `matchedCount` của bài; `match + mismatch + skipped` đúng bằng `comparableCount`.

**API.**
- `GET /quality/projects/{projectId}/attempts/{attemptId}/review`:
  - quyền: labeler (chỉ bài của mình, bài người khác → 404) hoặc admin;
  - `state`: `notGraded` | `archived` | `pending` (đang tính, hỏi lại sau vài giây) | `failed` (lỗi; mở lại sau 30 giây sẽ thử lại) | `ready`;
  - khi `ready` trả thêm `questions[{sampleId, result, majority}]` và `counts`.
- Frontend:
  - trang "Bài làm" tô màu từng ô câu theo kết quả, câu vàng có chấm xanh, hiện "Đã chọn" và "Đa số" bằng lời; tự hỏi lại mỗi 3 giây khi đang tính;
  - trang admin "Hồ sơ nghi gian lận" dùng chung component đó.

**Đánh đổi.**
- Lần đầu mở phải chờ một vòng worker (`quality.pending_work_interval`, mặc định 5 giây) cộng thời gian gộp lại cả dự án.
- Đổi lại không tốn chỗ lưu cho các dự án không ai xem lại, và không làm chậm transaction chấm.
- Tính lại dùng đúng tham số lúc chấm nên khớp kết quả đã công bố. Riêng câu trả lời mở chấm theo nghĩa thì cần vector của ml-svc còn trong `freetext_vectors` (bị xoá khi lưu trữ — lúc đó API đã trả `archived`).
- Tỉ lệ trùng đáp án so JSON y hệt: câu chọn lớp dễ trùng tự nhiên, câu vẽ khung / gõ chữ trùng y hệt mới đáng ngờ. Màn hình admin có ghi chú điều này, hệ thống không tự kết luận.

**Kiểm thử.**
- pytest `test_cham.py`: kết quả từng câu khớp tổng của bài.
- pytest `test_xem_lai.py`: tham số lúc chấm đọc lại y nguyên.
- pytest `test_fraud.py`: luật cũ đã bỏ.
- E2E [e2e_cham_va_uy_tin.py](../tests/e2e/e2e_cham_va_uy_tin.py) mục [3]:
  - lần đầu `pending`, sau đó `ready`; câu khác / bỏ trống / giống đúng như đã làm; có đáp án đa số; số đếm khớp tổng kết bài;
  - mở lại thì lấy kết quả giữ tạm; labeler khác → 404; người thuê → 403; admin xem được;
  - câu vàng đúng / sai đúng như đã làm; câu thường không có `goldCorrect`.
- E2E [e2e_hoan_thien.py](../tests/e2e/e2e_hoan_thien.py) mục [8]:
  - chọn cùng đáp án 4 câu liền không còn mở hồ sơ;
  - admin xem bài bị nghi (4 câu, đáp án đã chọn); labeler gọi API admin → 403;
  - hồ sơ tài khoản có cấp độ / trạng thái / email;
  - hồ sơ chung thiết bị liệt kê bài của cả hai tài khoản, tỉ lệ trùng 2/4 = 50%.

### 3.46. Một bảng việc nền chung cho mỗi service + bộ chạy việc dùng chung (12/2026)

**Vấn đề.** Sau 3.41 và 3.45 có ba bảng việc nền, mỗi bảng một kiểu:
- `export_jobs` (project): đi vòng qua outbox + RabbitMQ (`export.requested`) dù người phát và người làm đều là project-svc. Không có ai dọn việc kẹt; API tự báo `failed` khi quá `export.job_timeout`.
- `zip_imports` (project): worker `SKIP LOCKED` riêng (`ZipImportWorker`). Lỗi kỹ thuật là hỏng luôn, không thử lại.
- `review_jobs` (quality): vòng lặp riêng trong `viec_cho`. Lỗi kỹ thuật cũng hỏng luôn.

Ba chỗ cùng lặp lại các phần chung: trạng thái, nhận việc không tranh nhau, thử lại, việc kẹt, dọn dẹp. Mỗi chỗ làm một nửa.

**Đã cân.**
- **A. Dùng chung bảng outbox.** Bị loại. Outbox là *tin cần gửi*: gửi xong là hết vai trò và bị dọn theo `outbox.retention`. Việc nền là *trạng thái* mà giao diện hỏi lại nhiều lần (đang làm, tiến độ, kết quả, lỗi) và phải giữ tới khi hết dùng. Gộp hai thứ thì outbox phải thêm cột kết quả / tiến độ, và bộ gửi phải bỏ qua dòng việc.
- **B. Mỗi service một bảng `jobs` chung cho mọi loại việc + bộ chạy dùng chung.** Được chọn (người dùng chốt 04/12).
- **C. Một bảng việc toàn hệ thống.** Bị loại: phạm database-per-service.

**Quyết định.**

1. **Bảng `jobs`** trong project_db và quality_db, cùng một khuôn:

| Cột | Ý nghĩa |
|---|---|
| `kind` | Loại việc: `export`, `zip_import` (project); `review` (quality). Worker chọn handler theo cột này |
| `project_id` | Dự án của việc. Bên project có khoá ngoại `projects` (xoá dự án thì xoá việc) |
| `dedupe_key` | Khoá chống trùng trong (loại, dự án): định dạng file, khoá file ZIP, mã dự án |
| `state` | `queued` → `processing` → `done` / `failed` (CHECK `ck_jobs_state`) |
| `payload` / `result` | jsonb — đầu vào / đầu ra riêng của từng loại |
| `progress` | Tiến độ cho giao diện (số file trong ZIP đã đọc) |
| `attempts`, `next_attempt_at` | Số lần đã nhận việc, thử lại sớm nhất lúc nào |
| `error` | Lý do khi hỏng, bằng lời người dùng (≤ 1000 ký tự) |
| `created_at`, `started_at`, `finished_at` | Mốc thời gian |
| `expires_at` | Kết quả dùng tới lúc nào (quality: `quality.review_cache_ttl`) |

   Chỉ mục:
   - `ux_jobs_dang_chay`: UNIQUE (`kind`, `project_id`, `dedupe_key`) khi `state IN ('queued','processing')`. Mỗi khoá chỉ một việc đang chờ / đang chạy; bấm nhiều lần trả lại việc đang chạy.
   - `ix_jobs_cho`: hàng chờ theo `created_at`.
   - Riêng project: `ux_jobs_zip_khoa` (một file ZIP chỉ giải nén một lần).

2. **Bộ chạy việc dùng chung.**
   - C#: `JobWorker<TDbContext>` ở `shared/persistence/Jobs`. Service đăng ký bằng `AddBackgroundJobs<TDbContext>()` + `AddJobHandler<THandler>()`.
   - Python: `app/viec_nen.py`, gọi trong vòng `viec_cho`.
   - Hai bên cùng luật:
     - Nhận **một** việc bằng `UPDATE … WHERE id = (SELECT … FOR UPDATE SKIP LOCKED) RETURNING id` rồi commit ngay, để giao diện thấy "đang làm". Nhiều bản sao service không tranh nhau.
     - Việc nhận được: `queued` đã tới hạn thử, **hoặc** `processing` quá `jobs.lease` mà còn lượt (worker trước chết giữa chừng).
     - Handler làm việc và chốt `done` **cùng transaction** với dữ liệu nghiệp vụ (mẫu từ ZIP, file kết quả, `review_results`).
     - Lỗi nghiệp vụ (`ViecNenLoiException` / `ViecLoi`) → `failed` ngay; thử lại cũng vô ích.
     - Lỗi kỹ thuật → còn lượt thì về `queued`, thử lại sau 30 giây × 2^(lần − 1), tối đa 10 phút. Hết `jobs.max_attempts` → `failed`, handler dọn thứ còn lại (vd xoá file ZIP).
     - Việc `processing` quá `jobs.lease` mà hết lượt → `failed`.
     - Service tắt giữa chừng → việc về `queued`, không tính lần thử đó.

3. **Xuất kết quả bỏ RabbitMQ.** Bỏ event `export.requested`, consumer `ExportRequestedProcessor` và queue `project-svc.export-requested`. `POST .../exports` chỉ ghi một dòng `jobs` (kind `export`) rồi trả 202. Bỏ setting `export.job_timeout`: việc kẹt đã có lease + số lần thử lo.

4. **API không đổi.** Frontend vẫn thấy trạng thái cũ:
   - xuất kết quả: `done` → `ready`;
   - xem lại bài: `queued` / `processing` → `pending`, `done` → `ready`;
   - ZIP: giữ `queued` / `processing` / `done` / `failed`.

5. **Settings mới** (nhóm Kỹ thuật): `jobs.lease` (mặc định 30 phút), `jobs.max_attempts` (3), `jobs.worker_idle` (2 giây).

```
 API ─► INSERT jobs (queued) ─► 202
 JobWorker / viec_nen (mỗi vòng):
   failed các việc processing quá lease + hết lượt
   UPDATE jobs SET processing, attempts+1 WHERE id = (… FOR UPDATE SKIP LOCKED) ─► commit
   handler(kind) ─► dữ liệu nghiệp vụ + jobs done ─► commit
        ├─ lỗi nghiệp vụ ─► failed
        └─ lỗi kỹ thuật ─► queued, next_attempt_at = now + 30s·2^(n−1) │ hết lượt ─► failed + dọn
```

**Migration.**
- project: `BangViecNenChung` tạo `jobs`, chép `export_jobs` (`ready` → `done`; file, vân tay, số mẫu vào `result`) và `zip_imports` (`processed_count` → `progress`; số ảnh, số bỏ qua vào `result`), rồi xoá hai bảng cũ.
- quality: `008_bang_viec_nen_chung.sql` tạo `jobs`, chép `review_jobs` (`pending` → `queued`, `ready` → `done`), rồi xoá bảng cũ.
- Lưu trữ dự án ở quality xoá các dòng `jobs` của dự án thay cho `review_jobs`.

**Đánh đổi.**
- Phần riêng từng loại nằm trong jsonb nên database không kiểm kiểu. Mỗi loại có lớp đọc / ghi riêng (`ThamSoXuat` / `KetQuaXuat`, `ThamSoZip` / `KetQuaZip`) và unit test cho chúng.
- Hai bản cài đặt bộ chạy (C# và Python) phải giữ cùng luật. Test hai bên cùng kiểm giãn cách thử lại và giá trị trạng thái.
- Bỏ RabbitMQ cho xuất kết quả thì mất DLQ. Bù lại có thử lại có giãn cách, số lần tối đa, lý do lỗi bằng lời người dùng trên chính dòng việc, và người dùng bấm làm lại.

**Kiểm thử.**
- Unit `BackgroundJobTests` (persistence): vòng đời, thử lại, trả lại khi tắt service, cắt lý do lỗi, giãn cách thử lại.
- Unit `ViecZipTests` / `ViecXuatTests` (project): kiểm khoá ZIP chống dùng file dự án khác, mã mẫu cố định, payload / result.
- pytest `test_viec_nen.py`: giãn cách, cắt lỗi, handler `review` đã đăng ký, trạng thái giống bên C#.
- E2E [e2e_viec_nen.py](../tests/e2e/e2e_viec_nen.py) kiểm dòng `jobs` (kind, `done` sau một lần thử, khoá chống trùng). [e2e_cham_va_uy_tin.py](../tests/e2e/e2e_cham_va_uy_tin.py) kiểm việc `review` `done` còn hạn.

### 3.47. Sổ cái dạng "lần chuyển": một bảng lịch sử, bỏ chuỗi băm, bỏ khoá toàn cục (12/2026)

**Vấn đề.** Sổ cái cũ có hai bảng lịch sử: `journal_entries` (đầu bút toán: `type`, `reference`, `description`, `seq`, `prev_hash`, `hash`) và `journal_lines` (số tiền có dấu theo từng tài khoản). Ba điểm thừa:
- Chuỗi băm SHA-256 chỉ phát hiện người **có quyền chủ DB** sửa lén. Trigger cấm `UPDATE/DELETE/TRUNCATE` đã chặn mọi đường ghi bình thường. Đổi lại, mọi lần ghi phải đọc hash của bút toán trước, nên phải xếp hàng sau **một khoá toàn cục** (`pg_advisory_xact_lock`): hai labeler rút tiền, hai người thuê ký quỹ cũng phải chờ nhau.
- "Tổng mỗi bút toán = 0" chỉ được kiểm trong code và lúc đối soát. Database không tự chặn được một bút toán lệch.
- `invoice_counters` chỉ để cấp số hoá đơn, trong khi chính bảng `invoices` đã có đủ thông tin.

**Đã cân.**
- **A. Giữ hai bảng, chỉ bỏ hash.** Sửa ít nhất nhưng vẫn là hai bảng lịch sử.
- **B. Một bảng "dòng" có dấu** (`entry_id, type, reference, account_code, amount ≠ 0`). Gần code cũ, nhưng `type/reference` lặp trên mọi dòng và "tổng = 0" vẫn không do DB chặn.
- **C. Một bảng "lần chuyển"** (`from_account → to_account`, `amount > 0`). **Được chọn** (người dùng chốt 04/12), cùng với bỏ `invoice_counters` và bỏ khoá toàn cục.

**Quyết định.**

1. **Bảng `transfers`** thay `journal_entries` + `journal_lines`:

| Cột | Ý nghĩa |
|---|---|
| `id` | bigint identity — thứ tự ghi sổ (thay `seq`) |
| `type`, `reference` | Sự việc gốc, vd `RewardPayout` + `attempt:{id}`. Các hàng của cùng sự việc chung cặp này |
| `from_account`, `to_account` | Tiền đi từ đâu sang đâu |
| `amount` | Luôn > 0 (`ck_transfers_amount_duong`), nguồn ≠ đích (`ck_transfers_khac_tai_khoan`) |
| `created_at` | Thời điểm ghi |

Index: `ux_transfers_su_viec (type, reference, from_account, to_account)` UNIQUE (chống ghi trùng), `ix_transfers_from (from_account, id)`, `ix_transfers_to (to_account, id)` (lịch sử ví). Không lưu `description`: mô tả sinh từ `type` (`Transfer.MoTa`). Trigger `tg_transfers_cam_sua` / `tg_transfers_cam_truncate` giữ luật "chỉ được thêm".

Ví dụ thưởng một bài đạt (thưởng 100.000đ, phí 30%): trước là 1 dòng `journal_entries` + 3 dòng `journal_lines` (−130.000, +100.000, +30.000); nay là 2 hàng `escrow:project:P → labeler:B:pending 100.000` và `escrow:project:P → platform:fee 30.000`.

2. **Domain.** `Postings` trả về một `Posting` (gói các lần chuyển cùng `(type, reference)`, không lưu DB). `Posting.ThayDoiSoDu()` cộng dồn vào − ra theo từng tài khoản, sắp theo mã.

3. **Khoá theo hàng thay khoá toàn cục** (`LedgerWriter`):
   - `GhiAsync`: tạo (nếu chưa có) rồi `SELECT … FOR UPDATE` các tài khoản của posting **theo thứ tự mã** (`ORDER BY code COLLATE "C"`); *sau đó* mới kiểm `(type, reference)` đã ghi chưa. Hai giao dịch cùng sự việc chạm cùng tài khoản, nên giao dịch sau chờ giao dịch trước commit rồi mới kiểm và thấy hàng đã ghi. Tiếp theo là `UPDATE` có điều kiện số dư, rồi INSERT các hàng.
   - Chỗ phải "đọc rồi quyết định" khoá hàng nghiệp vụ trước: ký quỹ dự án (`KhoaKyQuyAsync` — trả thưởng, chi cổng link, đóng / hoàn ký quỹ, ghi điều khoản), lệnh rút (`KhoaLenhRutAsync` — admin duyệt / từ chối, kết quả cổng), ví khả dụng (xin rút, đặt ký quỹ). Lô cổng link nhận lượt bằng `FOR UPDATE SKIP LOCKED`; giữ doanh thu link vi phạm khoá các khoản treo của link.
   - Giao dịch ghi nhiều posting (trả thưởng cả dự án, lô cổng link) khoá trước **mọi** tài khoản sẽ chạm trong một lượt theo thứ tự mã, nên không vòng chờ với giao dịch một posting.

4. **Số hoá đơn = `MAX(number) + 1` theo ký hiệu** (ký hiệu có năm, vd `C26TDA`), tính trong transaction xuất hoá đơn sau `LOCK TABLE invoices IN SHARE ROW EXCLUSIVE MODE` (đọc vẫn chạy, hai lần xuất cùng lúc thì lần sau chờ). Rollback thì không có dòng nào, số đó được cấp lại, nên vẫn không nhảy số. `UNIQUE (serial, number)` chặn thêm một lớp. Bỏ bảng `invoice_counters`. *(Cách cấp số này lẫn bảng `invoices` đã bỏ ở mục 3.72.)*

5. **Đối soát** (từ 3.48 là job chạy nền, không còn quét bảng lúc mở trang) còn ba luật: `balance = Σ vào − Σ ra` (FULL JOIN, bắt cả tài khoản thiếu dòng `accounts`), tổng số dư = 0, không tài khoản âm trừ cổng. API trả `transferCount`, `grandTotal`, `balanceMismatches`, `negativeAccounts` (bỏ `entryCount`, `unbalancedEntries`, `brokenChain`). Lịch sử ví (`GET /ledger/me/transactions`) giữ khuôn cũ, thêm `counterpartyAccount`; mỗi lần chuyển vào / ra tài khoản của mình là một dòng (+ / −).

**Đánh đổi.**
- Mất khả năng phát hiện người có quyền chủ DB **tắt trigger** rồi sửa lén. Còn đối soát (`balance ≠ Σ vào − Σ ra` lộ ra nếu chỉ sửa một phía) và audit của admin-svc.
- Tài khoản dùng chung (`platform:fee`, `payout:in_flight`) vẫn là điểm xếp hàng: mọi lần trả thưởng đều cộng vào `platform:fee`. Song song thật sự chỉ có giữa các giao dịch không chung tài khoản: ký quỹ của các người thuê khác nhau, giải phóng treo của các labeler khác nhau, đọc trạng thái ký quỹ của các dự án khác nhau. Chưa đo lại NC-B-06 sau thay đổi.
- Hai giao dịch nhiều posting có thể vẫn chờ vòng nếu một khoản hoa hồng giới thiệu (người giới thiệu chỉ biết giữa chừng) chạm tài khoản đang bị giữ. PostgreSQL tự phát hiện deadlock, huỷ một bên, consumer thử lại. Không mất hay trùng tiền vì cả transaction rollback.

**Chuyển dữ liệu.** Migration `SoCaiChuyenKhoan` chép sổ cũ sang `transfers`: mỗi bút toán cũ có đúng một dòng âm (một nguồn → nhiều đích) hoặc đúng một dòng dương (nhiều nguồn → một đích, như đảo rút có thuế), nên tách được thành các lần chuyển. Bút toán không tách được thì migration dừng. Số dư `accounts` giữ nguyên. Trên stack demo: 3.388 bút toán / 7.854 dòng → 4.466 lần chuyển, số dư 1.652 tài khoản không đổi.

**Kiểm thử.**
- Unit `DoubleEntryTests` (ledger): chặn số tiền ≤ 0, chuyển vào chính nó, hai lần chuyển cùng chiều trong một posting; mọi luồng tiền cân bằng; thay đổi số dư sắp theo mã; loại nào cũng có mô tả.
- E2E [e2e_so_cai_chuyen_khoan.py](../tests/e2e/e2e_so_cai_chuyen_khoan.py): hình dạng các lần chuyển của nạp / thưởng / rút; hai người rút cùng lúc; một người bấm rút 6 lần cùng lúc (đúng 3 lệnh, 3 lần 409); 5 request cùng `Idempotency-Key` → 1 lệnh; CHECK / trigger của database; lịch sử ví; đối soát.

### 3.48. Đối soát tiền bằng job: bản sao ClickHouse, khép sổ từng ngày, đối soát ba bên với cổng, quét tiền treo (12/2026)

**Vấn đề.** Đối soát ở 3.47 chạy **đồng bộ** mỗi lần admin mở trang chủ, gồm ba truy vấn quét toàn bộ `transfers` và `accounts` (`Σ vào − Σ ra` theo từng tài khoản, tổng số dư, tài khoản âm). Ở quy mô lớn (hàng chục triệu lần chuyển), mỗi lần mở trang là vài phút CPU/IO trên chính DB đang ghi tiền. Trong lúc đó có thể chưa có ai nhìn kết quả. Ngoài ra còn ba lỗ hổng:
- Không ai đối chiếu với **cổng thanh toán**. Cổng đã thu tiền mà hệ thống không ghi, hoặc hệ thống ghi "đã chi" mà cổng không chuyển, thì sổ nội bộ vẫn cân.
- Tiền **nằm treo** ở tài khoản trung gian không bị phát hiện: lệnh rút đã duyệt nhưng cổng không trả kết quả, ký quỹ của dự án đã đóng vẫn còn tiền, khoản treo đến hạn mà worker không giải phóng.
- Kiểm theo kiểu "toàn bảng một lần" không cho biết lệch **từ ngày nào**.

**Đã cân** (lưu bản tổng hợp ở đâu để job đối soát chạy trên đó):
- **A. Tổng theo tháng.** Ít dòng nhất, nhưng lệch thì phải dò cả tháng, và tháng chưa hết thì chưa có gì để chốt.
- **B. Không lưu, job quét Postgres theo khoảng.** Không thêm kho, nhưng vẫn đè lên DB ghi tiền, và mỗi lần đối chiếu toàn bộ vẫn là quét toàn bảng.
- **C. Chép lịch sử sang ClickHouse, khép sổ theo ngày** (số dư cuối ngày từng tài khoản). **Được chọn.** Lệch thì biết ngày nào, ngày đã khép không phải tính lại, phép so nặng chạy trên ClickHouse. Người dùng chốt thêm hai việc: **quét tiền treo** và **đối soát ba bên với cổng**.

**Cách các hệ thống tiền lớn làm.** Ngân hàng, ví điện tử và cổng thanh toán đều đối soát **theo lô sau khi khép sổ ngày** (end-of-day close), không đối soát trên đường ghi:
1. **Khép sổ ngày.** Chốt số dư cuối ngày; ngày sau tính tiếp từ đó.
2. **Đối soát ba bên với file quyết toán** (settlement report) của cổng/ngân hàng: cổng ↔ lệnh trong hệ thống ↔ sổ cái, khớp theo mã lệnh.
3. **Theo dõi tài khoản trung gian** (clearing/suspense). Tiền không được nằm ở đó quá hạn; quá hạn thì thành việc cho người xử lý.
4. Lệch thì **tạo việc cho người xử lý**, không tự sửa sổ.

Mục này làm theo đúng bốn điểm đó.

**Quyết định.**

1. **Bản sao sổ cái trên ClickHouse** (database `ledger` trên `ch-gate`, user riêng `ledger_ch`):
   - `ChepSoCaiWorker` chạy mỗi `ledger.ch_copy_interval` (10 giây). Đọc `transfers` theo trang `(created_at, id)` bằng index mới `ix_transfers_created_at`, mỗi lô `ledger.ch_copy_batch` (5.000) hàng.
   - Mỗi vòng đọc lùi **15 giây** so với mốc đã chép, để không sót giao dịch commit trễ (`id`/`created_at` cấp trước nhưng commit sau). Bảng `transfers` trên ClickHouse là `ReplacingMergeTree` theo `(ngay, id)`, chép trùng thì tự gộp.
   - Cột `ngay` = ngày giờ Việt Nam (`toDate(created_at, 'Asia/Ho_Chi_Minh')`).
   - Sổ cái **không phụ thuộc** ClickHouse để chuyển tiền. ClickHouse chết thì job dừng, API đối soát trả `khong_ro`, nạp/rút/trả thưởng vẫn chạy.

2. **Khép sổ ngày** (`DoiSoatSoCaiWorker`, mỗi `ledger.reconcile_interval` = 5 phút). Ngày Việt Nam D được khép sau nửa đêm + `ledger.reconcile_close_after` (15 phút); mỗi vòng tối đa 31 ngày, theo thứ tự:
   1. Bắt kịp bản sao (một vòng chép), rồi đẩy tổng vào/ra **theo tài khoản** của ngày D từ Postgres sang bảng tạm `pg_bien_dong` và so với `transfers FINAL` trên ClickHouse.
   2. Lệch thì **chép lại cả ngày** rồi so lại. Vẫn lệch (bản sao có hàng mà Postgres không có, tức lịch sử bị xoá) thì ghi kết quả `loi`, báo đội kỹ thuật và **dừng**, không khép các ngày sau.
   3. Dựng `so_du_ngay`: số dư cuối D = số dư cuối D−1 + vào − ra.
   4. Kiểm **số dư Postgres tại cuối ngày D** cho các tài khoản có biến động: số dư hiện tại − các lần chuyển sau cuối ngày. Phần "sau cuối ngày" lọc bằng `id ≥ (id đầu tiên có created_at ≥ cuối ngày)`, đi theo index `(to_account, id)` / `(from_account, id)`, không quét bảng. Kết quả đẩy sang `pg_so_du` và so trên ClickHouse. Đồng thời kiểm không tài khoản nào âm, trừ `gateway:*`.
   - Mọi lần đọc Postgres đều trong transaction `REPEATABLE READ READ ONLY` (một ảnh chụp nhất quán) và đẩy sang ClickHouse theo lô, nên RAM của ledger-svc không phình theo số tài khoản.

3. **Đối chiếu toàn bộ** mỗi `ledger.reconcile_full_every` (7 ngày), hoặc khi admin bấm "Đối chiếu toàn bộ":
   - **Mọi** tài khoản, kể cả tài khoản lâu không có biến động: đi theo khoá chính `accounts` từng trang, so số dư Postgres tại cuối ngày đã khép với `so_du_ngay`.
   - Kiểm lại `ledger.reconcile_sample_days` (3) **ngày cũ chọn ngẫu nhiên**: số lần chuyển trên Postgres phải bằng bản sao đã khép. Khác nhau nghĩa là lịch sử bị sửa sau khi khép. Trigger "chỉ được thêm" đã chặn đường thường, nên đây là lớp bắt người có quyền chủ DB tắt trigger, bù cho chuỗi băm đã bỏ ở 3.47.

4. **Quét tiền treo** sau mỗi vòng:
   - Lệnh rút `Requested` (đã duyệt, tiền ở `payout:in_flight`) quá `ledger.stuck_payout_after` (1 ngày) → ~~việc tay `rut_tien_treo`~~ **đổi ở 3.66**: event `withdrawal.payout_overdue` một lần mỗi lệnh, notification báo cả vai trò admin. Đếm bằng index lọc `ix_withdrawals_dang_chi`, chọn lệnh cần báo bằng `ix_withdrawals_cho_bao_qua_han`.
   - Ký quỹ của dự án đã đóng còn tiền quá `ledger.stuck_escrow_after` (3 ngày) → việc tay `ky_quy_con_tien`. Dùng index lọc `ix_accounts_ky_quy_con_tien` (`code LIKE 'escrow:%' AND balance <> 0`), chỉ chạm vài dòng.
   - Khoản treo `Held` quá hạn `ledger.stuck_hold_after` (6 giờ) → cảnh báo kỹ thuật `tien_treo_qua_han` (worker giải phóng có thể đã dừng; không phải việc nghiệp vụ).
   - `ActionId` của việc tay **tất định** theo khoá (`MaCoDinh.Tu("rut_tien_treo:" + id)`). admin-svc ghi `ON CONFLICT (action_id) DO NOTHING`, nên quét lại nhiều lần vẫn chỉ một việc.

5. **Đối soát nạp / rút với sổ cái** (payment-svc, `DoiSoatCongWorker`, mỗi `payment.gateway_reconcile_interval` = 10 phút). Ngày D được đối soát sau nửa đêm + `payment.gateway_reconcile_after` (1 giờ, chờ sổ cái ghi xong), theo từng kênh. Bản đầu có thêm phía **cổng** (file quyết toán, chỉ cổng giả lập có); đã bỏ ở 3.49.
   - **B — payment:** lệnh nạp / lệnh chi `Succeeded` trong ngày, theo `completed_at` (index lọc `ix_intents_thanh_cong`, `ix_payouts_thanh_cong`).
   - **C — sổ cái:** view `v_chuyen_cong` của ledger_db (lần chuyển `Deposit` / `WithdrawalComplete` chạm `gateway:*`). payment-svc đọc qua role chỉ đọc `payment_reader`, theo luật 3.32 (view của chủ + role chỉ đọc, không bảng bản sao).
   - Khớp theo `(chiều, mã lệnh)`. Giao dịch chỉ có ở một bên được tra thêm **ngày khác** trước khi báo, vì giao dịch sát nửa đêm có thể rơi sang hai ngày ở hai bên. Mỗi trường hợp còn lại thành **một việc tay** `doi_soat_cong`, viết bằng lời thường: "Nạp tiền thành công nhưng ví chưa được cộng…", "Ví được cộng tiền nạp nhưng không có lệnh nạp thành công…", "Số tiền thanh toán khác số tiền ghi sổ…".
   - Kết quả lưu `gateway_reconciliations` (khoá `(day, provider)`; hàng `provider = '*'` là tổng ngày và đánh dấu ngày đã xong), ghi cùng transaction với outbox của việc tay.
   - Admin bấm "đối soát lại ngày X" (`POST /payments/admin/reconciliation/run?day=`): chạy lại được ngày đã xong, vd sau khi đội kỹ thuật sửa xong một lệnh lệch.

6. **Một job một lúc trên nhiều bản chạy.** Mỗi job giữ `pg_try_advisory_lock` (phiên) trên DB của service: ledger dùng khoá 3480001 (chép) và 3480002 (đối soát), payment dùng 3480011. Bản không lấy được khoá thì bỏ vòng đó.

7. **Báo đội kỹ thuật.** Event mới `ops.reconciliation_alert` `{area, day, kind, count, summary}` → notification-svc gửi email tới `ops.alert_email`. Chống báo trùng theo `(ngày, loại)` — ~~trong RAM~~ **bền ở bảng `reconciliation_alerts`, nhắc tối đa mỗi 24 giờ (3.66)**; lần kiểm sau mà sạch loại đó thì xoá dòng, để lỗi tái diễn được báo lại.

8. **Trang admin "Đối soát tiền"** (`/admin/doi-soat`) — **đã bỏ ở 3.66**, API giữ cho đội kỹ thuật / kiểm thử; mô tả cũ: bảng từng ngày của sổ nội bộ, lần đối chiếu toàn bộ gần nhất, tiền treo, bảng đối soát nạp / rút theo ngày và kênh. Lời thường; chi tiết kỹ thuật (mã tài khoản, mã lệnh) để trong mục thu gọn "dành cho đội kỹ thuật". Trang chủ admin chỉ đọc kết quả đã lưu (`GET /ledger/admin/reconciliation` không còn quét bảng).

**Không chọn: chia bảng `transfers` theo tháng (partition).** Postgres bắt mọi ràng buộc UNIQUE của bảng chia phải chứa khoá chia. `ux_transfers_su_viec (type, reference, from_account, to_account)` là thứ chống ghi trùng tiền (3.47), nên thêm `created_at` vào sẽ làm cùng một sự việc ghi lại ở thời điểm khác thành hai hàng hợp lệ. Bản sao ClickHouse đã gánh phần đọc nặng; Postgres giữ một bảng với index theo tài khoản.

**Đánh đổi.**
- Kết quả đối soát **chậm tối đa một ngày** (+15 phút). Lệch trong ngày hôm nay chỉ thấy khi khép ngày, hoặc khi admin bấm "Đối chiếu toàn bộ", vì lần này so số dư **hiện tại** với lịch sử.
- Thêm ClickHouse vào đường đối soát (không vào đường tiền). Bản sao có thể chậm vài giây; bước khép ngày tự chép bù.
- Không đối chiếu với file quyết toán của cổng (3.49): chỉ bắt lệch giữa payment và sổ cái.
- Ngưỡng tiền treo nhỏ nhất là 15 phút (ràng buộc setting), nên e2e phải lùi giờ lệnh rút trong DB để giả lập "đã treo 2 ngày".

**Số liệu trên stack demo** (sau khi triển khai, 05/12):
- Khép sổ 24/11 → 04/12: mọi ngày khớp; riêng ngày 03/12 có 2.901 lần chuyển trên 1.063 tài khoản.
- Đối chiếu toàn bộ 1.719 tài khoản và kiểm lại 3 ngày cũ: khớp.
- Đối soát nạp / rút: mọi kênh khớp payment ↔ sổ cái (số liệu đo lúc còn cổng giả lập; seed hiện nạp bằng chuyển khoản thủ công).

**Kiểm thử.**
- Unit `DoiSoatTests` (ledger): ngày Việt Nam, chưa qua giờ chờ thì chưa khép, khép từ ngày có giao dịch đầu tiên, chọn ngày kiểm lại không trùng và lặp lại được, mã việc tất định.
- Unit `DoiSoatCongTests` (payment): hai bên khớp, chỉ một bên / lệch tiền, cùng mã khác chiều, ghi trùng, giao dịch sát nửa đêm.
- E2E [e2e_doi_soat.py](../tests/e2e/e2e_doi_soat.py), 36 kiểm:
  - Kết quả có sẵn và khớp; bản sao ClickHouse đủ số lần chuyển của ngày đã khép.
  - Sửa thẳng số dư một tài khoản → đối chiếu toàn bộ báo lệch đúng tài khoản và gửi email đội kỹ thuật; trả lại → khớp.
  - Payment có lệnh nạp thành công mà sổ cái không ghi → đối soát lại ngày đó báo lệch, tạo một việc tay (đối soát lại không tạo trùng); xoá → khớp (sửa ở 3.49, trước đây là "cổng báo giao dịch hệ thống không có").
  - Rút tiền, lùi giờ lệnh → việc "rút tiền treo" đúng người; admin bấm "Đã chuyển" → lệnh hoàn tất, hết treo.
- [chay_hoi_quy.py](../tests/e2e/chay_hoi_quy.py) kết thúc bằng một lần đối chiếu toàn bộ, để phủ cả giao dịch hôm nay.

### 3.49. Bỏ cổng giả lập; chi tiền rút bằng tay qua admin; đối soát nạp / rút chỉ còn payment ↔ sổ cái (12/2026)

**Bối cảnh.**
- payment-svc có một **cổng giả lập** (`sandbox`, chỉ Development) cùng trang "VNPay" / "MoMo" giả, để chạy luồng nạp trong E2E.
- `PayoutWorker` chi tiền rút qua `IPaymentProvider`, nhưng chỉ cổng giả lập cài interface này. Lệnh rút "thành công" chỉ vì cổng giả lập nói vậy.
- Phía cổng của đối soát ba bên (3.48) cũng chỉ có nhờ sổ `sandbox_gateway_txns` của cổng giả lập.
- Chiều nạp đã tích hợp cổng thật VNPay, MoMo, ZaloPay. Chiều chi chưa tích hợp API chi hộ của cổng nào.

Cổng giả lập vì vậy làm dữ liệu, trang admin và kết quả đối soát hiện những thứ không có trong vận hành thật.

**Quyết định.**

1. **Xoá cổng giả lập và mọi thứ đi kèm:**
   - Code: `SandboxPaymentProvider`, `IPaymentProvider`, `CongGiaLapController` / `TrangGiaLap`, `IBaoCaoQuyetToan` + `SoCongGiaLap`.
   - Dữ liệu và cấu hình: bảng `sandbox_gateway_txns`, route `/payments/sandbox/*` ở gateway, cấu hình `PaymentProviders:Sandbox`.
   - Danh sách cổng còn lại = {vnpay, momo, zalopay} (setting `payment.enabled_providers`), cộng chuyển khoản thủ công luôn mở. Cổng thật chỉ mở khi `.env` có khoá.
   - Tạo lệnh nạp không chọn cổng → `400 thieu_cong` (trước đây mặc định sandbox).

2. **Chi tiền rút bằng tay.** Bỏ `PayoutWorker` cùng hai setting `payment.payout_interval` và `payment.payout_lookup_after`. `payout.requested` giờ chỉ tạo lệnh chi `Requested` trong hàng chờ. Admin chuyển khoản ở ngân hàng rồi bấm một trong hai nút:
   - **Đã chuyển:** `POST /payments/admin/payouts/{id}/paid {bankTxnRef}`.
     - Lệnh chi thành `Succeeded` và phát `payout.completed` (provider `manual_transfer`, `providerTxnId` = mã giao dịch ngân hàng).
     - Ledger chuyển `payout:in_flight → gateway:manual_transfer`.
   - **Không chuyển được:** `POST /payments/admin/payouts/{id}/fail {reason}`.
     - Lệnh chi thành `Failed` và phát `payout.failed`.
     - Ledger chuyển ngược, toàn bộ tiền về ví người nhận.
   - **Chốt lệnh bằng `xmin`.** Hai admin bấm cùng lúc thì một người thắng, người kia nhận `409 lenh_chi_da_chot`.
   - **Một mã giao dịch ngân hàng chỉ dùng cho một lệnh.** Index duy nhất `ux_payouts_provider_txn` chặn trùng, trả `409 ma_giao_dich_trung`.
   - **Hàng chờ không quét bảng.** Đọc qua index lọc `ix_payouts_cho_chi (created_at) WHERE status = 'Requested'`, phân trang.
   - **Lệnh chờ quá lâu.** Quá `ledger.stuck_payout_after` thì ledger phát `withdrawal.payout_overdue` (3.66; trước đây là việc tay `rut_tien_treo`), admin nhận một thông báo chung dẫn vào mục "Chi tiền rút".

3. **Đối soát nạp / rút chỉ còn hai bên.** `DoiSoatCongService` so lệnh `Succeeded` của payment với `v_chuyen_cong` của sổ cái, theo từng kênh (vnpay, momo, zalopay, manual_transfer).
   - Ba loại lệch: `chua_ghi_so` (payment thành công, sổ cái chưa ghi), `so_cai_khong_co_lenh`, `lech_tien_so_cai`.
   - Bảng `gateway_reconciliations` bỏ ba cột `gateway_status`, `gateway_count`, `gateway_total_vnd`.
   - Bỏ cảnh báo kỹ thuật `khong_lay_duoc_bao_cao`.

4. **Seed và E2E dùng chuyển khoản thủ công.**
   - Nạp tiền bằng `nap_chuyen_khoan` trong `tro_giup.py`: tạo lệnh → báo đã chuyển → admin duyệt. Dưới ngưỡng tự duyệt thì hệ thống duyệt luôn.
   - Lệnh rút hoàn tất bằng `chi_tien_rut`, tức admin bấm "Đã chuyển".

**Migration `ChiTayBoCongGiaLap`:**
- Lệnh chi `Sending` cũ trả về `Requested`.
- Xoá bảng `sandbox_gateway_txns` và hai cột `attempts`, `sent_at`.
- Đổi tên `last_error` → `failure_reason`, thêm cột `reviewed_by`.

**Đánh đổi.**
- **Tiền rút không còn tự động.** Người nhận chờ theo tốc độ admin xử lý hàng chờ. Khi tích hợp API chi hộ của một cổng thì thêm lại một worker gọi cổng, dùng cùng lệnh chi và cùng event; luồng tay giữ làm đường dự phòng.
- **Đối soát mất phía cổng.** Muốn so với file quyết toán của VNPay / MoMo / ZaloPay phải tải file qua kênh riêng của từng cổng, việc này chưa làm. Hiện chỉ bắt được lệch giữa payment và sổ cái.
- **E2E không còn chạy hết luồng cổng.** Luồng "trả tiền trên cổng → IPN đúng chữ ký → cộng tiền" không chạy end-to-end nữa.
  - Chữ ký và IPN của từng cổng được phủ bằng unit test `VnPayTests`, `MoMoTests`, `ZaloPayTests`.
  - `e2e_cong_thanh_toan.py` chỉ kiểm ký URL, IPN giả bị từ chối và lệnh hết hạn khi `.env` có khoá cổng.

**Kiểm thử.**
- Unit `PayoutTests` (payment): xác nhận đã chuyển phải có mã giao dịch; không chuyển được phải có lý do; lệnh đã chốt không đổi được nữa.
- E2E:
  - [e2e_tong_the.py](../tests/e2e/e2e_tong_the.py): rút → admin xác nhận đã chuyển → `Completed`. Lệnh khác bị đánh dấu không chuyển được thì hoàn về ví; bấm "Đã chuyển" sau đó → 409.
  - [e2e_cong_thanh_toan.py](../tests/e2e/e2e_cong_thanh_toan.py): quyền vào hàng chờ chi.
  - [e2e_doi_soat.py](../tests/e2e/e2e_doi_soat.py): lệnh nạp thành công mà sổ cái không ghi → lệch và một việc tay. Lệnh rút chưa được chuyển quá hạn → "rút tiền treo"; admin bấm "Đã chuyển" → hết treo.
  - [e2e_so_cai_chuyen_khoan.py](../tests/e2e/e2e_so_cai_chuyen_khoan.py): lần chuyển `payout:in_flight → gateway:manual_transfer` chỉ có sau khi admin xác nhận.

### 3.50. Cổng link bỏ câu đã loại; người thuê là cá nhân xác minh CCCD (bỏ KYB); bỏ thuế (12/2026)

**Bối cảnh.**
- **Câu bị loại vẫn được phát qua cổng link.** project-svc loại một câu (`samples.excluded_at`, người thuê loại sau khi câu bị labeler báo lỗi; trước 3.65 còn tự loại khi đủ `task.report_auto_exclude` người báo). Nhưng gate đã nạp câu đó vào bộ nhớ từ trước, nên khách vượt link vẫn nhận câu đó tới khi gate nạp lại cả dự án. Người thuê bị trừ tiền cho câu chính họ không muốn gán nữa.
- **Người thuê không phải doanh nghiệp.** Người đăng dự án là một **cá nhân** thuê người gán nhãn. Hồ sơ KYB (tên công ty, mã số thuế, giấy phép kinh doanh, bảng `business_profiles`, các event `business.*`) bắt người dùng khai những thứ họ không có.
- **Thuế làm sai phạm vi.** Khấu trừ 10% TNCN khi rút, hoá đơn GTGT, mã số thuế người bán / người mua, XML theo Thông tư 78 là một mảng nghiệp vụ riêng. Làm dở thì số liệu sai luật, còn làm đúng thì cần kê khai, ký số và gửi cơ quan thuế — ngoài phạm vi hiện tại.

**Quyết định.**

1. **Gate bỏ câu đã loại ở lần đọc lại kế tiếp (cách A).**
   - Migration project `GateBoMauDaLoai`:
     - `v_gate_samples` thêm điều kiện `excluded_at IS NULL`.
     - View mới `v_gate_excluded (sample_id, project_id, excluded_at)`, cấp `SELECT` cho `gate_reader` (đọc view của chủ dữ liệu, 3.32).
     - Index một phần `ix_samples_excluded_at WHERE excluded_at IS NOT NULL`.
   - `NguonCongLink` đọc `v_gate_excluded` **tăng dần** theo `excluded_at >= mốc đã đọc − 1 phút`, có `LIMIT`, không quét lại cả bảng. `GateCatalog` gỡ các câu đó khỏi bộ nhớ (`BoMauDaLoaiAsync`), không nạp lại cả dự án.
   - **Nộp phiên chỉ tính câu còn hiệu lực.** Phiên mở trước lúc loại mà nộp sau thì `GateService` chỉ đếm câu gate còn giữ. Từ đó suy ra tiền (`LuatCongLink.TinhTien`) và `LabelCount` trong `gate.solved`. Khách vẫn qua được link.
   - **Tiền đã trả không đụng tới.** Câu đã được trả qua cổng trước lúc loại vẫn giữ nguyên trong sổ cái; không có bút toán ngược.
   - Catalog nội bộ của gate trả thêm `realSamples` (số câu thật đang phát) để admin và E2E thấy câu đã rơi.

2. **Người thuê là cá nhân, điều kiện publish là xác minh danh tính bằng CCCD.**
   - Bỏ KYB:
     - Code: `KybController`, entity `BusinessProfile`, các event `business.kyb_submitted` / `business.verified` / `business.kyb_rejected`, route `/kyb/*` ở gateway.
     - Thông báo `kyb_ket_qua` và setting `identity.kyb_file_max_bytes`.
     - Migration identity `BoHoSoDoanhNghiep` xoá bảng `business_profiles`.
   - Người thuê dùng chung luồng xác minh danh tính của mọi người dùng (`/me/identity-verification`, ảnh CCCD hai mặt trong bucket riêng `identity-docs`, setting `identity.document_file_max_bytes`). Admin duyệt ở cùng một trang xác minh danh tính.
   - Claim **`identity_verified`** thay `kyb_verified`. project-svc kiểm claim của chính người gọi khi publish, sai thì trả `409 chua_xac_minh_danh_tinh`. Lý do dùng claim giữ nguyên như K3 (3.11): đây là trạng thái một chiều, về chính người gọi, nên không cần gọi đồng bộ và không cần bản sao.
   - Hiển thị và watermark:
     - Chữ hiển thị đổi "doanh nghiệp" → "người thuê"; định danh nội bộ (vai trò `business`, cột `business_id`, tài khoản sổ cái `business:{id}`) giữ nguyên để không phải đổi dữ liệu.
     - Watermark media in họ tên người thuê thay tên công ty.
     - Ảnh phát cho khách vượt link chỉ in mã phiên. gate bỏ `TenDoanhNghiepCong`, không còn gọi identity lấy tên.

3. **Bỏ thuế khỏi toàn hệ thống — ngoại lệ duy nhất của nguyên tắc "thiết kế cho quy mô thật".**
   - **Rút tiền:**
     - Không khấu trừ. Người nhận được đúng `amount_vnd`.
     - Bỏ tài khoản sổ cái `platform:tax_withheld` và hai setting `ledger.withdraw_tax_threshold_vnd`, `ledger.withdraw_tax_percent`.
     - Migration ledger `BoThue` xoá `withdrawals.tax_vnd`, `net_vnd`.
     - Migration payment `LenhChiBoSoThucNhan` đổi `payouts.net_vnd` → `amount_vnd`. Event `payout.*` mang `AmountVnd`.
   - **Hoá đơn phí nền tảng:**
     - Không còn hoá đơn GTGT. Hoá đơn ghi phí nền tảng từng dự án trong tháng cùng bảng kê thù lao chi hộ; người mua là họ tên đã xác minh của người thuê và email.
     - Migration `BoThue` xoá `vat_percent`, `total_net_vnd`, `total_vat_vnd`, `seller_tax_code`, `buyer_tax_code`, `buyer_address`.
     - Bỏ setting `invoice.vat_percent`, `invoice.seller_tax_code` và API `GET /ledger/invoices/{id}/xml`.
     - **Cập nhật (C30, mục 3.72):** hoá đơn tự xuất cũng đã bỏ hẳn (worker, bảng `invoices`, API `/ledger/invoices/*`); thay bằng màn Thống kê chi tiêu của người thuê và bản kê xuất khi bấm, ghi rõ "Bảng kê phí dịch vụ — không phải hoá đơn giá trị gia tăng".
   - **Hướng phát triển:**
     - Khấu trừ thuế TNCN khi chi trả cho cá nhân, kèm chứng từ khấu trừ.
     - Hoá đơn GTGT điện tử có ký số và gửi cơ quan thuế.
     - Mã số thuế người thuê (khi họ muốn hoá đơn đứng tên tổ chức).
     - Khi làm, thêm lại tài khoản `platform:tax_withheld` và cột thuế trên lệnh rút / hoá đơn bằng migration mới, không sửa lịch sử đã ghi.

4. **Seed.** Xoá volume (`down -v`) rồi seed lại, nên không còn dữ liệu của cổng giả lập (3.49) hay hồ sơ KYB. Kịch bản thêm hai người thuê (biz3, biz4) và sáu dự án lấy từ dữ liệu công khai thật (`shared/seeding/du-lieu-that`):

   | Dự án | Người thuê | Trạng thái | Dữ liệu và công cụ |
   |---|---|---|---|
   | P9 | biz3 | Running | Ảnh giống chó / mèo (Oxford-IIIT Pet), có câu vàng |
   | P10 | biz3 | PendingApproval | Phân loại rác 6 nhóm (TrashNet) |
   | P11 | biz4 | Running | Sắc thái tiêu đề tin tức |
   | P12 | biz4 | Running | Bình luận sản phẩm: cảm xúc + khía cạnh |
   | P13 | biz4 | Draft | Gỡ băng ghi âm nguyên file |
   | P14 | biz3 | Running | So sánh cặp câu tiếng Anh |

   Tài khoản seed đổi sang `nguoithue{1..4}@crowd.local`, đều đã xác minh danh tính.

**Đánh đổi.**
- **Cách A chậm tối đa một chu kỳ đọc lại** (`gate.cache_refresh_interval`). Trong khoảng đó câu đã loại vẫn có thể được phát. Phiên nộp sau thì không bị tính tiền câu đó, nhưng phiên đã nộp trước lúc gate đọc lại thì vẫn tính.
  - Cách B — gate nghe event loại câu — nhanh hơn nhưng thêm một consumer và một event.
  - Cách C — trả lại tiền câu đã phát — phải làm bút toán ngược cho tiền đã chia cho chủ link.
  - Cả hai đều không đáng so với độ trễ vài giây.
- **Không xác minh pháp nhân.** Nền tảng chỉ biết người thuê là ai (CCCD), không biết họ đại diện tổ chức nào. Hoá đơn vì vậy đứng tên cá nhân.
- **Thuế là phần duy nhất làm "cho đủ chạy".** Ở quy mô thật, nền tảng chi trả cho cá nhân bắt buộc phải khấu trừ và kê khai, nên mục này phải làm trước khi vận hành thương mại (van-de-can-giai-quyet M-11, G-02).

**Kiểm thử.**
- E2E [e2e_cong_bo_cau_loai.py](../tests/e2e/e2e_cong_bo_cau_loai.py):
  - Gate nạp 4 câu thật. Hai labeler báo cùng một câu → câu bị loại, có trong `v_gate_excluded`, không còn trong `v_gate_samples`.
  - Gate còn 3 câu mà không nạp lại cả dự án; 15 phiên mới không phiên nào có câu đó.
  - Phiên mở trước, nộp sau → `gate.solved` chỉ đếm câu còn hiệu lực.
- E2E [e2e_xac_minh_thong_bao.py](../tests/e2e/e2e_xac_minh_thong_bao.py) (đổi từ `e2e_kyb_thong_bao.py`):
  - Người thuê chưa xác minh publish → 409 `chua_xac_minh_danh_tinh`.
  - Nộp CCCD → bị từ chối → nộp lại → được duyệt → làm mới token → publish được; thông báo và email kết quả.
- E2E [e2e_hoa_don.py](../tests/e2e/e2e_hoa_don.py): hoá đơn không tách VAT, người mua không có mã số thuế, API XML cho cơ quan thuế trả 404 *(hoá đơn đã bỏ ở 3.72 — E2E này cần viết lại cho màn Thống kê chi tiêu)*.
- Unit:
  - `ThongBaoTests` (14 loại thông báo).
  - Snapshot hợp đồng event (bỏ `business.*`, đổi `payout.*`).
  - Snapshot seed (`KichBanSeedTests`: 41 ảnh rác, 12 ảnh thú cưng).

### 3.51. Cổng link thu phí một đầu (12/2026)

**Bối cảnh.** Đến 3.50, cổng link thu phí **hai đầu**:
- người thuê trả đơn giá + phí cho mỗi nhãn;
- người chia sẻ chỉ nhận đơn giá − phí;
- nền tảng giữ 2 × phí.

Với đơn giá 1.000đ, phí 30%: ký quỹ trừ 1.300đ, sharer nhận 700đ, nền tảng 600đ. Hai chỗ thu phí khó giải thích cho cả hai phía, và khác với kênh người làm bài (người thuê trả phí, labeler nhận trọn thưởng).

**Quyết định.** Phí nền tảng **chỉ thu ở người thuê**. Người chia sẻ nhận **trọn đơn giá**.

| Mỗi nhãn thật | Trước (hai đầu) | Nay (một đầu) |
|---|---|---|
| Ký quỹ bị trừ | đơn giá + phí = 1.300 | đơn giá + phí = 1.300 (không đổi) |
| Người chia sẻ | đơn giá − phí = 700 | **đơn giá = 1.000** |
| Nền tảng | 2 × phí = 600 | **phí = 300** |

- Chỉ đổi `LuatCongLink.TinhTien` của gate. Ký quỹ, ngân sách cổng, `ChiPhiMotLuot` và ledger không đổi: ledger vẫn chuyển `SharerAmountVnd` cho sharer và `PlatformAmountVnd` cho `platform:fee`, tổng vẫn bằng đơn giá + phí.
- Hoa hồng giới thiệu vẫn là `link.referral_percent` × tiền sharer, **lấy từ phần nền tảng** và không vượt phần đó: min(10% × 1.000, 300) = 100đ/nhãn.
- Phí = 0 thì nền tảng không nhận gì từ lượt đó, và không có hoa hồng giới thiệu.

**Đánh đổi.** Doanh thu nền tảng từ cổng link giảm một nửa (600 → 300 mỗi nhãn với phí 30%). Muốn giữ mức cũ thì tăng `fee.platform_percent` — người thuê thấy rõ con số phải trả, người chia sẻ không bị trừ.

**Kiểm thử.**
- Unit `LuatCongLinkTests.Tien_mot_luot_phi_mot_dau`: 2 nhãn × 1.000, phí 300 → sharer 2.000, nền tảng 600, ký quỹ 2.600; phí 0 → nền tảng 0.
- E2E [e2e_p2.py](../tests/e2e/e2e_p2.py): sharer treo 2.000 mỗi lượt 2 nhãn; người giới thiệu thêm 200; thống kê doanh thu ước tính 6.000 cho 3 lượt; link vi phạm giữ lại 6.000.

### 3.52. Bỏ treo tiền: mọi khoản thu vào thẳng ví khả dụng (12/2026)

**Bối cảnh.** Đến 3.51, tiền của người chia sẻ link và hoa hồng giới thiệu **treo** `ledger.hold_duration` (72 giờ) ở `labeler:{id}:pending`, rồi `HoldReleaseWorker` mới chuyển sang `labeler:{id}:available`. Thưởng bài đạt cũng đi qua cùng cơ chế, nhưng `ledger.reward_hold` = 0 nên được giải phóng ngay. Thời gian treo là để admin kịp **giữ doanh thu** của link vi phạm (đặc tả 2.4, cũ): admin vô hiệu hoá link thì các khoản đang treo chuyển sang `platform:withheld`.

Người dùng quyết định bỏ treo cho dễ hiểu. Khi link vi phạm, chọn **phương án A**: chỉ vô hiệu hoá link, không thu hồi tiền đã trả. Hai phương án còn lại bị loại: B (thu hồi từ số dư khả dụng còn lại) cần ghi doanh thu theo link và chỉ lấy lại được phần chưa rút; C (cho số dư âm thành nợ) phá luật "chỉ tài khoản cổng thanh toán được âm".

**Quyết định.**

| | Trước | Nay |
|---|---|---|
| Thưởng bài đạt | `escrow → labeler:pending`, rồi giải phóng ngay (`HoldRelease`) | `escrow → labeler:available` (một lần chuyển) |
| Doanh thu cổng link | `escrow → labeler:pending`, treo 72 giờ | `escrow → labeler:available` |
| Hoa hồng giới thiệu | `platform:fee → labeler:pending`, treo 72 giờ | `platform:fee → labeler:available` |
| Link vi phạm | Khoản đang treo của link → `platform:withheld` | Chỉ vô hiệu hoá link; tiền đã trả không thu hồi |
| Bảng | `holds` (trạng thái Held / Released / Withheld, `release_at`) | `earnings` (khoản thu, **không** trạng thái) |
| Event | `funds.held` + `hold.expired` | `funds.earned` (một event: tiền đã vào ví khả dụng) |

- **Sổ cái:** bỏ tài khoản `labeler:{id}:pending` và `platform:withheld`, bỏ loại chuyển khoản `HoldRelease` và `RevenueWithheld`.
- **Bảng `earnings` thay `holds`.** Cột: `id`, `source_id`, `kind` (`ProjectReward` / `GateClick` / `Referral`), `link_id`, `labeler_id`, `project_id`, `amount_vnd`, `earned_at`. Không giữ tiền; mỗi dòng là chỉ mục nghiệp vụ của một lần chuyển vào ví khả dụng, ghi cùng transaction. Bảng vẫn cần cho bốn việc:
  - chống trả trùng: `UNIQUE (source_id, kind)` (VD-M-02);
  - đếm số bài đã trả thưởng của dự án dưới khoá ký quỹ (VD-M-03). Index mới `ix_earnings_du_an (project_id, kind)`, vì trước đây phép đếm này không có index riêng;
  - tổng tiền đã kiếm qua cổng link, làm điều kiện hoa hồng (VD-L-05). Không còn khoản bị giữ, nên tổng này chỉ tăng;
  - thống kê thu nhập theo ngày / dự án (FL-11), index `ix_earnings_thu_nhap (labeler_id, earned_at)`.
- **Bỏ:** `HoldReleaseWorker`; consumer `link.disabled` của ledger; trường `WithholdRevenue` của `link.disabled` và của `POST /links/admin/{id}/disable`; năm setting `ledger.hold_duration`, `ledger.reward_hold`, `ledger.hold_release_interval`, `ledger.hold_release_batch_size`, `ledger.stuck_hold_after`; bước "khoản treo quá hạn" của job quét tiền nằm chờ (3.48). Job đó vẫn quét lệnh rút chờ chuyển quá lâu và ký quỹ còn tiền của dự án đã đóng.
- **API:** `GET /ledger/me/balance` bỏ `pendingVnd`. `GET /ledger/projects/{id}/cost` bỏ `heldVnd`. Lịch sử ví không còn dòng "Hết thời gian treo".
- **notification:** nghe `funds.earned` (queue `notification-svc.funds-earned`), vẫn gộp như trước, tiêu đề "Bạn vừa nhận tiền". **admin:** báo cáo tổng quan tính `labelerPayoutsVnd` từ `funds.earned`; mặc định `admin.audit_excluded_types` thay `funds.held,hold.expired` bằng `funds.earned`.
- **Hợp đồng event:** ngoại lệ thứ sáu ghi trong [CATALOG.md](../contracts/events/CATALOG.md) (đổi trên v1, chưa có production).
- **Không đổi:** `payout:in_flight`. Đây là tiền rút đang chuyển, không phải treo thu nhập; nó cần để trả lại ví khi chuyển khoản thất bại. Ký quỹ dự án cũng giữ nguyên: đó là tiền người thuê giữ cho dự án của họ.

**Đánh đổi.**
- Trại click (người thật được thuê, hoặc AI vượt câu vàng) có thể rút tiền ngay; không còn khoảng thời gian để giữ lại doanh thu. Chốt chặn còn lại là **duyệt lệnh rút**: lệnh lớn hơn `ledger.withdraw_auto_approve_max_vnd` (2.000.000đ) luôn chờ admin. Muốn admin xem nhiều lệnh hơn thì hạ ngưỡng này.
- Phát hiện traffic bất thường (đặc tả 2.4: spike, referrer giả, dải IP tập trung) **chưa làm**. Đây là lớp bảo vệ chính cần có tiếp theo, để báo admin trước khi họ duyệt lệnh rút.
- Đặc tả sửa theo: 2.4 bỏ "giữ doanh thu" khi vi phạm; 2.11 / FM-04 bỏ "thời gian treo ví".

**Dữ liệu.** Migration ledger `BoTreoTien`: bỏ `holds`, tạo `earnings`, không chuyển dữ liệu cũ. DB chỉ chứa seed: xoá và seed lại. Seed ledger bỏ bước "giải phóng khoản treo đến hạn".

**Kiểm chứng.**
- Unit ledger: lần chuyển thưởng / cổng link / hoa hồng đều vào `labeler:available`; không còn `:pending`.
- TLA+ `TienVaDongDuAn`: bỏ biến `treo` và action `GiaiPhongTreo`, khoản chi vào thẳng `khaDung`. Cả 6 biến thể vẫn đúng kỳ vọng (`dung` không vi phạm; các biến thể lỗi vẫn bắt đúng bất biến).
- E2E:
  - [e2e_p2.py](../tests/e2e/e2e_p2.py): sharer **khả dụng** 2.000 mỗi lượt 2 nhãn; người giới thiệu thêm 200; số dư không còn `pendingVnd`; link vi phạm bị vô hiệu hoá nhưng tiền của sharer giữ nguyên; không có tài khoản `:pending` hay `platform:withheld`.
  - [e2e_so_cai_chuyen_khoan.py](../tests/e2e/e2e_so_cai_chuyen_khoan.py): thưởng là một lần chuyển `escrow → labeler:available`; không có `HoldRelease`.
  - Các bài e2e từng đặt `ledger.reward_hold = 0` bỏ dòng đó; truy vấn `holds` đổi sang `earnings`.

### 3.53. Cổng link: cùng luật công cụ với project-svc, hết lượt thì không mở link đích, khoá Turnstile qua .env (12/2026)

**Vấn đề.**
- **Hai luật chọn dự án lệch nhau.** project-svc cho publish dự án bật cổng link khi mọi công cụ thuộc setting `gate.allowed_tools` (mặc định `classification,pairwise,number,bbox,keypoint,span`). gate-svc lại có luật cứng riêng: chỉ ảnh / văn bản / cặp, chỉ phân loại chọn một hoặc so sánh cặp. Dự án khung, nhập số, phân loại nhiều lớp, âm thanh, video publish được, người thuê đặt ngân sách cổng, nhưng gate âm thầm bỏ qua: ngân sách nằm im, không ai báo.
- **Không còn dự án nào phục vụ được thì khách vẫn sang link đích**, chỉ phải chờ đếm ngược. Người chia sẻ có traffic mà nền tảng không thu được nhãn nào. Người dùng chốt: hết lượt thì không đưa link đích.
- **Khoá Turnstile cố định trong appsettings.** Code gọi `siteverify` thật của Cloudflare, nhưng cả dev lẫn demo đều dùng khoá test (mọi token đều đạt), muốn dùng khoá thật phải sửa file trong repo.

**Quyết định.**
1. **Gate đọc `gate.allowed_tools`.** `LuatCongLink.LyDoKhongHoTro(tapNhan, congCuChoPhep)` chỉ còn kiểm: mọi công cụ thuộc setting. Bỏ luật cứng về loại dữ liệu và "chọn một".
   - `GateCatalog` đọc setting mỗi lần nạp lại (`gate.cache_refresh_interval`). Admin bỏ một công cụ khỏi setting → dự án đang chạy có công cụ đó rời cổng ở lần nạp kế tiếp; publish mới bị chặn như cũ.
   - Trang vượt link dùng chung component workspace của labeler, media-svc đã phát được ảnh / âm thanh / video có watermark cho khách (`NguoiXem.Khach`), nên không cần thêm gì ở frontend.
2. **Hết lượt.** Cổng đang bật (`gate.enabled`) mà không dự án nào phục vụ được (hết ngân sách, câu đủ `gate.max_labels_per_sample` nhãn, chỉ còn dự án của chính chủ link, không công cụ nào hợp setting):
   - `POST /g/{code}/sessions` → **409 `het_luot`** "Hiện đã hết lượt, vui lòng liên hệ admin.". Không lưu phiên, không có token, **không mở link đích**.
   - Vẫn ghi một dòng `click_events` `kind = view`, `outcome = khongCoCauHoi`, để người chia sẻ thấy lý do trong thống kê `outcomes` (truy vấn gom theo kết cục giờ lấy mọi dòng có `outcome`, không chỉ dòng `submit`).
   - Phiên đã phát mà dự án rời cổng trước lúc nộp (không còn đáp án vàng để chấm) → `submit` cũng trả `het_luot`, ghi dòng `submit / khongCoCauHoi`.
   - Giữ nguyên: admin **tắt hẳn** cổng (`gate.enabled = false`) thì trang chỉ đếm ngược rồi mở link đích, đúng mô tả của setting. Khách đạt câu vàng nhưng mọi câu thật bị loại giữa chừng (3.50) vẫn lấy được link — khách đã làm bài.
3. **Turnstile cấu hình qua `.env`.** Turnstile miễn phí. `docker-compose.demo.yml` truyền `TURNSTILE_SITE_KEY` / `TURNSTILE_SECRET_KEY`; để trống thì dùng khoá test của Cloudflare (bắt buộc cho E2E, vì E2E gửi token giả). gate chết lúc khởi động nếu bật Turnstile mà thiếu khoá, và ghi cảnh báo nếu còn dùng khoá test.

**Đánh đổi.**
- Khách có thể gặp công cụ khó hơn (khung, điểm) và trượt câu vàng nhiều hơn. Muốn giữ cổng chỉ cho câu dễ thì admin thu hẹp `gate.allowed_tools`; luật nằm ở một chỗ.
- Hết lượt làm link của người chia sẻ "chết" cho tới khi có dự án mới hoặc người thuê nạp thêm ngân sách. Đây là chủ ý: không có nhãn thì không có lý do mở link.

**Kiểm thử.**
- Unit `LuatCongLinkTests.Du_an_len_cong_khi_moi_cong_cu_nam_trong_gate_allowed_tools`: mặc định nhận khung / nhiều lớp / âm thanh; công cụ ngoài danh sách bị loại; thu hẹp setting thì khung rời cổng.
- E2E [e2e_p2.py](../tests/e2e/e2e_p2.py):
  - [7b] đặt `gate.allowed_tools = pairwise` → dự án phân loại rời cổng, tạo phiên trả 409 `het_luot`; trả lại setting → dự án lên cổng lại.
  - [8] hết ngân sách → 409 `het_luot` đúng câu thông báo (trước đây là bộ câu rỗng rồi mở link).
  - [9] thống kê `outcomes` có `khongCoCauHoi`.

### 3.54. Cổng link: trạng thái chung nằm ở Redis, nộp bài là một script nguyên tử, relay hai nhóm, dữ liệu cũ thì tạm ngừng (12/2026)

**Vấn đề.** Rà lại toàn bộ đường đi của một lượt vượt link (từ lúc phát câu tới lúc tiền vào ví) thấy các chỗ có thể lệch:

| # | Chỗ lệch | Hậu quả |
|---|---|---|
| L1 | Relay đọc stream bằng tên consumer `máy-PID`. Pod chết hoặc khởi động lại đổi tên → lô đã giao nhưng chưa ACK nằm mãi trong danh sách chờ của tên cũ | Lượt đã tính tiền không bao giờ tới ledger; nhãn không tới project-svc |
| L2 | Relay làm tuần tự outbox COMMIT → ClickHouse → ACK. ClickHouse sập thì mỗi vòng ghi lại **cùng** lô vào outbox | Hàng trăm event trùng mỗi giây vào RabbitMQ (bên nhận chặn được nhưng tốn tải); stream phình vô hạn tới khi Redis đầy |
| L3 | Một lần nộp gọi Redis nhiều lệnh rời (giữ IP, tăng đếm mẫu, XADD, SET jti). Redis / pod sập giữa chừng | IP đã bị đánh dấu mà không có sự kiện: khách mất lượt, người chia sẻ mất tiền |
| L4 | Ngân sách "đã tiêu tại chỗ" (`_daTieuTaiCho`) nằm trong RAM **từng pod** | N pod cùng tiêu một ngân sách → phát vượt tới N lần; ledger từ chối phần vượt nhưng khách đã được mở link |
| L5 | Nạp lại catalog xoá `_daTieuTaiCho` rồi lấy `remaining_vnd` từ ledger — các lượt đang trên đường (stream, outbox, broker) chưa vào ledger | Khoảng mỗi 5 giây "quên" phần đang trên đường → phát vượt ngân sách |
| L6 | Pod khởi động lại mất `_daTieuTaiCho` | Như L5 |
| L7 | Hai lần nộp cùng lúc cùng đọc "còn tiền" rồi cùng trừ | Vượt ngân sách |
| L10 | DB nguồn (project / ledger / link) không đọc được → gate giữ ảnh chụp cũ **vô thời hạn** | Phát câu đã bị loại, mở link đã bị khoá, tính tiền theo đơn giá / trạng thái cũ |
| G1 | `v_gate_gold` không lọc câu vàng đã bị loại; gate chỉ bỏ câu loại khỏi danh sách mẫu | Câu vàng đã loại vẫn được phát nhưng không còn nội dung để hiện; khách bị chấm trượt oan → khoá link, tăng đếm trượt, có thể chặn IP |
| S1 | `gate.max_labels_per_sample` kiểm lúc phát câu, cộng đếm lúc nộp | Nhiều khách cùng làm một mẫu → mẫu vượt trần |
| S2 | Lượt "tự vượt" / "trùng IP" vẫn lưu nhãn và vẫn cộng đếm mẫu | Mẫu có thể đầy bởi nhãn không tốn tiền (để sau, xem Đánh đổi) |

Người dùng đề xuất: đưa catalog lên Redis để các pod đồng bộ; không đọc được nguồn thì ngừng phục vụ (fail-closed); sửa G1, S1; Redis chỉ là trạng thái đang xử lý, đĩa là bản thật. Các quyết định dưới đây giữ đúng ý đó nhưng tách **dữ liệu tham chiếu** (ít đổi, đọc nhiều) khỏi **trạng thái dùng chung** (đổi mỗi lượt).

**Quyết định.**

1. **K2 — dữ liệu tham chiếu ở RAM, trạng thái dùng chung ở Redis.** Dự án, mẫu, câu vàng, link vẫn nạp vào RAM từng pod từ view của chủ dữ liệu (3.32) — đưa cả catalog lên Redis thì mỗi lượt phải kéo vài chục khoá qua mạng mà không thêm độ đúng nào, vì chủ dữ liệu vẫn là project / ledger / link. Mọi thứ **thay đổi theo lượt** nằm ở `redis-gate`, dùng chung giữa các pod:

   | Khoá | Ý nghĩa |
   |---|---|
   | `gate:issued:{dự án}` | **Tổng** tiền cổng link gate đã phát cho dự án (chỉ tăng, không TTL) — thay `_daTieuTaiCho` |
   | `gate:sample:{id}:n` | Số nhãn cổng link đã ghi nhận cho mẫu — trần **cứng** |
   | `gate:ip:{link}:{ipNgày}`, `gate:session:*`, `gate:jti:*`, `gate:fail:*`, `gate:block:*` | Như trước (khoá `gate:linklock:*` đã bỏ ở 3.69, thêm `gate:failq:{ip}`) |

2. **Trần ngân sách thay cho "còn lại".** `v_gate_budgets` trả `cap_vnd` (trần cổng = `LEAST(gate_budget_vnd, reserved_vnd − phần dành cho labeler)`, chỉ khi ký quỹ `Active`) và `spent_vnd` (ledger đã chi), thay cho `remaining_vnd`. Gate so `cap_vnd − gate:issued` với chi phí lượt. `gate:issued` không bao giờ bị nạp lại đè lên, nên phần đang trên đường không bị "quên" (L5, L6), và mọi pod cùng một số (L4). Ledger thêm `ProjectEscrow.TranNganSachCong()`; `NganSachCongConLai()` = trần − đã chi, vẫn là chốt cuối khi chi.

3. **Nộp bài là MỘT script Lua** (`RedisGateStore.NopBaiAsync`): xoá phiên (một request thắng) → tăng đếm từng mẫu, mẫu nào vượt trần thì trả lại và bỏ khỏi lượt (S1) → giữ IP (`SET NX PX`) → so `cap − issued ≥ chi phí` rồi `INCRBY` → `XADD` sự kiện kèm kết cục (`kq`) và danh sách câu được ghi nhận (`nhan`) → `SET` jti. Redis chạy script nguyên tử và ghi hiệu ứng vào AOF thành một khối: sập ở đâu thì hoặc có đủ, hoặc không có gì (L3, L7). Request chỉ ghi **mục nháp** (nhãn của mọi câu thật, đơn giá); relay gọi `SuKienCong.HoanTat` lọc nhãn theo `nhan` và dựng `click.validated` khi `kq = tinhTien` — tiền tính đúng theo số câu script đã ghi nhận.
   - Thứ tự phân loại giữ như `LuatCongLink.PhanLoai`: không câu → tự vượt → trùng IP → hết ngân sách → tính tiền. Tự vượt không giữ IP.
   - Khoá `gate:issued` của dự án chưa có (Redis mất dữ liệu) → script trả `chua_khoi_tao`, API trả **503 `cong_tam_ngung`**, phiên giữ nguyên để nộp lại.

4. **Khôi phục bộ đếm tiền khi Redis mất dữ liệu.** Lúc nạp catalog, dự án thiếu `gate:issued`:
   - ledger chưa chi đồng nào → `SET NX 0` ngay;
   - ledger đã chi → **không phục vụ** dự án đó, chờ `gate.budget_reseed_wait` (60 giây) **và** outbox của gate không còn event chưa gửi, rồi `SET NX` bằng số ledger đã chi. `SET NX` để nhiều pod cùng khởi tạo thì một pod thắng, không pod nào ghi đè bộ đếm đang chạy.
   - Đúng ý "xử lý hết phần tồn đọng rồi mới nạp lại": thứ cần cho tiền là ledger đã ghi hết các lượt trên đường; gate không đọc RabbitMQ, nên dùng "outbox rỗng + chờ một khoảng" làm điều kiện. *(3.75: không còn outbox cho hai event này; điều kiện là nhóm `outbox` của `gate:events` hết mục chờ.)*

5. **Độ bền Redis — D1.** `redis-gate` chạy `appendonly yes`, `appendfsync everysec`, `maxmemory-policy noeviction` (đã có). Mất điện mất tối đa ~1 giây lượt nộp; vì cả lượt nằm trong một script nên phần mất là **trọn lượt** (khách nộp lại được), không bao giờ là nửa lượt. Bản production (kế hoạch): **D3** — replica + Sentinel, `WAIT 1` sau script nộp bài để lượt đã báo "đạt" luôn có ở hai máy.

6. **Relay hai nhóm đọc (C1).** *(Đã thay phần outbox Postgres bởi 3.75: nhóm `outbox` gửi thẳng Kafka.)* Stream `gate:events` có hai consumer group độc lập: `outbox` (nhãn + tiền → outbox Postgres, nay: Kafka) và `clickhouse` (dòng `click_events`). ClickHouse sập không còn kéo outbox ghi lại (L2). Nhóm cũ `relay` bị xoá lúc khởi động; mục nó chưa xong vẫn còn trong stream và hai nhóm mới (đọc từ `0-0`) xử lý lại — bên nhận chặn trùng.

7. **Không bỏ rơi mục (L1).** Mỗi vòng relay: đọc mục đã giao cho chính mình chưa ACK → `XAUTOCLAIM` mục của consumer khác im lặng quá `gate.event_claim_idle` (60 giây) → đọc mục mới.
   - Lô lỗi thì thử **từng mục**. Mục vẫn lỗi trong khi đích còn sống (có mục khác cùng vòng ghi được, hoặc kiểm tra kết nối đích thành công) và đã thử `gate.event_max_deliveries` (10) lần → **để riêng** sang `gate:events:dead` (giới hạn ~100.000 mục). Nhóm outbox còn phát `manual_action.required` (kind `luot_vuot_link_khong_ghi_duoc`, mã việc cố định theo id mục) để admin thấy lượt có nhãn / tiền chưa ghi được. Mục có nội dung không đọc được thì để riêng ngay.
   - Đích sập (Postgres / ClickHouse không trả lời) thì **không để riêng gì cả**: giữ nguyên trong stream, đích sống lại thì ghi tiếp.

8. **Dọn stream.** `DonStreamWorker` mỗi 10 giây `XTRIM MINID` tới mục nhỏ nhất mà **cả hai** nhóm chưa xong. Stream dài quá `gate.event_stream_max` (1.000.000) thì bỏ phần **thống kê** chưa ghi (chỉ nhóm clickhouse) và ghi log lỗi; **không bao giờ** bỏ mục nhóm outbox chưa xong. Consumer không còn mục chờ và im lặng quá 1 giờ bị xoá.

9. **Dữ liệu cũ thì tạm ngừng (L10).** `GateCatalog.QuaCu`: lần nạp thành công gần nhất cũ hơn `gate.catalog_max_age` (15 giây = 3 chu kỳ nạp 5 giây) → `/g/*` và `/go/*` trả **503 `cong_tam_ngung`** (`Retry-After: 30`), `/health/ready` trả 503 `stale` để load balancer rút pod. Nạp lại thành công là phục vụ tiếp. Nạp vẫn là "tất cả hoặc không": lỗi giữa chừng thì giữ nguyên ảnh chụp cũ (trong hạn tuổi).

10. **Câu vàng bị loại (G1) — ba lớp.**
    - View: migration project `CauVangBoMauDaLoai` thêm vào `v_gate_gold` điều kiện `samples.ingest_state = 'ready' AND excluded_at IS NULL`.
    - Bộ nhớ: lần đọc tăng dần `v_gate_excluded` (3.50) bỏ mẫu khỏi **cả** danh sách mẫu **lẫn** đáp án vàng; lúc nạp, câu vàng không còn nội dung mẫu cũng bị bỏ.
    - Lúc nộp: chỉ chấm câu vàng còn đáp án. Phiên không còn câu vàng nào để kiểm → **409 `cau_hoi_doi`** "Bộ câu hỏi vừa thay đổi. Tải lại trang để nhận bộ câu hỏi mới.": không tính trượt, không khoá link, không mở link đích (chưa chứng minh làm thật).

11. **Setting mới** (nhóm kỹ thuật, catalog có **210 khoá**): `gate.event_claim_idle` (60 giây), `gate.event_max_deliveries` (10 lần), `gate.event_stream_max` (1.000.000 lượt), `gate.catalog_max_age` (15 giây), `gate.budget_reseed_wait` (60 giây). Mô tả `gate.cache_refresh_interval` ghi rõ: tạm dừng dự án / loại câu / khoá link có hiệu lực chậm nhất sau khoảng này, còn hết ngân sách có hiệu lực ngay.

**Đánh đổi.**
- Mỗi lần phát câu thêm một round-trip Redis (đọc `gate:issued` + đếm các mẫu ứng viên trong một lệnh); mỗi lần nộp vẫn một round-trip (script). Đổi lại số tiền phát ra đúng giữa mọi pod.
- Fail-closed nghĩa là DB nguồn sập quá 15 giây thì **cả cổng** ngừng, kể cả link không liên quan tới dự án bị ảnh hưởng. Chọn vậy theo yêu cầu: thà khách chờ còn hơn trả tiền / phát câu theo dữ liệu sai. Muốn chịu lỗi lâu hơn thì tăng `gate.catalog_max_age`.
- Redis mất trắng trong lúc dự án `spent = 0` còn lượt trên đường → khởi tạo 0, gate có thể phát vượt đúng phần đang trên đường; ledger từ chối phần vượt (khách đã mở link nhưng người chia sẻ không được trả lượt đó). Chấp nhận vì cần Redis mất trắng **và** dự án chưa từng được chi.
- **S2 để sau:** lượt tự vượt / trùng IP vẫn lưu nhãn (đã qua câu vàng) và vẫn chiếm trần nhãn mỗi mẫu. Hướng sửa: tách trần "nhãn tính tiền" và "nhãn miễn phí", hoặc không lưu nhãn của lượt không tính tiền.
- Phát hiện traffic bất thường vẫn chưa làm (3.52).

**Kiểm chứng.**
- Unit gate `SuKienCongTests`: tính tiền chỉ theo câu script ghi nhận, `ClickId` = `click_id` của dòng thống kê; trùng IP / hết ngân sách / tự vượt lưu nhãn nhưng không có `click.validated`; mọi mẫu đầy thì không có nhãn; JSON hỏng → null; so sánh id stream theo số (`9-0 < 10-0`). Unit ledger: `TranNganSachCong()` = `LEAST(gate_budget, reserved − phần labeler)`.
- E2E [e2e_cong_bo_cau_loai.py](../tests/e2e/e2e_cong_bo_cau_loai.py) [4]: hai labeler báo lỗi câu vàng v1 → `v_gate_gold` không còn v1, gate còn 1 câu vàng, 10 phiên mới không có v1; phiên mở trước lúc loại nộp → 409 `cau_hoi_doi`, khách vẫn mở phiên mới trên **cùng** link (không bị khoá oan). 16/16 pass.
- E2E [e2e_p2.py](../tests/e2e/e2e_p2.py): ngân sách đọc `cap_vnd − spent_vnd`; [12] (stack demo) tắt DB project 7 giây vẫn phục vụ; quá `gate.catalog_max_age` → `/g` 503 `cong_tam_ngung`, `/health/ready` 503, `/internal/catalog` `stale = true`; bật lại → phục vụ tiếp. 85/85 pass.
- Thử tay trên stack demo: dừng gate, thêm một mục và giao cho consumer giả `pod-chet` ở cả hai nhóm → sau ~60 giây gate `XAUTOCLAIM`, ghi ClickHouse, danh sách chờ về 0; mục JSON hỏng → mỗi nhóm một bản trong `gate:events:dead`, admin có việc "Một lượt vượt link chưa ghi được nhãn hoặc tiền".
- Khởi động gate mới trên dữ liệu cũ (chưa có `gate:issued`): dự án đã chi 10.400đ bị tạm ngừng phát câu, chờ rồi khởi tạo bằng số ledger đã chi.

### 3.55. Thông báo toàn hệ thống lưu một lần; vé WebSocket ký, không lưu; giới hạn tốc độ email hàng loạt (12/2026)

**Vấn đề.**

| # | Chỗ cũ | Hậu quả ở quy mô thật (1 triệu người dùng) |
|---|---|---|
| N1 | `system.announcement` chép ra **mỗi người nhận một dòng** `notifications` (`GhiHangLoatAsync`) | Mỗi thông báo toàn hệ thống thành 1 triệu dòng cùng nội dung; 10 thông báo ≈ 10 lần bảng user |
| N2 | Cả việc chép nằm trong **một transaction** của consumer: đọc 1 triệu người nhận, 1 triệu insert, 1 triệu `pg_notify` | Transaction kéo dài nhiều phút, phình WAL; lỗi giữa chừng → rollback toàn bộ → giao lại → chạy lại từ đầu → rơi vào DLQ: **không ai nhận được** |
| N3 | Có email thì thêm 1 triệu dòng `Pending`, `EmailWorker` gửi dồn hết tốc lực | Nhà cung cấp email chặn / đánh dấu spam vì gửi dồn |
| N4 | Vé WebSocket lưu trong bảng `realtime_tickets` (insert khi phát, `DELETE … RETURNING` khi dùng) | Mỗi lần mở WebSocket là một lượt ghi + một lượt xoá trên DB chung với thông báo; sau mỗi lần deploy hàng trăm nghìn người nối lại cùng lúc → hàng nghìn lượt ghi / giây + dòng chết chờ vacuum |

**Quyết định.**

1. **Thông báo phát chung dùng lại bảng `notifications`, `user_id` mang mã dành riêng.** `00000000-0000-0000-0000-000000000001` = mọi người, `…0002` = mọi labeler, `…0003` = mọi người thuê (hằng số `PhatChung` trong code). Không bao giờ trùng user thật vì id user là UUID v7 (bắt đầu bằng mốc thời gian). Consumer `system.announcement` ghi **một** dòng + **một** `pg_notify`, transaction vài mili giây. `audience` lạ → lỗi → DLQ (event sai hợp đồng), không nuốt im.
2. **Đọc thì ghép.** `GET /notifications/me` và `unread-count` lấy `user_id = tôi OR user_id = ANY(<mã phát chung khớp vai trò trong JWT>)` — chỉ mục `(user_id, created_at)` sẵn có dùng được cho cả hai. Người đăng ký sau vẫn thấy thông báo phát chung còn trong hạn giữ (`notification.retention_days`).
3. **Đã đọc của dòng phát chung = con trỏ của từng người.** Bảng nhỏ `broadcast_cursors (user_id PK, read_upto)`: dòng phát chung có `created_at <= read_upto` là đã đọc; chưa có con trỏ = chưa đọc cái nào. `POST /{id}/read` với dòng phát chung đẩy con trỏ tới `created_at` của dòng đó; `read-all` đẩy tới bây giờ. Upsert `GREATEST` nên hai tab cùng đọc không làm con trỏ lùi. Dòng phát chung **không bao giờ** có `read_at` (dùng chung cho mọi người). Tối đa một dòng mỗi người, chỉ khi người đó đã đọc; `RetentionWorker` xoá con trỏ cũ hơn hạn giữ (trước mốc đó không còn thông báo phát chung nào).
4. **Realtime theo vai trò.** Vé mang vai trò của JWT; mỗi kết nối nhớ vai trò. Listener thấy mã phát chung → đẩy tới mọi kết nối **trên instance đó** có vai trò khớp (một `NOTIFY` cho cả đối tượng, như pub/sub theo kênh). Mỗi kết nối có khoá gửi riêng (WebSocket không cho hai lệnh gửi cùng lúc — trước đây hai thông báo đến cùng lúc cho một người có thể làm lỗi kết nối).
5. **Email phát chung là một đợt có con trỏ, có giới hạn tốc độ.** Dòng phát chung `email_state = Pending` đại diện cho cả đợt; cột mới `email_cursor` giữ `user_id` người nhận cuối đã xử lý. Mỗi lô `EmailWorker` (khoá dòng `FOR UPDATE SKIP LOCKED`) đọc một trang `v_contacts` theo `user_id` tăng dần (keyset, `WHERE user_id > con trỏ … LIMIT`, không OFFSET), bỏ qua ai tắt email loại `he_thong`, gửi, ghi con trỏ, hẹn lô sau `= số email đã gửi × 60 / notification.broadcast_email_per_minute` giây. Trang ngắn hơn cỡ lô → hết người nhận → `Sent`. Gửi lỗi cho một người → email đó chuyển sang `transactional_emails` (tự thử lại giãn dần) — chỉ người lỗi mới có dòng riêng. Email cá nhân / giao dịch luôn gửi trước, không bị giới hạn này.
6. **Vé WebSocket ký HMAC, không lưu.** `vé = base64url({u, r, e}) + "." + base64url(HMAC-SHA256(khoá, "crowd.realtime-ticket.v1." + phần đầu))`. Pod nào cũng kiểm được (khoá chung `Realtime:TicketKey`, ≥ 32 byte, `.env` `NOTIFICATION_TICKET_KEY`, thiếu thì dừng khởi động); sửa `u` thì chữ ký sai; so sánh thời gian hằng. Bỏ bảng `realtime_tickets` và phần dọn vé.

**Đánh đổi.**
- **Vé dùng lại được trong thời hạn** (`notification.realtime_ticket_ttl`, mặc định 30 giây): ai lấy được vé trong 30 giây đó mở được WebSocket nghe thông báo của người kia. Vé chỉ mở được WebSocket thông báo, không gọi được API nào khác. Giảm rủi ro: gateway / proxy không ghi query string vào log. Muốn dùng một lần thì phải có chỗ lưu dùng chung (Postgres như cũ, hoặc Redis riêng) — không chọn.
- Đọc một thông báo phát chung mới hơn thì các thông báo phát chung **cũ hơn** cũng tính là đã đọc (con trỏ chỉ một mốc). Admin chỉ gửi vài thông báo, chấp nhận.
- Vai trò lấy từ JWT / vé lúc xin: người vừa đổi vai trò thấy thông báo phát chung của vai trò mới sau khi làm mới token / nối lại WebSocket.
- Email phát chung at-least-once như email thường: gửi xong một lô mà commit lỗi → lô đó gửi lại.
- Dòng `he_thong` cũ (mỗi người một bản, tạo trước 3.55) giữ nguyên tới hết hạn giữ.
- Setting mới: `notification.broadcast_email_per_minute` (600 email/phút, nhóm Thông báo) — catalog **211 khoá**.

**Kiểm chứng.**
- Unit notification (`PhatChungTests`, `VeRealtimeTests`, `RealtimeHubTests`): mã dành riêng theo đối tượng, không trùng UUID v7; vai trò → mã phát chung; một dòng phát chung không đánh dấu `read_at` được; đợt email ghi con trỏ / xong; tốc độ (50 email ở 600/phút → chờ 5 giây); con trỏ chỉ đẩy lên; vé đúng / hết hạn / sửa thân giữ chữ ký cũ / khoá khác / rác → từ chối, không ném; khoá thiếu / ngắn / sai base64 → dừng khởi động; hub đẩy phát chung chỉ tới kết nối khớp vai trò, kết nối đã đóng bị bỏ.
- E2E [e2e_thong_bao_realtime.py](../tests/e2e/e2e_thong_bao_realtime.py) (stack demo) 42/42: vé dùng lại trong hạn mở được; sửa thân vé sang người khác → 4401; vé quá hạn 5 giây → 4401; không còn `realtime_tickets`. Admin gửi cho labeler → labeler nhận qua WebSocket ngay, người thuê không nhận khung nào; bảng `notifications` **đúng một dòng** `user_id = …0002`; labeler thấy chưa đọc, đếm chưa đọc +1; người thuê không thấy, đánh dấu đọc → 404; đọc → `readAt` có, đếm −1, một dòng `broadcast_cursors`, dòng phát chung không đổi; labeler đăng ký **sau** vẫn thấy; `read-all` về 0; đợt email `Sent`, labeler nhận email, labeler tắt email loại này và người thuê không nhận. Đặt 1 email/phút → sau lô đầu đợt vẫn `Pending`, lô sau hẹn ~1 phút; bỏ giới hạn → xong. Con trỏ cũ hơn hạn giữ bị xoá.
- E2E [e2e_hoan_thien.py](../tests/e2e/e2e_hoan_thien.py) [9] (thông báo cho mọi labeler + email, người thuê không nhận) 125/125.

### 3.56. Lịch sử request thay nhật ký audit; tổng quan admin đếm thẳng ở service chủ qua gRPC (12/2026)

> **Thiết kế lại ở 3.57:** bảng lịch sử (mục 4–6: một bảng hai cột JSON, admin đọc Kafka, TTL thay `DROP PARTITION`, bỏ lọc phương thức / địa chỉ), trần body (mục 2–3: request không trần, Kafka 64 MiB) và tổng quan (mục 8: chỉ ngày đã qua, chốt sẵn ở ClickHouse). Phần còn lại giữ nguyên.

**Vấn đề.**

| # | Chỗ cũ | Hậu quả |
|---|---|---|
| A1 | Queue `admin-svc.audit` bind `#` nhận mọi **event**, ghi `audit_events` | Mục tiêu ban đầu là tra lại **mọi request** của người dùng, nhưng event chỉ có khi thao tác thành công: request bị từ chối (400/401/403/409), nội dung người dùng gửi lên, và lần hệ thống gọi bên thứ ba (cổng thanh toán, Turnstile, Safe Browsing, máy chủ email) đều không có dấu vết. Khi có khiếu nại ("tôi đã bấm nạp tiền", "tôi không nhận được email") không có bằng chứng |
| A2 | `stats_daily` + `audit_counted` tổng hợp số liệu tổng quan từ event | Bản sao số liệu của service khác: event sai / mất / giao lại thì lệch, không có cơ chế đối chiếu với nguồn; thêm hẳn một bảng chống trùng chỉ để đếm |
| A3 | Nhật ký chỉ ghi thêm khối lượng lớn đặt trong Postgres | Ghi mỗi request một dòng ở quy mô 1 triệu người dùng là hàng chục triệu dòng mỗi ngày; xoá theo hạn giữ bằng `DELETE` → phình bảng, vacuum nặng |

**Quyết định.**

1. **Một bản ghi = một lần trao đổi, có chiều `from → to`.** `direction = in`: client → hệ thống, ghi ở gateway bằng middleware `GhiRequestVaoMiddleware` đứng đầu pipeline (thấy cả request bị chặn ở rate limit / xác thực). `direction = out`: hệ thống → **bên thứ ba thật**, ghi bằng `DelegatingHandler` `GhiRequestRaHandler` gắn vào HttpClient gọi ra ngoài — gate (Cloudflare Turnstile), link (Google Safe Browsing), payment (VNPay / MoMo / ZaloPay), project (nhập nguồn ngoài HTTP / Google Drive / S3, cả `NguonS3`), notification (SMTP — ghi quanh lệnh gửi, `protocol = smtp`, `method = SEND`). Gọi nội bộ giữa các service không ghi (đã có correlation id + log tập trung). Trường: `id` (UUID v7), `time`, `direction`, `protocol` (http / websocket / smtp), `from_party`, `to_party`, `service` (nơi ghi), `correlation_id`, `user_id`, `client_ip` (IPv4 bọc trong IPv6 ghi dạng IPv4), `method`, `url`, `status` (0 = không có trả lời), `duration_ms`, `error`, và cho **mỗi chiều**: header, content-type, loại body, body, kích thước, SHA-256. Thư viện dùng chung `shared/request-log` (`Crowd.BuildingBlocks.RequestLog`).
2. **Giữ nguyên mọi thứ.** Header (kể cả `Authorization`, `Cookie`), body (kể cả mật khẩu đăng nhập, nội dung thư) — không che. Chủ dự án chốt: chấp nhận rủi ro bảo mật để có bằng chứng khi tra lại. Body dạng chữ (`text/*`, JSON, XML, form, JavaScript, GraphQL) giữ nguyên tới 16 MiB, quá thì loại `text_large` chỉ giữ SHA-256 + kích thước; dạng file (ảnh, video, zip, `octet-stream`, multipart) chỉ giữ SHA-256 + kích thước — hash tính dần khi dữ liệu chảy qua (`BoGomBody`), không giữ cả file trong RAM. Không có content-type thì xét byte có phải UTF-8 hợp lệ.
3. **Ghi qua Kafka, không chặn request.** Producer: `acks=all`, idempotence, lz4, linger 20 ms, `MessageTimeoutMs = 0` (giữ trong bộ nhớ, gửi lại tới khi Kafka nhận). `Produce` không chờ — Kafka chết thì request vẫn trả ngay. Topic `request-log` 3 partition, giữ 7 ngày, message tối đa 32 MiB (tạo bởi `kafka-init`, tắt tự tạo topic); bản ghi vượt thì bỏ body chữ lớn hơn (thành `text_large`) tới khi vừa (`GhiRequestKafka.ThanhByte`). Key = `correlation_id` (các bản ghi một thao tác cùng partition).
4. ~~**ClickHouse đọc thẳng từ Kafka.**~~ (→ 3.57 mục 7) Database `request_log` (user `admin_ch`, admin tạo bảng lúc khởi động — `LichSuRequestStore.CauTaoBang`): bảng Kafka engine `kafka_requests` (JSONEachRow, `kafka_handle_error_mode = 'stream'`, group `clickhouse-request-log`) → materialized view `mv_requests` → `requests` (ReplacingMergeTree, `PARTITION BY toYYYYMMDD(time)`, `ORDER BY (time, id)`, ZSTD cho cột chữ, bloom filter cho `id` / `correlation_id` / `user_id`); dòng không đọc được → `mv_requests_loi` → `requests_loi` (giữ nguyên message để dev xem). ClickHouse dừng thì message nằm lại ở Kafka (chưa commit offset), lên lại đọc tiếp.
5. ~~**Giữ 30 ngày, xoá cả partition.**~~ (→ 3.57 mục 8: TTL của bảng) Setting `admin.request_log_retention_days` (30 — cả dev lẫn production). `LichSuRequestWorker` lúc khởi động và mỗi giờ đọc `system.parts` (user chỉ được SELECT 4 cột `database, table, partition_id, active`) → `DROP PARTITION` từng ngày cũ hơn mốc: tức thì, không quét dòng. Không dùng TTL vì TTL xoá theo lịch merge, không biết khi nào xong.
6. **Tra cứu.** `GET /admin/requests` lọc chiều / service / phương thức / kết quả (`2xx` `4xx` `5xx` `0`) / người dùng / correlation id / chuỗi trong địa chỉ / khoảng thời gian; phân trang con trỏ `before = "<ms>_<id>"`, trả `nextCursor`, **không đếm tổng** (bảng rất lớn). `GET /admin/requests/{id}` lấy mốc thời gian nằm trong UUID v7 để chỉ quét ±1 giờ quanh đó. Mọi giá trị lọc truyền bằng tham số (không ghép chuỗi); bộ lọc sai → 400; chưa cấu hình / ClickHouse dừng → 503; không có → 404. Frontend: trang "Lịch sử request" (`/admin/lich-su-request`) thay "Nhật ký hoạt động" — chiều bằng lời ("Người dùng → hệ thống", "Hệ thống → dịch vụ bên ngoài"), tên dịch vụ ngoài bằng lời, mở dòng xem header + nội dung gửi đi / nhận về, file thì hiện mã băm; "Xem các request cùng thao tác" lọc theo correlation id.
7. **Bỏ nhật ký audit.** Bảng `audit_events` (cùng trigger chỉ-ghi-thêm), `stats_daily`, `audit_counted`; `AuditConsumer`, `AuditRetentionWorker`, `GET /admin/audit`; setting `admin.audit_excluded_types`, `admin.audit_retention_days`. Queue cũ `admin-svc.audit` (+ DLQ) admin tự xoá lúc khởi động (`DonHangDoiCu`) — để lại thì queue bind `#` không ai đọc sẽ gom message mãi. Admin chỉ còn nghe `manual_action.required` qua `EventConsumer` dùng chung (queue `admin-svc.manual-action-required`, chống trùng `processed_events`, thử lại / DLQ như mọi consumer); `manual_action.resolved` do chính admin phát sau khi đóng việc nên không cần nghe lại.
8. ~~**Tổng quan = đếm thẳng ở service chủ, giữ trong RAM.**~~ (→ 3.57 mục 1–5: bốn nguồn giữ nguyên, nhưng chỉ ngày đã qua, chốt vào `admin.thong_ke_ngay`) Hợp đồng gRPC `contracts/grpc/stats/v1/stats_source.proto`: `crowd.stats.v1.StatsSource/GetDailyStats(from_date, to_date) → [metric, date, value]`. Bốn nguồn tự đếm `GROUP BY` ngày giờ Việt Nam (`Asia/Ho_Chi_Minh`) trên chỉ mục mới; ledger đọc bản sao ClickHouse `ledger.transfers FINAL` (mục 3.48) — không đụng Postgres sổ cái. Admin gọi song song bốn nguồn (khoá nội bộ), ghép theo ngày, giữ `IMemoryCache` `admin.overview_cache_ttl` (60 giây). Nguồn không trả lời → chỉ số của nguồn đó là `null`, tên vào `unavailable` (FE: "Chưa lấy được số liệu: tiền"), kết quả thiếu không được giữ. Khoảng tối đa 366 ngày, `from > to` → 400.

| Nguồn (tên trong `unavailable`) | Chỉ số | Đếm trên |
|---|---|---|
| identity (`accounts`) | `new_users` · `identities_verified` · `accounts_blocked` | `ix_users_tao (created_at)` · `ix_identity_verifications_da_duyet (reviewed_at) WHERE status = 'Verified'` · `ix_users_bi_khoa (blocked_at) WHERE blocked_at IS NOT NULL` |
| project (`projects`) | `projects_published` · `projects_completed` · `projects_graded` · `attempts_submitted` | `ix_projects_publish (published_at)` · `ix_projects_hoan_thanh (closed_at) WHERE status = 'Completed'` · `ix_project_collections_da_cham (graded_at)` · `ix_attempts_nop (submitted_at)` (đều lọc `IS NOT NULL`) |
| ledger (`money`) | `deposits_vnd` · `withdrawals_vnd` · `labeler_payouts_vnd` | ClickHouse `transfers` theo loại chuyển (Deposit; WithdrawalRequest; RewardPayout + GateClickPayout + ReferralCommission vào ví `labeler:`) |
| quality (`fraud`) | `fraud_cases_confirmed` | `ix_fraud_cases_da_xac_nhan (resolved_at) WHERE status = 'confirmed'` (migration `009`) |

9. **`transactional_emails.body` giữ nguyên sau khi gửi** (trước đây xoá nội dung khi `Sent`) — cùng với bản ghi SMTP chiều "ra" là bằng chứng thư nào đã gửi, nội dung gì.

**Đánh đổi.**
- Dữ liệu nhạy cảm (token, mật khẩu đăng nhập, link đặt lại mật khẩu) nằm trong ClickHouse 30 ngày: ai có quyền admin hoặc quyền đọc database `request_log` đều xem được. Chủ dự án chấp nhận; giảm rủi ro: chỉ vai trò admin gọi được API, user ClickHouse riêng chỉ có quyền trên `request_log`, mật khẩu ở `.env` (`CH_REQUEST_LOG_PASSWORD`).
- Ghi bất đồng bộ: gateway chết khi bản ghi còn trong bộ nhớ producer (chưa tới Kafka) thì mất các bản ghi đó (thường chỉ vài chục mili giây). Đổi lại request không bao giờ chờ việc ghi lịch sử.
- Lọc theo người dùng / correlation id dùng bloom filter nên vẫn đọc các khối dữ liệu khớp — nên luôn kèm khoảng thời gian; tra theo id dùng mốc trong UUID v7.
- Lịch sử request không thay log kỹ thuật (Elasticsearch) và không ghi gọi nội bộ giữa các service.
- Tổng quan: mỗi lần hết hạn giữ là bốn lời gọi gRPC, mỗi nơi `COUNT … GROUP BY ngày` chỉ đọc chỉ mục trong khoảng ngày được hỏi (tỉ lệ số dòng phát sinh trong khoảng, không phải cả bảng); 60 giây giữ dùng chung cho mọi admin.
- Setting: bỏ 2 (`admin.audit_*`), thêm 2 (`admin.request_log_retention_days`, `admin.overview_cache_ttl`, nhóm Kỹ thuật) — catalog vẫn **211 khoá**.
- Hạ tầng thêm Kafka (KRaft một node trong compose dev / demo; production cần ≥ 3 broker, `min.insync.replicas = 2`).

**Kiểm chứng.**
- Unit request-log (`RequestLogTests`, 23): nhận dạng chữ / file theo content-type; gom body đủ / quá 16 MiB / file chỉ hash; cắt body chữ lớn khi vượt giới hạn message; handler ra ghi đủ hai chiều, lỗi mạng → status 0 + lỗi; middleware vào giữ header, body, người gọi, IPv4.
- Unit admin (`LichSuRequestVaTongQuanTests`): ghép bốn nguồn theo ngày; nguồn thiếu → `null` + `unavailable`; bộ lọc tham số hoá (chuỗi `DROP TABLE` chỉ là tham số), lọc sai → 400; câu tạo bảng đúng thứ tự, chặn cấu hình broker lạ; đọc mốc UUID v7; mốc giữ N ngày. Notification `GhiLichSuEmailTests`; quality `test_grpc_server.py` (khoảng ngày đổi theo giờ Việt Nam, khoảng sai bị từ chối, ngày bằng 0 không trả).
- E2E [e2e_lich_su_request.py](../tests/e2e/e2e_lich_su_request.py) (stack demo) 40/40: đăng nhập sai → bản ghi 401 giữ nguyên mật khẩu + header tự đặt + nội dung trả về, đúng correlation id, `client:<IPv4>` → identity; request đã đăng nhập ghi đúng người, `Authorization` nguyên vẹn, tra theo người / correlation; gửi file 200 KB → `binary`, đúng kích thước, SHA-256 khớp, không lưu nội dung; quên mật khẩu → bản ghi SMTP chiều ra notification → máy chủ email có link đặt lại, `transactional_emails.body` vẫn còn; dừng ClickHouse → request người dùng vẫn chạy, trang lịch sử 503, bật lại thì bản ghi vào đủ; dừng Kafka → gateway vẫn trả lời < 2 giây, bật lại bản ghi tới; dòng quá hạn bị xoá cả ngày, dòng còn hạn giữ nguyên; tổng quan hôm nay = đếm thẳng trong identity / project, đăng ký thêm → tăng ngay; dừng quality → chỉ "gian lận" trống, bật lại đủ bốn nguồn; labeler → 403; con trỏ trang sau không trùng, cũ hơn.
- E2E sửa theo (kiểm audit → kiểm lịch sử request): [e2e_ba_loai_loi.py](../tests/e2e/e2e_ba_loai_loi.py) 27/27 (admin bấm "đã xử lý" → `resolvedBy` + bản ghi POST 204 của admin), [e2e_hang_doi_duyet.py](../tests/e2e/e2e_hang_doi_duyet.py) 38/38 (S-07: lần admin xem ảnh CCCD nằm trong lịch sử request; ba bảng cũ không còn, `/admin/audit` → 404), [e2e_hoan_thien.py](../tests/e2e/e2e_hoan_thien.py) 124/124 (admin khoá tài khoản → tra theo correlation id, giữ nguyên lý do gửi lên; labeler → 403), [e2e_luu_tru.py](../tests/e2e/e2e_luu_tru.py) 55/55 (bài nộp vẫn đếm đủ trong tổng quan), [e2e_log_elasticsearch.py](../tests/e2e/e2e_log_elasticsearch.py) 15/15 (message hỏng gửi vào `admin-svc.manual-action-required` → DLQ + log Error). E2E đặt `admin.overview_cache_ttl = 0` trong lúc chạy (so số trước / sau một thao tác) và trả lại khi xong.

### 3.57. Lịch sử request một bảng hai cột JSON, admin đọc Kafka; thống kê ngày chốt sẵn ở ClickHouse, chỉ thêm (12/2026)

**Vấn đề.**

| # | Chỗ cũ (3.56) | Hậu quả |
|---|---|---|
| B1 | Tổng quan đếm thẳng ở bốn service mỗi lần mở trang, **cả hôm nay** | Số hôm nay thay đổi từng giây nên phải giữ RAM (`admin.overview_cache_ttl`) mới đỡ tải; mỗi lần hết hạn giữ là bốn lời gọi gRPC; số một ngày cũ có thể khác giữa hai lần xem (dữ liệu nguồn sửa sau) — không có "con số đã chốt" làm căn cứ |
| B2 | `request_log.requests` trải mọi trường thành ~30 cột (`request_headers`, `request_body`, `request_body_kind`…) | Header lưu dạng object JSON → **mất header lặp lại** (`Set-Cookie`, hai dòng `X-…` cùng tên) và mất thứ tự; thêm một trường là đổi bảng |
| B3 | ClickHouse tự đọc Kafka (Kafka engine + materialized view) | Message hỏng vào `requests_loi` riêng — dev phải vào ClickHouse xem; không theo luật chung "lỗi → log Error lên Kibana"; offset do ClickHouse giữ, admin không biết đang trễ bao nhiêu |
| B4 | Body chữ giữ tới 16 MiB, quá thì chỉ hash | Request người dùng gửi lên (Kestrel đã chặn 30 MB) bị mất nội dung khi lớn — trái quyết định "giữ nguyên như người dùng gửi" |
| B5 | Bảng lịch sử xoá bằng `DROP PARTITION` (admin_ch có quyền ALTER DELETE) | User của ứng dụng xoá / sửa được lịch sử — bằng chứng không còn là bằng chứng |

**Quyết định.**

1. **Thống kê chỉ tính ngày đã qua, chốt một lần, lưu ở ClickHouse.** Bảng `admin.thong_ke_ngay` (ClickHouse `ch-gate`, `MergeTree PARTITION BY toYYYYMM(ngay) ORDER BY ngay`): mỗi ngày (giờ Việt Nam) **một dòng**, đủ 11 chỉ số làm cột (`new_users, identities_verified, accounts_blocked, projects_published, projects_graded, projects_completed, attempts_submitted, deposits_vnd, withdrawals_vnd, labeler_payouts_vnd, fraud_cases_confirmed`) + `tong_hop_luc`, `tong_hop_boi` (`job` hoặc mã admin bấm nút), `lan_tong_hop` (UUID một lượt). Hôm nay **không** tổng hợp. Số liệu lấy từ **service chủ** qua gRPC `StatsSource` (như 3.56) — không lấy từ `request_log`.
2. **Job 00:00 + nút "Tổng hợp ngay".** `TongHopThongKeWorker` chạy lúc admin khởi động và mỗi 00:00 giờ Việt Nam: đọc ngày lớn nhất đã có (`maxOrNull(ngay)`), tổng hợp **mọi ngày còn thiếu** tới hôm qua (vd 00:00 thứ Năm, ngày cuối là thứ Hai → làm thứ Ba, thứ Tư). Lần đầu (bảng trống) bắt đầu từ **ngày sớm nhất có dữ liệu** ở bất kỳ nguồn nào (RPC mới `GetCoverage → {first_date, ready_through}`). Chưa đủ (nguồn chưa chốt / chưa trả lời) thì thử lại sau `admin.stats_retry_interval` (600 giây), không quá 00:00 kế tiếp. `POST /admin/stats/aggregate` (chỉ admin) làm đúng việc đó ngay, trả `{aggregatedThrough, latestDay, daysAdded, complete, message}` — `message` bằng lời ("Số liệu tiền mới chốt tới hết ngày 07/12/2026; các ngày sau sẽ được tổng hợp khi chốt xong.").
3. **Một lượt một lúc, chia đợt, đủ bốn nguồn mới ghi.** Khoá `pg_try_advisory_lock(3570001)` trên `admin_db` (nhiều bản admin + job + nút không chạy chồng; đang có lượt khác → 409 `dang_tong_hop`). Khoảng thiếu chia đợt `admin.stats_batch_days` (31) ngày; mỗi đợt hỏi song song bốn nguồn, **chỉ ghi khi cả bốn trả lời**; ghi một lệnh `INSERT` với `insert_deduplication_token = "thong-ke-ngay|<từ>|<đến>"` (bảng bật `non_replicated_deduplication_window`) — gửi lại cùng đợt không thành dòng trùng. Đọc dùng `LIMIT 1 BY ngay` (dòng đầu thắng) phòng khi hai bản admin cùng ghi.
4. **Nguồn chỉ trả ngày đã chốt.** `GetCoverage.ready_through`: identity / project / quality = hôm qua; ledger = `ChotToi(ngày chuyển đầu, ngày khép đối soát cuối, hôm qua)` — chỉ ngày **đã khép đối soát** sổ cái (mục 3.48), chưa có giao dịch nào thì mọi ngày đã qua đều chốt bằng 0. `GetDailyStats` hỏi quá `ready_through` → `FAILED_PRECONDITION` (không bao giờ đưa số chưa chốt). Ngày bằng 0 vẫn có dòng (không hổng).
5. **Trang tổng quan chỉ đọc bảng chốt.** `GET /admin/stats/overview` không gọi gRPC: mặc định 30 ngày kết thúc ở `aggregatedThrough`; trả `aggregatedThrough` (tổng hợp tới hết ngày nào), `latestDay` (hôm qua), `missingDays`, `daysWithData`, tổng 12 chỉ số và `daily` (mỗi ngày kèm `aggregatedAt`, `aggregatedBy`). FE ghi "Dữ liệu tổng hợp tới hết ngày dd/MM/yyyy (không tính hôm nay)", nút "Tổng hợp ngay" (tắt khi đã đủ), cảnh báo "Còn N ngày chưa tổng hợp…". Bỏ `IMemoryCache` và setting `admin.overview_cache_ttl`.
6. **Lịch sử request: một bảng, cột lọc + hai cột JSON.** `admin.request_log`: `id UUID` (v7), `time DateTime64(3)`, `direction`, `user_id`, `correlation_id`, `status` (cột để lọc, bloom filter `id` / `correlation_id` / `user_id`) + **`request`** và **`response`** là hai cột JSON (chuỗi ZSTD, `CHECK isValidJSON`). `request = {protocol, from, to, service, client_ip, method, url, headers, content_type, body}`, `response = {status, duration_ms, error, headers, content_type, body}`. Header là **danh sách cặp `[tên, giá trị]`** giữ thứ tự, header lặp lại giữ từng giá trị (HttpClient đọc `NonValidated` — không tách giá trị có dấu phẩy). `body = {kind, size, sha256, text?}`: `none` · `text` (nguyên văn) · `file` (chỉ SHA-256 + kích thước — ảnh, video, zip, `octet-stream`, multipart, hoặc khai là chữ nhưng byte không phải UTF-8 hợp lệ) · `text_large`. **Body request chữ không còn trần** (Kestrel đã giới hạn 30 MB); chỉ bản sao phản hồi ở gateway có trần 16 MiB (`BoGomBody.TranPhanHoi` — phản hồi tải xuống lớn không giữ trong RAM).
7. **Admin đọc Kafka, ghi lô.** `LichSuRequestWorker` (Confluent.Kafka, group `admin-request-log`, tắt auto commit): gom tối đa 1 000 message hoặc 1 giây → đọc từng message (`DocBanGhiKafka`) → **một** `INSERT` (BulkCopy) với `insert_deduplication_token = "request-log|<partition>:<offset đầu>-<offset cuối>|…"` → commit offset. ClickHouse lỗi: thử lại cùng lô (cùng token) 3 lần, rồi `Seek` về offset chưa commit và chờ 15 giây — không mất, không trùng. Message hỏng (không phải JSON / thiếu `request`) → log **Error** kèm **nguyên message** (base64 nếu không phải UTF-8) lên Elasticsearch / Kibana rồi bỏ qua — như mọi lỗi khác (không còn bảng `requests_loi`). Kafka: message tối đa **64 MiB** (broker, topic, producer, consumer); vượt thì bỏ chữ phản hồi trước, rồi chữ request (thành `text_large`, vẫn giữ SHA-256 + kích thước).
8. **Chỉ thêm, không sửa / xoá — bằng quyền.** ClickHouse không có trigger; user `admin_ch` chỉ được `SELECT, INSERT` trên đúng hai bảng (`REVOKE ALL` trước, `GRANT` sau — trong `ch-init`): `ALTER … DELETE/UPDATE`, `DELETE`, `TRUNCATE`, `DROP`, `CREATE` đều `ACCESS_DENIED` (497). Hạn giữ lịch sử request là **TTL của bảng** (`TTL toDateTime(time) + INTERVAL 30 DAY`, `ttl_only_drop_parts = 1` — ClickHouse bỏ nguyên phần dữ liệu đã quá hạn, partition theo ngày giờ Việt Nam), không ai cần quyền xoá; bỏ setting `admin.request_log_retention_days`. Bảng thống kê không có TTL (giữ vĩnh viễn, mỗi năm 365 dòng). DDL: `infra/clickhouse/admin.sql` (ch-init chạy lúc dựng stack; admin không tạo bảng).
9. **Tra cứu** `GET /admin/requests`: lọc `direction`, `status` (mã, `2xx`/`4xx`/`5xx`, `0`), `userId`, `correlationId`, `from`, `to`; con trỏ `before = "<ms>_<uuid>"`. **Bỏ lọc `method` / `path` / `service`** — các trường đó nằm trong JSON, lọc chuỗi con là quét toàn bộ cột JSON (trái luật không quét toàn bảng trên đường request); tra một thao tác cụ thể bằng `correlationId` (header `X-Correlation-Id` mọi phản hồi đều có). Chi tiết `GET /admin/requests/{id}` trả `{summary, request, response}` với `request` / `response` là JSON nguyên văn như đã lưu.

**Đánh đổi.**
- Số tổng quan chậm tối đa một ngày (không có hôm nay) — đổi lại mỗi ngày là con số đã chốt, mở trang không gọi service nào, xem lại năm sau vẫn ra đúng số đó.
- Ngày đã ghi **không sửa**: dữ liệu nguồn sửa sau (vd tài khoản bị khoá ngày 05 rồi mở lại) thì `accounts_blocked` ngày 05 vẫn là số lúc tổng hợp. Muốn đính chính chỉ có cách thêm bảng đính chính (chưa làm).
- Ngày ledger chưa khép đối soát thì **cả ngày đó** (mọi chỉ số) chưa có — vì một dòng phải đủ bốn nguồn.
- Bỏ lọc phương thức / địa chỉ: admin tìm theo người dùng, mã thao tác, thời gian, kết quả.
- Message định dạng cũ (3.56) còn trong topic lúc nâng cấp bị coi là hỏng (log Error, bỏ qua) — một lần.
- Database cũ `request_log` (bảng `requests`, `requests_loi`, `mv_*`, `kafka_requests` đã DETACH) không được `ch-init` xoá tự động — người vận hành xoá tay khi không cần đối chiếu nữa.
- Header phía vào lấy theo thứ tự Kestrel đưa ra (giữ thứ tự của client; header lặp lại gộp thành một mục nhiều giá trị rồi tách lại theo từng giá trị).
- Setting: bỏ 2 (`admin.request_log_retention_days`, `admin.overview_cache_ttl`), thêm 2 (`admin.stats_retry_interval` 600 giây, `admin.stats_batch_days` 31) — catalog vẫn **211 khoá**.

**Kiểm chứng.**
- Unit: request-log 27 (body request không trần, phản hồi trần 16 MiB, byte không phải UTF-8 → `file`, cấu trúc message `request` / `response`, thứ tự cắt khi vượt 64 MiB, header HttpClient / middleware giữ thứ tự + header lặp); admin 28 (`LapKeHoach` — lần đầu từ ngày sớm nhất, nguồn chậm cắt khoảng, đã đủ thì không làm; `GopNgay`; `ChoLanSau` không quá 00:00; `Gop` tổng quan + `missingDays`; `OffsetCommit` / `MaChongTrung`; đọc message hỏng); ledger `ThongKeTienTests` (`ChotToi`, `FailedPrecondition`, hôm qua theo giờ Việt Nam); quality `test_hom_qua_theo_gio_viet_nam`; notification `GhiLichSuEmailTests`.
- E2E [e2e_lich_su_request.py](../tests/e2e/e2e_lich_su_request.py) (stack demo, chạy riêng) 71/71: một dòng / request với cột lọc + hai JSON hợp lệ, mật khẩu + `Authorization` + header tự đặt nguyên văn, header lặp (`http.client`) giữ từng giá trị đúng thứ tự; file 200 KB → `file` + SHA-256 khớp; JSON byte hỏng → `file`; chữ 17 MiB giữ nguyên văn; SMTP chiều ra giữ thứ tự From / To / Subject / Content-Type; dừng ClickHouse → request vẫn chạy, hai trang 503, bật lại bản ghi vào đủ; dừng Kafka → gateway trả lời < 2 giây, bật lại bản ghi tới; message hỏng → log Error kèm message gốc, bản ghi sau vẫn vào; `admin_ch` bị từ chối ALTER / DELETE / TRUNCATE / DROP / CREATE trên cả hai bảng, JSON hỏng bị `CHECK` chặn, TTL nằm trong định nghĩa bảng; thống kê: job tự tổng hợp tới hôm qua từ ngày sớm nhất có dữ liệu, không hổng, số một ngày khớp đếm SQL ở identity / project / ledger, đăng ký hôm nay không đổi tổng quan, "Tổng hợp ngay" khi đủ → `daysAdded = 0` không thêm dòng, đang giữ khoá → 409; quyền / bộ lọc / con trỏ.
- E2E sửa theo: [e2e_ba_loai_loi.py](../tests/e2e/e2e_ba_loai_loi.py), [e2e_hang_doi_duyet.py](../tests/e2e/e2e_hang_doi_duyet.py) (tra theo `X-Correlation-Id` thay lọc địa chỉ), [e2e_hoan_thien.py](../tests/e2e/e2e_hoan_thien.py) (nội dung ở `request.body.text`; tổng quan kết thúc ở `aggregatedThrough`), [e2e_luu_tru.py](../tests/e2e/e2e_luu_tru.py) (3 bài nộp hôm nay nằm ở project-svc, tổng quan không đổi).

### 3.58. Bộ đệm vector của ml-svc khoá theo nguyên văn câu đã chuẩn hoá, bỏ khoá băm (12/2026)

**Vấn đề.** `embedding_cache` (3.19) khoá bằng SHA-256(mô hình + câu đã chuẩn hoá). Băm là ánh xạ nhiều-về-một: về nguyên tắc hai câu khác nhau có thể ra cùng mã, khi đó câu sau nhận nhầm vector của câu trước và bị chấm theo nghĩa của câu khác — sai lặng lẽ, không có cách phát hiện vì bảng không giữ chữ để so lại.

**Quyết định.**
1. Khoá là **(tên mô hình, nguyên văn câu đã chuẩn hoá)** — chuẩn hoá chỉ gộp khoảng trắng thừa (`chuan_hoa`); khác một dấu, khác hoa / thường là hai câu khác nhau. Bảng mới: `model`, `content` (text), `dim`, `embedding`, `created_at`, `last_used_at` (migration `002_cache_theo_noi_dung.sql` xoá bảng cũ — chỉ là bộ đệm, mất thì nhúng lại).
2. Ràng buộc duy nhất `ux_embedding_cache_noi_dung EXCLUDE USING hash ((model || E'\n' || content) WITH =)`: **chỉ mục hash, không dùng btree** vì một dòng btree tối đa ~2,7 KB trong khi câu được nhúng dài tới `ml.max_chars` = 5000 ký tự (~15 KB tiếng Việt có dấu). Hash chỉ để tìm ứng viên nhanh; Postgres luôn **so lại nguyên văn** (`Recheck Cond`) — hai câu khác nhau không bao giờ bị coi là một. Câu đã chuẩn hoá không còn ký tự xuống dòng nên `\n` ngăn tên mô hình với nội dung không nhầm được.
3. Tra: `WHERE (model || E'\n' || content) = ANY(:k)` — đúng biểu thức của ràng buộc để dùng chỉ mục (bitmap index scan, không quét bảng). Ghi: `INSERT … ON CONFLICT DO NOTHING` (hai yêu cầu cùng nhúng một câu cùng lúc → dòng sau bỏ qua, vector như nhau).

**Đánh đổi.**
- Bảng giữ **chữ câu trả lời** của người gán nhãn (trước chỉ giữ vector). Bộ đệm chưa có việc dọn theo `last_used_at` và không nằm trong danh sách xoá khi lưu trữ dự án — chữ ở đây sống lâu hơn bản trong quality-svc (xem 19-8).
- Mỗi dòng nặng thêm độ dài câu; chỉ mục hash nhỏ (4 byte mã băm mỗi dòng) dù câu dài.

**Kiểm chứng.** Unit ml (`test_api.py`): chuẩn hoá bỏ xuống dòng; bộ đệm theo nguyên văn + mô hình; ba câu khác nhau một dấu / hoa thường → ba lần nhúng, ba mục. E2E [e2e_cau_tra_loi_mo.py](../tests/e2e/e2e_cau_tra_loi_mo.py) 18/18: cột `model, content`, không còn `text_hash`; mỗi câu nộp đúng một dòng giữ nguyên văn tiếng Việt; tra bộ đệm đi qua chỉ mục hash có `Recheck Cond`. Thử tay trên stack demo: "thu bo dem 358", "  thu   bo dem 358 " dùng chung một dòng; "thu bo đem 358" dòng riêng, vector khác; gọi lại → cả hai lấy từ bộ đệm.

### 3.59. Giao diện đọc quyền thao tác từ dịch vụ; Chợ dự án chạy khi gợi ý sập; ví chỉ hiện dòng của ví (12/2026)

**Vấn đề.** Luật “trạng thái nào được làm gì” nằm hai nơi: domain của project-svc (đúng) và giao diện (tự chép lại, chép thiếu). Giao diện cho gõ, cho bấm rồi dịch vụ mới từ chối: sửa thông tin lúc Chờ duyệt, sửa câu vàng lúc Tạm dừng, nút Huỷ lúc Đang chạy, nút Tham gia chỉ kiểm cấp độ / uy tín. Thêm hai lỗi cùng nhóm: CSDL hoặc Redis của gợi ý sập thì Chợ dự án trả 500; lịch sử ví của người thuê lẫn các dòng nội bộ của két ký quỹ (mỗi lượt vượt link hai dòng, nguoithue1 có 191 dòng) và truy vấn phình theo số dự án.

**Quyết định.**
1. **Một hàm chặn cho mỗi thao tác.** `LabelingProject` có `RuleViolationException? Chan…()` (`ChanSuaCauHinh`, `ChanSuaCauHoiVang`, `ChanTamDung`, `ChanTiepTuc`, `ChanHuy`, `ChanXoa`, `ChanThemThanhVien`, `ChanXinThamGia`…). Lệnh thay đổi gọi `Nem(Chan…())`; `GET /projects/{id}` của **chủ dự án** trả khối `can` (18 cờ `{allowed, code, reason}`) tính bằng **chính các hàm đó** — cờ và lệnh không thể lệch nhau. Cờ tính trong code, **không lưu CSDL**; người không phải chủ nhận `can = null`. Huỷ lúc Tạm dừng còn cần “chưa có bài nộp”: đếm bài đã nộp của dự án (một `COUNT` theo chỉ mục `project_id`, chỉ khi dự án đang Tạm dừng).
2. **Kiểm trước khi tham gia.** `GET /projects/{id}/join-check` (labeler) trả `{allowed, code, reason}` bằng đúng chuỗi kiểm của lúc bấm tham gia (`ChanXinThamGia` + điều kiện labeler: cấp độ, uy tín, xác minh, đủ tuổi, kênh chuyên nghiệp, bị chặn). Chưa đồng ý điều khoản không tính là bị chặn.
3. **Giao diện chỉ đọc cờ.** Mục bị khoá hiện chữ thường (không ô nhập, không công tắc, không nút Lưu); nút điều khiển chỉ hiện khi cờ cho phép; Huỷ khi Đang chạy hiện lời dặn “tạm dừng trước”. Chờ ký quỹ / Chờ duyệt có nút "Huỷ gửi duyệt" (`can.withdrawSubmission`: về Nháp, hoàn đủ ký quỹ — 3.71); "Huỷ dự án" (đóng hẳn) chỉ ở Nháp / Tạm dừng.
4. **Chợ dự án chế độ giảm.** reco-svc: đọc sở thích / tập loại trừ lỗi hạ tầng (Redis, Postgres, hết giờ) → trả danh sách **không cá nhân hoá** (mới nhất trước) từ ảnh catalog trong RAM, lọc theo claim của token; ghi cảnh báo. Trang sau đi tiếp chế độ giảm (con trỏ dạng “mới nhất”), không trộn hai kiểu xếp.
5. **Ví chỉ hiện dòng của ví.** `GET /ledger/me/transactions` chỉ lấy lần chuyển chạm ví của chính người gọi (ví người thuê, ví labeler), bỏ két dự án — ký quỹ còn một dòng, truy vấn không phình theo số dự án. Dòng có đầu kia là két dự án kèm `projectId`, `projectName` (một lần gRPC `LedgerData.GetProjectNames` cho cả trang; project-svc không trả lời thì vẫn trả lịch sử, chỉ thiếu tên). Tiền đã chi từ két xem ở tab Kết quả của dự án.
6. **Dữ liệu mẫu tên lớp dễ đọc** (`TenLopMau`): kịch bản giữ mã (`meo_ba_tu`), model seed đổi sang “Mèo Ba Tư” lúc tạo tập nhãn và đáp án — một chỗ duy nhất.

**Đánh đổi.** Thêm một `COUNT` ở trang dự án của chủ khi Tạm dừng; một lần gRPC mỗi trang lịch sử ví (không phải đường nóng). Chế độ giảm có thể hiện dự án người đó đã nộp / bị chặn (không đọc được tập loại trừ) — bấm vào vẫn bị chặn đúng luật.

**Kiểm chứng.** `QuyenThaoTacTests`: 11 trạng thái × 18 thao tác, cờ `allowed` ⇔ lệnh không ném, cùng `code` và câu. Stack demo: cờ đúng theo từng trạng thái, labeler không nhận `can`; tắt `redis-reco` → `/projects/feed` 200 (trước là 500); lịch sử ví nguoithue1 còn 8 dòng có tên dự án. `e2e_dlq_tung_case.py` case 3/4 kiểm Chợ dự án 200 lúc sập, case 15 kiểm cờ `cancel` lúc Chờ duyệt.

### 3.60. Bốn chỗ có thể kẹt hàng lỗi: chặn từ đầu, nhận video dài, nạp mẫu tự thử lại, gộp thẻ trong CSDL (12/2026)

Rà soát hàng lỗi ([tong-hop-dlq.md](tong-hop-dlq.md)) tìm ra bốn chỗ mà **thử lại không bao giờ giúp được**: lần nào cũng hỏng y như nhau, nên sau 5 lần thì tin vào DLQ. Hoặc ngược lại: lỗi chỉ thoáng qua mà hệ thống lại coi là hỏng vĩnh viễn.

| Chỗ | Trước | Sau |
|---|---|---|
| Thư mời người chưa có tài khoản (Q10) | Tiêu đề = 42 ký tự + tên dự án (cho tới 200) → tràn ô 200; tên người nhận = địa chỉ email (cho tới 320) → tràn ô 100. Tin vào DLQ, thư không đi, người thuê vẫn thấy “Đang chờ” | **Chặn từ ô nhập**: `project.name_max_length` mặc định và trần là 150. Người chưa có tài khoản thì để trống tên người nhận (tên đăng ký vẫn ≤ 100 như cũ). Test `NoiDungVuaCotTests` chạy mọi mẫu thông báo / thư (cả bản tiếng Anh) với mọi chữ ở độ dài tối đa thật, rồi đối chiếu sức chứa đọc từ mô hình CSDL |
| Cắt video dài (Q11) | ffmpeg có hạn cố định 1 giờ mỗi đoạn; quá hạn bị coi là lỗi kỹ thuật → cắt lại 5 lần → DLQ, mẫu “đang chuẩn bị” mãi, không đăng được | Không giới hạn thời lượng. **Pha 1** cắt + in chữ chìm dùng chung trong tối đa `clamp(3 × độ dài, 10 phút, 1 giờ)`. Quá hạn: giữ các mảnh đã đóng (đọc danh sách mảnh của ffmpeg, chỉ giữ mảnh kết thúc đúng mốc), **pha 2** cắt phần còn lại bằng `ultrafast`, không in chữ chìm dùng chung, `-output_ts_offset` để nối tiếp thời gian, số mảnh nối tiếp. Mảnh đầu / cuối vẫn có chữ riêng từng người xem lúc phát. Pha 2 cũng quá hạn (`max(10 phút, 3 × phần còn lại)`) mới báo mẫu lỗi bằng câu dễ hiểu. Hạn ack của hàng việc cắt: 72 giờ |
| Nạp mẫu khi kho file / CSDL chập chờn (Q13) | Mọi lỗi không do file → mẫu `failed` luôn kèm chữ kỹ thuật (“Resource temporarily unavailable (minio:9000)”) | `Sample.ThuLaiNap`: còn lượt thì về `queued` với `ingest_next_at` giãn dần (30 giây × 2ⁿ, tối đa × 8); worker chỉ nhận mẫu đã tới hạn. Hết `dataset.ingest_retry_max` (5) lượt mới `failed` với câu dễ hiểu. Lỗi do file (hỏng, sai loại, trùng) vẫn báo ngay. Migration `NapMauThuLai` thêm `ingest_attempts`, `ingest_next_at` |
| Gộp thẻ chủ đề (Q12) | identity / project nạp **mọi** người dùng / dự án có thẻ cũ vào bộ nhớ rồi sửa từng dòng. Vài trăm nghìn labeler thì hết bộ nhớ hoặc quá hạn, thử lại vẫn hỏng → DLQ | **Một câu `UPDATE` trong CSDL**: `col = CASE WHEN col @> ARRAY[mới] THEN array_remove(col, cũ) ELSE array_replace(col, cũ, mới) END WHERE col @> ARRAY[cũ]`. Câu này chạy trong transaction của consumer (IdempotencyGuard) nên vẫn chỉ xử lý một lần. `xmin` của projects tự đổi theo nên khoá lạc quan vẫn đúng. Bỏ `User.DoiMaThe`, `KyNang.ThayMa`, `LabelingProject.DoiMaThe` |

Kiểm thử: `e2e_dlq_tung_case.py` case 5c (tắt MinIO lúc nạp → mẫu về hàng chờ, MinIO lên lại thì sẵn sàng) và case 16 / 17 (tên 151 ký tự → 400; tên 150 + email 111 ký tự → có thư, không vào DLQ). `e2e_gop_the.py`: chèn 200.000 labeler giả, gộp thẻ, đo thời gian và bộ nhớ identity. `test_han_cat.py` cắt thật bằng ffmpeg với hạn pha 1 rất ngắn: tổng thời lượng và lưới mảnh vẫn đúng.

### 3.61. Hồ sơ sở thích một dòng mỗi labeler (G9, 12/2026)

**Vì sao đổi.** Bảng cũ `labeler_affinity` mỗi (labeler, thẻ) là một dòng: một labeler chạm 30 thẻ là 30 dòng. 1 triệu labeler → khoảng 30 triệu dòng, mỗi dòng ~90 byte dữ liệu + ~50 byte chỉ mục khoá chính 3 cột ≈ 4 GB, và mỗi lần nộp bài là một câu `INSERT … ON CONFLICT` chạm 5–10 dòng.

**Cách lưu mới** (`reco_db`):

| Bảng | Cột | Ý nghĩa |
|---|---|---|
| `tag_dictionary` | `idx` (identity, 1–65535), `kind`, `code`, `merged_into` | Từ điển thẻ: mỗi (loại, mã) một số nhỏ. **Chỉ thêm**, không xoá. Vài trăm dòng — mỗi instance giữ cả bảng trong RAM (`TuDienThe`, nạp lại 60 giây) |
| `labeler_profile` | `user_id` (PK), `counters` bytea, `updated_at`, `version` | **Một dòng mỗi labeler**. `counters` = mỗi thẻ 10 byte `[idx uint16][a float32][b float32]`, xếp theo idx; `updated_at` là MỘT mốc cho cả hồ sơ |

Một mốc chung là đủ vì quên dần là phép nhân **đều** lên mọi thẻ: `a × 0,5^(ngày / chu kỳ)`. Quên cả hồ sơ tới cùng một lúc rồi cộng cho ra đúng số như quên từng thẻ theo mốc riêng — unit test `Cong_mot_moc_chung_bang_cong_tung_the_moi_the_mot_moc` chạy 300 lô hành vi ngẫu nhiên trên cả hai cách và so từng thẻ. 1 triệu labeler × 30 thẻ ≈ 300 byte + ~60 byte đầu dòng ≈ 0,4 GB (giảm ~10 lần), mỗi lần nộp bài ghi đúng một dòng.

**Cộng một lô** (`BoDemStore.CongAsync`, chạy trong transaction của consumer hoặc của relay):

1. Gom thay đổi theo người; đổi (loại, mã) → idx (thẻ mới thì thêm vào từ điển, `ON CONFLICT DO NOTHING` nên nhiều instance cùng thêm vẫn ra một idx).
2. Tạo dòng rỗng cho người chưa có (`ON CONFLICT DO NOTHING`).
3. `SELECT … FOR UPDATE` các dòng **theo thứ tự `user_id`** — hai lô cùng chạm nhiều người luôn khoá cùng thứ tự nên không khoá chéo nhau.
4. Giải mã → quên cả hồ sơ → cộng → mã hoá → một câu `UPDATE … FROM unnest(...)` cho cả lô.

Labeler bấm "thích" (đi qua hàng đợi hành vi → relay) đúng lúc bắt đầu làm bài (đi qua tin `attempt.started` → consumer): hai đường cùng muốn sửa một dòng; đường đến sau **chờ** đường trước commit rồi đọc bản mới, nên không lần cộng nào bị mất. `e2e_ho_so_song_song.py` bắn 8 lần thích + 8 lần bắt đầu làm cùng lúc và kiểm tổng cộng đúng 8 × 0,5.

**Đọc** (feed): Redis `aff:{u}` giữ nguyên bytes của dòng (8 byte mốc + `counters`), hết hạn `reco.affinity_cache_ttl`; thiếu thì đọc một dòng CSDL rồi ghi lại (chưa có dòng cũng cache hồ sơ rỗng). Giải mã theo từ điển trong RAM.

**Gộp thẻ** (`tag.merged`, consumer `reco-svc.tag-merged`): chỉ ghi `merged_into` cho thẻ cũ — O(1), không quét hồ sơ nào. Lúc đọc và lúc cộng, bộ đếm thẻ cũ cộng vào thẻ đích; lần ghi kế tiếp của từng người lưu bản đã gộp.

**Redis của reco đổi sang `volatile-lru`.** Trước là `allkeys-lru`: đầy RAM thì Redis có thể đẩy ra **chính stream `reco:events`** — hành vi chưa chuyển xuống ClickHouse / chưa cộng vào hồ sơ mất luôn. Mọi khoá cache (`aff:`, `ex:`, `feed:`, `served:`, `skip:`, `evd:`) đều có hạn; stream và `seen:{p}` không có hạn. `volatile-lru` chỉ đẩy khoá có hạn, nên stream không bao giờ bị đẩy. Nếu khoá có hạn đã hết mà vẫn đầy, lệnh ghi stream bị Redis từ chối — `RedisRamWorker` mỗi phút đọc RAM, quá 80 % `maxmemory` thì log Error `RedisRecoGanDay` (lọc trên Kibana; khi có Prometheus ở nhánh DevOps thì chuyển thành luật cảnh báo).

### 3.62. Tìm kiếm dự án bằng Elasticsearch riêng (G8, 12/2026)

**Bài toán.** Chợ dự án chỉ có lướt theo gợi ý / mới nhất. Labeler muốn gõ "gán nhãn y tế" và ra đúng dự án — kể cả gõ không dấu, gõ sai vài chữ — rồi lọc theo loại dữ liệu, lĩnh vực, thưởng, số câu. `LIKE '%…%'` trên Postgres không hiểu tiếng Việt không dấu, không chịu gõ sai, không xếp theo mức liên quan, và mỗi lần gõ là quét bảng.

**Hạ tầng.** Container `es-search` (Elasticsearch 8.15, một nút, heap 512 MB, **bật mật khẩu**) tách khỏi cụm log `elasticsearch` — log dồn dập không làm chậm tìm kiếm và ngược lại. **project-svc là nơi duy nhất GHI Elasticsearch** (giữ mapping, tạo index, ghi / xoá tài liệu); reco-svc chỉ ĐỌC để phục vụ `GET /projects/search` và `/projects/search/suggest`. `es-search-init` tạo hai role + user, tách quyền: `project_search` (project-svc) có mọi quyền trên index `projects*` (tạo index, chuyển alias, ghi, xoá); `reco_search` (reco-svc) **chỉ `read` + `view_index_metadata`** trên `projects*` — reco-svc có lỗi hay bị lộ khoá cũng không ghi / xoá được index. Mật khẩu trong `.env` (`ES_SEARCH_PASSWORD` của `elastic`, `ES_SEARCH_WRITER_PASSWORD` cho `project_search`, `ES_SEARCH_APP_PASSWORD` cho `reco_search`; sinh bởi `deploy/tao_env.py`); mục cấu hình `Search` (Url / User / Password) có ở cả project-svc và reco-svc.

**Index** (đọc / ghi qua alias `projects`, index thật `projects_v2` — đổi mapping thì tạo index mới, chuyển alias, xoá index cũ). Chỉ dự án **đang nhận bài** có tài liệu. `projects_v1` còn trường `est_minutes`; v2 bỏ trường đó (bộ lọc thời gian làm đổi thành lọc theo số câu — xem dưới). Khi khởi động, project-svc tự đảm bảo index + alias: nếu alias `projects` chưa trỏ đúng và chỉ vào `projects_v2` thì tạo `projects_v2` (400 `resource_already_exists` coi là xong — nhiều instance cùng khởi động an toàn), một lệnh `_aliases` nguyên tử gỡ alias khỏi mọi index cũ rồi gắn vào `projects_v2`, và xoá `projects_v1` nếu còn. Mọi bước đều lặp lại được.

| Trường | Kiểu | Dùng để |
|---|---|---|
| `name` | text giữ dấu + `.khong_dau` (asciifolding) + `.ghep` (shingle 2 âm tiết) | Khớp đúng dấu xếp trên; không dấu vẫn ra; khớp đúng cụm "gán nhãn" xếp trên khớp rời rạc |
| `name_goi_y` | `search_as_you_type` không dấu | Gợi ý khi đang gõ ("gan nhan anh y" → "Gán nhãn ảnh y tế") |
| `description`, `tool_questions`, `class_names` | text + `.khong_dau` | Tìm theo mô tả, câu hỏi, tên lớp |
| `modality`, `domains`, `languages`, `tool_kinds`, `owner_id`, `id` | keyword | Lọc, đếm nhóm, chốt thứ tự |
| `reward_vnd`, `slots`, `question_count` | số | Lọc khoảng (`question_count <= maxQuestions`), sắp xếp |
| `deadline`, `published_at` | date | Lọc (kể cả luôn loại dự án quá hạn chót), sắp xếp |
| `min_level`, `min_reputation`, `require_verified_identity`, `sensitive_content`, `is_private`, `require_entrance_test` | số / boolean | Lọc theo điều kiện của người tìm |

**Đồng bộ — hàng đợi riêng `search_sync_queue` trong `project_db`, project-svc ghi.**

```
người thuê / admin / BaiLamWorker / consumer đổi dự án hoặc đợt thu bài
   └─ ProjectDbContext.SaveChanges ── CÙNG transaction ──► INSERT search_sync_queue (project_id)
                                                           ON CONFLICT DO UPDATE SET version = version + 1, attempts = 0, next_attempt_at = NULL
DongBoTimKiemWorker (project-svc, mọi instance)
   1. nhận ≤ 500 dòng đến hạn   (FOR UPDATE SKIP LOCKED, đặt hạn nhận tạm 2 phút để instance khác không lấy trùng)
   2. đọc dự án + đợt theo lô   (WHERE id = ANY(...), không quét bảng)
   3. dự án ĐANG NHẬN BÀI → tài liệu index; còn lại (hoặc đã bị xoá) → xoá khỏi index
   4. MỘT lệnh _bulk
   5. DELETE FROM search_sync_queue WHERE project_id = x AND version = <version đã đọc>
```

- **Bảng `search_sync_queue`**: `project_id` (PK), `version` (bigint), `changed_at`, `attempts`, `next_attempt_at?`. **Không có khoá ngoại** tới `projects` — dự án bị xoá vẫn phải được xử lý để xoá khỏi index. Chỉ mục `ix_search_sync_queue_den_han` trên `(coalesce(next_attempt_at, '-infinity'), changed_at)` nên việc nhận 500 dòng đến hạn đọc đúng 500 dòng, không quét bảng.
- **Ghi hàng đợi nguyên tử với thay đổi nghiệp vụ.** `ProjectDbContext` ghi đè `SaveChanges` / `SaveChangesAsync`: thấy entry `LabelingProject` hoặc `CollectionRound` ở trạng thái Added / Modified / Deleted thì upsert hàng đợi **trong cùng transaction** — đã có transaction ngoài (IdempotencyGuard, service tự mở) thì chạy trong nó, chưa có thì tự mở một transaction bọc cả lưu lẫn upsert. Commit thì cả hai có, rollback thì cả hai mất — không bao giờ có thay đổi mà thiếu dấu "cần ghi lại". Upsert `ON CONFLICT` nên trùng khoá không bao giờ làm hỏng thao tác nghiệp vụ; id được xếp tăng dần để hai transaction chen nhiều dự án luôn khoá dòng cùng thứ tự (không deadlock). Sửa hai lần liên tiếp chỉ còn **một** dòng, `version` tăng 2.
- **Đường SQL thô đi vòng change tracker** (SaveChanges không thấy) tự upsert hàng đợi trong chính câu lệnh: admin gộp thẻ ngôn ngữ / lĩnh vực (`ProjectService.GopTheAsync`, `tag.merged`) là `WITH d AS (UPDATE projects … RETURNING id) INSERT INTO search_sync_queue … FROM d ON CONFLICT …` — cho đúng những dự án bị đổi. Các câu SQL thô khác của project-svc chỉ chạm `samples`, `sample_results`, `sample_reports`, `ingest_duplicate_counters`, `jobs`, không đổi tài liệu index. Hết hạn chót: `BaiLamWorker` đóng đợt (`het_han`) bằng entity `CollectionRound` nên đi qua SaveChanges; bộ lọc `deadline > now` trong truy vấn che khoảng trễ trước khi worker kịp đóng.
- **Không mất thay đổi.** Dự án bị sửa trong lúc worker đang ghi → `version` lệch → câu `DELETE … AND version = <đã đọc>` không xoá, dòng ở lại (upsert cũng đã đặt lại "đến hạn ngay") → vòng sau ghi lại bản mới. Dòng đang bị một instance khác ghi (nhận tạm) thì instance này bỏ qua.
- **Không bao giờ bỏ cuộc.** Cụm ES lỗi / mạng lỗi → các dòng của lô tăng `attempts`, `next_attempt_at` lùi dần 5 → 10 → 20 → 40 → 80 → 160 giây rồi trần 300 giây (5 phút); `_bulk` lỗi riêng một dòng thì chỉ dòng đó lùi, các dòng còn lại xoá khỏi hàng đợi. ES sống lại thì hàng đợi tự chạy bù — không có "đối chiếu toàn bộ" và không có khoá Redis. Hết việc thì nghỉ `search.sync_idle` (mặc định 1 giây, nhóm Kỹ thuật); đầy lô thì làm tiếp ngay. Chưa cấu hình `Search:Url` → ghi cảnh báo một lần, worker không chạy.
- **"Đang nhận bài"** là đúng công thức cột `accepting` của `v_reco_projects`: `status = Running` VÀ `allow_professional` VÀ có đợt thu bài chưa đóng (`finish_reason IS NULL`) VÀ (không có hạn chót HOẶC hạn chót còn ở tương lai) VÀ `published_at IS NOT NULL`. `tool_kinds`, `tool_questions`, `class_names` rút từ `label_schema`, `description` cắt 300 ký tự như view, `is_private` = hiển thị Riêng tư.
- **Vì sao không dùng bảng `jobs` chung** (đã cân nhắc, loại): (1) `jobs` có ràng buộc UNIQUE cho việc đang chờ / đang chạy theo khoá — nhét việc "ghi lại dự án" vào cùng transaction nghiệp vụ thì thay đổi thứ hai trong lúc việc đầu đang chạy hoặc vi phạm UNIQUE làm hỏng transaction nghiệp vụ, hoặc bị nuốt mất (mất thay đổi); bảng riêng dùng upsert + `version` nên không có hai kết cục đó. (2) `jobs` không dọn dòng xong, bảng riêng xoá dòng khi ghi xong nên luôn nhỏ. (3) Bộ chạy việc nền nhận từng việc một (`LIMIT 1`), còn ở đây một lệnh `_bulk` cho 500 dự án. (4) `jobs` có `max_attempts` rồi bỏ cuộc; chỉ mục tìm kiếm không được phép "bỏ cuộc" với một dự án.
- **Reco-svc không còn ghi gì.** Ảnh catalog trong RAM của reco (nạp từ view 30 giây / ngay khi có event mở – đóng, 3.39) vẫn phục vụ feed và làm chốt chặn thứ hai của tìm kiếm (`DieuKienGoiY.LamDuoc`), nhưng không còn đồng bộ index. Dự án tạm dừng / đóng biến khỏi kết quả sau ~1–2 giây (một nhịp worker + làm mới index 1 giây).
- **Seed.** Drop + seed lại CSDL thì Elasticsearch không bị drop theo — tài liệu cũ còn nguyên. Khi `ProjectSeeder` thấy bảng `projects` rỗng (đúng tình huống drop + nạp lại) nó **xoá sạch tài liệu trong index** (`_delete_by_query` match_all, sau khi đảm bảo index + alias) TRƯỚC khi nạp dự án; `SaveChanges` của seed tự đưa từng dự án seed vào hàng đợi, worker nạp lên sau khi service khởi động. Nâng cấp một CSDL đã có dự án (không drop) lên bản này: tài liệu cũ nằm ở `projects_v1` bị xoá cùng index, hàng đợi trống → phải drop + seed lại (đúng quy ước "CSDL chỉ chứa dữ liệu seed").

**Truy vấn** (`TruyVanTimKiem`, hàm thuần có unit test):
- `must`: hai `multi_match` (ít nhất một khớp) — có dấu trên `name^4, name.ghep^3, tool_questions^1.5, description, class_names`; không dấu trên các trường `.khong_dau` kèm `fuzziness: AUTO` (gõ sai 1–2 chữ vẫn ra).
- `filter`: **hạn chót** (không có HOẶC `deadline > now` — dự án quá hạn mà `BaiLamWorker` chưa kịp đóng không lọt ra), bộ lọc người dùng chọn (`maxQuestions` = số câu tối đa, `< 1` → 400 `bo_loc_khong_hop_le`; không còn `maxMinutes`; thẻ feed vẫn tính `estimatedMinutes` trên RAM của reco) + **điều kiện của người tìm** lấy từ claim token và tập loại trừ trong Redis — cùng luật `DieuKienGoiY.LamDuoc` của feed: cấp, uy tín, đã xác minh, đủ tuổi; dự án riêng tư chỉ khi id nằm trong tập thành viên.
- `must_not`: dự án đã nộp / bị chặn / "không quan tâm", người thuê đã chặn mình, dự án của chính mình.
- Kết quả ES trả về còn qua `LamDuoc` trên ảnh RAM (**chốt chặn thứ hai**: dự án vừa đóng / vừa bị chặn mà index chưa kịp xoá vẫn không lọt ra), rồi dựng `FeedCard` như feed.
- "Phù hợp nhất": 100 kết quả đầu nhân nhẹ với điểm gợi ý cá nhân: `điểm ES × (0,85 + 0,3 × điểm cá nhân / điểm cá nhân lớn nhất)` — tối đa ±15 %, liên quan từ khoá vẫn quyết định, hai người gõ cùng từ khoá thấy thứ tự hợp với mình. Quá 100 thì đi tiếp bằng `search_after` theo thứ tự ES; các kiểu xếp khác (thưởng, hạn chót, mới đăng) luôn `search_after` — không dùng `from/size` sâu.
- Phiên `tim_…`: lượt hiện ở trang tìm kiếm ghi phiên bản `tim_kiem`, **không** tính "đã lướt qua" (3.40) — tìm ra mà chưa bấm không phải là chê.

**Cô lập lỗi.** `es-search` sập → `GET /projects/search` trả 503 `tim_kiem_tam_ngung` với câu "Tìm kiếm đang tạm ngừng. Bạn vẫn xem được Chợ dự án — thử tìm lại sau ít phút."; feed không dùng ES nên vẫn chạy. Phía ghi: worker của project-svc ghi cảnh báo một lần và các dòng `search_sync_queue` lùi dần; mọi thay đổi dự án trong lúc ES sập nằm lại trong hàng đợi (CSDL, không mất) và được ghi bù khi ES lên lại. Thao tác nghiệp vụ (tạo / sửa dự án) không phụ thuộc ES.

**Giao diện** (fe-datn): ô tìm ở đầu Chợ dự án (gợi ý sau 250 ms ngừng gõ, ↑ ↓ Enter), trang `/cho/tim-kiem?q=&…` dùng lại kiểu lướt thẻ, bảng lọc có số đếm từng nhóm, 4 kiểu sắp xếp, mọi bộ lọc nằm trên URL.

Kiểm thử: unit reco `TimKiemTests` (dựng truy vấn, điều kiện người tìm → bộ lọc, con trỏ, lọc hạn chót, lọc `maxQuestions`); unit project `TaiLieuTimKiemTests` (tài liệu đủ trường theo mapping và không `est_minutes`, chỉ dự án đang nhận bài có tài liệu, cắt mô tả, ChangeTracker thấy dự án / đợt Added – Modified – Deleted) và `HangDoiTimKiemTests` (Postgres thật: SaveChanges chen hàng đợi, sửa liên tiếp một dòng tăng version, xoá dự án, rollback không còn dòng, SQL thô gộp thẻ, xoá theo version, lùi dần + trần 5 phút, vòng đồng bộ ghi / xoá, dự án đổi giữa chừng thì dòng ở lại, ES lỗi và lỗi riêng một dòng, hai instance không lấy trùng, nhận 500 dòng mỗi vòng); e2e `e2e_tim_kiem.py` (có dấu / không dấu / gõ sai, lọc + đếm nhóm, sắp xếp, dự án riêng tư không lộ cả ở gợi ý, "không quan tâm" và đã nộp biến mất, lọc `maxQuestions` + tham số sai → 400, tạm dừng biến mất / chạy lại hiện lại / đổi tên tìm ra theo tên mới trong ≤ 15 giây — đo thực tế 0,6–1,8 giây, tắt `es-search` → 503 còn Chợ dự án 200) — 42/42 đạt, hồi quy đầy đủ đạt (15/12/2026).

### 3.63. Bỏ khiếu nại kết quả bài: chấm xong là chốt luôn (C20, 12/2026)

**Bài toán.** Labeler trượt được khiếu nại cả bài trong `task.appeal_window` (3 ngày), admin phân xử; chấp nhận thì nhãn của bài vào kết quả, ledger trả thưởng (nếu còn suất), identity tính lại cấp độ. Hệ quả: dự án **chỉ Hoàn thành sau 3 ngày** kể từ lúc chấm, ký quỹ còn thừa nằm đó chờ — người thuê đã nhận xong kết quả vẫn phải đợi mới thấy tiền về. Tính năng phải nuôi thêm một đường API cho labeler, hàng đợi cho admin, hai event, ba consumer, một setting, một worker chốt theo hạn, nhiều nhánh "khiếu nại được chấp nhận" trong tính nhãn / thống kê / báo cáo — mà đội vận hành không muốn làm trọng tài từng bài.

**Luật mới.** Kết quả chấm là **cuối cùng**. Khi project-svc nhận `project.graded` (consumer `project-svc.project-graded`), **trong cùng một transaction**:

```
project.graded ──► khoá dòng đợt thu bài (FOR UPDATE)
                   1. CollectionRound.GhiDaCham(gradedAt)            giao lại → false → dừng, không làm gì
                   2. Attempt.GhiKetQua(...) từng bài
                   3. phát project.grading_applied                   (identity xếp hàng tính cấp)
                   4. CollectionRound.ChotSauCham(dự án, bài đã nộp)  Chot(số bài được thưởng) + LabelingProject.HoanThanh
                   5. phát project.completed {PassedAttemptCount = số bài được thưởng}   (chỉ khi dự án vừa Hoàn thành)
                   ──► ledger hoàn ký quỹ thừa cho người thuê (hoặc `Closing` nếu còn bài được thưởng chưa trả — NC-B-01)
```

Ví dụ: dự án chấm xong lúc 10:00 ngày 1. Trước: Hoàn thành + hoàn tiền thừa lúc 10:00 ngày 4. Sau: Hoàn thành + hoàn tiền thừa ngay sau khi chấm. Giai đoạn đợt thu bài chỉ còn `open → finished → settled` (bỏ `graded`).

**Đã bỏ.**

| Nơi | Bỏ |
|---|---|
| project | `POST /tasks/attempts/{id}/appeal`; `GET /tasks/admin/appeals`, `POST /tasks/admin/attempts/{id}/appeal/resolve` (giữ `GET /tasks/admin/attempts/{id}` — hồ sơ gian lận vẫn cần); enum `AppealState` + 6 cột `appeal_*` trên `attempts`; `project_collections.appeal_deadline`; chỉ mục `ix_attempts_khieu_nai`, `ix_attempts_khieu_nai_mo`, `ix_project_collections_cho_chot`; `ix_attempts_chap_nhan` lọc lại còn `passed = true`; bước "chốt theo hạn khiếu nại" của `BaiLamWorker`; trường khiếu nại ở `AttemptSummary` (`appealState`, `appealMessage`, `appealedAt`, `appealNote`, `appealResolvedAt`, `appealDeadline`, `canAppeal`), `SlotsResponse.appealDeadline`, `ProgressResponse.appealDeadline` / `openAppeals`; số liệu thống kê `appeals_opened`. Migration `BoKhieuNai` |
| contracts | `attempt.appeal_opened`, `attempt.appeal_resolved`; trường 16 `appeal_state` của `AttemptInfo` (gRPC `QualityData`) — `reserved 16` |
| ledger | consumer `ledger-svc.attempt-appeal-resolved`, `MoneyFlowService.ChiThuongKhieuNaiAsync` |
| identity | consumer `identity-svc.attempt-appeal-resolved` |
| notification | consumer `notification-svc.attempt-appeal-resolved`, nội dung thông báo kết quả khiếu nại; câu "bạn có thể khiếu nại" trong thông báo bài trượt đổi thành "kết quả chấm là kết quả cuối cùng"; thông báo "dự án đã chấm xong" nói ký quỹ dư hoàn về ví ngay |
| admin | cột `appeals_opened` ở thống kê ngày (ClickHouse `thong_ke_ngay` còn 11 chỉ số), `appealsOpened` ở tổng quan |
| quality | `appeal_state` ở `project_client.Bai` |
| setting | `task.appeal_window` (catalog giảm một khoá) |

**Giữ nguyên có chủ đích.** `AttemptSummary.finalPassed` giữ lại cho client cũ — nay luôn bằng `passed`. `CollectionRound.GradedAt` / `SettledAt` vẫn là hai cột (hai mốc gần nhau vài mili giây, không còn cách nhau 3 ngày).

**Hệ quả cho tiền (NC-B-01).** `project.graded` (quality → ledger) và `project.completed` (project → ledger) vẫn đi hai queue, nhưng trước đây cách nhau 3 ngày nên `project.completed` hầu như luôn tới sau; nay `project.completed` chỉ phát sau khi project-svc xử lý xong `project.graded` của chính nó, hai event cách nhau mili giây — ledger bị chậm hoặc khởi động lại thì `project.completed` có thể tới **trước**. Trạng thái `Closing` của ký quỹ (3.18, quyết định 18-9) đã xử lý đúng chuyện này: `TraKyQuyAsync` thấy chưa trả đủ `PassedAttemptCount` bài thì chuyển `Closing`, khi `project.graded` tới thì trả thưởng rồi tự hoàn phần thừa. Trường hợp **không bài nào được thưởng** (`PassedAttemptCount = 0`) thì `TraKyQuyAsync` đóng ký quỹ ngay; nếu `project.graded` (danh sách không có bài được thưởng) tới sau, `ChiThuongDuAnAsync` gặp `ky_quy_da_dong` và tạo một việc cần xử lý tay không cần thiết (chỉ là cảnh báo thừa, không mất tiền). **Việc còn mở:** cho `ChiThuongDuAnAsync` bỏ qua khi `project.graded` không có bài nào được thưởng — chưa làm vì đụng đường tiền, chờ chủ đồ án chốt.

**Dữ liệu.** CSDL chỉ chứa dữ liệu seed: drop + seed lại. Seed dự án Completed nay có `CompletedAgo = GradedAgo` (cùng lúc chấm xong và chốt); `shared/seeding/quality-seed.json` sinh lại.

Kiểm thử: unit domain (`CollectionRoundTests`: nhận kết quả chấm → Hoàn thành ngay + `PassedCount`, giao lại không chốt hai lần, chưa chấm không chốt, không bài nộp vẫn chốt, giai đoạn không còn `graded`; `AttemptTests`: bài chưa đạt chỉ được thưởng khi lấp suất trống, lịch sử bài chỉ còn nộp + đạt / trượt); `ThongBaoTests` (thông báo không nhắc khiếu nại); `test_project_client.py` (gRPC không còn `appeal_state`). E2E chạy lại sau khi sửa các bộ còn nhắc khiếu nại.

### 3.64. Bỏ báo cáo link vi phạm: còn chặn tên miền + vô hiệu hoá theo mã (C21, 12/2026)

**Bài toán.** Trang vượt link có nút "Báo cáo link vi phạm"; đủ `link.report_review_threshold` (3) IP khác nhau thì link vào hàng đợi "Link bị báo cáo" của admin. Tính năng ít dùng mà kéo theo một bảng, hai cột, một chỉ mục, hai event và một setting.

**Luật mới.** Link xấu được chặn bằng hai cách, đều do admin chủ động:
1. **Chặn tên miền** (giữ nguyên): vô hiệu hoá ngay mọi link đang chạy / chờ quét tới tên miền đó và tên miền con.
2. **Vô hiệu hoá một link theo mã** (mới): admin gõ mã link ở màn Kiểm duyệt link → `GET /links/admin/by-code/{code}` trả link (kèm `ownerId`) → bấm Vô hiệu hoá = `POST /links/admin/{id}/disable` (giữ nguyên). Đây là cách duy nhất chặn một link xấu mà không chặn cả tên miền (ví dụ trang lừa đảo trên tên miền dùng chung như `sites.google.com`).

Mã link **phân biệt hoa thường** (unique index `ux_links_code`), nên tra theo mã cũng so đúng từng ký tự (chỉ cắt khoảng trắng hai đầu); không có → 404 `khong_tim_thay`. Truy vấn đi qua chỉ mục có sẵn, không quét bảng.

**Đã bỏ.**

| Nơi | Bỏ |
|---|---|
| link | `POST /links/r/{code}/report`; `GET /links/admin/review-queue`; `POST /links/admin/{id}/dismiss-reports`; bảng `link_reports`; cột `links.report_count`, `links.needs_review`; chỉ mục `ix_links_cho_kiem_duyet`; `ShortLink.GhiBaoCao` / `BoQuaBaoCao`; `ModerationService.BaoCaoAsync` / `HangDoiAsync` / `BoQuaBaoCaoAsync` |
| contracts | `link.review_requested`, `link.review_dismissed` |
| setting | `link.report_review_threshold` (catalog giảm một khoá) |

**Thêm.** `GET /links/admin/by-code/{code}` (vai trò Admin); `LinkResponse` có thêm `ownerId`.

**Thay đổi CSDL.** Migration link `BoBaoCaoLink` (DROP `link_reports`, DROP chỉ mục + hai cột trên `links`). CSDL chỉ chứa dữ liệu seed: drop + seed lại, seeder không có dữ liệu báo cáo link.

Kiểm thử: unit link (`LinkRulesTests`: chuẩn hoá mã tra cứu giữ nguyên hoa thường, mã rỗng / quá dài không khớp, vô hiệu hoá chỉ một lần). Phần truy vấn CSDL kiểm bằng e2e `e2e_hang_doi_duyet.py` (cần viết lại theo tra theo mã).

### 3.65. Báo lỗi câu: chỉ người thuê loại câu, xem gộp theo câu, câu loại không vào kết quả; file trùng bỏ hẳn (C18, C14, C22, 12/2026)

**Bài toán.**
- **Tự loại câu (C18).** Đủ `task.report_auto_exclude` (3) labeler báo một câu thì câu tự bị loại. Người thuê trả tiền cho dữ liệu của chính họ, nên chỉ họ được quyết định bỏ câu nào; vài labeler báo sai (hoặc thông đồng) là đủ để mất câu.
- **Màn báo lỗi liệt kê từng lượt báo (C14).** Mỗi dòng là một lượt báo kèm người báo. Một câu bị 5 người báo hiện 5 dòng, người thuê phải tự gom; tên người báo không giúp quyết định mà còn lộ ai báo.
- **Câu đã loại vẫn nằm trong file kết quả.** Loại câu chỉ bỏ câu khỏi bài mới và khỏi phần chấm; nhãn đã chốt của câu đó vẫn được xuất ra.
- **File trùng thành câu lỗi (C22).** Upload một file trùng nội dung (và câu hỏi) với câu đã có thì câu đó ở lại danh sách với trạng thái lỗi "Trùng nội dung". Người thuê phải tự xoá, danh sách ảnh đầy câu lỗi.

**Luật mới.**
1. **Không còn tự loại câu.** Bỏ setting `task.report_auto_exclude` và nhánh tự loại trong `BaoLoiService`. Labeler báo lỗi xong vẫn làm tiếp bài; câu chỉ bị loại khi người thuê bấm "Loại câu".
2. **Màn báo lỗi gộp theo câu.** `GET /tasks/projects/{id}/reports?status=open|dismissed|excluded|all` trả **mỗi câu một dòng**: xem trước câu (tên file, `fileUrl` bản gốc / nội dung text, câu hỏi), tổng lượt báo, số lượt theo từng lý do, lần báo gần nhất, trạng thái của câu. **Không có** id / tên người báo. Trạng thái câu suy từ các lượt báo: còn lượt mở → `open`; mọi lượt đã bỏ qua → `dismissed`; câu đã loại → `excluded`. `total` = số câu, `totalReports` = tổng lượt báo của các câu đó.
3. **Xử lý theo câu.** `POST /tasks/projects/{p}/samples/{s}/reports/resolve {"action":"dismiss"|"exclude"}`: `dismiss` đóng mọi lượt báo đang mở của câu, câu ở lại; `exclude` đặt `samples.excluded_at` và đóng mọi lượt báo. Gọi lại khi đã xử lý xong thì không đổi gì. Labeler báo một câu đã bị loại (bài lấy từ trước) → lượt báo ghi thẳng `excluded`, giữ bất biến "câu đã loại thì mọi lượt báo của nó là `excluded`". `POST /tasks/reports/{id}/resolve` (xử lý từng lượt) đã bỏ.
4. **Câu đã loại không vào kết quả.** Nhãn đã chốt của câu có `excluded_at` bị bỏ khỏi kết quả, file xuất và thống kê phân bố nhãn (`AnnotationService.NhanDaChotAsync`). Tập câu đã loại đọc qua chỉ mục một phần `ix_samples_da_loai (project_id) WHERE excluded_at IS NOT NULL`, không quét bảng câu.
5. **File trùng bỏ hẳn.** Câu trùng nội dung (và câu hỏi) với câu đã có — kể cả hai file giống nhau nạp song song, bên về sau thua ở ràng buộc UNIQUE — bị **xoá dòng** và xoá file vừa tải lên kho (audio / video chỉ xoá khi không câu nào khác dùng chung khoá file). Dấu vết duy nhất là bộ đếm `ingest_duplicate_counters` (một dòng mỗi dự án, chỉ cộng dồn), trả ở `GET /projects/{id}/samples/status` → `skippedDuplicates` để màn Dữ liệu báo "bỏ qua N file trùng". Bộ đếm nằm bảng riêng chứ không trong `projects` vì dự án dùng khoá lạc quan (`xmin`): mỗi file trùng mà cập nhật dòng dự án sẽ làm người thuê đang sửa dự án gặp xung đột.
6. **Lọc danh sách câu.** `GET /projects/{id}/samples?state=ready|failed|processing|all` (mặc định `all` cho màn Dữ liệu; chọn câu vàng, bài test, xem trước gọi `state=ready`). `trangThai=san_sang|loi|dang_xu_ly` là tên cũ của cùng bộ lọc, vẫn nhận. Chọn câu vàng là câu chưa nạp xong / bị lỗi → 400 `mau_chua_san_sang` nêu tên câu (trước đây báo nhầm "không thuộc dự án").

**Thay đổi CSDL.** Migration project `CauBiBaoGomTheoCau`: chỉ mục `ix_sample_reports_mau (project_id, sample_id) INCLUDE (state, created_at, reason)` thay cho hai chỉ mục cũ (gộp theo câu chỉ đọc chỉ mục), `ix_samples_da_loai`, bảng `ingest_duplicate_counters`. CSDL chỉ chứa dữ liệu seed: drop + seed lại.

Kiểm thử: unit project (`BaoLoiTheoCauTests`: trạng thái câu suy từ lượt báo, bỏ nhãn của câu đã loại giữ nguyên thứ tự, chuẩn hoá bộ lọc `state` / `trangThai`, truy vấn gộp theo câu dịch được sang SQL một GROUP BY, model có đủ chỉ mục và bảng bộ đếm). E2E: `e2e_cong_bo_cau_loai.py`, `e2e_hoan_thien.py` còn đặt `task.report_auto_exclude` — cần viết lại theo luật người thuê loại câu.

### 3.66. Lệnh rút đã duyệt quá hạn chưa chuyển: báo thẳng cho admin; đối soát lệch gửi email, nhắc tối đa mỗi ngày một lần; bỏ màn Đối soát tiền (C17, C12, 12/2026)

**Bối cảnh.**
- Lệnh rút đã duyệt mà quá `ledger.stuck_payout_after` (1 ngày) vẫn chưa được chuyển khoản trước đây thành một việc tay `rut_tien_treo` trong "Việc cần xử lý tay". Đó là việc *theo dõi*, không phải một ca cần quyết: admin chỉ cần biết để vào màn Chi tiền rút xử lý.
- Lần đối soát sổ cái **vẫn lệch sau khi chép lại** đã có đường báo đội kỹ thuật (`ops.reconciliation_alert` → email `ops.alert_email`, mục 3.48 điểm 7), nhưng chống báo trùng chỉ nằm trong RAM của một tiến trình: ledger khởi động lại, hoặc chạy nhiều bản, là email gửi lại; ngược lại, ngày chép lỗi chỉ báo đúng một lần rồi im, kể cả khi lỗi kéo dài nhiều ngày.
- Trang admin "Đối soát tiền" (3.48 điểm 8) bỏ đi: admin không tự sửa được lệch sổ cái; việc đó của đội kỹ thuật, và họ nhận email.

**Quyết định.**

1. **Lệnh rút quá hạn → một event, một thông báo.** `DoiSoatSoCaiService.QuetTienTreoAsync` (mỗi vòng đối soát, 5 phút) không còn tạo việc tay `rut_tien_treo`. Thay vào đó:
   - Chọn lệnh `Requested` có `payout_overdue_notified_at IS NULL` và đã duyệt quá `ledger.stuck_payout_after` (tính từ `reviewed_at`, lệnh cũ chưa có thì `created_at`), tối đa 200 lệnh một vòng, đi theo chỉ mục lọc mới `ix_withdrawals_cho_bao_qua_han (created_at) WHERE state = 'Requested' AND payout_overdue_notified_at IS NULL` — không quét lại các lệnh đã báo.
   - `Withdrawal.DanhDauDaBaoQuaHanChi` đặt `payout_overdue_notified_at` (luật ở Domain: chỉ lệnh `Requested`, chưa báo, đủ hạn mới được đánh dấu). Dấu và event `withdrawal.payout_overdue` `{withdrawalId, userId, amountVnd, approvedAt}` cùng nằm trong **một** `SaveChanges` (outbox), nên quét lại bao nhiêu lần cũng chỉ phát **một event mỗi lệnh**. Admin vừa chốt lệnh đúng lúc quét (cột `xmin` đổi) thì cả lô không lưu và vòng sau đọc lại.
   - Ký quỹ còn tiền của dự án đã đóng (`ky_quy_con_tien`) và các việc tay khác **giữ nguyên**.
   - Kết quả `tien_treo` ở bản sao ClickHouse vẫn đếm số lệnh rút quá hạn (kể cả lệnh đã báo) để API đối soát còn số liệu.

2. **Thông báo cho cả vai trò admin.** notification-svc có consumer `WithdrawalPayoutOverdueProcessor` ghi **một** dòng thông báo phát chung (3.55) cho mã danh riêng mới `00000000-0000-0000-0000-000000000004` (mọi admin). Đọc danh sách: admin ghép dòng này nhờ vai trò `admin` trong JWT; đã đọc / chưa đọc theo con trỏ của từng admin như các thông báo toàn hệ thống khác. Không gửi email (email là đường của đội kỹ thuật).
   - Nội dung đời thường: tiêu đề "Lệnh rút tiền chưa được chuyển", thân "Lệnh rút 5.000.000 đ duyệt lúc 09:00 10/12 chưa được chuyển — vào Chi tiền rút." (giờ Việt Nam). Loại `he_thong`. Link `/admin/chi-tien?id={withdrawalId}`.
   - **Idempotent theo lệnh:** id dòng thông báo = id lệnh rút. Event đến lại thì thấy dòng đã có và bỏ qua (kiểm theo khoá chính, không thêm bảng).
   - Vì `PhatChung.Admin` là mã mới, `system.announcement` với `audience = "admin"` cũng ghi được vào đúng nhóm này; admin-svc hiện chỉ gửi `all | labeler | business`.

3. **Cảnh báo kỹ thuật chống trùng bền.** Bảng mới `reconciliation_alerts (key PK = "yyyy-MM-dd:loại", last_alert_at, alert_count)` trong ledger_db. `BaoKyThuatAsync` đọc dòng của `(ngày lệch, loại)`: chưa có thì ghi và phát; có rồi thì chỉ phát lại khi đã qua **24 giờ** (`CanhBaoDoiSoat.NhacToiDa`) kể từ lần báo trước. Dòng ghi cùng transaction với outbox (không báo mà quên ghi, không ghi mà không báo). Khi lần kiểm sau sạch loại đó (`HetLoiAsync`) thì **xoá dòng**, để lỗi tái diễn được báo ngay.
   - Ngày chép lỗi (`chep_loi`, dừng khép ngày) giờ được gọi mỗi vòng 5 phút nhưng tự chặn; lỗi còn thì cứ đủ 24 giờ lại nhắc một email.
   - Hằng 24 giờ không phải setting: `ops.alert_repeat` là của DLQ (mặc định 1 giờ), đặt chung sẽ sai ý "mỗi ngày một lần".
   - Email đội kỹ thuật không còn dẫn tới "trang Đối soát của admin"; chỉ API `GET /ledger/admin/reconciliation` / `GET /payments/admin/reconciliation` và log Kibana.

4. **Bỏ màn Đối soát tiền khỏi admin (phần frontend làm sau).** API không xoá vì còn chỗ dùng:
   - `GET /ledger/admin/reconciliation`, `POST /ledger/admin/reconciliation/run?full=` (ledger) — các bộ E2E đối soát và `chay_hoi_quy.py` gọi để ép đối chiếu toàn bộ.
   - `GET /payments/admin/reconciliation`, `POST /payments/admin/reconciliation/run?day=` (payment) — `cho_san_sang` và E2E gọi.
   - Chúng thành API cho đội kỹ thuật / kiểm thử, không còn màn.

**Thay đổi CSDL.** Migration ledger `NhacLenhRutQuaHanVaCanhBaoBen`: cột `withdrawals.payout_overdue_notified_at` (null), chỉ mục lọc `ix_withdrawals_cho_bao_qua_han`, bảng `reconciliation_alerts`. CSDL chỉ chứa dữ liệu seed nên drop + seed lại, không viết script chuyển dữ liệu: lệnh rút seed không có dấu báo, nên lệnh `Requested` đã quá hạn lúc khởi động sẽ được báo đúng một lần.

**Hợp đồng.** Event mới `withdrawal.payout_overdue` v1 (ledger → notification); ghi vào `contracts/events/CATALOG.md` và `contracts/payloads.snapshot.txt`. Loại việc tay `rut_tien_treo` không còn được phát (việc đã tạo trước đó trong admin-svc vẫn xử lý bình thường).

**Đánh đổi.**
- Thông báo cho admin chỉ nhắc **một lần** lúc lệnh vừa quá hạn; không nhắc lại mỗi ngày như việc tay (việc tay còn nằm đó cho tới khi xử lý). Admin chưa vào xem thì thông báo vẫn chưa đọc (con trỏ theo người), và màn Chi tiền rút vẫn có lệnh đó trong hàng chờ.
- Bỏ `rut_tien_treo` nghĩa là "Việc cần xử lý tay" không còn đếm lệnh rút treo; con số này nằm ở thông báo và hàng chờ Chi tiền rút.
- Lệnh bị báo mà sau đó admin chuyển xong: thông báo cũ không tự biến mất (thông báo là lời nhắc đã phát, không phải trạng thái).

**Kiểm thử.**
- Unit ledger `QuaHanChiVaCanhBaoTests`: lệnh chưa quá hạn không báo; quá hạn chỉ báo đúng một lần; tính từ lúc duyệt chứ không từ lúc tạo; lệnh chờ duyệt / đã chốt không báo; một vòng quét phát đúng một event cho mỗi lệnh quá hạn và vòng sau không phát lại; cảnh báo đối soát chỉ nhắc lại sau 24 giờ, khác ngày / khác loại không chặn nhau.
- Unit notification `ViecChoAdminTests`: nội dung đúng chữ, link tới lệnh, không lộ chữ kỹ thuật, bản tiếng Anh; dòng phát chung của admin có id = id lệnh, không email; chỉ admin ghép được dòng này; con trỏ đã đọc theo người. `PhatChungTests` cập nhật: admin nhận `TatCa` + `Admin`.
- E2E cần sửa (chưa chạy): `e2e_doi_soat.py` — ca "lùi giờ lệnh rút → việc `rut_tien_treo`" đổi thành "→ admin có một thông báo mới với link `/admin/chi-tien?id=`; quét lại không thêm thông báo; chuyển xong thì lệnh hoàn tất"; kiểm `doi_soat_cong` giữ nguyên.

### 3.67. Ba chỗ nhập liệu của admin đỡ vướng: chặn tên miền nhận cả link, mẫu bài toán tự sinh mã, màn chi tiền hiện trạng thái khoá tài khoản (C6, C11, C13, 12/2026)

**Chặn tên miền nhận cả link (link-svc, C6).**
- Admin dán `https://www.casino.com/abc?x=1` vào ô "Tên miền" → hệ thống chặn `casino.com`. Hàm thuần `UrlRules.TachTenMien` dùng chung cho **thêm** và **bỏ** chặn: cắt khoảng trắng; bỏ scheme (`xxx://` hoặc `//` đầu), userinfo (phần trước `@` cuối), cổng, đường dẫn, query, fragment, dấu chấm cuối và `*.` đầu; chữ thường; bỏ tiền tố `www.` (chỉ khi phần còn lại vẫn có dấu chấm — `www.com` giữ nguyên); chữ có dấu / không phải ASCII đổi sang punycode bằng `IdnMapping` (`bücher.de` → `xn--bcher-kva.de`).
- Mỗi nhãn tên miền 1–63 ký tự `a-z 0-9 - _`, không bắt đầu / kết thúc bằng `-`; cả tên tối đa 253 ký tự (cột `blocked_domains.domain`). Không ra tên miền hợp lệ (rỗng, `https://`, có khoảng trắng, có `$`, `,`, địa chỉ IPv6 trong ngoặc…) → `400 ten_mien_khong_hop_le` kèm câu tiếng Việt "Không nhận ra tên miền hợp lệ. Hãy nhập tên miền (vd: casino.com) hoặc dán link đầy đủ (vd: https://casino.com/trang)."
- Chặn `casino.com` vẫn chặn cả tên miền con (`vip.casino.com`) như trước. Phản hồi trả `domain` đã chuẩn hoá để frontend hiện "Đã chặn: casino.com".
- `DELETE /links/admin/blocked-domains/{domain}`: phần `{domain}` cũng đi qua hàm này, nhưng link đầy đủ có `/` không đi được trong đường dẫn — frontend bỏ chặn bằng đúng `domain` lấy từ danh sách.

**Mẫu bài toán không nhập mã (admin-svc, C11).**
- Bỏ trường `code` khỏi request tạo mẫu (request cũ còn gửi `code` thì bị bỏ qua). Mã sinh từ tên bằng `MaMauBaiToan`: bỏ dấu tiếng Việt (`đ` → `d`), chữ thường, ký tự không phải chữ / số → `-`, gộp gạch, cắt đầu / cuối, tối đa 50 ký tự (dùng lại `MaThe.TuChu` của thẻ chủ đề; cột 60 ký tự còn chỗ cho hậu tố). "Phân loại cảm xúc" → `phan-loai-cam-xuc`.
- Trùng mã → thêm `-2`, `-3`…. Tên toàn ký tự đặc biệt (không còn chữ / số) → mã dự phòng `mau-` + 6 ký tự ngẫu nhiên a-z0-9.
- **Chọn mã không quét bảng và an toàn khi hai admin tạo cùng lúc:** hỏi CSDL theo lô 20 mã ứng viên (`goc`, `goc-2`…`goc-20`) bằng `code IN (...)` (khớp chính xác, dùng chỉ mục duy nhất `ux_workspace_templates_code`), lấy số nhỏ nhất còn trống; rồi ghi. Hai admin cùng chọn một mã thì bên thua gặp lỗi unique, **thử số kế tiếp** (tối đa 5 lần, sau đó 409). Không dùng `LIKE 'goc-%'` vì collation mặc định không dùng chỉ mục cho tiền tố.
- Sửa mẫu **không đổi mã**; mẫu seed giữ mã cố định như cũ. Mã `ma_khong_hop_le` và `ma_da_ton_tai` (trùng) không còn trả khi tạo thường; `ma_da_ton_tai` chỉ còn khi hết 5 lần thử hoặc quá 1000 mẫu cùng tên.

**Màn Chi tiền rút hiện trạng thái khoá tài khoản (identity + payment, C13).**
- **View của chủ dữ liệu (3.32).** Migration identity `ViewTrangThaiNguoiDung` tạo view `v_user_status (user_id, is_locked, lock_reason, locked_at)` — `is_locked` = `blocked_at IS NOT NULL` — và role `payment_reader` chỉ `SELECT` view này. Mật khẩu role: `ReadAccess__Readers__payment_reader` ở identity (compose demo + `appsettings.Development.json`), dùng chung `DB_READER_PAYMENT_PASSWORD` với role cùng tên bên ledger (hai DB khác máy chủ). payment nối bằng `ConnectionStrings:IdentityRead`.
- **Ghép theo trang.** `GET /payments/admin/payouts` lấy một trang lệnh chi như cũ rồi hỏi view **một truy vấn** `WHERE user_id = ANY(các người rút của trang)` (khoá chính của `users`) — không N+1, không quét bảng người dùng. Mỗi dòng thêm `accountLocked` (bool) và `accountLockReason` (chuỗi, chỉ khi bị khoá).
- **Bộ lọc `?lockedOnly=true`.** Khác DB nên không JOIN được: payment đọc danh sách người đang bị khoá từ view (`WHERE locked_at IS NOT NULL ORDER BY locked_at DESC LIMIT 5000`, khớp chỉ mục một phần `ix_users_bi_khoa` có sẵn), rồi lọc lệnh chi `labeler_id IN (...)` + trạng thái, dùng chỉ mục mới `ix_payouts_nguoi_rut (labeler_id, status)`. **Giới hạn:** chỉ xét **5000 tài khoản khoá gần nhất** (`PayoutService.SoBiKhoaToiDa`); nếu số người bị khoá vượt, log Warning và lệnh của người khoá từ rất lâu sẽ không hiện trong bộ lọc này (danh sách không lọc vẫn đủ). Không đọc được view khi đang lọc → `503 du_lieu_tam_thoi_khong_doc_duoc` (không trả danh sách chưa lọc cho một bộ lọc đã chọn).
- **Mở một lệnh theo id:** `GET /payments/admin/payouts?id={withdrawalId}` (đường dẫn từ thông báo lệnh rút quá hạn, 3.66) tra thẳng theo khoá chính `payouts.id` (= id lệnh rút của ledger), bỏ qua `status` / `lockedOnly`, trả cùng định dạng trang kèm trạng thái khoá — lệnh nằm ngoài trang đang xem vẫn tìm ra.
- **Identity tắt / chưa cấu hình `IdentityRead`:** danh sách vẫn trả, `accountLocked` / `accountLockReason` là `null`, log Warning; chờ tối đa 3 giây mỗi lần đọc. Màn chi tiền không hỏng vì một cột phụ.
- **Nút "Không chuyển"** vẫn đúng luồng cũ: `POST .../fail {reason}` → `payout.failed` → ledger trả tiền về ví khả dụng → notification báo người rút "Rút tiền thất bại — Lý do: {reason}. Tiền đã được trả lại ví khả dụng" (đã kiểm trong code: `Payout.FailureReason` → `PayoutFailed.Reason` → `NoiDungThongBao.RutThatBai`). Lý do admin nhập tới thẳng thông báo của người rút.

**Thay đổi CSDL.** identity: migration `ViewTrangThaiNguoiDung` (view + role). payment: migration `ChiMucLenhChiTheoNguoiRut` (`ix_payouts_nguoi_rut`). admin / link không đổi schema.

**Đánh đổi.**
- Cột trạng thái khoá là *tại thời điểm xem trang*; admin có thể thấy "đang hoạt động" ngay trước khi tài khoản bị khoá — việc chuyển tiền vẫn do admin quyết, lệnh rút của tài khoản bị khoá không tự bị chặn (đổi luật nghiệp vụ đó cần chốt riêng).
- Thêm một đường đọc chéo DB: payment khởi động không phụ thuộc identity (khác gate / setting), vì cột này chỉ để xem.

**Kiểm thử.**
- Unit link `LinkRulesTests`: hơn 35 ca chuẩn hoá tên miền (scheme, `www.`, userinfo, cổng, đường dẫn / query / fragment, dấu chấm cuối, `*.`, punycode, độ dài, ký tự lạ) + lỗi 400 tiếng Việt.
- Unit admin `MaMauBaiToanTests`: bỏ dấu / `đ`, gộp gạch, cắt độ dài, tên toàn ký tự đặc biệt → mã dự phòng, hậu tố `-2`/`-3`, bỏ qua khe trống, hết chỗ trong lô.
- Unit payment `GhepTrangThaiKhoaTests`: một truy vấn cho cả trang (người rút trùng chỉ hỏi một lần), nhận đúng trạng thái từng dòng, nguồn không đọc được → `null` không ném lỗi, trang rỗng không gọi nguồn, identity tắt (kết nối bị từ chối) → `null`.
- E2E cần thêm / sửa (chưa chạy): xem báo cáo C6 / C11 / C13 — `e2e_hang_doi_duyet.py` mục [5] (không còn `code`, "trùng tên → mã `-2`"), `e2e_p2.py` (chặn bằng link đầy đủ), `e2e_tong_the.py` / `e2e_cong_thanh_toan.py` (cột `accountLocked`, `lockedOnly`).

### 3.68. Chủ dự án chặn người làm khi dự án chưa kết thúc thì huỷ cả bài đã nộp; "Bài làm của tôi" giữ dòng bài khi dự án đã chặn mình (C26, C25, 12/2026)

**Bài toán.** Dự án 10 suất, labeler X đã nộp bài; người thuê thấy X làm bừa nên chặn lúc dự án đang chạy. Trước đây chặn chỉ huỷ bài **đang làm**: bài **đã nộp** của X vẫn được chấm, vẫn vào so "đa số" với mọi bài khác (có thể kéo lệch kết quả) và vẫn được thưởng nếu đạt. Thêm hai lỗi nhỏ: màn "Bài làm của tôi" của người bị chặn hiện "…" ở cột dự án (frontend hỏi tên từng dự án, dự án chặn mình trả lỗi quyền); dự án đang chạy công khai vẫn hiện trong `GET /projects` và mở được theo id với người đã bị chặn.

**Luật mới (theo trạng thái dự án lúc bấm chặn).**

| Trạng thái dự án | Bài của người bị chặn |
|---|---|
| Đang chạy / Tạm dừng | Huỷ **mọi bài** — đang làm và đã nộp — sang trạng thái mới `VoidedByOwner` ("bị huỷ do chủ dự án chặn"): không gửi đi chấm, không vào so đa số / kết quả / file xuất, không thưởng |
| Đang chấm | **Không cho chặn**: `409 dang_cham_khong_chan_duoc` — "Dự án đang chấm — chặn sau khi chấm xong (bài đã nộp sẽ được tính)". Lý do: kết quả chấm đã dùng bài đó để so đa số với mọi bài khác; huỷ giữa chừng là phải chấm lại cả dự án |
| Hoàn thành / Đã huỷ | Chỉ chặn (người đó không còn thấy / vào lại dự án); **không đổi bài nào**, kết quả và tiền đã trả giữ nguyên |

Không phải hoàn tiền gì: tiền thưởng chỉ ra khỏi két dự án sau khi chấm (`project.graded` → ledger trả cho bài `rewarded`); bài `VoidedByOwner` không bao giờ được chấm nên chưa có khoản nào để thu hồi.

**Cách làm.**
1. **Domain.** `AttemptState.VoidedByOwner`; `Attempt.HuyDoChuChan(huyBaiDaNop, luc)` huỷ bài đang làm (và bài đã nộp khi `huyBaiDaNop`), không bao giờ đụng bài đã có kết quả chấm, giữ nguyên `SubmittedAt` + câu trả lời (lịch sử bài ghi "đã nộp" rồi "bị huỷ"). `KiemConLamDuoc` ném `bai_bi_huy_do_chan` — labeler nộp đúng lúc bị chặn thì một bên nhận 409. `LabelingProject.ChanChanThanhVien()` (409 khi Đang chấm) và `ChanThiHuyBaiDaNop()` (Đang chạy / Tạm dừng). Khối `can` của `GET /projects/{id}` thêm cờ `blockMember` (**19 cờ**, từ đúng hàm `ChanChanThanhVien`, cùng `QuyenThaoTacTests`) để frontend tắt nút Chặn lúc Đang chấm.
2. **Một transaction, cùng thứ tự khoá với nộp bài / đóng thu bài.** `MemberService.ChanAsync`: mở transaction → khoá dòng đợt thu bài (`FOR UPDATE`, như `BatDauAsync` / `NopAsync` / `DongThuBaiAsync`) → **đọc lại** dự án sau khi khoá → kiểm Đang chấm → `ProjectMember.Chan` → `BaiLamRevoker.HuyDoChuChanAsync` (khoá `FOR UPDATE` mọi bài đang làm + đã nộp của người đó trong dự án rồi huỷ) → ghi `member.blocked` vào outbox → commit. "Chặn" và "đóng thu bài" không thể chạy xen nhau: đóng trước thì lệnh chặn thấy Đang chấm và bị từ chối; chặn trước thì bài bị huỷ đã không còn `Submitted` khi đóng.
3. **Bỏ bài `VoidedByOwner` khỏi mọi nơi dùng bài đã nộp.** Tập gửi đi chấm (`project.collection_finished`), ghi kết quả chấm, `QualityData.ListSubmittedAttempts` dùng chung `LamBaiQueries.BaiDaNopTinhDuoc` (chỉ `state = 'Submitted'`); `QualityData.StreamLabels` nối thêm điều kiện bài `Submitted` (nhãn của bài bị huỷ vẫn nằm trong kho nhưng không ra khỏi project-svc); thống kê labeler / bảng xếp hạng / chấp nhận (`Passed = true`) và `GetLabelerSubmissionStats` (`Submitted`) vốn đã loại. Nhãn của bài bị huỷ có trạng thái **Excluded** (`LabelAnnotation.TrangThai`, `AnnotationService.KemBai`) nên không vào `NhanDaChotAsync` → kết quả gộp / file xuất. Tiến độ (`ProgressResponse`) thêm `voidedByOwner`.
4. **Thông báo đúng một lần.** `MemberBlocked` thêm 3 trường không bắt buộc: `via` (`project` | `owner_list`), `projectName`, `voidedSubmittedCount`. notification-svc nghe `member.blocked` (queue `notification-svc.member-blocked`), chỉ báo khi `via = project`: "Bạn đã bị chủ dự án chặn khỏi dự án “…”; bài đã nộp không được tính." (bỏ vế sau khi không có bài đã nộp nào bị huỷ). Idempotent nhờ bảng `processed_events` của bộ nhận event; mỗi lần chặn phát đúng một event. `owner_list` (chặn lan theo danh sách chặn của người thuê) không báo từng dự án.
5. **Phía labeler.** `GET /tasks/me/attempts` / `GET /tasks/projects/{id}/slots`: `state = "voidedByOwner"`; `GET /tasks/attempts/{id}` của bài bị huỷ → `403 bai_bi_huy_do_chan` (bị chặn thì không còn xem nội dung dự án); `GET /annotations/attempts/{id}/history` vẫn đọc được, thêm sự kiện `voided_by_owner`. Labeler được bỏ chặn rồi muốn làm lại thì mở bài mới (ràng buộc một-bài-một-người chỉ tính `InProgress` / `Submitted`).

**C25 — tên dự án trong "Bài làm của tôi".** `GET /tasks/me/attempts` trả thêm `projectName` và `projectAvailable` cho mỗi bài: dự án đã **chặn người gọi** (dòng `project_members.state = Blocked`) hoặc không còn → `projectName: null`, `projectAvailable: false`, dòng bài vẫn có đủ số liệu. Lấy theo **lô**: một truy vấn bài (≤ 200), một truy vấn tên dự án `WHERE id IN (...)`, một truy vấn thành viên bị chặn `WHERE user_id = ? AND state = 'Blocked' AND project_id IN (...)` (khoá chính `(project_id, user_id)`) — không hỏi từng dự án. `DuAnKhaDung` là chỗ duy nhất quyết định cả tên lẫn cờ.

**Rà soát "dự án chặn người gọi có bị ẩn không".**

| Nơi | Kết luận |
|---|---|
| Chợ `GET /projects/market` (`GoiYService.UngVien`) | Ẩn — loại thành viên `Blocked` và người thuê đã đưa vào danh sách chặn |
| Feed gợi ý / Đã thích / Tìm kiếm (reco-svc) | Ẩn — tập loại trừ `ex:{user}` (event `member.blocked` → Redis, dựng lại từ view `v_reco_exclusions`) rồi `DieuKienGoiY.LamDuoc`; ES chỉ là bước lọc thô, `LamDuoc` là chốt chặn thứ hai. **Còn hở (reco, không sửa):** chế độ giảm (Redis / CSDL gợi ý sập → tập loại trừ rỗng, 3.59) có thể hiện dự án đã chặn, bấm vào vẫn bị chặn đúng luật; và có độ trễ event giữa lúc chặn và lúc Redis cập nhật |
| `GET /projects` (danh sách) và `GET /projects/{id}` (project-svc) | **Hở, đã sửa:** vị từ `XemDuoc` cho xem mọi dự án Đang chạy + công khai, kể cả với người đã bị chặn. Nay `XemDuoc` loại dự án mà người gọi là thành viên `Blocked` → không còn trong danh sách, mở theo id = 404 (cùng một vị từ cho cả hai, như thiết kế 3.8). Hệ quả: `join-check` / `join` / bài test đầu vào của người bị chặn trả 404 thay vì 409 `bi_chan` (các đường qua lời mời / mã mời vẫn giữ 409) |
| `GET /tasks/projects/{id}/slots` | Không dùng `XemDuoc` (chỉ trả số suất, hạn chót, bài của chính người gọi) — không lộ nội dung; không đổi |

**Thay đổi CSDL.** Không có: cột `attempts.state` là chuỗi (tối đa 20 ký tự, giá trị mới 13 ký tự), không có ràng buộc CHECK; thêm giá trị enum không đổi schema nên không có migration EF. Truy vấn mới đều có chỉ mục: khoá bài của một người trong một dự án dùng `ux_attempts_project_labeler_active` (`state IN ('InProgress','Submitted')` suy ra được từ điều kiện của chỉ mục một phần), tập bài đã nộp dùng `ix_attempts_project_state`.

**Đánh đổi / điều chưa chốt.**
- Lệnh chặn giờ giữ khoá dòng đợt thu bài của dự án trong lúc huỷ bài của MỘT người (ngắn, hiếm) — nộp bài / bắt đầu bài của người khác trong cùng dự án xếp hàng sau nó.
- **Chặn theo danh sách chặn của người thuê** (`QuanHeLabelerService.ChanOMoiDuAnAsync`, chặn cùng lúc ở mọi dự án chưa kết thúc của người thuê) **chưa đổi**: vẫn chỉ huỷ bài đang làm (trạng thái `Cancelled`), bài đã nộp vẫn được chấm. Muốn đồng bộ thì phải chốt: dự án Đang chấm trong danh sách thì làm sao (bỏ qua dự án đó và để thành viên còn hoạt động, hay từ chối cả lệnh). **→ Đã chốt và làm ở 3.74 (B):** cùng luật — Đang chạy / Tạm dừng huỷ cả bài đã nộp; Đang chấm vẫn chặn, bài đã nộp vẫn tính, không từ chối cả lệnh; Hoàn thành / Đã huỷ chỉ chặn.
- Thống kê "bài nộp theo ngày" của admin (`attempts_submitted`, đếm theo `submitted_at`) vẫn đếm bài đã nộp rồi bị huỷ: đó là số lượt nộp đã xảy ra, và bảng thống kê chỉ-thêm (3.57) không sửa lại ngày đã chốt.
- quality-svc không đổi: bài bị huỷ không bao giờ được `ListSubmittedAttempts` / `StreamLabels` trả ra; hàng chờ xét gian lận (`pending_attempts`) của bài vừa nộp rồi bị huỷ gặp "không còn là bài đã nộp" và bỏ qua, như vốn có.

**Kiểm thử.**
- Unit project `ChanLabelerHuyBaiTests`: chặn lúc Đang chạy / Tạm dừng huỷ cả bài đang làm lẫn bài đã nộp; Đang chấm → `dang_cham_khong_chan_duoc` + cờ `blockMember` khớp; Hoàn thành / Đã huỷ chỉ chặn, bài đã chấm và bài hết hạn giữ nguyên; bài đã có kết quả chấm không bị huỷ, huỷ hai lần không đổi; bài bị huỷ nộp → `bai_bi_huy_do_chan`, không chấm được; lịch sử bài có `voided_by_owner`; nhãn của bài bị huỷ là Excluded; tập gửi chấm dịch ra SQL chỉ có `'Submitted'`; `projectName = null` + `projectAvailable = false` khi dự án chặn người xem hoặc không còn; `XemDuoc` có điều kiện `Blocked`. `QuyenThaoTacTests` thêm thao tác `BlockMember` (11 trạng thái × 19 thao tác).
- Unit notification `BiChanKhoiDuAnTests`: chỉ báo khi `via = project`; câu chữ có / không vế "bài đã nộp không được tính", bản tiếng Anh. Unit contracts: ảnh chụp payload cập nhật `member.blocked`.
- E2E cần thêm / sửa (chưa chạy): xem báo cáo C25 / C26 — `e2e_tong_the.py` mục [9] (chặn lab2 lúc đã có bài nộp), bộ mới "3 labeler nộp → chặn 1 → kết thúc → bài bị chặn không vào kết quả, hai bài còn lại chấm đúng; chặn lúc Đang chấm → 409; `GET /tasks/me/attempts` của người bị chặn có `projectName: null`; `GET /projects` không còn dự án đó".

### 3.69. Cổng link: bài là bài, link là link — trượt thì làm bài khác cùng link, không khoá link, không chuyển link (C2, 12/2026)

**Bài toán.** Khách mở link của chị A (đích: bài báo X), trả lời sai câu kiểm tra. Trước đây (3.27 mục 7) gate khoá *link của chị A* với IP đó và đưa khách sang **link của người chia sẻ khác**; đạt ở đó thì khách ra đích của link kia, chị A mất khách và không được trả tiền dù khách đến từ link của chị. Người dùng chốt: bài và link vốn đã tách (mỗi phiên bốc ngẫu nhiên một dự án + bộ câu, người khác mở cùng link cũng nhận bộ riêng) — chỗ sai chỉ nằm ở xử lý trượt.

**Luật.** Mỗi lần vượt là **một bài mới bốc ngẫu nhiên**; link chỉ quyết định **đích đến** và **ai được trả tiền**.

| Bước | Điều xảy ra |
|---|---|
| Khách mở link chị A, mở phiên | Bài 1 bốc ngẫu nhiên (có thể của dự án P hoặc Q) |
| Trả lời sai câu kiểm tra | `passed = false`, `attemptsLeft = 2` (với `gate.max_fails_before_block` = 3). Không khoá link, không đổi link |
| Bấm "Làm bài khác" | `POST /g/{code}/sessions` **cùng mã link của chị A** → bài 2 bốc ngẫu nhiên, **khác các câu của bài vừa trượt** |
| Đạt | Mở đích của link chị A; chị A nhận tiền (đúng dòng `click.validated` của link A) |
| Người khác mở cùng link chị A | Nhận bài riêng của họ, không liên quan bài của khách trên |

Giữ nguyên luật chống phá: trượt đủ `gate.max_fails_before_block` lần (đếm theo IP) → chặn IP `gate.block_duration` (`403 ip_bi_chan` + `blockedUntil`, chặn cả cổng, mọi link); đạt cùng link cùng IP trong `gate.ip_dedupe_window` thì vẫn mở đích nhưng kết cục `trungIp`, không trả tiền lần nữa.

**Cách làm (`GateService`).**
1. **Bỏ khoá link và chuyển link.** Xoá `ChonLinkKhacAsync`, `KhoaLinkVoiIpAsync` / `LinkBiKhoaAsync`, `GateCatalog.LinkDangPhucVu`, mã lỗi `link_da_truot`, trường `nextLinkCode` / `nextLinkUrl` của phản hồi nộp. Khoá Redis `gate:linklock:*` không còn ai ghi (khoá cũ tự hết hạn theo TTL, không cần dọn).
2. **Trượt = đếm + nhớ câu.** `XuLyTruotAsync`: `INCR gate:fail:{ip}` (TTL `gate.block_duration` tính từ lần trượt đầu); `LuatCongLink.DanhGiaTruot(lần, giới hạn)` (hàm thuần, ở Domain) cho biết chặn hay còn mấy lần thử. Đủ giới hạn → `gate:block:{ip}`; chưa đủ → ghi `gate:failq:{ip}` = id mọi câu (vàng + thật) của phiên vừa trượt, **ghi đè** (chỉ nhớ phiên trượt *gần nhất*), TTL `gate.block_duration`.
3. **Phiên mới tránh câu cũ.** `ChonCauHoiAsync` đọc `gate:failq:{ip}` (một khoá nhỏ trong Redis, đường nóng vẫn chỉ đọc bộ nhớ + Redis, không thêm truy vấn DB) rồi bốc ngẫu nhiên như cũ nhưng lấy dư thêm số câu cũ và đẩy câu cũ xuống cuối (`LuatCongLink.UuTienCauMoi`) trước khi chọn: còn đủ câu mới thì **không câu nào trùng** (cả câu vàng lẫn câu thật); không đủ (dự án quá nhỏ, vd chỉ 1 câu vàng + 2 câu thật) thì dùng lại câu cũ — khách không bao giờ bị kẹt. Chi phí thêm: một `GET` Redis mỗi lần mở phiên, và lấy dư tối đa vài câu khi bốc.
4. **Phản hồi nộp.** `SubmitResponse` thêm `attemptsLeft` (số lần thử còn lại trước khi bị chặn tạm; `0` khi vừa bị chặn); giữ `failCount`, `failLimit`, `blocked`, `blockedUntil`. Hợp đồng cho giao diện `/g/[code]`: [tich-hop-frontend.md](tich-hop-frontend.md) mục Cổng link.
5. **Test được không cần Redis.** `GateService` nhận `IKhoGate` (do `RedisGateStore` cài) và `ICatalogCong` (do `GateCatalog` cài) thay vì lớp cụ thể; Program.cs đăng ký hai interface trỏ vào bản thật. Không đổi hành vi, chỉ để test dựng kho giả trong bộ nhớ.

**Thống kê / sự kiện.** Không đổi hợp đồng: lượt trượt vẫn ghi một dòng `submit / truotCauVang` (đúng link đang vượt) vào ClickHouse; không sự kiện nào mang `link_da_truot` hay thông tin chuyển link. Người chia sẻ thấy khách trượt rồi làm lại cùng link là các dòng `submit / truotCauVang` rồi `submit / tinhTien` trên **cùng link** — trước đây dòng tính tiền nằm ở link khác.

**Đánh đổi.**
- Người chia sẻ không còn "mất" khách trượt, nhưng một khách trượt-đạt-trượt-đạt trên cùng link sinh nhiều phiên; chống lạm dụng vẫn là đếm trượt theo IP + chặn IP + một lượt tính tiền mỗi IP mỗi link mỗi `gate.ip_dedupe_window`. Tải thêm: một phiên (một lần bốc câu) cho mỗi lần "làm bài khác", tối đa `gate.max_fails_before_block` lần mỗi IP trong `gate.block_duration`.
- Chỉ nhớ câu của **phiên trượt gần nhất**: trượt bài 1, trượt bài 2 thì bài 3 chỉ tránh câu của bài 2, có thể gặp lại câu của bài 1. Chủ ý — nhớ nhiều hơn tốn Redis mà không chặn thêm được gian lận nào (mỗi IP vẫn chỉ có `gate.max_fails_before_block` lần thử).
- Khách đổi IP vẫn có bộ đếm trượt mới và không có danh sách câu cũ: đúng như trước, chống phá theo IP không chặn được người đổi IP.

**Kiểm thử.**
- Unit `LuatCongLinkTests`: `DanhGiaTruot` (còn bao nhiêu lần thử, đủ giới hạn thì chặn, giới hạn 1), `UuTienCauMoi` (câu cũ xuống cuối, không mất câu, toàn câu cũ vẫn trả đủ).
- Unit `GateServiceTests` (kho Redis giả chép đúng luật script nộp bài): trượt không đổi link và báo `attemptsLeft` 2 / 1 / 0; trượt lần thứ N thì chặn IP (`403 ip_bi_chan`, chặn cả link khác, hết hạn chặn thì vào lại được); phiên sau không trùng câu phiên trượt (40 vòng ngẫu nhiên, đủ câu); không đủ câu mới thì phát lại câu cũ, không kẹt; trượt rồi làm bài khác đạt → mở đích link chị A, `click.validated` có `sharerId` là chị A, không phải chủ link khác; đạt lặp cùng link cùng IP → `trungIp`, không tiền nhưng vẫn mở đích, link khác vẫn tính tiền, hết `gate.ip_dedupe_window` thì tính tiền lại.
- E2E [e2e_p2.py](../tests/e2e/e2e_p2.py): các kiểm tra `link_da_truot` / `nextLinkCode` (khoảng dòng 262 – 275) cần viết lại theo luật mới (chưa chạy, xem báo cáo C2).

### 3.70. Cách chấm là setting chung của admin, chốt vào dự án lúc đăng; bỏ công cụ "Quan hệ giữa đoạn" (C8, C10, 12/2026)

**Bài toán.** Người thuê (cá nhân, không rành thuật toán) từng phải nhập các số chấm: "Ngưỡng khớp" cho từng công cụ (IoU bao nhiêu thì hai khung là một), "Lệch cho phép" của câu hỏi nhập số, "Ngưỡng đạt t" (chọn trong khoảng admin cho phép), "Lấp suất trống". Nhập sai thì người làm bị chấm oan, và không có căn cứ chung để so hai dự án. Cách chấm phải là **một luật chung của nền tảng** do admin đặt; người thuê không thấy, không chỉnh.

**Luật.**

| Thông số | Trước | Nay |
|---|---|---|
| Ngưỡng khớp theo công cụ (khung, đa giác, đoạn, điểm mốc...) | `matchThreshold` từng công cụ, bỏ trống thì `labeling.threshold.*` | Chỉ còn `labeling.threshold.<loại>` (admin). Trường `matchThreshold` trong tập nhãn **được nhận rồi bỏ qua** và không lưu |
| Lệch cho phép (công cụ số) | `tolerance` tuyệt đối do người thuê nhập | Setting `labeling.number_tolerance_percent` (mặc định 0, tối đa 50): lệch tối đa = % × (`max` − `min`) của công cụ. Công cụ thiếu `min` hoặc `max` không có "khoảng" để lấy % → phải bằng nhau. `tolerance` được nhận rồi bỏ qua |
| Ngưỡng đạt `t` | Người thuê chọn trong `[project.pass_threshold_min, _max]` | Một setting `project.pass_threshold_percent` (mặc định 80). Bỏ hai setting min / max |
| Lấp suất trống | Người thuê bật, chọn 0..t | Hai setting `project.fill_slots_enabled` (mặc định tắt) và `project.fill_slots_min_percent` (mặc định 50). Chốt vào dự án thì `min(mức này, t)` — đúng luật cũ "0..t" |

**Chốt lúc nào: lúc người thuê đăng dự án (`LabelingProject.YeuCauPublish`), cùng mốc với phí nền tảng.** Giá trị setting lúc đó được chụp vào dự án (`ThongSoCham`: `PassThresholdPercent`, `FillSlotsMinPercent`, `NumberTolerancePercent`, `MatchThresholds` theo loại công cụ — bảng `projects`, cột `pass_threshold_percent`, `fill_slots_min_percent`, `number_tolerance_percent`, `match_thresholds jsonb`) và không đổi nữa: `ChotThongSoCham` chỉ chạy khi dự án còn Nháp hoặc Chờ ký quỹ, sau đó ném `khong_doi_thong_so_cham`. Lý do chọn mốc đăng chứ không phải mốc duyệt: người làm chỉ nộp bài được từ khi dự án Chạy, nên chụp ở đăng không đổi luật của ai đã nộp; người thuê ký quỹ và admin duyệt khi luật đã cố định, nên cái họ thấy lúc duyệt là cái sẽ chấm. Dự án bị từ chối / huỷ về Nháp rồi đăng lại thì **chụp lại** theo setting lúc đó (chưa ai nộp bài). Dự án còn Nháp chưa chốt: xem trước và bài test đầu vào dùng setting hiện hành (`ThongSoChamDangDung`).

**Trước khi đăng, dự án hiện mức hiện hành.** Dự án còn Nháp chưa chốt: các cột thông số chấm trong dự án chỉ là giá trị tạm ghi lúc tạo, nên mọi chỗ trả cách chấm ra ngoài (chi tiết dự án, danh sách của tôi, xem trước, bài test thử) đọc qua `QuyDinhTuSetting.ThongSoChamCua` — Nháp thì theo setting lúc này (admin vừa đổi thì người thuê thấy ngay), đã đăng thì theo bản đã chốt. Setting đọc từ bộ nhớ, dự án đã đăng không đọc setting. Chợ / gRPC cho quality chỉ có dự án đã đăng nên đọc thẳng bản đã chốt.

**Nơi chấm đọc bản đã chốt, không đọc setting lúc chấm.**
- project-svc: chấm câu vàng lúc nộp (`LamBaiService`), bài test đầu vào (`EntranceTestService`), xem trước (`XemTruocService`), gộp kết quả giao người thuê (`AnnotationService` — dấu vân tay bộ nhớ đệm `sample_results` gồm ngưỡng theo loại + lệch số + F1 từ dự án) đều dùng `NguongKhop` dựng từ `ThongSoCham` của dự án. `NguongKhop` có thêm `SaiLechSoPhanTram`; `IToolKind.Khop` nhận `NguongKhop` thay cho `double?`.
- quality-svc (Python): gRPC `QualityData.GetProject` trả thêm `match_thresholds` (map, trường 14) và `number_tolerance_percent` (trường 15) cạnh `pass_threshold_percent`, `fill_slots_min_percent` đã có; `LabelAggregation.AggregateRequest` thêm `number_tolerance_percent` (trường 5). `processors.thu_cham` dựng `ThamSoGop` từ dự án (hết gọi `settings_store.nguong_gop`, đã xoá); `project_gradings.params` lưu thêm `numberTolerancePercent`; xem lại bài dùng `params`, thiếu thì lấy bản chốt của dự án. Chỉ còn `quality.consensus_min_f1` đọc từ setting lúc chấm (xem phần chưa làm).
- Cổng link (gate-svc): lúc đầu vẫn dùng `NguongKhopTuSetting.Doc` (setting hiện hành); **đã đổi ở 3.74 (C)** sang bản đã chốt của dự án qua `v_gate_projects`.

**Bỏ công cụ `relation` ("Quan hệ giữa đoạn").** CSDL chỉ có seed và không seed nào dùng nó nên bỏ hẳn: xoá `RelationTool`, `ToolKinds.Relation`, `ToolDefinition.SpanTool` (trường "Công cụ đoạn gốc"), kiểm chéo quan hệ ↔ span trong `LabelPayload` / `LabelSchema`, `ChuanHoaMotPhan(..., ngoaiCanh)` (tham số này chỉ phục vụ quan hệ), file `contracts/labeling/tools/relation.result.schema.json`, nhánh `relation` trong `quality/app/gop.py`, setting `labeling.threshold.relation`, lựa chọn `relation` của `gate.allowed_tools` (mặc định của setting này vốn không có). Tập nhãn khai `kind: "relation"` bị `LabelSchema.Doc` chặn **trước** bước JSON Schema với mã `cong_cu_da_bo` và câu tiếng Việt chỉ sang "Đoạn văn bản (NER)" / "Phân loại" — không rơi vào lỗi "loại lạ" chung chung (API trả 400 `cong_cu_da_bo`).

**Đánh đổi.**
- Nhận rồi bỏ qua `matchThreshold` / `tolerance` (thay vì báo lỗi): FE cũ, mẫu bài toán cũ và E2E cũ vẫn tạo được dự án; cái giá là người gửi không biết số của mình không còn tác dụng — nên ghi rõ trong hợp đồng FE. Dạng chuẩn lưu và gửi sang service khác không còn hai trường này.
- Mọi dự án dùng chung một ngưỡng: không còn cách nới riêng cho dự án khó (ví dụ ảnh vệ tinh khung nhỏ). Muốn khác phải đổi setting cho tất cả dự án đăng sau đó.
- Bỏ khoảng `[x, y]`: admin tự chịu trách nhiệm không đặt `t` quá thấp / cao; không còn cửa sổ nào cản setting `project.pass_threshold_percent` ở 1% hay 100%.
- Dự án đã đăng trước khi đổi luật này (nếu có) mang cột mới ở giá trị mặc định (lệch số 0, ngưỡng theo loại rỗng = mặc định thư viện). CSDL chỉ có seed nên chạy lại seed (drop + seed) là đủ — không có script chuyển dữ liệu.

**Kiểm thử.**
- Unit `Crowd.Labeling.Tests` 61: tập nhãn có `relation` bị chặn `cong_cu_da_bo`; `matchThreshold` / `tolerance` được nhận nhưng không có trong dạng chuẩn và không ảnh hưởng chấm; số chấm theo % khoảng (25% của 1–5 = lệch 1), thiếu `min` / `max` thì phải bằng; ngưỡng theo loại lấy từ `NguongKhop`.
- Unit `LabelingProjectTests`: chụp thông số lúc đăng; dự án đang chạy giữ giá trị cũ khi admin đổi setting (`khong_doi_thong_so_cham`) còn dự án đăng sau dùng giá trị mới; về Nháp rồi đăng lại chụp lại; kiểm giá trị `ThongSoCham`.
- Python `pytest` quality: vector gộp `contracts/labeling/testdata/gop.vectors.json` mang `thresholds` / `numberTolerancePercent` ở cấp ví dụ (bỏ ví dụ relation); test gRPC `AggregateRequest.number_tolerance_percent`; `project_client` đọc hai trường mới; xem lại bài đọc `numberTolerancePercent`.
- `SettingCatalogTests` (catalog.json khớp code) với bốn setting mới và ba setting bỏ.

**Chưa làm / cần chốt — đã xong ở 3.74 (C).** `quality.consensus_min_f1` nay cũng chụp vào dự án lúc đăng và gate dùng bản đã chốt của dự án (cột `consensus_min_f1`, `v_gate_projects` thêm `match_thresholds` + `number_tolerance_percent`).

### 3.71. Admin từ chối / người thuê huỷ gửi duyệt thì dự án về Nháp để sửa; ký quỹ theo từng lần gửi duyệt (C15, C16, 12/2026)

**Bài toán.** Trước đây admin từ chối dự án Chờ duyệt thì dự án thành **Đã huỷ** (đóng hẳn) và người thuê phải tạo lại từ đầu; người thuê bấm huỷ lúc Chờ duyệt cũng đóng hẳn. Cả hai đều là "chưa xong, cần sửa" chứ không phải "bỏ". Mà ledger lại coi mỗi dự án **ký quỹ đúng một lần trong đời** (mã giao dịch `escrow:{dự án}`): nếu chỉ đưa dự án về Nháp rồi để người thuê publish lại thì ledger thấy "đã ký quỹ từ trước — bỏ qua" và dự án kẹt ở Chờ ký quỹ mãi.

**Luật.**

| Việc | Trạng thái | Tiền | Ai được báo |
|---|---|---|---|
| Admin từ chối (`POST /projects/{id}/reject`, bắt buộc có lý do) | Chờ duyệt → **Nháp**, `statusReason` = lý do, `returnedBy = admin_rejected` | Hoàn ký quỹ lần gửi đó về ví khả dụng | Thông báo + email người thuê: "Dự án bị từ chối: {lý do} — đã về Nháp, tiền ký quỹ đã hoàn" |
| Người thuê "Huỷ gửi duyệt" (`POST /projects/{id}/withdraw-submission`) | Chờ ký quỹ **hoặc** Chờ duyệt → **Nháp**, `returnedBy = owner_withdrew` | Hoàn nếu đã giữ | Không (giao diện hiện thông báo nhanh) |
| Quá hạn chờ duyệt (`project.approval_timeout`, worker) | Chờ duyệt → **Nháp**, `returnedBy = approval_expired` | Hoàn | Thông báo "Dự án chờ duyệt quá hạn — đã về Nháp, tiền ký quỹ đã hoàn" |
| "Huỷ dự án" (`POST /projects/{id}/cancel`, đóng hẳn) | Chỉ từ **Nháp** hoặc **Tạm dừng** (Đang chạy phải tạm dừng trước). Đang gửi duyệt → 409 `dang_gui_duyet_dung_huy_gui_duyet` | Như cũ | Như cũ |

Sửa xong người thuê publish lại như thường. `statusReason` và `returnedBy` xoá khi publish lại. Ký quỹ lúc Nháp = 0 (cờ `wasEscrowed` về `false`), nên "Huỷ dự án" rồi "Xoá" một dự án từng bị từ chối vẫn xoá hẳn được (chưa từng chạy, tiền đã hoàn).

**Chọn endpoint riêng, không đổi nghĩa `cancel`.** Hai nút có hậu quả khác nhau (một đóng hẳn, một về Nháp). Nếu `cancel` đổi nghĩa theo trạng thái thì cùng một lời gọi lúc Chờ duyệt thì "về Nháp", lúc Nháp thì "đóng hẳn" — FE và E2E dễ gọi nhầm, và dự án sẽ bị đóng oan khi người dùng bấm hai lần. `can.withdrawSubmission` (khối `can`, 3.59) mở khi Chờ ký quỹ / Chờ duyệt; `can.cancel` ở hai trạng thái đó đóng kèm câu "bấm Huỷ gửi duyệt".

**Rút lúc Chờ ký quỹ cũng được** (trước đây bị chặn vì yêu cầu giữ tiền đang trên đường tới ledger). Cái chặn đó không còn cần: ledger xử lý đúng ở mọi thứ tự (bên dưới) và `escrow.reserved` của lần đã rút bị bỏ qua phía project.

**Lần gửi duyệt và ký quỹ theo (dự án, lần gửi).**
- `LabelingProject.SubmissionRound` (cột `submission_round`, 0 = chưa publish): mỗi lần publish tăng 1, đi kèm trong `project.publish_requested` v2. Cột `returned_by` lưu nguyên nhân về Nháp gần nhất (`admin_rejected | owner_withdrew | approval_expired | escrow_rejected`).
- ledger `project_escrows`: khoá chính `(project_id, submission_round)`; **chỉ một ký quỹ đang hiệu lực mỗi dự án** — chỉ mục duy nhất một phần `ux_project_escrows_dang_giu (project_id) WHERE state <> 'Returned'` (trạng thái mới `Returned` = lần gửi đã rút về Nháp, tiền đã trả). Mã giao dịch `escrow:{dự án}:{lần}`, `refund:{dự án}:{lần}`, `release:{dự án}:{lần}`. Tài khoản `escrow:project:{id}` vẫn một cái cho mỗi dự án (số dư về 0 khi trả lần cũ).
- Event mới `project.returned_to_draft` `{projectId, ownerId, submissionRound, by, reason}` (consumer: ledger, notification). **Không dùng `project.cancelled`** — reco, gate, tìm kiếm, quality, thông báo hiểu nó là "đóng hẳn". Ledger không phát `refund.issued` cho đường này (thông báo từ chối đã nói "ký quỹ đã hoàn"). `escrow.reserved` v2 và `escrow.rejected` v3 thêm `submissionRound`.

**Đúng ở mọi thứ tự event (luật thuần `KyQuyTheoLan`, test mọi hoán vị).** Event đi các queue khác nhau nên không có thứ tự đảm bảo:

| Event tới | Tình huống | Xử lý |
|---|---|---|
| yêu cầu ký quỹ lần N | đã có dòng lần ≥ N (giao lại, hoặc lần N đã bị rút — "bia mở" bên dưới, hoặc dự án đã gửi lại lần lớn hơn) | Bỏ qua, không phát event |
| yêu cầu ký quỹ lần N | còn ký quỹ **lần cũ hơn** đang giữ (`returned_to_draft` của lần đó chưa tới) | Dự án chỉ gửi lại sau khi lần cũ đã về Nháp, nên event kia chắc chắn đang tới: trả lần cũ ngay rồi giữ lần N. Event kia tới sau thì thấy dòng `Returned` và bỏ qua — hoàn đúng một lần |
| yêu cầu ký quỹ lần N | lần cũ đã được duyệt / đã đóng | Ném lỗi (`ky_quy_lan_cu_dang_chay`) — bất thường, để người xem |
| `returned_to_draft` lần N | dòng lần N đang giữ (Active, chưa có điều khoản thưởng) | Trả hết số dư về ví khả dụng, dòng → `Returned` |
| `returned_to_draft` lần N | **chưa có dòng nào** (yêu cầu ký quỹ chưa tới) | Ghi "bia mở": dòng `Returned`, giữ 0đ. Yêu cầu tới sau bị bỏ qua — ledger không bao giờ giữ tiền cho lần đã rút |
| `returned_to_draft` lần N | đã `Returned` (giao lại) | Không làm gì |
| `returned_to_draft` lần N | đã duyệt / đóng | Bỏ qua kèm cảnh báo |
| `escrow.reserved` / `escrow.rejected` tới project | dự án đã ở Nháp (rút lúc ledger đang giữ tiền), đã huỷ, hoặc đang chờ ký quỹ **lần khác** | Bỏ qua (loại 1): ledger tự hoàn qua `returned_to_draft`. Không còn mở "việc cần xử lý tay" cho dự án đã huỷ; chỉ còn khi dự án **không tồn tại** |

Ví dụ: người thuê có 5.000.000đ, ký quỹ 1.300.000đ. Publish (lần 1) → ví 3.700.000đ. Admin từ chối → ví 5.000.000đ, dự án Nháp kèm lý do. Sửa, publish (lần 2) → ví 3.700.000đ, `escrow:{dự án}:2`. Nếu yêu cầu lần 2 tới ledger **trước** event từ chối lần 1: ledger trả lần 1 (`refund:{dự án}:1`) rồi giữ lần 2 — kết quả cuối y hệt.

**Các chỗ ledger tra ký quỹ theo dự án — đều lấy dòng đang hiệu lực:** `LedgerWriter.KhoaKyQuyAsync` (chi thưởng, trả công link, hoàn khi hoàn thành / huỷ, `project.published`), `ThongKeService.ChiPhiDuAnAsync` (chi phí chỉ tính lần đang hiệu lực: bỏ qua giao dịch của các lần đã trả), `WalletService.SoDuAsync` (không cộng trùng két), `LedgerWriter` khi cộng bảng chi tiêu của người thuê (tra chủ ký quỹ theo dự án, mục 3.72), đối soát `ky_quy_con_tien` (chỉ dòng `Closed`), view `v_gate_budgets` (lọc `state <> 'Returned'`, vẫn một dòng mỗi dự án).

**Đánh đổi.**
- Thêm bảng một dòng cho mỗi lần gửi và một event; đổi lại luật "ký quỹ một lần" không còn kẹt khi gửi lại.
- Rút lúc Chờ ký quỹ phụ thuộc "bia mở" — lớp xử lý thêm nhưng bỏ được chặn cứng "đợi vài giây".
- Người thuê rút rồi gửi lại liên tục sinh nhiều dòng ký quỹ / giao dịch hoàn; không có giới hạn tần suất (chưa cần: mỗi lần gửi phải qua kiểm tra publish và đủ số dư).
- Khoá: `returned_to_draft` và yêu cầu ký quỹ cùng khoá ví người thuê (như nhau trước khi xem dòng ký quỹ) nên chúng nối đuôi nhau; chi / hoàn sau khi duyệt khoá dòng ký quỹ rồi mới đến tài khoản. Hai nhóm này không bao giờ cùng chạm một dự án (chỉ một bên hợp lệ ở mỗi trạng thái); nếu có chạm hiếm, Postgres phát hiện khoá chéo và message được thử lại.

**Kiểm thử.** `LabelingProjectTests` (Chờ duyệt → Nháp hai đường + quá hạn, publish lại tăng lần gửi và xoá lý do, huỷ dự án chặn khi đang gửi duyệt), `QuyenThaoTacTests` (cờ `withdrawSubmission` ⇔ lệnh ở 11 trạng thái), `KyQuyTheoLanTests` ledger (ký quỹ lần 2 sau khi trả lần 1, event lặp, về Nháp tới trước, mọi hoán vị 3 và 4 event, chỉ một ký quỹ hiệu lực), `DuAnVeNhapTests` notification (nội dung thông báo, người thuê tự huỷ không báo). Phần khoá hàng / SQL của `MoneyFlowService` cần CSDL thật nên kiểm ở E2E: publish → từ chối → Nháp, ví hoàn đủ → sửa → publish lại → ký quỹ lần 2 → duyệt → chạy; huỷ gửi duyệt → Nháp, ví hoàn đủ.

### 3.72. Thống kê chi tiêu của người thuê thay trang Hoá đơn: bảng tổng hợp theo (người thuê, ngày, dự án) cộng cùng giao dịch ghi sổ; bỏ hoá đơn tự xuất (C30, 12/2026)

**Bài toán.** Trước đây ledger tự xuất "hoá đơn phí nền tảng" mỗi đầu tháng (worker + bảng `invoices` + số hoá đơn tăng dần + trang admin liệt kê mọi hoá đơn). Người thuê không cần hoá đơn đánh số — họ cần **biết mình đã chi bao nhiêu**: nạp bao nhiêu, ký quỹ bao nhiêu, trả thưởng cho người làm bao nhiêu, nền tảng giữ bao nhiêu phí, hoàn về ví bao nhiêu, theo từng dự án và từng tháng. Mà đồ án không làm thuế (3.50), nên hoá đơn đánh số không có giá trị pháp lý — chỉ làm phức tạp (khoá bảng, cấp số, worker, ảnh chụp tên dự án).

**Quyết định.** Bỏ hoá đơn. Thay bằng màn **Thống kê chi tiêu** cho người thuê, đọc từ **bảng tổng hợp** `business_spending_daily` và nút **Xuất hoá đơn** dựng bản kê **file PDF** khi bấm.

**Ví dụ.** Người thuê nạp 5.000.000đ, ký quỹ dự án A 1.300.000đ (ngày 02/10). Hai người làm đạt bài, mỗi bài thưởng 100.000đ và phí 30.000đ (ngày 03/10). Dự án A hoàn thành, trả ký quỹ còn dư 1.040.000đ. Bảng có các hàng: `(người thuê, 02/10, —)` đã nạp 5.000.000; `(người thuê, 02/10, A)` đã ký quỹ 1.300.000; `(người thuê, 03/10, A)` thưởng 200.000, phí 60.000, hoàn 1.040.000. Chọn khoảng "tháng 10" → đã nạp 5.000.000, thưởng 200.000, phí 60.000, hoàn 1.040.000. Chọn riêng dự án A → "đã nạp" = 0 (tiền nạp không thuộc dự án nào).

**Bảng tổng hợp `business_spending_daily`.**

| Cột | Nghĩa |
|---|---|
| `business_id`, `day`, `project_id` | Khoá chính. `day` là ngày **giờ Việt Nam** của lần ghi sổ. Nạp tiền không thuộc dự án nào nên dùng `project_id = 00000000-…` |
| `deposited_vnd` | Cổng → ví khả dụng (`Deposit`) |
| `reserved_vnd` | Ví khả dụng → ký quỹ dự án (`EscrowReserve`), mỗi lần gửi duyệt tính một lần (3.71) |
| `reward_paid_vnd` | Ký quỹ → người làm (`RewardPayout`) |
| `gate_paid_vnd` | Ký quỹ → người chia sẻ (`GateClickPayout`) |
| `platform_fee_vnd` | Ký quỹ → `platform:fee`: phần phí của bài đạt + phần nền tảng của lượt cổng link |
| `refunded_vnd` | Ký quỹ → ví khả dụng (`Refund` huỷ / về Nháp, `EscrowRelease` trả phần còn dư khi hoàn thành) |

Chỉ mục: khoá chính `(business_id, day, project_id)` phục vụ mọi truy vấn "người thuê + khoảng ngày" (một lần quét khoảng chỉ mục, không đụng sổ cái); `ix_business_spending_daily_du_an (business_id, project_id, day)` cho lọc một dự án. Hàng rút tiền, hoa hồng giới thiệu (lấy từ phí nền tảng) không thuộc người thuê nên không vào bảng.

**Cộng đúng một lần — trong cùng giao dịch ghi sổ.** Mọi dòng tiền đã đi qua một cửa duy nhất `LedgerWriter.GhiAsync` (3.3): khoá tài khoản → kiểm `(loại, tham chiếu)` đã ghi chưa (đã có thì **dừng**, trả `false`) → cập nhật số dư → **cộng bảng tổng hợp** → thêm các dòng `transfers`. Cộng nằm sau bước kiểm trùng và cùng transaction nên: event giao lại không cộng hai lần; transaction quay lui thì bảng cũng quay lui; không có cửa phụ nào ghi sổ mà bỏ sót. Luật "khoản nào vào cột nào" là hàm thuần `PhanTichChiTieu.Tu(Posting)` (Domain, có unit test); cộng bằng một câu `INSERT … ON CONFLICT (khoá) DO UPDATE SET cột = cột + phần mới`. Lần ghi chỉ xuất phát từ ký quỹ (thưởng, cổng link) chỉ có mã dự án → tra chủ ký quỹ (`project_escrows`, khoá chính theo dự án); không thấy thì ném lỗi (không để bảng lệch im lặng). Nhiều lần ghi cùng (người thuê, ngày, dự án) xếp hàng trên một hàng — đã xếp hàng sẵn trên khoá ký quỹ / ví người thuê / `platform:fee`, nên không tạo điểm nghẽn mới.

**Khớp sổ cái.** Seed: `LedgerSeeder` ghi qua `MoneyFlowService` (cùng đường với event thật) nên bảng sinh đúng cùng lúc; trước khi commit, `ChiTieuDoiChieu.KiemAsync` tính lại **từ bảng `transfers`** bằng SQL độc lập (phân loại theo tên tài khoản) rồi so từng hàng với bảng tổng hợp — lệch thì seed dừng. **Job đối soát sổ cái (3.48):** sau mỗi lần khép sổ, `DoiSoatSoCaiService.DoiChieuChiTieuAsync` chạy cùng phép kiểm cho **đúng các ngày vừa khép** (chỉ đọc `transfers.created_at` trong các ngày đó theo chỉ mục `ix_transfers_created_at` và các hàng bảng tổng hợp có `day` trong khoảng — không quét cả bảng, một câu SQL nên thấy trạng thái nhất quán). Lệch → log Error + email đội kỹ thuật loại `chi_tieu_lech` (nhắc tối đa mỗi ngày một lần, như các lỗi đối soát khác; tiền vẫn đúng, chỉ thống kê sai); phép kiểm tự lỗi thì chỉ cảnh báo và không chặn các bước đối soát tiền. Phép kiểm không bao giờ chạy trên đường request. Ở unit test: cùng bộ lần ghi, tổng bảng = tổng tính thẳng từ các lần chuyển, theo khoảng, theo dự án, theo ngày giờ VN.

**API (người thuê; `from` / `to` = ngày giờ VN `yyyy-MM-dd`, gồm cả hai đầu, bỏ trống = tháng này; `projectId` tuỳ chọn).**

| Đường dẫn | Việc |
|---|---|
| `GET /ledger/me/spending/summary` | Số tổng: đã nạp, đã ký quỹ, thưởng, cổng link, phí nền tảng, hoàn về ví |
| `GET /ledger/me/spending/projects?page=&pageSize=` | Bảng theo dự án (dự án mới phát sinh trước; trang tối đa 100): tên, thời gian chạy, ký quỹ, thưởng, cổng link, phí, hoàn lại |
| `GET /ledger/me/spending/monthly` | Chuỗi theo tháng cho biểu đồ cột chồng (thưởng / cổng link / phí), đủ mọi tháng trong khoảng, tháng trống = 0 |
| `GET /ledger/me/spending/statement` | "Xuất hoá đơn" (bên dưới) |

Khoảng xem trên màn hình tối đa 60 tháng (chặn truy vấn / biểu đồ vô hạn; quá → 400 `khoang_qua_dai`). Ba API đầu là ba lời gọi riêng để frontend gọi song song (luật 3, mục 4): một phần lỗi thì chỉ phần đó báo lỗi.

**Tên dự án và thời gian chạy.** Tên: ledger đã có đường hỏi project-svc (gRPC `LedgerData.GetProjectNames`, 3.24) — hỏi **một lần** cho cả trang (≤ 100 dự án), không có bảng bản sao, không chụp. Chọn cách này thay vì mở view mới theo 3.32 vì đã sẵn đường gRPC, mỗi lần chỉ vài chục id và màn thống kê không phải đường nóng; project-svc không trả lời thì dòng hiện "Dự án xxxxxxxx", số tiền vẫn đúng. Thời gian chạy lấy từ chính `project_escrows` của ledger (lần ký quỹ đang hiệu lực): bắt đầu = lúc ký quỹ, kết thúc = lúc đóng ký quỹ (`null` = đang chạy). Đây là xấp xỉ "lúc duyệt" — ledger không có thời điểm duyệt; muốn chính xác thì mở rộng gRPC `LedgerData` trả `started_at` / `ended_at` của dự án.

**Xuất hoá đơn (bản kê PDF).** `GET /ledger/me/spending/statement?from=&to=&projectId=` bắt buộc `from` + `to`, **tối đa 12 tháng lịch** (`from = 01/10/2026` thì `to` tối đa `30/09/2027`; quá → 400 `khoang_qua_dai` kèm câu "Mỗi lần xuất chỉ được tối đa 12 tháng"). Dựng **khi bấm**, không lưu, không đánh số. Trả **`application/pdf`** kèm `Content-Disposition: attachment; filename="bang-ke-chi-tieu-{from}-{to}.pdf"` (frontend gọi bằng `fetch` kèm token, nhận blob rồi lưu). Nội dung (khổ A4): tiêu đề, khoảng ngày, **câu "Bảng kê phí dịch vụ — không phải hoá đơn giá trị gia tăng" ở đầu và cuối văn bản** (và chân trang), đơn vị cung cấp (setting `invoice.seller_name` / `invoice.seller_address`), người thuê (họ tên đã xác minh + email, hỏi identity lúc xuất), phạm vi (tất cả dự án / một dự án), tổng hợp, bảng theo dự án (tối đa 2.000 dự án — hơn thì 400 `qua_nhieu_du_an`, thu hẹp khoảng), bảng theo tháng; không tách VAT, không mã số thuế (thuế là hướng phát triển, 3.50). `HoaDonRenderer` tách **văn bản** (`DungVanBan`, kiểm thử được) khỏi **vẽ PDF** (`Pdf`, thư viện **QuestPDF**, giấy phép **Community** đặt một lần lúc dựng: `QuestPDF.Settings.License = LicenseType.Community` — đủ cho đồ án; dùng thương mại lớn phải mua giấy phép). **Phông Be Vietnam Pro (SIL OFL 1.1, file `Fonts/OFL.txt`) nhúng vào assembly ledger (EmbeddedResource) và đăng ký bằng `FontManager.RegisterFontFromStream`** — không dựa vào phông của image Linux; publish tự mang theo phông vì nằm trong DLL. Gói `QuestPDF` khai ở `Directory.Packages.props` (quản lý tập trung). Cần kiểm lại khi build image thật: QuestPDF trên Linux dùng thư viện native kèm gói (thư mục `runtimes/linux-x64`), image `aspnet` Debian có thể cần thêm gói hệ thống nếu thiếu thư viện dùng chung.

**Giới hạn số lần xuất.** Đếm ở **gateway** (cơ chế sẵn có, VD-S-12): tầng mới `xuat` theo người dùng, setting `gateway.rate_limit_export_per_minute` (mặc định 5 lần / phút; nhóm Kỹ thuật), đếm chung trong Redis khi có nhiều bản gateway, lui về bộ nhớ khi Redis lỗi. Không tự đếm trong ledger vì ledger không có Redis và đếm theo từng bản sẽ sai khi chạy nhiều bản. Vượt → 429 `qua_nhieu_yeu_cau` kèm `Retry-After`.

**Bỏ.** Worker tự xuất hoá đơn đầu tháng (`InvoiceWorker`), `InvoiceService`, bảng `invoices` (migration xoá bảng và trigger chặn sửa của nó), đọc số tiền bằng chữ (`DocSoTien`), API `GET/POST /ledger/invoices`, `/invoices/preview`, `/invoices/{id}`, `/invoices/{id}/html`, `/invoices/admin` (frontend bỏ trang người thuê "Hoá đơn phí nền tảng", trang admin "Hoá đơn" và mục menu). Bỏ 4 setting `invoice.serial_template`, `invoice.auto_issue`, `invoice.auto_issue_interval`, `invoice.allow_open_period`; giữ `invoice.seller_name` / `invoice.seller_address` (in trên bản kê). Thêm `gateway.rate_limit_export_per_minute`. Endpoint nội bộ identity `GET /internal/users/{id}/invoice-buyer` vẫn dùng (tên + email người thuê).

**Đánh đổi.**

- Bảng tổng hợp là dữ liệu dẫn xuất: nếu sau này thêm một loại ghi sổ mới liên quan người thuê mà quên thêm vào `PhanTichChiTieu`, bảng sẽ thiếu. Phép kiểm `ChiTieuDoiChieu` (seed + job đối soát 3.48 theo ngày vừa khép) và unit test phân loại từng loại ghi sổ bắt lỗi này.
- Mỗi lần ghi sổ liên quan người thuê thêm một câu upsert trong transaction đang mở (một hàng, khoá chính) — chi phí nhỏ so với các câu khoá và cập nhật số dư đã có.
- Thời gian chạy xấp xỉ theo lúc ký quỹ (xem trên).
- Không còn "hoá đơn đã xuất không sửa được": số liệu trên màn thống kê luôn là số hiện tại; bản kê chỉ là ảnh chụp lúc bấm, không lưu.

**Kiểm thử.** `ChiTieuTests` (ledger): từng loại ghi sổ → cột đúng (nạp, ký quỹ nhiều lần gửi, thưởng + phí, cổng link lẻ + theo lô, hoàn / trả còn dư, rút và hoa hồng không tính), ngày giờ VN (18:00 UTC = 01:00 ngày hôm sau), giao dịch lặp không cộng hai lần, tổng bảng = tổng sổ cái theo khoảng / dự án / ngày, giới hạn 12 tháng (ngày biên), chuỗi tháng đủ cột; bản kê: văn bản có câu "không phải hoá đơn giá trị gia tăng", khoảng ngày, số tổng, dòng dự án + dòng Cộng, bỏ dòng "đã nạp" khi lọc một dự án, tên file; **PDF sinh ra không rỗng, bắt đầu bằng `%PDF-`, dựng được tên dự án tiếng Việt rất dài và dựng lần hai** (phông đăng ký một lần; chữ trong PDF trích ra đúng tiếng Việt có dấu khi mở thử). Gateway: `Phan_loai_duong_xuat_ban_ke_chi_tieu`. Phần upsert SQL, tra chủ ký quỹ, đối chiếu `ChiTieuDoiChieu` và API cần Postgres thật nên kiểm ở E2E (`tests/e2e/e2e_hoa_don.py` kiểm hoá đơn cũ nên phải viết lại cho màn thống kê).

### 3.73. Bỏ toàn bộ watermark: phát file một kiểu duy nhất; khung bảo vệ ở frontend chỉ che nội dung (C23, C24, 12/2026)

**Bài toán.** Mục 3.13 / 3.37 gắn dấu truy vết **ở server, riêng cho từng người xem**: ảnh vẽ lại mỗi lần phát (Pillow), video cắt HLS từng đoạn câu + mã hoá lại bằng ffmpeg lúc nạp rồi mã hoá lại mảnh đầu / cuối **riêng từng người** lúc phát (PyAV + bộ đệm đĩa), âm thanh nhúng dấu chìm QIM đầu + cuối file riêng từng người (FLAC + bộ đệm đĩa). Chi phí CPU / đĩa tăng theo **số lượt xem**, và dự án video **phải chờ cắt xong mới publish được**. Đổi lại chỉ cản được người "thả file gốc ra ngoài", không cản được quay màn hình.

**Ví dụ.** Người thuê nạp 200 video, mỗi video cắt câu 10 giây. Trước: mỗi file vào hàng đợi cắt HLS, dự án ở trạng thái "đang chuẩn bị video" cho tới khi cắt xong, nên bấm Đăng thì báo "còn 200 video đang được chuẩn bị". Sau: video nạp xong (đọc được thời lượng, cắt câu như cũ theo `segmentSeconds`) là **sẵn sàng ngay**; bấm Đăng không còn chờ gì từ media. Người làm mở câu số 7 (đoạn 60–70 giây của file) → frontend nhận một link duy nhất tới **file gốc**, tự tua tới 60 giây và dừng ở 70 giây.

#### C23 — bỏ watermark

| | Trước | Sau |
|---|---|---|
| Phát file (`/media/v/{token}`) | Hai nhánh: `original` (chủ dự án / admin) và `watermarked` (labeler / reviewer / khách) với 3 cách phát khác nhau (ảnh vẽ chữ, video HLS, âm thanh FLAC nhúng dấu) | **Một kiểu duy nhất cho mọi vai trò:** proxy file gốc từ MinIO, hỗ trợ `Range` (tua video / âm thanh), `Cache-Control: no-store`, `Content-Disposition: inline`, `nosniff` |
| Token | AES-256-GCM, hết hạn `storage.view_link_ttl` (5 phút), kèm chế độ `m` + chữ `wt` / `ws` | **Giữ nguyên mã hoá + hạn ngắn.** Bỏ `m`, `wt`, `ws`. Còn: mẫu, khoá MinIO, người xem + vai trò, đoạn `a` / `b` (video cắt đoạn, dùng cho clip xem trước), cờ `xt`. Token cũ còn sống vài phút vẫn đọc được — media-svc bỏ qua trường thừa |
| Hết hạn | Danh sách phát + mảnh HLS được tải thêm `hls_grace_seconds` (6 giờ) sau khi token hết hạn | Hết hạn là 410 `link_het_han` (xin link mới từ API) — không còn thời gian gia hạn |
| Video | Cắt HLS lúc nạp (queue `media-svc.chuan-hoa`, event `samples.ingested` → `video.prepared`), `samples.media_state` chặn publish / duyệt | **Không cắt, không event, không chặn.** Video cắt đoạn (`segmentSeconds`) giữ nguyên: mỗi câu vẫn là đoạn `[segmentStart, segmentEnd]` trong metadata, frontend phát đúng đoạn đó |
| Bản xem trước trên chợ (`/media/xt/{token}`, mục 3.40) | Chữ dùng chung in lên ảnh / video, âm thanh nhúng dấu chìm mã dự án | **Giữ** (ảnh thu nhỏ 1080 px, clip 15 giây dùng chung cho mọi người xem — để chợ nhẹ), **bỏ hết chữ / dấu**. Đường lưu MinIO đổi `_preview/v1/…` → `_preview/v2/…` để không bao giờ phát lại bản cũ còn chữ |
| Truy người làm lộ dữ liệu | Admin tải file nghi bị lộ lên `POST /media/admin/watermark/decode` | **Bỏ API.** Không còn dấu truy vết nào trên file hay trên màn hình (C24, bên dưới) |
| Setting / khoá | `media.watermark_enabled`, `MEDIA_WATERMARK_KEY`, `MEDIA_AV_CACHE_DIR` + volume `media-cache`, font DejaVu trong image | Đã bỏ hết (catalog.json + `SettingCatalog.cs` + `TenSetting.cs`, `.env.example`, `deploy/tao_env.py`, compose) |
| Thư viện | PyAV, Pillow, python-multipart (upload giải mã) | Bỏ. Còn OpenCV + numpy (thu nhỏ ảnh xem trước) và binary ffmpeg (clip xem trước) |

**Đã xoá.** media-svc: `chu_noi.py`, `watermark.py`, `watermark_av.py`, `hls.py`, `ban_chuan.py`, `bo_dem.py`, route HLS (`index.m3u8`, `c/{so}.ts`, `p/{ten}.ts`), `POST /media/admin/watermark/decode` (kèm route gateway `/media/admin/*`), setting `media.watermark_enabled`. Hợp đồng: event `samples.ingested`, `video.prepared`, record `IngestedSample`, trường `ProjectPreviewRequested.WatermarkText`. project-svc: consumer `VideoPreparedProcessor` + queue `project-svc.video-prepared`, đếm / chặn "video đang chuẩn bị" ở publish, duyệt, kiểm tra sẵn sàng (`readiness`) và trạng thái nạp mẫu, cảnh báo `video_khong_xu_ly_duoc`, trường DTO `watermarkText`, `videoPreparingCount`, `videoFailedCount`, `preparingVideo`, `mediaState`, `mediaError`. Dùng chung: `ChuWatermark`, `CheDoXem`, `IMediaLinks.ChuDeLenTrinhPhat / ChuDungChung`, `MediaGrant.TenDanhSachPhat`. gate-svc: chữ của khách cổng link. Hàng đợi `media-svc.chuan-hoa` và `project-svc.video-prepared` (cùng DLQ) không còn nên không cần theo dõi DLQ cho chúng (`docs/tong-hop-dlq.md`).

**Đổi một điều cần ghi rõ.** Video **không còn bị giới hạn ở đoạn của câu**: người làm biết cách (tự gõ link / đọc request mạng) mở được **cả file gốc**, vì link nay trỏ file gốc và frontend chỉ phát `[segmentStart, segmentEnd]`. Chấp nhận được vì đó là dữ liệu của chính dự án họ được giao (đã nhận dự án, đã đồng ý điều khoản). Cái bảo vệ còn lại: token mã hoá + hết hạn ngắn, mỗi bài chỉ cấp link của các câu trong bài, hồ sơ gian lận "làm quá nhanh" (mục 3.13 M3, 3.45), khung bảo vệ ở frontend (C24).

**Cột `samples.media_state` / `media_error` còn trong CSDL project nhưng không ai ghi, không ai đọc** (luôn null). Xoá cột cần migration project-svc — gộp vào đợt migration sắp tới (property `Sample.MediaState` / `MediaError` đánh dấu "không còn dùng").

#### C24 — khung bảo vệ: chỉ che nội dung, chỉ nằm ở frontend

Sự thật: trang web không chặn được quay / chụp màn hình. Mục tiêu là **khó lấy dữ liệu hàng loạt bằng thao tác thường**, không phải bảo mật tuyệt đối. Áp cho trang làm bài, bài test đầu vào, trang vượt link; màn duyệt của người thuê không áp.

**Một kiểu che duy nhất:** ẩn hẳn nội dung (không làm mờ), dừng âm thanh / video đang phát, hiện thông báo trong khung.

| Khi nào | Thông báo | Hiện lại khi |
|---|---|---|
| Rời trang (cửa sổ mất focus, chuyển tab), bấm PrintScreen, in trang | "Quay lại để tiếp tục làm bài" — đồng hồ làm bài vẫn chạy | Quay lại trang (PrintScreen: sau 2 giây) |
| Mở công cụ nhà phát triển | "Đóng công cụ nhà phát triển để tiếp tục" — bài làm vẫn được giữ | Đóng công cụ |

Kèm theo: chặn chuột phải / kéo thả / chọn chữ / sao chép / in và phím tắt DevTools - xem nguồn - lưu; ảnh vẽ lên `<canvas>`, video / âm thanh nạp bằng `fetch` rồi blob URL; không đếm, không gửi số lần rời trang.

**Ví dụ.** Người làm đang nghe đoạn ghi âm câu 3 thì chuyển sang tab khác để chép lời bằng công cụ ngoài: đoạn ghi âm dừng, khung câu ẩn. Quay lại thì khung hiện lại, người làm tự bấm Phát để nghe tiếp.

**Giới hạn.** Công cụ nhà phát triển mở ở cửa sổ riêng, tắt JavaScript, dùng trình duyệt khác hay chụp bằng điện thoại đều qua được.

**Đã bỏ mã người xem (13/12/2026).** Bản đầu của C24 phủ chữ mờ "mã + giờ" lên mẫu để ảnh lộ ra ngoài truy được tài khoản; người dùng chốt chỉ giữ che nội dung. Đã gỡ: lớp chữ, trang tra mã của admin, `GET /users/admin/viewer-code/{code}`, trường `viewerCode` của `GET /me/profile`, cột `users.viewer_code` (migration identity `BoMaNguoiXem`). **Hệ quả đã chấp nhận:** ảnh chụp lộ ra ngoài không còn cách nào biết ai đã chụp.


### 3.74. Bỏ trang "Việc cần xử lý tay" và thẻ "Tình trạng hệ thống"; chặn qua "Danh sách labeler" cùng luật với chặn trong dự án; chốt nốt ngưỡng đồng thuận vào dự án (C27, C28, C26 phần danh sách, C8 phần còn lại, 12/2026)

Ba việc nhỏ gom một mục vì cùng đợt và cùng đụng vài bảng / event.

#### A. C27 + C28 — admin không còn màn "việc tay" và "tình trạng hệ thống"

**Bài toán.** Trang "Việc cần xử lý tay" có 9 loại việc. Đối chiếu từng nhánh code: chỉ một loại xảy ra trong vận hành bình thường — "lệnh rút đã duyệt quá 24 giờ chưa chuyển" — và loại đó đã chuyển thành thông báo cho admin ở 3.66 (C17). 8 loại còn lại chỉ xảy ra khi **code lỗi hoặc dữ liệu hỏng**: admin không tự sửa được, chỉ biết báo đội kỹ thuật. Một trang có nút "Đã xử lý" cho việc mà admin không xử lý được chỉ gây hiểu nhầm. Thẻ "Tình trạng hệ thống" (số tin nằm trong hàng lỗi) cùng lý do: admin thấy con số nhưng không làm được gì; email cho đội kỹ thuật đã có.

**Luật mới.** Các phép KIỂM giữ nguyên (chạy nền, rẻ; "không xảy ra" là theo code hôm nay) nhưng khi phát hiện thì: ghi log **Error** + gửi **một email tới đội kỹ thuật** (`ops.alert_email`), **mỗi ca đúng một email**. Không còn trang, API, bảng, event nào dành cho admin.

| Ca (mã `kind`) | Ai phát hiện | Xảy ra khi nào (chỉ khi code lỗi / dữ liệu hỏng) | Đội kỹ thuật nhận gì | Xử lý thế nào |
|---|---|---|---|---|
| `thuong_khong_chi_duoc` | ledger, khi nhận `project.graded` | Dự án chấm xong có bài đạt nhưng sổ không có ký quỹ, ký quỹ đã hoàn, hoặc đã trả đủ số suất — luồng thường không dẫn tới (ký quỹ đã giữ lúc đăng, chỉ hoàn sau khi trả đủ) | Email nêu dự án, số bài đạt, mã lỗi; handler đã **quay lui**, không ghi sổ dở | Đối chiếu sổ ký quỹ của dự án trong CSDL ledger, sửa dữ liệu rồi phát lại `project.graded` (trả thưởng không bao giờ trùng) |
| `tien_cong_link_khong_chi_duoc` | ledger, khi nhận `click.validated` | Lượt vượt link hợp lệ nhưng dự án không có ký quỹ trong sổ | Email nêu mã lượt, người chia sẻ, số tiền | Sửa sổ ký quỹ rồi phát lại `click.validated` (chi theo mã lượt nên không trùng) |
| `doi_soat_rut_tien` | ledger, khi nhận `payout.completed` / `payout.failed` | Cổng báo kết quả cho một lệnh rút ledger không có | Email nêu mã lệnh, số tiền, mã giao dịch / lý do | Đối chiếu sao kê ngân hàng với ví người nhận, tìm vì sao lệnh rút không có |
| `ky_quy_con_tien` | ledger, job đối soát tiền treo (5 phút / lần) | Dự án đã đóng quá `ledger.stuck_escrow_after` mà tài khoản ký quỹ còn tiền | Email nêu dự án, người thuê, số tiền còn | Xem lịch sử chuyển tiền của dự án, tìm vì sao phần còn lại không được hoàn, hoàn bằng bút toán sửa |
| `ky_quy_du_an_da_huy` | project, khi nhận `escrow.reserved` | Ledger đã giữ ký quỹ cho một dự án mà project-svc không còn (không có đường nghiệp vụ nào xoá dự án đang chờ ký quỹ) | Email nêu dự án, lần gửi duyệt, số tiền | Tìm vì sao dự án biến mất, hoàn ký quỹ đó về ví người thuê bằng bút toán sửa |
| `doi_soat_cong` | payment, job đối soát payment ↔ sổ cái (mỗi ngày một lần) | Ba kiểu lệch từng giao dịch: tiền đã thu nhưng ví chưa cộng, ví được cộng nhưng không có lệnh thành công, hai bên lệch số tiền | Email nêu loại lệch, mã lệnh, số tiền; mỗi giao dịch một ca | Kiểm tra event `deposit.confirmed` / `payout.completed` và bút toán sổ cái |
| `luot_vuot_link_khong_ghi_duoc` | gate, relay nhóm outbox | Một lượt vượt link có nhãn / tiền không gửi được sang Kafka (từ 3.75; trước đây: ghi outbox) sau nhiều lần thử (mục nằm ở `gate:events:dead`) | Email nêu mục stream, lý do cuối, số nhãn và tiền người chia sẻ chưa được cộng | Sửa nguyên nhân rồi đưa mục từ `gate:events:dead` về `gate:events`; ghi lại nhiều lần không cộng tiền trùng |

**Cách làm.**
1. **Một event cảnh báo chung** `ops.technical_alert` (v1): `{ caseKey, source, kind, title, description, projectId?, userId?, amountVnd?, sourceEventType?, sourceEventId? }`. Bỏ `manual_action.required` / `.resolved`.
2. **Chống trùng bền theo `caseKey`** (khoá tất định của ca, như `action_id` cũ): notification-svc dùng id email = mã tất định (UUID v5 từ SHA-256 của `caseKey`) nên phát lại — khởi động lại, hai bản ledger, quét lại — không tạo email thứ hai; hàng `transactional_emails` giữ nội dung sau khi gửi nên dấu vết bền. Thêm lớp chặn ở nơi phát cho các job lặp (ledger giữ danh sách ca đã phát trong bộ nhớ để khỏi phát lại mỗi 5 phút). `ops.alert_email` trống = không gửi, log Error vẫn còn.
3. **Consumer.** `CanXuLyTayException` / `ViecCanXuLyTay` → `CaKyThuatException` / `CaKyThuat` (cùng chỗ `Crowd.BuildingBlocks.Persistence.Consumers`). Loại 2 của 3.29 đổi nghĩa: không còn "việc cho admin" mà là "ca dữ liệu hỏng / code lỗi có kết cục tất định" — thử lại vô ích nên **không** vào DLQ; EventConsumer quay lui thay đổi của handler (quan trọng: `vuot_so_suat` có thể đã ghi vài bài trước khi lỗi), log **Error**, phát `ops.technical_alert` đúng một lần (cùng dấu vết `processed_events`, `caseKey = tên queue + ":" + eventId`) rồi ack. Giữ ngoại lệ thay vì bắt lỗi trong handler vì handler đã chạy `ExecuteSql` ghi số dư trong cùng transaction — bắt lỗi rồi commit sẽ chốt luôn phần ghi dở.
4. **Admin-svc.** Xoá `ViecTay`, `ViecTayService`, `ManualActionRequiredProcessor`, `GET /admin/manual-actions`, `POST /admin/manual-actions/{id}/resolve`, `GET /admin/system-health`, `TrangThaiDlq`. Admin-svc không còn nghe event nào. **Giữ** `DlqMonitorWorker` (đếm hàng `.dlq`, phát `ops.dlq_alert`, email `ops.alert_email`) và cơ chế hàng lỗi — không mất tin. Migration admin `BoViecCanXuLyTay` (DROP `manual_actions`). Không có thống kê / tổng quan admin nào đếm việc tay nên không phải sửa.
5. **Đội kỹ thuật xem ở đâu.** Hàng lỗi: RabbitMQ management (hàng đợi `*.dlq`, có thể "Move messages" về hàng chính sau khi sửa); log: Kibana (`app.LogLevel : Error`, tìm theo `kind` / `caseKey` trong email). Bốn setting `ops.*` và `consumers.retry_max_delay` vẫn ở nhóm Kỹ thuật; mô tả setting bỏ nhắc "thẻ Tình trạng hệ thống" / "hàng đợi duyệt".

**Đánh đổi.**
- Mất "sổ ghi chú ai đã xử lý" ở phía admin: ca nằm trong email và log; việc theo dõi đã xử lý chưa là của đội kỹ thuật (ngoài hệ thống).
- Ca chỉ phát hiện một lần: nếu đội kỹ thuật chưa sửa mà ca vẫn còn, hệ thống **không nhắc lại** (khác cảnh báo đối soát sổ cái nhắc mỗi 24 giờ). Chấp nhận vì các ca này hiếm và tất định; muốn nhắc lại thì thêm hạn nhắc vào `caseKey`.
- Email phụ thuộc `ops.alert_email`; để trống thì chỉ còn log Error — giống cảnh báo DLQ hiện có.

#### B. Chặn qua "Danh sách labeler" — cùng luật C26 (3.68)

**Bài toán.** Thêm labeler vào danh sách chặn của người thuê là chặn ở **mọi dự án** của người thuê đó. Trước đây (3.68 "chưa đổi"): chỉ huỷ bài đang làm, bỏ qua dự án đã kết thúc, bài đã nộp vẫn được chấm — lệch với chặn trong một dự án.

**Luật (đã chốt 12/12).** Với mỗi dự án của người thuê mà labeler là thành viên, theo trạng thái dự án lúc chặn:

| Trạng thái dự án | Kết quả |
|---|---|
| Đang chạy / Tạm dừng | Chặn thành viên + huỷ **mọi bài** (đang làm và đã nộp, `VoidedByOwner`) |
| Đang chấm | **Vẫn chặn**, bài đã nộp **vẫn được tính** — không từ chối cả lệnh (khác chặn riêng trong dự án, bị 409) |
| Hoàn thành / Đã huỷ | Chỉ chặn (nay có chặn; trước đây bỏ qua dự án đã kết thúc) |

**Cách làm** (`QuanHeLabelerService.ChanOMoiDuAnAsync`): theo đúng thứ tự khoá của `MemberService.ChanAsync` cho **từng dự án** — mở transaction → khoá dòng đợt thu bài (`FOR UPDATE`) → **đọc lại** dự án và thành viên → `ProjectMember.ChanTheoDanhSach` → `BaiLamRevoker.HuyDoChuChanAsync` (không huỷ gì khi Đang chấm / đã kết thúc) → `member.blocked` (`via = owner_list`, kèm tên dự án và số bài đã nộp bị huỷ).
- Nhiều dự án: lấy danh sách id dự án (đi theo `ix_project_members_user` + `ix_projects_owner`, không quét bảng), **sắp theo id tăng dần** — hai lệnh chặn cùng lúc khoá theo cùng thứ tự nên không deadlock; chia **lô 50 dự án một transaction** (`LoDuAnToiDa`) để không giữ khoá nhiều dự án lâu (nộp bài của người khác trong cùng dự án chỉ xếp hàng sau khoá của đúng dự án đang xử lý).
- Dòng danh sách chặn + `owner_blocklist.changed` nằm trong lô đầu / lô cuối. Chặn lại khi đã trong danh sách (đổi ghi chú) **chạy lại** phần chặn dự án: dự án đã chặn thì bỏ qua — chính là đường "chạy nốt" nếu lô trước dừng giữa chừng.
- **Thông báo cho người bị chặn: MỘT thông báo gộp**, không phải mỗi dự án một thông báo (người làm ở 30 dự án của cùng người thuê không nhận 30 thông báo). `owner_blocklist.changed` thêm hai trường không bắt buộc `projectCount` và `voidedSubmittedCount`; phát một lần ở lô cuối. notification-svc nghe event này (queue `notification-svc.owner-blocklist-changed`): "Một người thuê đã chặn bạn: bạn không còn vào được N dự án của họ; bài đã nộp ở các dự án chưa kết thúc không được tính." Chỉ báo khi vừa chặn và `projectCount > 0`. Idempotent nhờ `processed_events` của bộ nhận event. `member.blocked` với `via = owner_list` vẫn không báo (reco vẫn dùng để loại dự án khỏi gợi ý).

**Đánh đổi.**
- Lô thứ hai trở đi nằm ngoài transaction của lô đầu: nếu tiến trình chết giữa chừng, dòng danh sách chặn đã lưu nhưng một số dự án chưa chặn. Mọi cửa vào dự án mới vẫn kiểm danh sách chặn; phần còn lại chạy nốt khi người thuê bấm chặn lại (hoặc đổi ghi chú). Muốn tự chạy nốt thì phải có việc nền quét `owner_labeler_entries` đối chiếu `project_members` — chưa làm vì hiếm.
- Số dự án không bị trần: người thuê có hàng nghìn dự án mà labeler đều tham gia sẽ làm lệnh chặn lâu (tuần tự theo lô). Thực tế một labeler làm cho một người thuê ở vài chục dự án; nếu cần, chuyển phần chặn lô sau sang việc nền.

#### C. Chốt nốt thông số chấm vào dự án lúc đăng (tiếp 3.70)

- **`quality.consensus_min_f1`** (F1 tối thiểu để một người tính là khớp ở công cụ nhiều đối tượng) chụp vào dự án cùng mốc `YeuCauPublish` như các thông số khác: `ThongSoCham.F1GopToiThieu` (0–1, mặc định 0,8), cột `projects.consensus_min_f1`, `LabelingProject.ConsensusMinF1`; sau khi đăng không đổi (`khong_doi_thong_so_cham`). Gộp kết quả giao người thuê (`AnnotationService`, kể cả dấu vân tay bộ nhớ đệm `sample_results`) dùng giá trị đã chốt. quality-svc: `ProjectInfo` thêm `optional double consensus_min_f1 = 16` — **có mặt (kể cả 0) thì dùng, vắng (project-svc bản cũ) thì dùng setting lúc chấm**, nên triển khai lệch hai phía vẫn chạy; `processors.f1_gop` dùng chung cho chấm lần đầu và xem lại. Bài đã chấm trước đó giữ `params.minF1` đã lưu (không đổi). Mô tả setting thêm "dự án đang chạy giữ mức đã chốt lúc đăng".
- **Cổng link (gate) chấm câu vàng theo bản đã chốt.** `v_gate_projects` thêm hai cột ở **cuối** — `match_thresholds` (jsonb) và `number_tolerance_percent` — bằng `CREATE OR REPLACE VIEW` (giữ tên / thứ tự / kiểu cột cũ nên `v_gate_samples`, `v_gate_gold` không phải tạo lại). gate nạp vào bộ nhớ cùng các trường khác của dự án (`DuAnCong.NguongKhop`); lúc nộp bài `GateService` dùng `d.DuAn.NguongKhop` thay cho `NguongKhopTuSetting.Doc` — **đường nóng không thêm truy vấn**. Admin đổi `labeling.threshold.*` / `labeling.number_tolerance_percent` thì cổng link của dự án đang chạy không đổi, dự án đăng sau dùng mức mới; gate thấy thay đổi theo chu kỳ nạp lại danh mục như các thay đổi khác.
- **Bỏ cột `samples.media_state` / `media_error`** (không còn ai đọc / ghi từ khi bỏ chuẩn bị video, 3.73) trong cùng migration.

**Thay đổi CSDL.** admin: migration `BoViecCanXuLyTay` (DROP `manual_actions`). project: migration `ChotF1GopVaViewGate` (thêm `projects.consensus_min_f1` mặc định 0,8; tạo lại `v_gate_projects`; DROP `samples.media_state`, `samples.media_error`); `Down` không hỗ trợ (bỏ cột khỏi view phải DROP VIEW kéo theo hai view khác; CSDL chỉ có seed — drop + seed lại). Không có script chuyển dữ liệu.

**Kiểm thử.** Unit: `Crowd.BuildingBlocks.Persistence.Tests` (`CaKyThuat.Tien`), notification `CanhBaoKyThuatTests` (mã ca tất định, email mang id theo mã ca, nội dung nêu nguồn / loại / mã ca, cắt vừa cột) + `BiChanKhoiDuAnTests` (thông báo gộp: chỉ báo khi vừa chặn và có dự án bị chặn; câu chữ có / không vế bài đã nộp, bản tiếng Anh), project `ChanTheoDanhSachTests` (Đang chạy / Tạm dừng huỷ cả bài đã nộp; Đang chấm vẫn chặn, bài đã nộp giữ nguyên; Hoàn thành / Đã huỷ chỉ chặn; đã chặn riêng thì giữ; chạy lại không chặn hai lần; chia lô giữ thứ tự id, lô rỗng vẫn có một lô) + `LabelingProjectTests` (chốt `ConsensusMinF1` lúc đăng, dự án đang chạy giữ 0,8 khi setting đổi, kiểm giá trị 0–1), gate `NguongKhopDaChotTests` (lệch số đã chốt quyết định đạt / trượt câu vàng, đọc jsonb từ view, mặc định thư viện khi chưa có số), quality pytest (`consensus_min_f1` qua gRPC, `f1_gop`, xem lại dùng bản đã chốt), contracts snapshot (`ops.technical_alert` thêm, `manual_action.*` bỏ, `owner_blocklist.changed` thêm hai trường). Khoá dòng, transaction theo lô và hai lệnh chặn chạy cùng lúc cần CSDL thật → E2E.
- E2E cần sửa / thêm (chưa chạy): `e2e_ba_loai_loi.py`, `e2e_dlq_tung_case.py`, `e2e_doi_soat.py`, `e2e_hang_doi_duyet.py`, `e2e_log_elasticsearch.py` (bỏ `manual-actions` / `system-health` / bảng `manual_actions`; đổi sang kiểm email trong Mailpit hoặc `transactional_emails`), bộ mới "chặn qua danh sách": 3 dự án (Đang chạy, Đang chấm, Hoàn thành) → bài đã nộp ở dự án chạy bị huỷ, ở dự án chấm vẫn tính, thành viên cả ba bị chặn, người bị chặn nhận đúng một thông báo gộp.

### 3.75. Hai event của cổng link (`click.validated`, `gate.solved`) đi bằng Kafka, không qua outbox Postgres → RabbitMQ (G4, 12/2026)

**Vấn đề.** Một lượt vượt link hợp lệ đang đi: script Redis → `gate:events` → relay → **outbox Postgres** (INSERT, chờ dispatcher quét, UPDATE, rồi DELETE sau 7 ngày) → RabbitMQ → **một** queue cho mỗi bên nhận (`ledger-svc.click-validated`, `project-svc.gate-solved`). Hai chỗ không co giãn theo lượng khách:
- Mỗi lượt tốn thêm một vòng ghi / đọc / cập nhật / xoá trên Postgres của gate chỉ để làm hàng chờ bền — trong khi hàng chờ bền đó đã có sẵn: Redis Stream (AOF) giữ mục tới khi được ACK.
- Một queue RabbitMQ được đọc tuần tự bởi một consumer: không chia theo người chia sẻ / dự án để nhiều bản ledger / project cùng xử lý mà vẫn giữ thứ tự của một người (ledger nạp ví theo từng người chia sẻ).

**Quyết định (đã chốt 12/12/2026 — phương án A).**
1. **Relay nhóm "outbox" gửi thẳng Kafka.** Nhóm đọc `gate:events` tên vẫn là `outbox` (giữ nhóm và con trỏ đã có trong Redis). Thay vì ghi outbox Postgres, relay gửi bằng **producer idempotent** (`enable.idempotence=true`, `acks=all`, hết hạn gửi 20 giây) và **chỉ XACK mục stream sau khi Kafka xác nhận cả lô**. Chặng outbox Postgres cho hai event này **bị bỏ**.
2. **Gate vẫn giữ Postgres** (`gate_db`): outbox còn dùng cho `ops.technical_alert` (relay để riêng một lượt có nhãn / tiền, 3.74) và dấu vết xử lý. Không có gì khác bị xoá; container / CSDL không đổi.
3. **Topic và khoá phân vùng** (`GateKafka`, `shared/contracts/Gate/GateKafka.cs`):

   | Event | Topic | Khoá phân vùng | Vì sao khoá này | Bên nhận (consumer group) | Topic lỗi |
   |---|---|---|---|---|---|
   | `click.validated` | `gate.click-validated` | `sharerId` | Mọi lượt của một người chia sẻ vào cùng phân vùng → ledger cộng ví người đó theo đúng thứ tự, hai bản ledger không tranh khoá ví một người | ledger (`ledger-svc.click-validated`) | `gate.click-validated.dlt` |
   | `gate.solved` | `gate.solved` | `projectId` | Nhãn của một dự án vào cùng phân vùng; project ghi theo thứ tự | project (`project-svc.gate-solved`) | `gate.solved.dlt` |

   6 phân vùng cho hai topic chính (tối đa 6 bản ledger / project cùng đọc song song), 3 phân vùng cho `.dlt`. Giữ 7 ngày (chính) / 30 ngày (`.dlt`). Replication = 1 vì cụm demo một nút; cụm thật: 3 nút + `min.insync.replicas=2` (đã đủ với `acks=all`). Topic tạo bằng `kafka-init` ở `docker-compose.demo.yml` / `docker-compose.infra.yml` (cùng cách topic `request-log`, 3.56).
4. **Hợp đồng không đổi:** payload và version của `GateSolved` / `ClickValidated` giữ nguyên (`shared/contracts/Gate/GateEvents.cs`); nội dung bản ghi vẫn là `EventEnvelope` JSON như trên RabbitMQ. Chỉ **`eventId` tất định**: UUID từ (`click_id` của dòng thống kê, loại event). Trước đây mỗi lần relay gửi lại sinh `eventId` mới nên bên nhận chỉ chặn được ở lớp dưới (ledger theo `ClickId`, project theo id nhãn tất định); nay chặn ngay ở `processed_events` — `click_id` đã tất định theo mục stream (3.54). Header Kafka: `event-type`, `event-id`, `correlation-id` (= `click_id`).
5. **Bên nhận** dùng chung một lớp ở `shared/kafka-events` (`KafkaEventConsumer<TDbContext, TPayload, THandler>`, đăng ký bằng `AddKafkaEventConsumer`) thay cho `AddEventConsumer` (RabbitMQ). **Handler không đổi một dòng nghiệp vụ**: `ClickValidatedProcessor` → `MoneyFlowService.ChiTraCongLinkAsync`, `GateSolvedProcessor` → ghi nhãn; vẫn chạy trong `IIdempotencyGuard` (dấu vết `processed_events` trùng tên cũ `ledger-svc.click-validated` / `project-svc.gate-solved`).

**Luồng một lượt hợp lệ.**
```
Khách nộp phiên đạt (script Redis, 3.54)  →  XADD gate:events (mục nháp + kết cục + câu được ghi nhận)
Relay nhóm "outbox"  →  dựng click.validated / gate.solved  →  Kafka (idempotent, acks=all)  →  Kafka xác nhận  →  XACK mục
Ledger (nhóm ledger-svc.click-validated)  →  gom tối đa 100 bản ghi / 300 ms  →  từng bản ghi:
     DB: [processed_events + chi trả cổng link] COMMIT  →  hết lô thì COMMIT OFFSET
Project (nhóm project-svc.gate-solved)    →  tương tự: ghi nhãn Accepted (id tất định (phiên, mẫu)) COMMIT → commit offset
```
Chết ở bất kỳ chỗ nào: chưa XACK → Redis giao lại; chưa commit offset → Kafka đọc lại; gửi / xử lý lại đều chặn được (`eventId` tất định + `processed_events`; ledger theo `ClickId`; project theo id nhãn).

**Ba loại kết quả xử lý (giữ nguyên ngữ nghĩa 3.29 + 3.74, `BoXuLyBanGhi`):**

| Loại | Handler làm | Consumer Kafka làm |
|---|---|---|
| 1. Bỏ qua | `BoQuaEventException` | Quay lui, log Information, **coi như xong** (commit offset được) |
| 2. Ca kỹ thuật | `CaKyThuatException` | Quay lui, log Error, phát `ops.technical_alert` một lần (cùng mã `handler:eventId`, dùng chung `BaoCaKyThuat` với RabbitMQ), coi như xong. Báo không được thì xử lý như lỗi thường — không bỏ bản ghi |
| 3. Lỗi kỹ thuật | lỗi khác | Hỏi CSDL (`SELECT 1`): **CSDL sập** → xem dưới; **CSDL còn sống** → thử lại giãn cách 1 s, 3 s, 9 s, 27 s (trần `consumers.retry_max_delay`) tối đa 5 lần, hết lần thì **đẩy `.dlt`** |

- **CSDL sập → dừng đọc, không bỏ bản ghi nào.** Consumer `Pause` mọi phân vùng đang giữ (vẫn gọi `Consume` định kỳ để không bị đẩy khỏi nhóm; nếu cân bằng lại làm `Consume` trả về một bản ghi thì tua về và pause phân vùng đó), cứ 5 giây thử CSDL, sống lại thì `Resume` và xử lý lại **chính bản ghi đang dở**. Không đếm vào số lần thử, offset không commit.
- **Bản ghi sai hợp đồng** (không phải JSON hợp lệ / sai `eventType` / thiếu trường) → `.dlt` ngay, không thử lại.
- **Đẩy `.dlt`:** chép nguyên khoá + nội dung sang `<topic>.dlt` kèm header `dlt-topic-goc`, `dlt-phan-vung`, `dlt-offset`, `dlt-handler`, `dlt-loai` (`sai_hop_dong` | `loi_mai`), `dlt-ly-do`, `dlt-luc`; **chờ Kafka xác nhận**; log **Error**; phát `ops.technical_alert` (`kind = ban_ghi_kafka_vao_dlt`, mã ca = nhóm + topic + phân vùng + vị trí) → email `ops.alert_email`, mỗi bản ghi đúng một email; rồi mới đi tiếp. Chép hoặc báo lỗi (Kafka / CSDL sập) thì thử lại đúng bước đó, không bỏ bản ghi, không commit offset.
- Phát lại từ `.dlt`: sửa nguyên nhân rồi chép bản ghi (đúng khoá) về topic gốc; xử lý lặp lại an toàn.

**Gate khi Kafka sập.** Giữ nguyên cách đối xử của nhóm outbox ở 3.54 (mục 7): lô lỗi thì thử từng mục; mục lỗi trong khi **Kafka còn trả lời** (kiểm bằng metadata cụm) và đã giao `gate.event_max_deliveries` lần thì để riêng sang `gate:events:dead` + email; **Kafka sập thì không để riêng gì cả**, giữ trong stream và gửi tiếp khi Kafka sống lại. Stream không bao giờ bỏ mục nhóm outbox chưa xong.
- **Khởi tạo lại bộ đếm tiền (3.54 mục 4)** từng đợi "outbox của gate rỗng". Nay đợi: `gate.budget_reseed_wait` đã qua **và** nhóm `outbox` của `gate:events` không còn mục chờ ACK / chưa giao (`RedisGateStore.NhomOutboxConChoAsync`). Phần đã vào Kafka nhưng ledger chưa xử lý vẫn dựa vào khoảng đợi như trước.

**Đánh đổi.**
- Hai tầng "tối thiểu một lần" vẫn tồn tại (Redis → Kafka, Kafka → CSDL), không có "đúng một lần" xuyên suốt; thay vào đó **mọi tầng đều chặn được bản trùng** (`eventId` tất định, `processed_events`, `ClickId`, id nhãn).
- Mỗi instance xử lý **tuần tự** các phân vùng của nó, từng bản ghi một transaction (như consumer RabbitMQ trước đây); song song hoá bằng cách thêm instance (≤ 6). Gộp nhiều bản ghi vào một transaction (ledger `batched`, 3.47) là tối ưu có thể làm sau.
- Bản ghi `.dlt` **không** vào thẻ đếm hàng lỗi của admin (chỉ đếm `.dlq` RabbitMQ): đội kỹ thuật nhận email từng bản ghi. Không có công cụ "Move messages" như RabbitMQ; phát lại bằng cách chép topic (ví dụ `kafka-console-consumer` / producer).
- Trong khi ledger hoặc project dừng, bản ghi nằm chờ trong Kafka (7 ngày); quá 7 ngày không đọc thì mất — cùng giới hạn thời gian chấp nhận được với các topic khác.
- Cụm demo một nút: `acks=all` chỉ có nghĩa đầy đủ khi có ≥ 3 nút.
- Phụ thuộc mới: ledger và project cần Kafka sống lúc khởi động (`KafkaEvents:Bootstrap` bắt buộc, thiếu thì dừng ngay); `depends_on kafka-init` ở compose.

**Thay đổi code / cấu hình.** `shared/kafka-events` (project mới: `KafkaEventProducer`, `KafkaEventConsumer`, `BoXuLyBanGhi`, `QuyetDinhKafka`); `shared/persistence/Consumers/BaoCaKyThuat.cs` (tách khỏi `EventConsumer`, dùng chung cho Kafka); `GateKafka` + `UuidV5` ở contracts; `GateKafkaPublisher` ở gate; `OutboxRelayWorker` gửi Kafka; `GateCatalog` / `RedisGateStore.NhomOutboxConChoAsync`; ledger / project `Program.cs`. Cấu hình `KafkaEvents__Bootstrap` (compose demo cho mọi service .NET; `appsettings.Development.json` của gate / ledger / project trỏ `localhost:9092`). **Không đổi schema CSDL, không migration.** Sau khi triển khai trên cụm đang chạy: xoá queue RabbitMQ cũ `ledger-svc.click-validated`, `project-svc.gate-solved` và `.dlq` của chúng (không còn consumer; DB chỉ chứa dữ liệu seed nên drop + seed lại là đủ).

**Kiểm thử.**
- Unit `Crowd.BuildingBlocks.KafkaEvents.Tests` (20): chọn offset commit (cuối + 1 theo từng phân vùng / topic), tên `.dlt`, header `.dlt`, id bản ghi tất định, cấu hình producer (idempotent, `acks=all`), message Kafka, khoá phân vùng, `eventId` tất định; `BoXuLyBanGhi`: xong / bỏ qua / ca kỹ thuật (báo một lần; báo lỗi thì xử lý lại) / lỗi thoáng qua thử lại giãn cách / lỗi mãi khi CSDL sống → `.dlt` / CSDL sập → chờ, không tính lần, không `.dlt`, xử lý tiếp khi sống lại / kiểm tra CSDL ném lỗi cũng coi là sập / huỷ giữa chừng.
- Unit gate `GateKafkaPublisherTests` (4): đúng topic, khoá phân vùng, envelope đọc lại bằng nhau, `eventId` tất định giữa hai lần gửi, lượt không tiền chỉ gửi nhãn, lượt xem không gửi gì. Test cũ của handler ledger / project giữ nguyên.
- E2E cần sửa / thêm (chưa chạy, giao người kiểm thử): xem báo cáo G4.

### 3.76. Quan sát: số liệu Prometheus, trace OpenTelemetry, kiểm tra sống / sẵn sàng cho mọi service (giám sát 1a, 12/2026)

Hợp đồng chung (tên số liệu, đường kiểm tra, biến môi trường) nằm ở `docs/giam-sat-va-k8s.md`; mục này ghi cách làm trong code.

**Cách bật.** Mọi service .NET gọi `builder.AddCrowdObservability("<tên>-svc")` đầu `Program.cs` và `app.MapCrowdOps()` cuối `Program.cs` (thư viện `shared/building-blocks/Observability`). Gateway map ở `UseRouting + UseEndpoints` đặt TRƯỚC lịch sử request / CORS / giới hạn tần suất / Ocelot (Ocelot là khâu cuối, không gọi khâu sau) nên probe không bị ghi lịch sử, không tốn lượt đếm; `ocelot.json` không có route nào trùng `/health`, `/metrics` (có test). Python (quality, ml, media): `app/telemetry.py` — **cùng một file chép ở cả ba service** (có test đối chiếu).

**Số liệu (`GET /metrics`, cổng HTTP của service).** OpenTelemetry SDK → bộ xuất Prometheus. Chuẩn kỹ thuật: ASP.NET Core (`http_server_request_duration_seconds`...), HttpClient, gRPC (`Grpc.AspNetCore.Server`, `Grpc.Net.Client`), Npgsql, EF Core, Kestrel, runtime, tiến trình. Số liệu nghiệp vụ `crowd_*` ở một Meter `Crowd`: `crowd_event_consumed_total{event,result}` (thư viện nhận tin: `ok` = xử lý xong / bỏ qua loại 1, `retry` = trả lại hàng đợi, `dead` = vào DLQ / `.dlt` hoặc ca kỹ thuật đã báo đội kỹ thuật), `crowd_outbox_pending`, `crowd_outbox_oldest_age_seconds`, và các số liệu riêng đặt đúng service (`crowd_attempts_submitted_total` ở project, `crowd_gate_solves_total` ở gate, `crowd_deposits_total` ở payment, `crowd_payouts_total` + `crowd_reconciliation_mismatch_days{kind=ledger}` ở ledger, `crowd_reconciliation_mismatch_days{kind=payment}` ở payment, `crowd_grading_pending` ở quality). Nhãn chỉ nhận tập hữu hạn (loại sự kiện, kết quả, kênh nạp, loại đối soát); **không** có id người dùng / dự án.
- Gauge đọc CSDL (`CachedGaugeWorker`): một tiến trình nền đọc mỗi 15 giây rồi giữ trong RAM; callback của gauge không chạm CSDL nên Prometheus scrape bao nhiêu lần cũng không tăng tải. Chưa đọc được lần nào thì chưa có điểm đo (không báo 0 giả); đọc lỗi thì giữ số cũ + log cảnh báo.
- Outbox: `count` và `min(occurred_at)` trên các dòng `published_at IS NULL` (chỉ mục bộ phận `ix_outbox_cho_gui`), **có trần 100000 dòng** (backlog lớn hơn thì số bão hoà ở trần), lệnh hạn 5 giây. quality (Python) dùng cùng truy vấn; `crowd_grading_pending` đếm `project_gradings WHERE graded_at IS NULL` (`ix_project_gradings_cho`) cũng có trần.
- Đối soát: `kind=ledger` đếm ngày `lech` trong 30 kết quả gần nhất của job đối soát trên ClickHouse (bảng nhỏ, mỗi ngày một dòng); `kind=payment` đếm `gateway_reconciliations` dòng tổng (`provider='*'`) `ledger_status='lech'` trong 30 ngày (khoá chính `(day, provider)`).

**Trace.** ASP.NET Core vào, HttpClient / gRPC ra, Npgsql (câu SQL), Redis, và span gửi / nhận tin RabbitMQ / Kafka (`TraceContext`). `traceparent` W3C đi trong **header tin** (RabbitMQ `BasicProperties.Headers`, Kafka `Headers`); `correlationId` giữ nguyên và gắn thêm thuộc tính span `crowd.correlation_id`. Bộ xuất OTLP chỉ bật khi có `OTEL_EXPORTER_OTLP_ENDPOINT` (gửi theo lô ở luồng nền: Collector chưa chạy thì chỉ bỏ lô, không chặn request); lấy mẫu do `OTEL_TRACES_SAMPLER` / `_ARG` (SDK tự đọc).
- **Outbox gửi bất đồng bộ nên phải nhớ ngữ cảnh.** Cột mới `outbox.trace_parent` (`varchar(55)`, null được; migration `ThemTraceParentOutbox` ở 9 service C# và `quality/migrations/010_outbox_trace_parent.sql`): lúc ghi dòng, `OutboxMessage.From` chép `traceparent` của request đang chạy; dispatcher dùng nó làm cha của span gửi rồi ghi `traceparent` của span gửi vào header tin; consumer đọc header, mở span nhận, handler chạy BÊN TRONG span đó nên event handler phát tiếp lại nối tiếp. Không đổi envelope (hợp đồng `envelope.schema.json` giữ nguyên).
- Gate: request nộp bài → mục stream `gate:events` mang `TraceParent` (thuộc tính mới của `MucSuKien`) → relay đặt vào header Kafka → ledger / project nối tiếp trace của khách.
- Python: `opentelemetry-instrumentation-aio-pika` tự chép / đọc header; outbox Python lưu `trace_parent` như C#.
- Log JSON: formatter `crowd-json` (`CrowdJsonLogFormatter`) thay formatter "json" có sẵn khi cấu hình đòi `Logging__Console__FormatterName=json` (compose / Helm không đổi), thêm `trace_id`, `span_id` vào các trường cũ (`Timestamp, LogLevel, Category, Message, Exception`); Python `app/log_json.py` thêm cùng hai trường. Filebeat giải mã vào `app.trace_id` / `app.span_id`.

**Kiểm tra sống / sẵn sàng.** `GET /health/live` luôn 200 (không kiểm phụ thuộc ngoài: DB sập không được làm pod bị giết). `GET /health/ready`: 200 khi DB của service kết nối được và warm-up (gate: bộ nhớ cổng link đã nạp và chưa cũ quá `gate.catalog_max_age`; reco: bộ nhớ dự án đã nạp) xong, kèm Redis với gate / reco / gateway; 503 + JSON ngắn `{"status":"not_ready","problems":[{"check","status","reason"}]}` (chỉ tên phép kiểm + mã lý do, không bao giờ lộ nội dung lỗi hay chuỗi kết nối). Mỗi phép kiểm có hạn 2 giây; kết quả giữ 2 giây để nhiều probe liên tiếp không dồn xuống CSDL. **Broker (RabbitMQ / Kafka) sập chỉ báo `degraded` (vẫn 200)**: outbox giữ tin, gate giữ stream (kiến trúc 3.75) nên pod vẫn phục vụ được; kéo cả pod ra khỏi load balancer chỉ vì broker chớp tắt sẽ biến sự cố nhỏ thành sự cố toàn hệ thống. Đặt `Health__BrokerRequired=true` (Python `HEALTH_BROKER_REQUIRED=true`) nếu muốn broker sập cũng là 503. Phép kiểm broker chỉ là kết nối TCP (không mở phiên AMQP / Kafka mỗi lần probe). Gate / reco không còn `HealthController` — thay bằng phép kiểm `warm_up` + `redis`; đường `/health/live`, `/health/ready` giữ nguyên.

**Gói đã chọn (NuGet, `Directory.Packages.props`).** `OpenTelemetry.Extensions.Hosting`, `.Exporter.OpenTelemetryProtocol`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http`, `.Instrumentation.Runtime` — bản ổn định 1.21.0. Chưa có bản ổn định cho ba gói: `OpenTelemetry.Exporter.Prometheus.AspNetCore` 1.21.0-beta.1 (bộ xuất Prometheus chính thức của OpenTelemetry .NET; chọn vì tên số liệu theo đúng hợp đồng — `http_server_request_duration_seconds`, đơn vị giây, `_total` cho counter — còn `prometheus-net` đặt tên khác), `OpenTelemetry.Instrumentation.GrpcNetClient` 1.21.0-beta.1, `OpenTelemetry.Instrumentation.StackExchangeRedis` 1.21.0-beta.1, `OpenTelemetry.Instrumentation.Process` 1.21.0-rc.1. Npgsql / EF Core / gRPC server không cần gói riêng (tự phát số liệu + trace qua `AddSource("Npgsql")`, `AddMeter(...)`). Python: `opentelemetry-sdk`, `-exporter-otlp-proto-grpc`, `-exporter-prometheus`, `-instrumentation-fastapi / -sqlalchemy / -httpx / -aio-pika / -grpc`, `prometheus-client` (kiểm với 1.46.1 / 0.67b1).

**Kiểm thử.** `Crowd.BuildingBlocks.Tests` (`CrowdHealthTests`, `MetricsEndpointTests`, `TraceContextTests`), `Crowd.BuildingBlocks.Persistence.Tests` (`QuanSatOutboxTests`: DB sập → ready 503 / live 200, gauge outbox trong `/metrics`, dòng outbox lưu `traceparent`, header RabbitMQ), `Crowd.BuildingBlocks.KafkaEvents.Tests` (`TraceParentKafkaTests`), `Crowd.Gate.Tests` (`GateKafkaPublisherTests`: gửi → nhận cùng trace id qua Kafka, `GateMetricsTests`), `Crowd.Gateway.Tests` (`DuongVanHanhTests`), `ProjectMetricsTests`, `PaymentMetricsTests`, `LedgerMetricsTests`; pytest `test_telemetry.py` ở quality / ml / media.

### 3.77. Chạy nhiều bản (replica) an toàn: khoá tư vấn, hạn thuê, yêu cầu bền, quy tắc triển khai (phần 2a-sửa, 12/2026)

Trên Kubernetes mỗi service chạy từ 2 bản trở lên (gateway, reco, gate, project có HPA 2–4 bản), và cuốn chiếu nghĩa là hai phiên bản mã cùng chạy một lúc. Báo cáo rà soát `docs/kiem-nhieu-ban.md` liệt kê 12 chỗ không an toàn; mục này ghi cách đã sửa và các quy tắc rút ra.

**Quy tắc chung.**
1. **Việc nền chạy định kỳ phải có khoá hoặc hạn thuê**, không dựa vào "chỉ một tiến trình". Khoá tư vấn Postgres cấp phiên (`pg_try_advisory_lock`) trên **kết nối riêng**; pod chết thì kết nối đóng và Postgres nhả khoá. Thư viện dùng chung `shared/persistence/Locks/KhoaTuVan.cs` (C#, `ThuLayAsync` = không lấy được thì bỏ vòng; `LayCoChoAsync` = chờ có hạn) và `db.khoa_khoi_dong()` / `db.thu_khoa()` (Python, quality và ml).
2. **Trạng thái "đã báo / yêu cầu của admin" phải nằm trong CSDL**, không nằm trong RAM của một bản.
3. **Không đặt lại việc của bản khác lúc khởi động** (pod mới lên không được xoá / reset dữ liệu mà pod cũ còn đang dùng).
4. **Không xây luật phụ thuộc thứ tự giữa hai sự kiện cùng loại** (nhiều bản cùng nghe một hàng đợi thì thứ tự không còn).

| Mã khoá (theo từng database) | Dùng ở |
|---|---|
| `3900001` | Khởi động của mọi service C# (migration + role đọc chéo + seed + khởi tạo setting) và của quality, ml |
| `3900002` | ml: học mô hình gợi ý mỗi đêm và `POST /internal/reco/train` |
| `3570001` | admin: tổng hợp thống kê ngày (3.57) |
| `3570011` | admin: `DlqMonitorWorker` |
| `3480001`, `3480002` | ledger: chép sổ cái, đối soát sổ cái (3.48) |
| `3480011` | payment: đối soát payment ↔ sổ cái |
| `3480012` | payment: `DepositReconcileWorker` (hỏi cổng thanh toán về lệnh nạp đang chờ) |

**Đã sửa (đánh số theo mục 5 của báo cáo rà soát).**
- **5.1 Setting của admin.** Khởi động admin **không còn xoá** khoá "không có trong danh mục của bản này": bản cũ khởi động lại (rollback, HPA) không biết khoá mới nên sẽ xoá cả khoá mới lẫn giá trị admin đã đặt, quay về mặc định. Khoá đã bỏ khỏi danh mục nằm yên trong bảng (vô hại: `DanhSachAsync` đi theo danh mục, service khác đọc view `v_settings` và bỏ qua khoá lạ). Hai bản cùng thêm khoá khởi tạo thì bản thua thử lại (khoá chính) thay vì chết.
- **5.2 IP thật của khách.** Gateway dùng `UseForwardedHeaders` + `ProxyTinCay` (cùng cách gate / link / payment / project): chỉ tin `X-Forwarded-For` từ loopback và `ForwardedHeaders:TrustedNetworks`. Chart đặt `10.244.0.0/16` (dải pod, nơi ingress-nginx chạy); compose không khai nên giữ hành vi cũ. Khi đó giới hạn đăng nhập 20/phút và chống gian lận theo IP tính theo khách thật.
- **5.3 Nạp mẫu (project).** Cột mới `samples.ingest_started_at` là **hạn thuê** (hạn = `jobs.lease`). Khởi động **không còn** đặt lại mọi mẫu `processing` về `queued`. Mẫu `processing` quá hạn thuê mới được nhận lại (tính một lượt thử; hết lượt thì báo lỗi, không nhận mãi). Bản chốt kết quả (hoặc ghi lỗi) phải **còn giữ quyền**: dòng mẫu còn `processing` và `ingest_started_at` đúng giá trị lúc nhận, khoá dòng trong cùng transaction; nếu không thì **bỏ kết quả của mình** và không đụng tới nhánh "mẫu trùng" — nhờ vậy không xoá nhầm mẫu gốc mà bản kia vừa chốt.
- **5.4 Relay hành vi (reco).** `XAUTOCLAIM` mục chờ của consumer im lặng quá `reco.event_claim_idle` (60 giây) rồi xử lý + ACK + xoá; định kỳ xoá consumer chết khỏi nhóm. Stream không còn phình khi pod bị thay.
- **5.5 Khởi động.** Migration + role đọc chéo + seed (+ khởi tạo setting ở admin) chạy **nối tiếp** dưới khoá `3900001` trên DB của service (`KhoaKhoiDong`); bản đến sau chờ rồi thấy việc đã làm. quality và ml bọc bộ chạy migration SQL tự viết bằng `khoa_khoi_dong()`; quality bọc cả seed. **Chart vẫn đặt `ASPNETCORE_ENVIRONMENT=Development`** (mọi pod seed): chọn cách ít đổi nhất vì seed đã idempotent (kiểm "đã có" rồi thêm, `ON CONFLICT DO NOTHING`) và compose đã khởi động lại nhiều lần trên cùng dữ liệu; thêm khoá làm hai pod không chạy chồng và pod sau không thấy dữ liệu dở dang. Tách seed thành Job Helm là việc của giai đoạn production thật (khi bỏ `Development`).
- **5.6 Bộ nhớ setting của admin.** `SettingNapLaiWorker` nạp lại bảng `settings` mỗi `settings.reload_interval` (5 giây) như các service khác: mọi bản admin thấy giá trị mới.
- **5.7 Đối soát lệnh nạp (payment).** `DepositReconcileWorker` giữ khoá `3480012` mỗi vòng: chỉ một bản hỏi cổng thanh toán (trước đây hai bản cùng gọi, gấp đôi hạn mức API của cổng). Về tiền không đổi (`xmin` + `UNIQUE`).
- **5.8 Email (notification).** Không còn gửi cả lô trong một transaction. Bước 1 nhận lô (`FOR UPDATE SKIP LOCKED`) và đẩy `email_next_at` ra tương lai **bằng hạn thuê** `notification.email_lease` (120 giây) rồi commit ngay. Bước 2 gửi từng email và **lưu kết quả ngay sau mỗi email** (email phát chung: ghi con trỏ sau mỗi người nhận). Pod bị thay giữa lô: email đã gửi đã được đánh dấu nên không gửi lại; SIGTERM trả phần chưa gửi về hàng chờ ngay; chết đột ngột thì hết hạn thuê bản khác gửi tiếp. Còn lại ở mức giới hạn của SMTP (không có khoá chống trùng): chỉ email **đang gửi dở** lúc pod chết có thể tới người nhận hai lần.
- **5.9 Cảnh báo DLQ (admin).** `DlqMonitorWorker` giữ khoá `3570011` mỗi vòng (chỉ một bản hỏi RabbitMQ, gửi email); trạng thái "đã báo" nằm ở bảng `dlq_alert_state` (cùng transaction với outbox) nên bản khác và pod mới sau cuốn chiếu không báo lại ngay.
- **5.10 Học đêm (ml).** `thu_khoa(KHOA_HOC_GOI_Y)`: bản nào lấy được khoá thì học, bản kia bỏ đêm đó; `POST /internal/reco/train` trả 409 `dang_hoc` nếu có lần học khác đang chạy. Chart giữ 1 bản nhưng đã an toàn nếu tăng.
- **5.11 "Đối soát ngay" (ledger, payment).** Yêu cầu của admin **lưu bền**: bảng `reconcile_requests` (ledger, "đối chiếu toàn bộ") và `gateway_reconcile_requests` (payment, "đối soát lại ngày X"). Bản nhận lệnh ghi yêu cầu rồi đánh thức worker của mình; bản nào lấy được khoá job đọc yêu cầu, làm, **xoá sau khi xong** (chỉ xoá bản đã đọc: admin bấm thêm lúc đang chạy thì giữ). Còn yêu cầu chờ thì worker nhìn lại sau 5 giây thay vì chờ hết chu kỳ. Chọn cách này (không trả 409): việc nền kéo dài, admin đã nhận "202 chấp nhận" và không có cách biết khi nào bản kia xong; yêu cầu cũng sống sót khi pod bị thay.

**Quy tắc triển khai khi đổi hợp đồng sự kiện hoặc schema (5.12; quyết định D-12 không đổi).**
- Payload sự kiện giữ `UnmappedMemberHandling = Disallow`: thêm **bất kỳ** trường vào payload thì bản nhận cũ ném `EventContractException` và đẩy tin vào DLQ. Cuốn chiếu luôn có khoảng hai phiên bản cùng chạy, nên: **(1)** đợt 1 chỉ lên **bên nhận** (hiểu trường mới, trường mới tuỳ chọn); chờ cuốn chiếu xong; **(2)** đợt 2 mới lên **bên phát**. Hợp đồng đổi kiểu hoặc bỏ trường: tăng `Version` của sự kiện và phát song song hai phiên bản (cách `PayloadSnapshotTests` chỉ ra) cho tới khi mọi bên nhận đã lên.
- Migration "**mở rộng rồi thu hẹp**": bản N chỉ thêm (cột nullable hoặc có mặc định, bảng mới, chỉ mục); việc bỏ / đổi tên cột và `NOT NULL` không mặc định chỉ ở bản N+1, khi không còn pod bản N-1. Không trộn thay đổi schema phá vỡ với đổi hợp đồng sự kiện trong cùng một đợt.
- Rollback (`helm rollback`) an toàn với hai quy tắc trên vì bản cũ không còn xoá khoá setting (5.1) và không dọn mẫu đang nạp (5.3).
- Công cụ: `bash deploy/k8s/scripts/cai-dich-vu.sh --tuan-tu <bên nhận...>` rồi `--tuan-tu <bên phát...>` (mỗi service chờ cuốn chiếu xong mới tới service kế); không tham số + `--tuan-tu` dùng thứ tự "bên nhận trước, cổng vào (gateway) sau cùng".

**Giới hạn còn lại (cần kiểm trên cụm thật).** `Ocelot {RemoteIpAddress}` lấy giá trị đã ghi đè bởi `UseForwardedHeaders` — kiểm bằng đăng nhập từ hai máy; ingress-nginx (`use-forwarded-headers: "true"`) chỉ cho IP khách thật khi Service của ingress giữ nguồn (`externalTrafficPolicy: Local` hoặc LB chuyển `X-Forwarded-For`). Hạn thuê mẫu nạp dùng `jobs.lease` (mặc định 30 phút) nên pod chết đột ngột làm mẫu chờ tối đa khoảng đó mới được nhận lại.

**Kiểm thử.** Test cần Postgres / Redis / Elasticsearch thật chạy khi đặt `DATN_TEST_PG` (chuỗi kết nối tới một Postgres tạm cho phép tạo database; mỗi test tạo database riêng rồi xoá), `DATN_TEST_REDIS` hoặc `DATN_TEST_ES` (cụm Elasticsearch tạm không mật khẩu — test xoá mọi index `projects*`), không đặt thì bỏ qua nên `dotnet test` / `pytest` vẫn xanh: `KhoaTuVanTests`, `KhoiDongNhieuBanTests` (persistence), `NhieuBanTests` (admin, payment), `SampleIngestNhieuBanTests`, `HangDoiTimKiemTests` (hàng đợi đồng bộ tìm kiếm, 3.62), `EsGhiTimKiemTests` (ES thật), `YeuCauDoiSoatNhieuBanTests`, `GuiEmailNhieuBanTests`, `RelayNhieuBanTests`, `IpKhachSauIngressTests` (không cần DB), `test_khoa_khoi_dong.py` (quality, ml).

### 3.78. Sửa bốn lỗi lộ ra khi chạy nhiều bản trên K8s: tắt gọn producer Kafka, danh mục reco theo từng bản, link xem trước tất định, 429 có dấu (12/2026)

Chi tiết nguyên nhân / cách kiểm: `docs/kiem-nhieu-ban.md` mục 8.

- **Tắt gọn (SIGTERM).** `GhiRequestKafka` được đăng ký DI hai lần (kiểu cụ thể và `IGhiRequest`) nên bị `Dispose()` hai lần; lần hai `Flush` trên handle librdkafka đã huỷ → `ObjectDisposedException` thoát ra làm tiến trình chết bằng crash. Quy tắc cho mọi bao bọc producer Kafka: `Dispose` **idempotent** (cờ `Interlocked`), `Flush` có hạn (10 giây), bọc `ObjectDisposedException`, sau khi đóng không tạo lại producer. **Không gọi `Produce` trên producer đã huỷ**: librdkafka không ném lỗi mà làm chết tiến trình (access violation, test `Ghi_sau_khi_da_dong_khong_nem` bắt được 14/12) — `GhiRequestKafka.Ghi` giữ khoá đọc (`ReaderWriterLockSlim`) và kiểm cờ đã đóng trước `Produce`, `Dispose` bật cờ, `Flush`, rồi giữ khoá ghi khi huỷ producer; `KafkaEventProducer` chỉ có một relay gọi tuần tự và relay dừng trước khi DI huỷ nên không cần khoá. Áp dụng cho `GhiRequestKafka` (lịch sử request, 3.56) và `KafkaEventProducer` (cổng link, 3.75).
- **Danh mục dự án của reco (3.39 / 3.40) theo từng bản.** Bộ nhớ RAM là của từng bản nên tín hiệu "danh mục vừa đổi" phải tới **mọi** bản: mỗi bản reco khai queue riêng không bền (`reco-svc.catalog-refresh.<pod>.<mã>`, exclusive, auto-delete) gắn vào `datn.events` với `project.published / paused / resumed / cancelled / collection_finished` (cùng mẫu `ThuHoiPhienListener` của gateway, 3.24). Nhận tin chỉ đánh dấu nạp lại (`CatalogGoiY.YeuCauNapLai`, gộp tin), không xử lý nghiệp vụ; năm consumer cạnh tranh `reco-svc.project-*` đã bỏ. Quy tắc chung: event nào chỉ để làm mới bộ nhớ RAM từng bản thì dùng queue riêng mỗi bản, không dùng queue cạnh tranh.
- **Link xem trước tất định (3.40).** Token `/media/xt/…` mã hoá tất định theo (mẫu, ngày UTC): bản rõ tất định, nonce AES-GCM = `HMAC-SHA256(HKDF(khoá token, "crowd-media-grant-preview-siv-v1"), toàn bộ bản rõ)` cắt 12 byte (synthetic IV) — nonce chỉ lặp khi bản rõ giống hệt nên không bao giờ dùng lại nonce cho hai bản rõ khác nhau. Mọi bản reco ra cùng một URL trong ngày → trình duyệt / CDN dùng chung cache. Token luồng cá nhân (`/media/v/…`) giữ nonce ngẫu nhiên. media-svc đọc nonce từ token nên không đổi.
- **Chữ hiển thị.** Thông báo 429 của gateway có dấu tiếng Việt ("Gửi quá nhiều yêu cầu — thử lại sau ít giây."); chú thích code vẫn không dấu.

### 3.79. Bỏ công tắc xem trước trên chợ; số câu cổng link lấy từ setting (12/2026)

- **Xem trước luôn bật.** Người thuê không còn bật / tắt mẫu xem trước: mỗi dự án được phép (không NDA / nhạy cảm / riêng tư) luôn có 1 mẫu thật do hệ thống tự lấy. Bỏ `PUT /projects/{id}/preview`, `LabelingProject.PreviewEnabled` / `DatXemTruoc`, quyền `EditPreview`, cột `projects.preview_enabled` (migration `BoCongTacXemTruoc`: tạo lại view `v_reco_preview_samples` không lọc `p.preview_enabled` rồi mới bỏ cột, vì view phụ thuộc cột). `HienMauXemTruoc()` chỉ còn kiểm luật NDA / nhạy cảm / riêng tư (`LyDoKhongChoXemTruoc`).
- **Bỏ công tắc "Gán nhãn cộng tác"** khỏi màn cấu hình dự án (frontend; cột `allow_collaborative` giữ nguyên, mặc định `false`).
- **Số câu cổng link không ghi cứng.** `GET /projects/{id}/readiness` thêm `gateQuestionsPerSession` = `gate.gold_per_session` + `gate.real_per_session` (mặc định 1 + 2 = 3). Hai setting nằm trong bộ nhớ (`SettingsStore`, nạp định kỳ), nên thêm trường này không tốn truy vấn nào.

### 3.80. Trợ lý trò chuyện (assistant-svc): trả lời nghiệp vụ theo vai, chỉ đọc, dẫn người dùng tới trang để tự làm (12/2026)

Kế hoạch, hợp đồng API, kết quả từng giai đoạn: `docs/ke-hoach-chatbot.md`.

**Làm gì / không làm gì.**
- Trợ lý trả lời câu hỏi về nghiệp vụ của **đúng vai** người hỏi (người thuê, labeler, admin).
- Nó đọc số liệu của chính người hỏi qua **API GET đã có**.
- Việc cần POST / PATCH / DELETE thì trợ lý không làm. Nó trả **thẻ hành động** (đường dẫn trang FE) để người dùng tự làm ở trang đó, với đầy đủ kiểm tra như bình thường.

Lý do: model nhỏ chạy trên máy dễ gọi sai tham số, nên mọi thay đổi dữ liệu phải đi qua màn hình có xác nhận của con người.

**Mô hình.**
- Ollama + `qwen3.5:4b` chạy trên máy (miễn phí), gọi qua API chuẩn OpenAI `/v1/chat/completions` có `tools`, tắt suy nghĩ (`reasoning_effort: "none"`).
- Container gọi `host.docker.internal:11434`; Ollama vẫn chỉ nghe `127.0.0.1`.
- Triển khai thật: chọn model lớn hơn trên máy chủ GPU (vd vLLM), chỉ đổi `Llm:BaseUrl` / `Llm:Model`, không sửa code.

**Luồng một câu hỏi** (`TroLyService`, `HoiThoaiService.GuiTinAsync`):
1. **Kiểm chủ cuộc trò chuyện:** không phải của người gọi → 404.
2. **Chống gửi trùng:** `conversations.last_client_message_id` / `last_question_seq` / `last_reply_seq`.
   - Gửi lại cùng mã tin, câu đó đã có câu trả lời → trả cặp tin đã lưu.
   - Câu đó chưa có câu trả lời (lần trước 503) → chỉ sinh lại câu trả lời.
3. **Giữ lượt:** `UPDATE … SET busy_until = now + 90 s WHERE busy_until IS NULL OR busy_until < now`; 0 dòng → 409 `dang_tra_loi`.
   - Không giữ transaction trong lúc chờ model.
   - Trả lượt trong `finally`, chỉ trả đúng lượt của mình.
4. **Ngữ cảnh trang:** FE gửi `page` (đường dẫn + query của trang đang đứng).
   - Khớp với file kiến thức **của vai đó** (`KienThuc/{business,labeler,admin}.json`, nạp RAM lúc khởi động, sai cấu trúc thì dừng khởi động), mẫu dài nhất thắng.
   - Trang có đối tượng (vd `/du-an/{id}`) → GET đối tượng bằng token người dùng, lấy vài trường.
   - Labeler gửi `page=/admin/...` → không nạp kiến thức admin.
5. **Lời dặn gửi model:** tổng quan vai + trang đang đứng (câu hỏi mơ hồ thì hiểu theo trang này) + ngày hôm nay + quy tắc trả lời + 6 tin gần nhất.
   - Quy tắc trả lời: chỉ dùng số liệu từ công cụ; muốn làm việc gì thì dùng `mo_trang`; với admin nói bằng ngôn ngữ nghiệp vụ.
   - Hỏi số liệu / trạng thái của chính người dùng thì bắt buộc gọi công cụ đọc (không chỉ chỉ đường bằng chữ); hỏi để hiểu ("thì sao", "trang này làm gì") thì trả lời bằng kiến thức trang, không `mo_trang`, không đọc lại số liệu. Câu hỏi số liệu ("có bao nhiêu", "mấy", "những … gì", "bao giờ", "… chưa?") không bao giờ bị coi là ý định làm việc (`TroLyService.MuonLamViec`); ngược lại, model trả lời câu hỏi số liệu bằng chữ mà chưa gọi công cụ nào thì bị nhắc đúng một lần gọi công cụ đọc (`LaCauHoiSoLieu`).
   - Câu trả lời đi qua `VanBanThuan.ChuanHoa` (xác định, không nhờ model): gỡ `**` / `__` / `#` đầu dòng, đổi gạch đầu dòng `*`, `+`, `•` về `- ` (FE chỉ hiện dòng `- ` thành gạch đầu dòng), giữ danh sách `1.`.
6. **Vòng công cụ:** tối đa 3 vòng, sau đó gọi lần cuối không kèm công cụ.
   - Mỗi vai có 9 công cụ: 2 chung (`xem_huong_dan_trang`, `mo_trang`) + 7 công cụ đọc.
   - Tham số kiểm theo lược đồ; sai thì trả lỗi cho model sửa đúng một lần.
   - Tên công cụ ngoài vai → "không có công cụ này", không gọi API.
   - `tim_du_an`: tham số lọc chỉ đặt khi người dùng nêu con số cụ thể (câu hỏi không chứa chữ số thì công cụ bỏ lọc thưởng / số câu do model tự bịa); lọc theo thưởng / số câu mà không có kết quả thì công cụ tự tìm lại không lọc (giữ từ khoá) và ghi `luu_y` để model nói rõ (đỡ một vòng gọi model, model không bịa lọc lần nữa).
   - `xem_san_sang`: đọc trạng thái dự án trước; dự án không còn là bản nháp thì trả "đã được đăng / đang ở trạng thái X", không liệt kê điều kiện gửi duyệt.
7. **Thẻ hành động:**
   - nguồn: `mo_trang` (enum mã trang của vai, backend dựng `href`) cộng thẻ tự thêm theo công cụ đọc đã dùng;
   - gộp trùng, tối đa 3, chỉ đường dẫn nội bộ của trang có thật.
   - Người dùng muốn làm việc mà model chưa đưa nút → nhắc model đúng một lần.
8. **Lưu kết quả:** lưu câu trả lời + thẻ + tên công cụ đã gọi. **Không** lưu dữ liệu công cụ trả về.

**Hạn thời gian.** 75 giây là hạn **tổng** cho cả câu, gồm mọi lần gọi model và dịch vụ chủ (`HanTong`). Hạn này nhỏ hơn hạn giữ lượt 90 s và `Timeout` 90 s của route gateway `/assistant/{everything}`. Hết hạn hoặc Ollama không với tới → 503 `tro_ly_ban`.

**Bảo mật.**
- Công cụ gọi thẳng dịch vụ chủ (`InternalApi__<Ten>Url`), chuyển nguyên header `Authorization` của người dùng. Vì vậy chống BOLA (3.8) giữ nguyên: qua trợ lý không xem được gì mà giao diện không cho xem.
- Kết quả công cụ map sang **danh sách trường được phép** (bỏ email, SĐT, số CCCD, mã nội bộ), tối đa 10 dòng, tiền / ngày định dạng sẵn.
- Công cụ admin chỉ trả **số đếm + thời gian chờ lâu nhất + tổng tiền**, không trả danh sách người.
- Hàng chờ admin đọc **một trang** (100 dòng) + một dòng cuối để biết dòng cũ nhất, không đọc hết hàng chờ trên đường request. Nhiều hơn một trang thì bỏ tổng tiền.
- FE chỉ nhận `href` bắt đầu bằng `/` (bỏ `//`, `/\`), hiện chữ của model như văn bản thuần.

**Luật 2 (không gọi HTTP đồng bộ trong đường nóng).** Trợ lý không nằm trên đường nóng nghiệp vụ nào: không phải mở bài, nộp bài hay ghi sổ cái. Nó gọi API công khai của **chủ dữ liệu** bằng token người dùng, đúng như FE gọi, nên không đọc bản sao nào. Cùng kiểu ngoại lệ có kiểm soát như lời gọi đóng dự án (dòng "Ngoại lệ có kiểm soát với luật 1 mục 4").

**Kho lịch sử: PostgreSQL riêng, `messages` chia phân vùng theo ngày UTC.**
- **Cấu trúc:** `PARTITION BY RANGE (created_at)`, PK `(id, created_at)`, chỉ mục `(conversation_id, seq)`.
  - Không FK, không phân vùng DEFAULT. Bảng cha tạo bằng SQL trong migration `KhoiTao`.
  - `seq` duy nhất trong một cuộc nhờ giữ lượt + `UPDATE conversations SET last_seq = last_seq + 1 … RETURNING`.
- **`PhanVungWorker`** chạy dưới `pg_try_advisory_xact_lock` (nhiều bản chỉ một bản làm), mỗi lượt:
  1. tạo trước phân vùng hôm nay → +3 ngày (cũng chạy một lần lúc khởi động, trước khi mở HTTP);
  2. bỏ phân vùng có ngày < hôm nay − `assistant.retention_days` (mặc định 30) — chỉ đụng tên đúng mẫu `messages_pYYYYMMDD` lấy từ `pg_inherits`;
  3. xoá `conversations` hết hạn theo lô `SKIP LOCKED`.

  Chu kỳ theo `assistant.cleanup_interval`.
- **Hệ quả:** xoá theo tuổi từng tin; cuộc kéo dài hơn 30 ngày mất các tin đầu.
- **Đã cân nhắc ClickHouse và bác bỏ.**
  - Ngang nhau ở xoá theo phân vùng; ClickHouse nén tốt hơn 3–5 lần.
  - Nhưng ClickHouse không có transaction / UNIQUE / cập nhật có điều kiện, nên giữ lượt và chống trùng phải thêm một kho nữa.
  - Nó cũng ghét nhiều lần ghi nhỏ (mỗi tin một part, phải gom lô / `async_insert`, ghi xong chưa chắc đọc lại thấy).
  - Danh sách cuộc của tôi phải dùng `ReplacingMergeTree` + `FINAL`; xoá một cuộc là mutation.
  - Cuối cùng, phải thêm một ClickHouse mới (không dùng chung `ch-gate`).
- **Ước lượng:** 1 triệu người dùng, 10 % hỏi mỗi ngày, 5 câu, ~600 byte / tin → ~0,6 GB / ngày, ~18 GB cho 30 ngày trên Postgres.

**Không dùng ml-svc.** Kiến thức là file JSON theo vai + trang trong assistant-svc (mỗi trang: nội dung nghiệp vụ, tab, đối tượng, công cụ ưu tiên, câu hỏi mẫu). Không nhúng vector, không lưu thêm gì ở ml-svc.

**Nạp model trước (`NapModelWorker`).**
- Lúc khởi động và mỗi 10 phút gửi `POST /api/generate {model, keep_alive: "30m"}` (không prompt → Ollama chỉ nạp model), để câu đầu không phải chờ nạp (~15 s).
- Tắt stack thì 30 phút sau Ollama tự nhả RAM.
- Lỗi chỉ log Warning, không chặn khởi động, không làm `/health/ready` đỏ.

**API** (`/assistant/...`, chi tiết `docs/tich-hop-frontend.md`):
- `POST/GET conversations`, `GET conversations/{id}/messages`, `POST conversations/{id}/messages`, `DELETE conversations/{id}`;
- `GET suggestions?page=` — câu hỏi mẫu của trang đang đứng.

**Số liệu.** `assistant_replies_total{role,outcome}`, `assistant_llm_seconds`, `assistant_tool_calls_total{tool,outcome}`, `assistant_page_context_total{role,matched}`, `assistant_partitions_created_total`, `assistant_partitions_dropped_total`.

**Kiểm thử.**
- Unit `Crowd.Assistant.Tests` (model giả bằng `HttpMessageHandler`; phần Postgres thật cần `DATN_TEST_PG`).
- E2E `tests/e2e/e2e_tro_ly.py`.
- Đánh giá chất lượng 30 câu: `experiments/tro-ly/`.

## 4. Dữ liệu chéo — ba luật cứng

Đây là chỗ dự án microservice hay vỡ nhất.

```
1. KHÔNG gọi HTTP / gRPC đồng bộ để lấy dữ liệu chéo trong ĐƯỜNG NÓNG.
   Việc nền (chấm, lô thống kê, xét gian lận) ĐƯỢC đọc thẳng từ chủ dữ liệu (mục 3.22).
2. Service cần field của service khác → ĐỌC VIEW của chủ dữ liệu (role chỉ SELECT view, mục 3.32);
   đọc nhiều thì nạp vào BỘ NHỚ + warm-up trước khi nhận việc. KHÔNG giữ bảng bản sao cập nhật bằng event.
       gate         ← project v_gate_projects / v_gate_samples / v_gate_gold,
                      ledger v_gate_budgets, link v_gate_links            (bộ nhớ, đường nóng mục 3.6)
       mọi service  ← admin v_settings                                    (bộ nhớ)
       notification ← identity v_contacts;  identity ← quality v_reputations;  ledger ← link v_referrals
       payment      ← ledger v_chuyen_cong (đối soát, 3.48);  payment ← identity v_user_status (màn chi tiền, 3.67)
       reco         ← project v_reco_projects / v_reco_exclusions / v_reco_owner_blocks /
                      v_reco_preview_samples                              (bộ nhớ + Redis, mục 3.39)
       (labeler_cache đã bỏ — mở bài hỏi identity qua gRPC, mục 3.24; thành viên cùng project_db — 3.21)
3. Màn hình gộp nhiều nguồn → frontend gọi song song nhiều API qua gateway (mỗi phần lỗi thì chỉ phần đó báo lỗi);
   số tổng hợp nặng (tổng quan admin) đọc bảng thống kê đã chốt sẵn (mục 3.57). Không nhồi vào service nghiệp vụ.
```

Nhờ luật 2, đường nóng của gate (traffic gấp ~100 lần) chỉ đọc bộ nhớ — không gọi service nào, không chạm DB — và vẫn chạy khi project-svc hay DB của nó tắt (giữ ảnh chụp đã nạp). Chỗ đọc không nằm ở đường nóng thì hỏi thẳng chủ dữ liệu qua gRPC, đọc nhiều thì thêm cache trong bộ nhớ (mục 3.22–3.24).

**Khi nào KHÔNG cần bản sao.** Bản sao tốn một bảng + consumer ở mỗi service cần nó. Nếu điều cần biết là sự thật **một chiều về chính người đang gọi** (email đã xác thực, người thuê đã được duyệt KYB) thì đưa vào **claim của access token** (`email_verified`, `kyb_verified`): service đọc thẳng từ token, không bảng, không event. Điều kiện: không bao giờ đảo chiều (token cũ mang `true` không được phép sai), và client làm mới token khi trạng thái đổi. Thứ có thể đảo chiều (bị khoá, bị chặn khỏi dự án) hoặc cấp độ / uy tín thì hỏi chủ dữ liệu lúc cần (mục 3.24). Ngoại lệ có chủ đích: claim `level` / `reputation` (3.39) chỉ để **lọc gợi ý** — cũ tối đa một đời token thì chỉ gợi ý lệch, nơi quyết định (bắt đầu làm bài) vẫn hỏi identity.

**Ví dụ luật 3 — trang tổng quan labeler** cần hồ sơ + bài đã làm + ví:

```
frontend ──┬─► GET /me/profile          (identity-svc)
           ├─► GET /tasks/me/attempts   (project-svc)
           └─► GET /ledger/me/balance   (ledger-svc)
           (3 lời gọi song song qua gateway; phần nào lỗi thì chỉ khung đó hiện lỗi)
```

Tổng quan admin không gọi vòng quanh các service: `TongHopThongKeWorker` chốt số theo ngày vào bảng thống kê của admin-svc, trang chỉ đọc bảng đó (mục 3.57).

Ranh giới đọc/ghi: quyết định **tiền bạc** luôn hỏi lại chủ sở hữu dữ liệu, không bao giờ đọc từ bản sao. Ví dụ hiện có của lời gọi đồng bộ giữa hai service nghiệp vụ: **quality đọc bài nộp / nhãn / bằng chứng uy tín qua gRPC** (mục 3.22, việc nền), **gate kéo mẫu của dự án bật cổng link qua gRPC lúc publish** (mục 3.23, việc nền — đường nóng vẫn đọc bản sao), **mở bài hỏi identity, kết quả dự án nhờ quality gộp, identity đọc số câu được chấp nhận, ledger đọc tên dự án** (mục 3.24), **rút tiền** (ledger hỏi identity tài khoản có bị khoá), **mời / vào dự án** (project hỏi identity hồ sơ labeler), **nhận mã giới thiệu** (link hỏi identity ngày đăng ký) — đều hiếm, không ở đường nóng. Kiểm tra trước khi đóng dự án (mục 3.4.1) nay nằm trong cùng database (mục 3.21).

---

## 5. Cross-cutting

| Mối quan tâm | Giải pháp |
|---|---|
| Outbox | Bảng `outbox(id, event_type, payload, occurred_at, published_at)` ghi cùng transaction nghiệp vụ; `BackgroundService` (C#) / worker (Python, Node) đẩy sang RabbitMQ. Event **đã gửi** bị xoá sau `outbox.retention` (mục 3.14, L1) |
| Idempotency | Bảng `processed_events(event_id PK, handler, processed_at)` ở mọi consumer; dấu vết bị xoá sau `consumers.processed_retention` (mặc định 14 ngày — dài hơn mọi lần giao lại) |
| Truy vết | `correlationId` sinh ở gateway, xuyên mọi hop và mọi event; OpenTelemetry (trace qua Collector → Tempo, số liệu Prometheus, `traceparent` đi trong header tin; mục 3.76). Jaeger đã bỏ |
| AuthN | JWT access 15 phút + refresh rotation. Gateway verify chữ ký; service verify claim. JWKS lấy từ identity-svc |
| AuthZ — chiều dọc | RBAC (FC-07), claim trong token, kiểm ở từng service |
| AuthZ — chiều ngang | `project_members` + **một predicate dùng chung** cho kiểm-một-bản-ghi và lọc-danh-sách (mục 3.8). Chống BOLA |
| Chuyển trạng thái | Máy trạng thái khai báo (định nghĩa trong code, validate lúc khởi động). **Bắt buộc optimistic concurrency**: `UPDATE ... WHERE id=:id AND state=:expected`, kiểm `rowcount`. Hook chạy trong cùng transaction hoặc qua outbox — xem `VD-D-11` |
| Đơn phê duyệt | 7 luồng duyệt (xác minh danh tính — gồm người thuê, KYB bỏ ở 3.50 —, publish, rút, tranh chấp, báo link, giới thiệu nghi lạm dụng; khiếu nại bài làm bỏ ở 3.63): mỗi service giữ bảng trạng thái và API duyệt của loại đơn nó sở hữu; ~~`admin-svc` nghe event dựng read model `approval_requests` để có MỘT màn hình duyệt (3.17)~~ — bỏ ở 3.33, mỗi loại duyệt ở trang riêng. Không dựng khung `IRequestProcessor` dùng chung — xem lý do ở 3.17 |
| Nhật ký nghiệp vụ | `state_histories(entity_type, entity_id, from, to, action, actor, at)` cho mọi vòng đời — phục vụ FL-09, FM-06. `diagnostic_logs` ghi đầu vào của mỗi lần tính CPM để trả lời "sao doanh thu thấp thế" (FS-07). Lỗi hệ thống đi Serilog/OTel, **không ghi vào DB** |
| Config | **Hai tầng** (mục 3.10): biến môi trường / appsettings chỉ giữ thứ gắn với hạ tầng (chuỗi kết nối, host, khóa bí mật, cổng, topology queue); **mọi tham số nghiệp vụ và vận hành** (phí, tự duyệt, hạn mức, thời hạn, chu kỳ worker, kích thước lô…) là setting do `admin-svc` quản, phát `setting.changed` |
| Migration | EF Core (C#) · Alembic (Python) · Prisma (Node) — mỗi service tự quản, chạy lúc khởi động |
| Kiểm thử | Unit + Testcontainers cho integration; contract test dựa trên `contracts/` |
| Định nghĩa event | `eventType` và `version` khai bằng `static abstract` ngay trong payload record (`IEventPayload`), không truyền chuỗi ma thuật. Gắn nhầm eventType cho payload là **lỗi biên dịch** |
| Hợp đồng nghiêm ngặt | `UnmappedMemberHandling = Disallow` cho **cả** envelope lẫn payload: trường lạ làm message rơi vào DLQ thay vì bị bỏ qua âm thầm. Hệ quả — thêm trường vào payload là **breaking change**, phải deploy đồng loạt. Chấp nhận có chủ đích, kèm điều kiện **cảnh báo độ sâu DLQ** (xem `VD-D-12`) |
| Payload record | Ở `Crowd.Contracts`, tách khỏi `BuildingBlocks` vì nhịp thay đổi khác nhau. Quy ước: `sealed record`, mọi thuộc tính `required` hoặc nullable, tiền là `long` số nguyên đồng — `Crowd.Contracts.Tests` quét reflection ép cả bốn luật |

---

## 6. Cấu trúc thư mục

```
datn/
├─ docs/
│  └─ kien-truc-backend.md
├─ contracts/                       ← hợp đồng giữa 3 ngôn ngữ
│  ├─ labeling/                     ← JSON Schema của tập nhãn + kết quả từng loại công cụ
│  └─ events/
│     ├─ envelope.schema.json
│     ├─ CATALOG.md                 ← danh mục event đầy đủ
│     └─ <event_type>.schema.json
├─ shared/
│  ├─ building-blocks/              ← Crowd.BuildingBlocks: hạ tầng dùng chung
│  │                                  envelope, outbox, idempotency, correlation, auth
│  ├─ contracts/                    ← Crowd.Contracts: ~55 payload record
│  ├─ labeling/                     ← Crowd.Labeling: TẬP NHÃN (LabelSchema: loại dữ liệu + công cụ)
│  │                                  và NHÃN (LabelPayload) — kiểm, chấm câu vàng, gộp kết quả
│  ├─ persistence/                  ← Crowd.BuildingBlocks.Persistence: outbox, idempotency (EF Core)
│  ├─ seeding/                      ← Crowd.Seeding: kịch bản dữ liệu mẫu (chỉ Development)
│  ├─ auth/                         ← Crowd.BuildingBlocks.Auth
│  └─ test/                         ← mọi project test của shared gom một chỗ
│     ├─ building-blocks-tests/
│     ├─ contracts-tests/           ← canh quy ước cho mọi payload
│     ├─ labeling-tests/
│     ├─ persistence-tests/
│     └─ seeding-tests/
├─ Directory.Build.props             ← thuộc tính chung mọi project C#
├─ Directory.Packages.props          ← Central Package Management: phiên bản gói ở MỘT chỗ
├─ datn.slnx
├─ services/
│  ├─ gateway/  identity/  project/  task/  annotation/
│  ├─ ledger/   payment/  link/      gate/     media/ notification/  admin/
│  ├─ quality/  ml/       fraud/     ← Python (FastAPI; quality: app/, migrations/*.sql, tests/)
│  └─ collab/                        ← Node/TS (Fastify + ws + Yjs)
├─ docker-compose.infra.yml         ← core + 15 container Postgres (theo profile)
└─ docker-compose.yml               ← 17 service nghiệp vụ
```

Bật hạ tầng theo phase đang làm:

```bash
docker compose -f docker-compose.infra.yml up -d                # core (6 container)
docker compose -f docker-compose.infra.yml --profile p0 up -d   # core + 4 DB của P0
docker compose -f docker-compose.infra.yml --profile all up -d  # core + 15 DB
```

### 6.1. Bố cục project theo độ phức tạp

Không áp một khuôn cho cả 13 service C#. **Tiêu chí:**

> Service có **quy tắc nghiệp vụ cần kiểm thử mà không cần database** → 4 project.
> Service chủ yếu là CRUD và gọi ra ngoài → 2 project.

| Bố cục | Project | Service |
|---|---|---|
| **4 project** | `X.Api` · `X.Domain` · `X.Infrastructure` · `X.Tests` | `ledger` · `project` · `task` · `annotation` · `payment` · `gate` |
| **2 project** | `X.Api` · `X.Tests` | `gateway` · `identity` · `link` · `media` · `notification` · `admin` |

Tổng: 6×4 + 6×2 = **36 project C#** (+ `Platform.BuildingBlocks`).

Lý do từng nhóm 4 project:

| Service | Logic cần test không cần DB |
|---|---|
| `ledger` | Ghi kép, bất biến `SUM = 0`, quy tắc escrow, làm tròn phần dư. Cũng là mục tiêu của `NC-B-01` (TLA+) và `NC-B-04` (DST) |
| `project` | Máy trạng thái vòng đời, công thức ký quỹ, orchestrator saga publish |
| `task` | Quy tắc eligibility, vòng đời lease, chuyển trạng thái redundancy |
| `annotation` | Validate payload đa hình theo `label_schema`, luồng duyệt/khiếu nại |
| `payment` | `Infrastructure` tách adapter VNPay/MoMo ra sau interface → **mock được cổng thanh toán trong test**, đây mới là lý do chính |
| `gate` | Chấm câu vàng và phát token — phải test được mà không cần ClickHouse lẫn Redis |

Service 2 project tổ chức nội bộ theo **lớp** kiểu controller/service/helper — không dùng Minimal API:

```
X.Api/
├─ Controllers/     ← [ApiController]: kiểm đầu vào (qua helper), gọi service, đổi kết quả thành mã HTTP
├─ Services/        ← nghiệp vụ; trả kết quả nghiệp vụ, không biết gì về HTTP
├─ Helpers/         ← hàm tĩnh dùng lại: validator, correlationId…
├─ Dtos/            ← hình dạng request/response
├─ Entities/        ← entity EF Core
├─ Settings/        ← lớp Options đọc từ appsettings
├─ Persistence/     ← DbContext, Configurations/, Migrations/
└─ Program.cs       ← composition root: đăng ký DI + AddControllers/MapControllers
```

Service 4 project cũng dùng Controllers ở tầng `Api`; nghiệp vụ nằm ở `Domain` (DDD) thay vì `Services/`.

Ba service Python (`quality`, `ml`, `fraud`) và một service Node (`collab`) có bố cục riêng, không thuộc bảng này.

**Quy ước đặt tên:** tiền tố sản phẩm `Crowd.` + tên service + vai trò → `Crowd.Ledger.Api`, `Crowd.Ledger.Domain`, …

**Một ngoại lệ bắt buộc (lịch sử — task-svc đã gộp vào project-svc, mục 3.21; namespace contract `Crowd.Contracts.Tasking` vẫn giữ vì cùng lý do):** `task-svc` từng có assembly là **`Crowd.Tasking.*`**, không phải `Crowd.Task.*`. Lý do là ràng buộc của C#: trong `namespace Crowd.Task.Api`, định danh `Task` phân giải về namespace `Crowd.Task` trước khi tới `System.Threading.Tasks.Task`, nên `async Task Foo()` không biên dịch được. Thư mục vẫn giữ `services/task/`, tên service, container và database vẫn là `task-svc` / `task_db` để khớp toàn bộ tài liệu.

**Đồ thị tham chiếu** (service 4 project):

```
Domain           ← không tham chiếu gì cả, kể cả BuildingBlocks (giữ thuần nghiệp vụ)
Infrastructure   → Domain, BuildingBlocks
Api              → Domain, Infrastructure, BuildingBlocks     (Api là composition root)
Tests            → Api, Domain
```

Service 2 project: `Api → BuildingBlocks`, `Tests → Api`.

---

## 7. Lộ trình

| Phase | Service dựng thêm | Kiểm chứng được |
|---|---|---|
| **P0** | gateway, identity, project, task, annotation | Chạy end-to-end **mọi loại dữ liệu** (ảnh, văn bản, âm thanh, video, cặp) với 15 loại công cụ nhãn trên 6 loại dữ liệu (mục 3.9, 3.15). Tạo dự án → upload → gán nhãn → xem kết quả, xuất JSON / CSV / COCO |
| **P1** | ledger, payment | Vòng tiền khép kín: nạp → ký quỹ → duyệt nhãn → hold → rút |
| **P2** | link, gate | Kênh thu thập thứ hai + chống lạm dụng (**đã có**, mục 3.6) |
| **P3** | quality | Chất lượng đo được bằng số: đồng thuận đa số theo từng loại công cụ, câu vàng kiểm tra, uy tín (**đã có**, mục 3.7; Krippendorff alpha / Dawid–Skene bỏ ở mục 3.42) |
| **P4** | ml, fraud | Pre-labeling + active learning (SAM để sau cùng) |
| **P5** | collab | Kênh thu thập thứ ba |
| **P6** | media, notification, admin | Watermark, audit, export thêm định dạng (YOLO, Pascal VOC, CoNLL), bảng quản trị; workspace frontend cho từng công cụ. **Đã có:** admin-svc (setting), notification-svc (thông báo + email), KYB và khoá tài khoản ở identity (mục 3.11) |

P0→P3 là lõi bảo vệ được của đồ án. Nếu thời gian ép, cắt SAM (FA-03) và collab realtime (mục 2.5) trước — tốn công nhất trên mỗi điểm giá trị.

### 7.1. Mở rộng sau đồ án

Đặc tả ở [Phần III](../dac-ta-he-thong-gan-nhan-cong-dong.md#phần-iii-hướng-phát-triển-mở-rộng). Các service dưới đây là **dự kiến**: ranh giới và datastore sẽ chốt bằng bảng phương án khi bắt đầu từng phase, giống cách đã làm với các phase trên.

| Phase | Nội dung | Service dự kiến | Tái dùng |
|---|---|---|---|
| **P7** | Chợ dữ liệu cơ bản (FD-01→07): phiên bản bộ dữ liệu, thẻ dữ liệu, công khai / bán, quyền truy cập, tải có dấu vân tay | `catalog-svc` (listing, phiên bản, entitlement, đơn hàng) | ledger (tiền, escrow), payment, media (xem trước có watermark), quality (chỉ số chất lượng) |
| **P8** | Gán nhãn để mở khóa + chia doanh thu cho labeler (FD-08, FD-09); đặt thêm nhãn (FD-10) | mở rộng `catalog-svc` + ledger (tài khoản phi tiền tệ cho lượt tải) | task, annotation, quality (câu vàng chống farm lượt), fraud |
| **P9** | Code mức 1 (FN-01→03) + cuộc thi (FX-01) | `code-svc` (notebook, phiên bản, fork), `competition-svc` (bài nộp, chấm điểm, bảng xếp hạng) | MinIO, escrow cho giải thưởng |
| **P10** | Chạy code trong sandbox, cho thuê dữ liệu/code (FN-04, FN-05) | `runner` (hàng đợi job, sandbox cô lập, cụm máy tách riêng) | entitlement của P7 |
| **P11** | Compute-to-data (FN-06) | mở rộng `runner` + kiểm duyệt output | — |

Thay đổi lớn nhất về kiến trúc nằm ở P10: lần đầu hệ thống **chạy code do người dùng viết**. Cụm chạy sandbox phải tách hẳn khỏi cụm nghiệp vụ (mạng, máy, quyền truy cập datastore). Đây là một ranh giới bảo mật mới, cần ghi thêm vào [sổ vấn đề](van-de-can-giai-quyet.md) khi tới phase đó.

---

## 8. Stack

```
C#       .NET 10 (LTS) · ASP.NET Core Web API (Controllers) · EF Core (Npgsql) · MassTransit
         Ocelot · FluentValidation · Serilog · OpenTelemetry
Python   FastAPI · Arq (Redis) · numpy/scipy/scikit-learn · PyTorch (SAM)
Node     TypeScript · Fastify · ws · Yjs (+ y-redis cho multi-instance)
Store    PostgreSQL 16 · Redis 7 · RabbitMQ 3.13 · MinIO
Vận hành Docker Compose (dev) · OpenTelemetry → Collector → Tempo · Prometheus + Grafana + Alertmanager · Mailpit (SMTP dev)
```
