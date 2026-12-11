# Kế hoạch: bổ sung báo cáo, tìm kiếm dự án bằng Elasticsearch, hồ sơ sở thích một dòng mỗi người, gate sang Kafka

Lập 10/12/2026. Cập nhật lần 2 cùng ngày: thêm tìm kiếm (G8) và hồ sơ sở thích (G9).
Trạng thái: Q1–Q6 **đã chốt theo đề xuất** (Q5–Q6 chốt 10/12/2026).

## 0. Hiện trạng

| Nội dung | Báo cáo / hệ thống hiện có | Thiếu |
|---|---|---|
| Giao tiếp giữa dịch vụ | `nd_c2.py` mục 2.1.3: REST, gRPC, RabbitMQ, Kafka mỗi cái khoảng một đoạn | Lý thuyết nền, so sánh, tiêu chí chọn, bảng "cặp dịch vụ nào dùng kênh nào, vì sao" |
| Thuật toán gợi ý | Chỉ nhắc tên | Toàn bộ lý thuyết + thiết kế + ví dụ số + số đo |
| Thiết kế từng dịch vụ | 3.3.2: biểu đồ lớp + CSDL của một số dịch vụ | Lưu gì / vì sao / giao tiếp / tải đo được / dữ liệu phình / phương án |
| Số đo hiệu năng | `docs/thi-nghiem/nc-b-06-hieu-nang.md` đo kiến trúc **cũ** (task-svc đã gộp, ledger đã bỏ khoá toàn cục ở 3.47) | Đo lại trên kiến trúc hiện tại |
| Tìm kiếm dự án | **Không có.** Labeler chỉ lướt feed / "Mới nhất" / "Đã thích". Elasticsearch đang có chỉ dùng chứa log (stack demo) | Toàn bộ tính năng |
| Sở thích labeler | `reco_db.labeler_affinity`: **một dòng cho mỗi (labeler, thẻ)** → số dòng = k × số labeler (k = số thẻ người đó từng chạm, thường 15–40). reco không nghe `tag.merged` → gộp thẻ để lại bộ đếm mồ côi | Thiết kế theo cách hệ thống lớn làm |
| web-bff | `services/web-bff` chỉ có `MapGet("/", "Hello World!")`; không trong compose, gateway không trỏ tới | Xoá sạch |

Sơ đồ mục 2 và câu "17 service" của `kien-truc-backend.md` đã cũ từ trước (còn task, annotation, collab, fraud). Hệ thống thật có **13 dịch vụ**.

## 1. Quyết định

### Đã chốt

| # | Nội dung | Chốt |
|---|---|---|
| Q1 | RabbitMQ → Kafka | **Chuyển thật `click.validated` + `gate.solved`**, đo trước / sau. Các luồng còn lại giữ RabbitMQ, báo cáo có bảng phân tích từng luồng |
| Q2 | Thực nghiệm gợi ý | Ví dụ số tính tay **và** mô phỏng labeler ảo (DB / ClickHouse riêng, xong thì xoá) |
| Q3 | Phạm vi đo tải | 5 đường nóng (đăng nhập, mở feed, nộp bài, vượt link → chi tiền, thông báo) **+ tìm kiếm** (thêm do G8) |
| Q4 | Mốc quy mô | 10 nghìn / 100 nghìn / 1 triệu người dùng đăng ký |

### Q5. Lưu hồ sơ sở thích — đã chốt theo đề xuất

| | Cách lưu | Số dòng ở 1 triệu labeler (k ≈ 30) | Dung lượng ước | Ghi chú |
|---|---|---|---|---|
| A | Giữ bảng dọc như hiện tại, thêm partition hash theo `user_id` | 30 triệu | ~4–6 GB (dòng + chỉ mục) | Ít việc nhất; vẫn là k × số người |
| **B** *(đề xuất)* | **Một dòng mỗi labeler**: `labeler_profile(user_id PK, counters bytea, updated_at, version)`. `counters` = vector thưa đóng gói, mỗi thẻ đã chạm 10 byte (chỉ số thẻ uint16 + a float32 + b float32). Kèm từ điển thẻ `tag_dictionary(idx, kind, code, merged_into)` chỉ thêm | 1 triệu | ~0,4–0,5 GB | Đúng kiểu "feature store": đọc một khoá, cache Redis là một chuỗi byte thay vì hash. Quên dần dùng **một** `updated_at` cho cả người vẫn chính xác (nhân hệ số quên là phép nhân đều trên mọi thẻ). Ghi: gom lô theo người, khoá dòng `FOR UPDATE` theo thứ tự `user_id` (không deadlock), tính trong C#. Nghe thêm `tag.merged` → cộng bộ đếm thẻ cũ vào thẻ đích |
| C | Vector nhúng học được (two-tower) + tìm láng giềng gần (ANN) | 1 triệu | ~0,3 GB (64 số / người) | Cần nhiều dữ liệu tương tác thật — hiện chỉ có seed. Ghi vào báo cáo là hướng phát triển, kèm ngưỡng nên chuyển (khi số dự án đang mở > ~50 nghìn, cần thêm tầng lấy ứng viên) |

### Q6. Tìm kiếm dự án — đã chốt theo đề xuất

| Câu hỏi | Lựa chọn | Đề xuất |
|---|---|---|
| Đặt ở đâu | A: **trong reco-svc** — reco đã có dự án trong RAM, luật "làm được không" (`DieuKienGoiY`), tập loại trừ trong Redis, dạng thẻ `FeedCard`. B: `search-svc` mới — tách bạch nhưng phải chép lại luật lọc và tập loại trừ (trái quyết định 3.24 "không viết một thuật toán hai lần") | **A** |
| Cụm Elasticsearch | A: dùng chung ES chứa log. B: **ES riêng cho tìm kiếm** (`es-search`, có mật khẩu) — log dồn dập không làm chậm tìm kiếm, khác hạn giữ / quyền; ES log chỉ có ở stack demo còn tìm kiếm cần ở cả dev | **B** |
| Bộ phân tích tiếng Việt | A: **sẵn có của ES**: tách theo khoảng trắng + chữ thường + `asciifolding` (bỏ dấu, đ → d), thêm trường ghép 2 âm tiết (shingle) để cụm từ đúng thứ tự xếp trên. B: plugin tách từ tiếng Việt (coccoc-tokenizer) — phải tự build image ES | **A** (không plugin; tiếng Việt vốn tách âm tiết bằng khoảng trắng) |
| Đồng bộ dữ liệu | Worker nạp RAM 30 giây của reco (và khi có event mở / đóng dự án) so băm từng dự án → `_bulk` dự án đổi, xoá dự án đóng. Đổi cấu trúc index: tạo index mới + đổi alias (không gián đoạn) | Như mô tả |

## 2. Các giai đoạn

### G0 — Bỏ web-bff

1. Xoá `services/web-bff/`, hai project + folder trong `datn.slnx`.
2. `docs/kien-truc-backend.md`: bỏ ô web-bff khỏi sơ đồ mục 2, dòng bảng 2.1, luật 3 mục 4 + ví dụ dashboard (viết theo cách làm thật: frontend gọi song song nhiều API qua gateway; tổng quan admin đọc bảng thống kê chốt — 3.57), cây thư mục, bảng số project; sửa câu đếm service thành 13.
3. `docs/co-so-du-lieu-va-api.md` dòng 26: xoá câu.
4. `tests/e2e/ket-qua/_deploy.txt` là log build lưu lại → sinh lại ở lần deploy kế tiếp (G10).
5. Kiểm: `dotnet build datn.slnx`; tìm "bff" chỉ còn trong lịch sử git (không viết lại lịch sử).

### G1 — Lý thuyết giao tiếp (Chương 2)

Mục cấp 2 mới **"2.2. Giao tiếp giữa các dịch vụ"** (mục 2.2 → 2.7 hiện có lùi số):
2.2.1 đồng bộ / bất đồng bộ, đảm bảo giao nhận (at-most / at-least / exactly-once), Outbox + Idempotent Consumer · 2.2.2 REST · 2.2.3 gRPC (HTTP/2, Protobuf, 4 kiểu gọi, deadline; 6 service `.proto` hiện có) · 2.2.4 RabbitMQ (AMQP, các loại exchange, ack / prefetch, quorum queue, DLX, ba loại kết quả xử lý 3.29) · 2.2.5 Kafka (log, partition, offset, consumer group, ISR, retention) · 2.2.6 Redis Stream · 2.2.7 bảng so sánh + tiêu chí chọn.

### G2 — Thuật toán gợi ý (Chương 2 lý thuyết + Chương 3 thiết kế + mô phỏng)

- Chương 2, mục mới "Cơ sở lý thuyết về hệ gợi ý": kiến trúc nhiều tầng của hệ lớn (lấy ứng viên → xếp hạng → xếp lại), lọc theo nội dung / cộng tác / lai và vì sao không dùng lọc cộng tác, Beta–Bernoulli + quên dần, xếp theo giá trị kỳ vọng, logistic / LightGBM / AUC, khai thác – khám phá, A/B + kiểm định hai tỉ lệ, HyperLogLog, feature store.
- Chương 3, mục mới "Thiết kế thuật toán gợi ý": pipeline, công thức, 21 đặc trưng, bảng hành vi → bộ đếm, luật xếp lại, phạt lướt qua, ví dụ số đầy đủ, mã giả, lưu hồ sơ theo Q5. Viết rõ hai câu người đọc hay hỏi: "số phút" là công sức ước tính (không phải giới hạn thời gian); "học" là học **cách cân 21 dấu hiệu** để đoán P(bấm làm), P(đạt) — mức hợp chỉ là một trong các dấu hiệu.
- Mục xử lý lỗi bất đồng bộ (DLQ) viết **theo luồng nghiệp vụ**: luồng bình thường → chỗ có thể hỏng → hệ quả với người dùng → cách xử lý (đăng dự án, chấm và trả tiền, cổng link, thông báo, hành vi gợi ý, chuẩn hoá media).
- Mô phỏng: N labeler ảo có sở thích ẩn; so "Mới nhất" / g1 / logistic theo tỉ lệ thấy → bắt đầu, tiền kỳ vọng / phút, độ phủ dự án mới, AUC. Chạy trên `reco_sim`, xong thì xoá.

### G3 — Bộ đo tải + đo nền

- k6 (ảnh `grafana/k6:0.54.0` có sẵn), kịch bản ở `experiments/tai/`, JSON tóm tắt + `docker stats` + chỉ số riêng (độ sâu queue, consumer lag, phiên Postgres chờ).
- 6 kịch bản theo Q3; tăng dần người ảo tới bão hoà; 1 và 3 instance; quy đổi ra số người dùng đồng thời theo mô hình hành vi.
- Đo trần broker: `rabbitmq-perf-test`, `kafka-producer/consumer-perf-test`.
- Kỷ luật đo: chạy một mình trên stack demo, gọi `127.0.0.1`, ghi CPU bộ sinh tải, **đo xong drop + seed lại**.

### G4 — gate sang Kafka

1. Trình phương án thiết kế trước khi code: chống trùng ở ledger / project (khoá `clickId`, id nhãn tất định đã có), message hỏng khi Kafka không có DLQ (log Error + đẩy sang topic `.dlt` + việc cần xử lý tay), gate còn cần outbox Postgres hay relay Redis Stream ghi thẳng Kafka bằng idempotent producer.
2. Code + hợp đồng + `CATALOG.md` + `kien-truc-backend.md`.
3. Unit + E2E cổng link + hồi quy đầy đủ.
4. Đo lại kịch bản vượt link → bảng trước / sau.

### G5 — Dữ liệu phình theo người dùng

Đo byte thật mỗi dòng (Postgres, ClickHouse `system.parts`, MinIO) → mô hình tăng trưởng theo động lực × hạn giữ → bảng ba mốc Q4 sau 1 tháng / 1 năm → kho nào chạm giới hạn trước → phương án theo thứ tự chi phí.

### G6 — Thẻ thiết kế 13 dịch vụ + mục 3.5

Mỗi dịch vụ một thẻ: trách nhiệm · lưu gì, ở đâu, vì sao · giao tiếp · đường nóng · tải đo được · phình dữ liệu · giới hạn và phương án. Mục mới **"3.5. Đánh giá hiệu năng và khả năng mở rộng"** (Kết luận chương thành 3.6).

### G7 — Hoàn thiện báo cáo

Hình PlantUML mới, biểu đồ matplotlib, KẾT LUẬN, chữ viết tắt, tài liệu tham khảo, `tao_bao_cao.py` → `word_pdf.ps1 -CapNhat`, đọc lại PDF; thay phần cũ của NC-B-06.

### G8 — Tìm kiếm dự án bằng Elasticsearch (theo Q6)

**Hạ tầng.** Container `es-search` (8.15, một nút, bật mật khẩu, heap 512 MB) ở cả `docker-compose.infra.yml` và `docker-compose.demo.yml`; user ứng dụng chỉ có quyền trên index `projects*`; `.env` thêm mật khẩu.

**Index `projects`** (đọc qua alias `projects`, index thật `projects_v1`):

| Trường | Kiểu | Dùng để |
|---|---|---|
| `name` | text (có dấu) + `.khong_dau` (asciifolding) + `.ghep` (shingle 2 âm tiết) + `search_as_you_type` | Tìm theo tên, ưu tiên khớp có dấu và đúng cụm |
| `description`, `tool_questions`, `class_names` | text + `.khong_dau` | Tìm theo mô tả, câu hỏi, tên lớp |
| `modality`, `domains`, `languages`, `tool_kinds`, `owner_id` | keyword | Lọc, đếm theo nhóm |
| `reward_vnd`, `slots`, `question_count`, `est_minutes` | số | Lọc khoảng, sắp xếp |
| `deadline`, `published_at` | date | Lọc, sắp xếp, ưu tiên dự án mới |
| `min_level`, `min_reputation`, `require_verified_identity`, `sensitive_content`, `is_private`, `require_entrance_test` | số / boolean | Lọc theo điều kiện của người tìm |

Chỉ index dự án **đang nhận bài**; dự án đóng bị xoá khỏi index ở vòng đồng bộ kế tiếp (≤ 30 giây, hoặc ngay khi có event).

**API (reco-svc, qua gateway).**
- `GET /projects/search?q=&modality=&domain=&language=&tool=&minReward=&maxMinutes=&deadlineBefore=&noEntranceTest=&sort=relevance|reward|deadline|newest&cursor=&pageSize=` → `{ items: FeedCard[], nextCursor, total, facets: {modality, domains, languages, tools} }`.
- `GET /projects/search/suggest?q=` → tối đa 8 tên dự án (gợi ý khi đang gõ).

**Truy vấn.**
- `bool.must`: `multi_match` trên `name^4, name.ghep^3, name.khong_dau^2, tool_questions^1.5, description, class_names`; trường không dấu có `fuzziness: AUTO` (gõ sai 1–2 ký tự vẫn ra).
- `bool.filter`: `accepting`; bộ lọc người dùng chọn; **điều kiện của người tìm** lấy từ claim của access token như feed đang làm (cấp, uy tín, đã xác minh, đủ tuổi) — cùng luật với `DieuKienGoiY.LamDuoc`; dự án riêng tư chỉ khi id nằm trong tập thành viên (Redis `ex:{u}`, mục `m:`).
- `bool.must_not`: dự án đã nộp / bị chặn / đã ẩn, người thuê đã chặn mình, dự án của chính mình.
- Sau khi ES trả về, reco kiểm lại `LamDuoc` trên RAM (chốt chặn thứ hai), dựng `FeedCard` như feed.
- Sắp xếp "Phù hợp nhất": điểm liên quan của ES; top 100 được nhân nhẹ với điểm gợi ý cá nhân (cùng `ChamDiem`) để hai người gõ cùng từ khoá thấy thứ tự hợp với mình.
- Phân trang bằng `search_after` (không dùng from / size sâu).
- ES sập → `503` với thông báo bằng lời; feed vẫn chạy (cô lập lỗi).

**Frontend** (`D:\learn\fe-datn`): ô tìm kiếm ở trang Chợ dự án (gợi ý khi gõ, debounce 250 ms), trang kết quả `/cho/tim-kiem?q=` dùng lại thẻ dự án của feed, bảng lọc + đếm theo nhóm, sắp xếp, cuộn vô hạn.

**Kiểm thử.** Unit: dựng truy vấn, ánh xạ điều kiện người tìm → bộ lọc. E2E `e2e_tim_kiem.py`: có dấu / không dấu / gõ sai, lọc + đếm nhóm, **dự án riêng tư không lộ cho người ngoài**, dự án đã nộp / đã ẩn không hiện, dự án vừa đóng biến mất ≤ 30 giây, ES tắt → 503 còn feed vẫn chạy. Tải: kịch bản tìm kiếm trong G3.

**Báo cáo.** Chương 2: Elasticsearch (chỉ mục đảo ngược, analyzer, BM25, shard / replica, near-real-time refresh). Chương 3: thiết kế index + truy vấn + đồng bộ, ảnh giao diện, số đo p95.

### G9 — Hồ sơ sở thích một dòng mỗi labeler (theo Q5)

1. Migration reco_db: `tag_dictionary`, `labeler_profile`; chuyển dữ liệu từ `labeler_affinity` rồi bỏ bảng cũ (DB chỉ có seed → drop + seed lại).
2. `BoDemStore` → gom lô theo người, `FOR UPDATE` theo thứ tự `user_id`, giải mã / cộng / mã hoá trong C#; giữ nguyên công thức quên dần và bảng trọng số hành vi.
3. Redis `aff:{u}`: chuỗi byte thay hash.
4. Consumer mới `reco-svc.tag-merged`.
5. Unit test: kết quả cộng / quên **trùng khớp** bản cũ trên cùng chuỗi hành vi; nhiều instance cộng cùng một người không mất lần nào. E2E `e2e_goi_y.py` chạy lại.
6. `kien-truc-backend.md` mục mới; báo cáo dùng số đo dung lượng trước / sau.
7. Sửa rủi ro phát hiện khi rà: Redis của reco chạy `allkeys-lru` nên khi đầy RAM có thể đẩy ra **chính stream `reco:events`** (mất hành vi chưa chuyển xuống DB). Kiểm mọi khoá cache đều có hạn → đổi sang `volatile-lru` (chỉ đẩy khoá có hạn; stream không có hạn nên không bị đẩy) + cảnh báo khi RAM > 80 %.

### G10 — Đóng gói

Hồi quy E2E đầy đủ (chạy một mình), deploy lại stack demo (sinh lại `_deploy.txt`), drop + seed lại, đề xuất thông điệp commit cho từng giai đoạn.

## 3. Thứ tự

```
G0 ─► G9 hồ sơ sở thích ─► G8 tìm kiếm ─► G3 đo nền ─► G4 Kafka ─► đo lại ─┐
G1, G2 (viết + mô phỏng), G5 (đo dung lượng) ──────────────────────────────┼─► G6 ─► G7 ─► G10
```

G9 và G8 làm trước khi đo, để số đo phản ánh hệ thống cuối. Báo cáo dài thêm khoảng 25–30 trang.

## 4. Rủi ro

- Một máy 16 luồng / 28 GB chạy cả bộ sinh tải, 13 dịch vụ, hai cụm ES → số tuyệt đối thấp hơn máy chủ thật; ghi rõ trong báo cáo.
- `click.validated` mang tiền; mất DLQ theo message → phương án xử lý message hỏng phải chốt ở G4.1.
- Dữ liệu đo / mô phỏng không được ở lại: drop + seed lại sau mỗi đợt.
- Dự án riêng tư lộ qua tìm kiếm là lỗi bảo mật → có test E2E riêng.
