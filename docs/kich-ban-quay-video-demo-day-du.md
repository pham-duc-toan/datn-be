# Kịch bản quay video demo — nghiệp vụ + kỹ thuật + vận hành

Mục tiêu: một bộ video cho thấy **mọi tính năng** của nền tảng và **mọi kỹ năng** của nhóm (microservice, hàng đợi, Kafka,
thanh toán, chấm điểm, gợi ý / tìm kiếm, chatbot, giám sát, xử lý sự cố, Kubernetes, kiểm thử).

Chia **3 tập** vì máy không đủ RAM chạy cả chatbot lẫn cụm Kubernetes cùng lúc (Docker 14 GB khi dùng chatbot, 20 GB khi dùng kind):

| Tập | Nội dung | Thời lượng | Cấu hình máy |
|---|---|---|---|
| 1 | Nghiệp vụ 3 vai: người thuê → admin → labeler → cổng link → chấm → trả tiền → chatbot | 22–28 phút | Stack demo + FE + Ollama + bộ giám sát |
| 2 | Góc nhìn đội kỹ thuật: log, số liệu, trace, hàng đợi, sự cố có chủ đích | 15–20 phút | Như tập 1 (quay ngay sau tập 1, dữ liệu tập 1 còn trên các bảng) |
| 3 | Kubernetes + kiểm thử + đo tải + kiểm chứng hình thức | 10–12 phút | Docker 20 GB, tắt Ollama, cụm kind |

Mỗi cảnh ghi: **Màn hình** (làm gì), **Nói** (lời thoại gợi ý — sửa theo giọng của mình), **Kỹ năng** (điểm cần người xem nhận ra).

---

## 0. Chuẩn bị trước khi bấm quay

### 0.1 Dựng sạch (khoảng 15 phút, làm trước 1 ngày để còn sửa)

```bash
cd /d/datn
python deploy/tao_env.py                                  # chỉ khi chưa có .env
docker compose -f docker-compose.demo.yml build
docker compose -f docker-compose.demo.yml down -v
MSYS_NO_PATHCONV=1 docker run --rm -v datn-demo_rabbitdata:/v alpine sh -c \
  'test -s /v/.erlang.cookie || head -c 32 /dev/urandom | od -An -tx1 | tr -d " \n" > /v/.erlang.cookie; chown 100:101 /v/.erlang.cookie; chmod 600 /v/.erlang.cookie'
docker compose -f docker-compose.demo.yml up -d
python tests/e2e/cho_san_sang.py                          # chờ mọi dịch vụ sẵn sàng
bash deploy/giam-sat/bat.sh --khong-cum                   # Prometheus, Grafana, Alertmanager, Tempo, OTel Collector
cd /d/learn/fe-datn && npm run dev                        # giao diện ở http://localhost:5173
```

Ollama phải đang chạy model `qwen3.5:4b` (chatbot). Hỏi thử một câu trước khi quay để model đã nạp sẵn (câu đầu tiên chậm).

**Không chạy E2E trong lúc quay** (E2E tạo dự án / đổi setting, lẫn vào hình). Nếu đã chạy thì seed lại như trên.

Admin đặt setting **`ops.alert_email` = `quan-tri@crowd.local`** ở `/admin/cai-dat` (mặc định trống → không gửi email cảnh báo hàng lỗi;
cảnh 2.6 cần email này). Cảnh báo của Alertmanager thì đã gửi vào Mailpit sẵn.

Bật thêm (chỉ dùng ở tập 2, cảnh 2.6) công cụ "Move messages" của RabbitMQ:
```bash
docker exec datn-demo-rabbitmq rabbitmq-plugins enable rabbitmq_shovel rabbitmq_shovel_management
```

### 0.2 Tài khoản (mật khẩu chung `Matkhau@123`)

| Vai | Email | Tình trạng trong seed |
|---|---|---|
| Admin | `admin@crowd.local` | — |
| Người thuê 1 | `nguoithue1@crowd.local` | Đã nạp 2.000.000 đ; nhiều dự án đang chạy, 1 dự án đã chấm xong, 1 dự án nháp sẵn sàng đăng |
| Người thuê 2 | `nguoithue2@crowd.local` | **Chưa có tiền**, có 1 lệnh chuyển khoản 1.000.000 đ chưa báo; dự án nháp "Khoanh vùng vật thể rác thải…" |
| Labeler 1 | `labeler1@crowd.local` | Đã đạt ở dự án "So sánh câu trả lời của trợ lý AI" → có tiền rút được ngay |
| Labeler 2 | `labeler2@crowd.local` | Đang làm dở bài |
| Labeler 3 | `labeler3@crowd.local` | **Chưa tham gia dự án nào** — dùng để quay tham gia + bài test đầu vào |
| Labeler (rev1) | `reviewer1@crowd.local` | Trượt ở dự án đã chấm (khác đa số) |

### 0.3 Cửa sổ và trình duyệt

Mỗi vai một hồ sơ trình duyệt riêng để không phải đăng xuất / đăng nhập trên hình:

| Cửa sổ | Dùng cho |
|---|---|
| Chrome hồ sơ 1 | Người thuê (nguoithue2, sau đó nguoithue1) |
| Chrome hồ sơ 2 | Admin |
| Edge | Labeler (labeler3, labeler1) |
| Cửa sổ ẩn danh | Khách vào cổng link |
| Chrome hồ sơ 3 — 8 tab ghim sẵn | Mailpit `127.0.0.1:18025` · Kibana `127.0.0.1:15601` · Grafana `127.0.0.1:13000` · Prometheus `127.0.0.1:19090` · Alertmanager `127.0.0.1:19093` · RabbitMQ `127.0.0.1:25672` · MinIO `127.0.0.1:19001` · Gateway `127.0.0.1:18080` |
| Terminal (Git Bash), chữ cỡ 16 | Lệnh docker / kubectl |

Đăng nhập công cụ: RabbitMQ `datn` + `RABBIT_PASSWORD` trong `.env`; MinIO `datn` + `MINIO_PASSWORD`; Grafana xem ẩn danh được
(sửa bảng: `admin` + mật khẩu trong `deploy/giam-sat/secrets/grafana.env`); Kibana, Mailpit, Prometheus không cần đăng nhập.
**Đừng để mật khẩu hiện trên hình** — đăng nhập sẵn trước khi quay.

Màn hình 1920×1080, zoom trình duyệt 110–125 %, tắt thông báo Windows (Focus assist), ẩn thanh dấu trang.

### 0.4 Tập dượt

Chạy hết kịch bản một lần không quay. Cảnh nào lỗi thì ghi lại, sửa, **seed lại** rồi mới quay thật (các cảnh nối tiếp nhau
theo dữ liệu: dự án đăng ở cảnh 1.4 được labeler làm ở cảnh 1.8, chấm ở cảnh 1.11).

---

## Tập 1 — Nghiệp vụ ba vai (22–28 phút)

### 1.0 Mở đầu (1 phút)

**Màn hình:** sơ đồ kiến trúc tổng thể trong báo cáo (chương 3) → terminal `docker ps --format "table {{.Names}}\t{{.Status}}" | head -40`.
**Nói:** "Nền tảng gán nhãn dữ liệu cộng đồng: người thuê đăng dự án và ký quỹ, labeler làm bài nhận thưởng, admin vận hành.
Hệ thống gồm 13 dịch vụ — 10 dịch vụ .NET và 3 dịch vụ Python — mỗi dịch vụ một cơ sở dữ liệu riêng, nói chuyện qua RabbitMQ, Kafka và gRPC."
**Kỹ năng:** kiến trúc microservice, database-per-service, đa ngôn ngữ.

### 1.1 Đăng ký tài khoản mới + xác thực email (1,5 phút)

**Màn hình:** Edge (chưa đăng nhập) → `/dang-ky` → tạo labeler mới → mở Mailpit → thư xác thực → bấm link → đăng nhập.
Vào `Tài khoản → Bảo mật` bật xác thực hai bước (quét QR bằng app điện thoại), đăng xuất, đăng nhập lại có hỏi mã.
**Nói:** "Email thật đi qua hàng đợi tới dịch vụ thông báo; ở môi trường demo thư rơi vào Mailpit."
**Kỹ năng:** luồng xác thực (JWT + refresh token), 2FA TOTP (bí mật mã hoá trong CSDL), gửi email bất đồng bộ.

### 1.2 Người thuê thiếu tiền → nạp bằng chuyển khoản (2 phút)

**Màn hình (Chrome 1, `nguoithue2`):** mở dự án nháp "Khoanh vùng vật thể rác thải…" → thử đăng → hệ thống báo thiếu tiền ký quỹ.
Vào **Ví** → lệnh chuyển khoản 1.000.000 đ đang chờ → bấm báo "đã chuyển". Chỉ ra hạn mức nạp tối thiểu / tối đa hiện trên form.
**Nói:** "Cổng VNPay / MoMo / ZaloPay đã tích hợp, chỉ bật khi có khoá merchant; demo dùng chuyển khoản thủ công có admin duyệt."
**Kỹ năng:** ký quỹ, ví, nhiều kênh thanh toán cấu hình bằng setting, webhook + đối soát.

### 1.3 Admin duyệt nạp tiền + xác minh CCCD (1,5 phút)

**Màn hình (Chrome 2, admin):** `/admin` tổng quan → `/admin/nap-tien` → duyệt lệnh của người thuê 2.
Quay lại Chrome 1: **ví tăng 1.000.000 đ** + thông báo hiện ngay góc màn hình (không cần tải lại trang).
Nếu có hồ sơ chờ: `/admin/xac-minh` duyệt CCCD.
**Nói:** "Tiền đi qua sổ cái kép (ledger) — mỗi bút toán có hai vế, đối soát hằng ngày; thông báo đẩy về trình duyệt qua WebSocket."
**Kỹ năng:** sổ cái kép, outbox + RabbitMQ, thông báo realtime.

### 1.4 Người thuê tạo dự án mới từ đầu (4 phút) — cảnh dài nhất, quay kỹ

**Màn hình (Chrome 1, `nguoithue1`):** `/du-an/moi`:
1. Chọn loại dữ liệu **ảnh**, đặt tên, thẻ lĩnh vực / ngôn ngữ.
2. Tab công cụ: thêm **Phân loại** + **Khung chữ nhật** (giới thiệu nhanh danh sách 14 công cụ: đa giác, điểm mốc, mặt nạ, NER, chép lời, đoạn thời gian, theo dõi đối tượng, so sánh cặp, xếp hạng…).
3. Tải lên vài ảnh (kéo thả) — checklist bên cạnh hiện "dữ liệu đang xử lý" rồi **tự chuyển sang xong** không cần F5.
4. Đánh dấu vài câu **câu vàng** kèm đáp án; bật **bài kiểm tra đầu vào**.
5. Bảo vệ dữ liệu (riêng tư / nhạy cảm); thưởng, số suất, hạn chót → màn tóm tắt ký quỹ + phí nền tảng.
6. Kênh tham gia: bật **cổng link** + ngân sách cổng link.
7. Gửi duyệt → tiền ký quỹ bị giữ (ví giảm).
**Nói:** "Ký quỹ giữ trước khi admin duyệt; từ chối hay huỷ thì tiền trả về. File tải thẳng lên kho đối tượng bằng link ký sẵn, không đi qua server."
**Kỹ năng:** form nhiều bước, upload presigned URL lên MinIO, xử lý file nền (media-svc Python), polling readiness, saga ký quỹ.

> Muốn ngắn hơn: dùng dự án nháp có sẵn "Đánh giá cảm xúc bình luận điện thoại" (đã đủ điều kiện), chỉ bật cổng link rồi gửi duyệt.

### 1.5 Admin duyệt dự án (1,5 phút)

**Màn hình (Chrome 2):** `/admin/du-an` → hàng chờ duyệt → mở dự án vừa gửi: dải "đủ điều kiện / còn thiếu", dữ liệu thật, câu vàng + đáp án, cấu hình tài chính → **Duyệt**.
Thử một dự án khác ("Nhận diện bệnh trên lá cây đậu") → **Từ chối** kèm lý do → người thuê thấy dự án về Nháp, ký quỹ trả lại.
**Kỹ năng:** quy trình duyệt, trạng thái dự án (máy trạng thái), hoàn tiền tự động.

### 1.6 Admin: cài đặt, thẻ, thông báo, mẫu bài toán (1,5 phút)

**Màn hình (Chrome 2):** `/admin/cai-dat` — đổi một setting (vd phí nền tảng hoặc ngưỡng đạt) → nói "các dịch vụ tự đọc lại setting, không khởi động lại";
`/admin/the` gộp hai thẻ chủ đề; `/admin/thong-bao` gửi thông báo toàn hệ thống → hiện ngay ở cửa sổ labeler; `/admin/mau` mẫu bài toán.
**Kỹ năng:** cấu hình tập trung (catalog setting có kiểm kiểu), event fan-out.

### 1.7 Labeler mới: chợ dự án, gợi ý, tìm kiếm (2 phút)

**Màn hình (Edge, `labeler3`):** `/cho` — danh sách **gợi ý theo sở thích** → `/cho/tim-kiem` gõ tiếng Việt có dấu / không dấu ("rac thai", "ghi âm"), lọc theo loại dữ liệu, thưởng, số câu → mở một dự án: **xem trước 1 mẫu** → thả tim (`/da-thich`).
**Nói:** "Tìm kiếm chạy trên Elasticsearch riêng; dự án đổi thì project-svc ghi vào hàng đợi đồng bộ cùng giao dịch, worker đẩy sang index — không mất cập nhật."
**Kỹ năng:** hệ gợi ý (hồ sơ sở thích, mô hình logistic — số mô phỏng ở báo cáo 3.3.5), Elasticsearch + analyzer tiếng Việt, pattern outbox cho index.

### 1.8 Tham gia + bài kiểm tra đầu vào + làm bài nhiều công cụ (4 phút)

**Màn hình (Edge, `labeler3`):**
1. Dự án "Phân loại rác thải – yêu cầu bài kiểm tra đầu vào" → làm bài test (thử thoát giữa chừng, mở lại thấy nút **Làm tiếp**, câu trả lời còn nguyên) → đạt → vào làm.
2. Khung làm bài: phím tắt, chuyển câu, lưu nháp tự động.
3. **Khung bảo vệ dữ liệu:** chuyển sang tab khác / mở công cụ dev → nội dung bị che + thông báo; quay lại thì hiện lại.
4. Nộp bài.
5. Đổi sang dự án vừa duyệt ở 1.5 (hoặc "Khoanh vùng…" sau khi người thuê 2 đăng) → vẽ **khung chữ nhật / khung xoay, đa giác, điểm mốc** trên canvas.
6. Nhanh: dự án ghi âm (sóng âm, chép lời, đánh dấu đoạn thời gian), dự án tiêu đề báo (bôi đoạn văn bản NER).
**Nói:** "Một bài gồm tất cả câu của dự án, nộp một lần; giữ suất có hạn, hết hạn tự trả suất cho người khác."
**Kỹ năng:** canvas react-konva, 14 công cụ gán nhãn, bảo vệ nội dung phía trình duyệt, giữ suất có hạn (lease).

### 1.9 Labeler tạo link rút gọn → khách vượt cổng link (2,5 phút)

**Màn hình:**
1. Edge (`labeler1`): `/link` → tạo link rút gọn tới một trang bất kỳ → copy link `/g/<mã>`.
2. Cửa sổ ẩn danh: mở link → đếm ngược → kiểm tra chống bot (Turnstile, khoá test luôn qua) → trả lời 1–3 câu gán nhãn nhỏ → được chuyển tới trang đích.
3. Edge: `/link/thong-ke` lượt click tăng, `/vi` tiền thưởng người tạo link tăng.
**Nói:** "Đây là đường nóng nhất hệ thống: gate-svc giữ dữ liệu cổng trong RAM + Redis, lượt hợp lệ đi qua **Kafka** (khoá theo người tạo link, idempotent producer) sang sổ cái để trả tiền và sang project để lưu nhãn. Kafka sập hay CSDL sập đều không mất lượt."
**Kỹ năng:** Redis Stream → Kafka relay, exactly-once về nghiệp vụ (chống trùng theo clickId), chống gian lận theo IP, crowdsourcing qua quảng cáo link.

### 1.10 Người thuê theo dõi + quản lý labeler (1,5 phút)

**Màn hình (Chrome 1, `nguoithue1`):** `/du-an/[id]` tab tiến độ → bài đã nộp → báo lỗi theo câu / loại câu → `/labeler-cua-toi` **chặn** một labeler (hộp thoại nói rõ bài đã nộp bị huỷ, không tính).
**Kỹ năng:** quyền theo chủ dữ liệu, sự kiện chặn lan sang gợi ý + thông báo.

### 1.11 Kết thúc dự án → chấm → trả thưởng (2,5 phút)

**Màn hình:**
1. Chrome 1: dự án "Phân loại rác thải sinh hoạt tại nguồn" (labeler 1 đã nộp) → **Kết thúc sớm** → trạng thái "Đang chấm".
   (labeler 2 còn làm dở ở dự án này — tập dượt trước xem dự án sang chấm ngay hay chờ hết hạn giữ suất; nếu phải chờ lâu thì quay
   kết thúc sớm ở dự án vừa làm ở 1.8 và cắt đoạn chờ.)
2. Chờ vài giây → "Hoàn thành". Mở dự án "So sánh câu trả lời của trợ lý AI" (đã chấm sẵn) để xem đầy đủ: đạt / trượt từng người, độ đồng thuận.
3. Edge (`labeler1`): `/bai-lam/[id]` kết quả, `/cap-do` uy tín + huy hiệu, `/vi` tiền thưởng → **rút tiền**.
4. Chrome 2 (admin): `/admin/rut-tien` duyệt → `/admin/chi-tien` đánh dấu đã chi → labeler nhận thông báo.
**Nói:** "Chấm theo đa số có trọng số uy tín cộng câu vàng — thuật toán Dawid–Skene ở quality-svc (Python); câu trả lời mở so theo nghĩa bằng vector nhúng do ml-svc tính (ml-svc sập thì tự hạ xuống so chữ). Ký quỹ dư tự trả về người thuê."
**Kỹ năng:** thuật toán đồng thuận, saga nhiều bước qua sự kiện, sổ cái kép, quy trình chi tiền có kiểm soát.

### 1.12 Kết quả cho người thuê: xuất dữ liệu + thống kê chi tiêu (1,5 phút)

**Màn hình (Chrome 1):** dự án đã hoàn thành → **Xuất** COCO / YOLO / VOC (ảnh), CoNLL (văn bản), CSV / JSONL → mở file tải về.
`/chi-tieu` → biểu đồ theo tháng → **xuất PDF** bảng kê phí.
**Kỹ năng:** nhiều định dạng xuất chuẩn ML, sinh PDF.

### 1.13 Admin: gian lận, người dùng, nhật ký truy cập (1,5 phút)

**Màn hình (Chrome 2):** `/admin/gian-lan` (bài nghi gian lận do quality-svc gắn cờ) → xác nhận + khoá tài khoản → `/admin/nguoi-dung` thấy tài khoản bị khoá.
`/admin/lich-su-request` lọc theo mã người dùng vừa khoá → thấy từng request vào và **request ra dịch vụ ngoài** do thao tác đó gây ra.
**Nói:** "Lịch sử request ghi qua Kafka vào ClickHouse — kho cột, truy vấn hàng triệu dòng vẫn nhanh."
**Kỹ năng:** phát hiện gian lận, ClickHouse, audit.

### 1.14 Trợ lý trò chuyện cho 3 vai (2 phút)

**Màn hình:** mở khung trợ lý ở cả ba cửa sổ:
- Labeler: "Dự án nào hợp với tôi?" → trả lời có **thẻ dự án** bấm được. Đứng ở trang làm bài hỏi "làm sao vẽ khung xoay?" → trả lời theo đúng trang.
- Người thuê: "Dự án của tôi còn bao nhiêu suất?" → số liệu thật.
- Admin: "Có bao nhiêu lệnh rút đang chờ?" → kèm nút mở trang.
- Hỏi trợ lý làm hộ một việc ghi (vd "duyệt giúp lệnh rút") → trợ lý **không làm**, chỉ dẫn tới trang.
**Nói:** "LLM chạy tại máy (Ollama, 4 tỉ tham số), chỉ được gọi API đọc của đúng vai đang đăng nhập — không thể làm thay thao tác ghi. Lịch sử lưu 30 ngày, bảng chia phân vùng theo ngày."
**Kỹ năng:** tool-calling LLM, phân quyền theo vai, ngữ cảnh trang, partition PostgreSQL.

---

## Tập 2 — Góc nhìn đội kỹ thuật (15–20 phút)

Quay ngay sau tập 1 để các bảng còn số liệu. Mở đầu nói: "Phần này là những gì đội kỹ thuật dùng khi vận hành — người dùng cuối không thấy."

### 2.1 Bản đồ công cụ (1 phút)

**Màn hình:** lướt 8 tab đã ghim (mục 0.3). Một câu cho mỗi tab:

| Công cụ | Trả lời câu hỏi |
|---|---|
| Kibana | Dịch vụ nào ghi lỗi gì, lúc nào? |
| Grafana | Hệ thống đang khoẻ không, chậm ở đâu, tiền có lệch không? |
| Tempo (trong Grafana) | Một request cụ thể đi qua những dịch vụ nào, chậm ở bước nào? |
| Prometheus / Alertmanager | Luật cảnh báo nào đang bắn, gửi cho ai? |
| RabbitMQ | Hàng đợi nào tồn, tin nào bị lỗi (hàng `.dlq`)? |
| MinIO | File dự án nằm ở đâu? |
| Mailpit | Email người dùng + email cảnh báo đội kỹ thuật |

### 2.2 Trace một lần nộp bài xuyên dịch vụ (3 phút) — cảnh "ăn điểm" nhất

**Màn hình:**
1. Edge (labeler) nộp một bài.
2. Grafana → **Explore** → nguồn Tempo → tìm theo `service.name = gateway`, thời gian 5 phút gần nhất → mở trace của `POST …/submit`.
3. Chỉ trên biểu đồ thác: gateway → project-svc → câu lệnh SQL (Npgsql) → ghi outbox → **span gửi RabbitMQ** → span nhận ở quality / reco / notification (cùng một trace dù đi qua hàng đợi).
4. Bấm span có log → nhảy sang **log cùng `trace_id`** (nguồn "Nhật ký (Elasticsearch)").
**Nói:** "`traceparent` W3C được lưu cùng dòng outbox nên kể cả tin gửi sau vài giây vẫn nối đúng trace gốc. Collector lấy mẫu theo đuôi: giữ 100 % trace lỗi hoặc chậm hơn 1 giây, 10 % còn lại."
**Kỹ năng:** OpenTelemetry, distributed tracing qua message broker, tail sampling, liên kết log ↔ trace.

### 2.3 Kibana: tra log (2 phút)

**Màn hình:** Kibana → Discover → data view **Crowd logs** → lọc:
- `container.name : "datn-demo-project"` — log một dịch vụ.
- `app.LogLevel : Error` — mọi lỗi toàn hệ thống.
- dán `app.trace_id : "<id từ cảnh 2.2>"` — mọi dòng log của một request trên mọi dịch vụ.
**Nói:** "Mỗi dịch vụ ghi một dòng JSON, Filebeat gom từ Docker, Elasticsearch giữ 7 ngày theo ILM."
**Kỹ năng:** ELK, log có cấu trúc, ILM.

### 2.4 Grafana: 4 bảng điều khiển (3 phút)

**Màn hình:** thư mục "Đồ án DATN":
- **Tổng quan dịch vụ** — yêu cầu/giây, tỉ lệ 5xx, p95/p99 từng dịch vụ, CPU/RAM.
- **Luồng nghiệp vụ** — số bài nộp (thấy cột tăng đúng lúc quay tập 1), hàng chờ chấm, outbox tồn + tuổi tin cũ nhất, tin nhận ok/retry/dead, hàng đợi RabbitMQ, **Kafka lag**, lượt vượt link, SLO.
- **Tiền** — nạp theo kênh / kết quả, trả thưởng, số ngày đối soát lệch.
- **Cụm Kubernetes** — để dành tập 3.
**Nói:** "Số liệu nghiệp vụ đặt tên `crowd_*`, cấm nhãn theo userId / projectId để số chuỗi không phình theo người dùng."
**Kỹ năng:** Prometheus metrics, RED method, SLO + error budget, quản lý cardinality.

### 2.5 Prometheus + Alertmanager (1 phút)

**Màn hình:** Prometheus → **Status → Targets** (mọi dịch vụ + exporter UP) → **Alerts** (30 luật, chia nhóm dịch vụ / nghiệp vụ / hạ tầng / cụm / SLO) → mở `docs/runbook-canh-bao.md` chỉ một luật có hướng dẫn xử lý.
**Kỹ năng:** alerting có runbook.

### 2.6 Sự cố có chủ đích #1: CSDL gợi ý sập → tin vào hàng lỗi → cảnh báo → chạy lại (4 phút)

**Màn hình + lệnh:**
```bash
docker stop datn-demo-db-reco
```
1. Edge (labeler) bắt đầu làm / nộp một bài (việc nghiệp vụ chính **vẫn chạy** — chỉ phần ghi sở thích bị ảnh hưởng). Chợ dự án lỗi trong lúc sập — nói rõ đây là hành vi đã ghi trong `docs/tong-hop-dlq.md`.
2. Chờ ~70 giây (đủ số lần thử lại) → RabbitMQ → **Queues**, lọc `dlq` → hàng `reco-svc…dlq` có tin.
3. Kibana: `app.LogLevel : Error and app.Message : DLQ`.
4. Mailpit: email cảnh báo hàng lỗi gửi `quan-tri@crowd.local` (sau tối đa 1 phút — `ops.dlq_check_interval`).
5. Grafana "Luồng nghiệp vụ": cột `dead` tăng; Alertmanager có cảnh báo `KhoDuLieuMatKetNoi`.
6. Sửa:
```bash
docker start datn-demo-db-reco
```
   RabbitMQ → mở hàng `.dlq` → **Move messages** về hàng chính → hàng lỗi về 0, chợ dự án hoạt động lại.
**Nói:** "Không mất tin: thử lại giãn cách, hết lượt thì cô lập vào hàng lỗi, báo đội kỹ thuật, sửa xong phát lại. Xử lý lặp lại an toàn nhờ bảng `processed_events`."
**Kỹ năng:** retry + DLQ, idempotent consumer, quan sát đủ 3 trụ (log, metric, alert), quy trình sự cố.

### 2.7 Sự cố có chủ đích #2: Kafka sập giữa lúc khách vượt link (2 phút)

```bash
docker stop datn-demo-kafka
```
Cửa sổ ẩn danh vượt link 2–3 lần → **khách vẫn qua bình thường** (gate giữ lượt trong Redis Stream). Ví người tạo link chưa tăng.
```bash
docker start datn-demo-kafka
```
Sau ~30 giây ví tăng **đúng số lượt, không trùng**. Grafana: Kafka lag nhô lên rồi về 0.
**Kỹ năng:** chịu lỗi broker, at-least-once + chống trùng = đúng một lần về tiền.

> Kịch bản tự động tương ứng: `tests/e2e/e2e_kafka_pha_hoai.py` (tắt Kafka / CSDL ledger / project giữa chừng). Không chạy trên hình — chỉ mở file nói "đã tự động hoá".

### 2.8 Kiểm tra sống, MinIO (1,5 phút)

Dịch vụ link mở cổng ra máy (18107) nên dùng nó minh hoạ (container .NET không có `curl`, mở bằng trình duyệt):
1. Mở `http://127.0.0.1:18107/health/live` và `/health/ready` → 200.
2. `docker stop datn-demo-db-link` → F5 `/health/ready` → **503** kèm lý do ngắn (tên phép kiểm, không lộ chuỗi kết nối); `/health/live` **vẫn 200**
   (CSDL sập không được làm Kubernetes giết pod).
3. `docker start datn-demo-db-link` → về 200.
4. Gateway công khai `127.0.0.1:18080/health/ready` trả 404 — đường kiểm tra không mở ra ngoài.
5. MinIO console: bucket dữ liệu dự án, file gốc + bản xem trước.

**Kỹ năng:** liveness / readiness tách biệt, không lộ thông tin nội bộ.

---

## Tập 3 — Kubernetes, kiểm thử, đo tải (10–12 phút)

Chuẩn bị: tắt Ollama, đặt Docker 20 GB, rồi:
```bash
bash deploy/k8s/scripts/dung-cum.sh
bash deploy/k8s/scripts/tao-secret.sh
bash deploy/k8s/scripts/nap-image.sh
bash deploy/k8s/scripts/tam-dung-compose.sh
bash deploy/k8s/scripts/cai-dich-vu.sh
bash deploy/giam-sat/bat.sh                  # lần này KHÔNG có --khong-cum
```
Giao diện trỏ vào gateway trong cụm `127.0.0.1:28080` (đổi biến môi trường API của FE trước khi quay, tập dượt trước).

### 3.1 Cụm và chart (2 phút)

**Màn hình:**
```bash
kubectl --context kind-datn get nodes
kubectl --context kind-datn -n datn get deploy,hpa,pdb
kubectl --context kind-datn -n datn get pods -o wide        # mỗi dịch vụ ≥ 2 bản, rải trên 2 nút worker
```
Mở `deploy/k8s/charts/dich-vu` — **một chart dùng chung cho 13 dịch vụ**, mỗi dịch vụ chỉ một file values.
**Nói:** "Mô hình lai: dịch vụ ứng dụng chạy trong cụm, kho dữ liệu vẫn ở compose, nối bằng mạng Docker chung — không phải đổi một tên host nào."
**Kỹ năng:** Helm, probe, PDB, HPA, topology spread, Secret không nằm trong manifest.

### 3.2 Tự lành + cập nhật không gián đoạn (3 phút)

Chia đôi màn hình: trái `kubectl … get pods -w`, phải labeler đang thao tác trên giao diện.
```bash
kubectl --context kind-datn -n datn delete pod -l app.kubernetes.io/name=project --wait=false   # xoá 1 pod: pod mới lên, người dùng không thấy lỗi
kubectl --context kind-datn -n datn rollout restart deploy/gateway                               # cập nhật cuốn chiếu
```
**Nói:** "`maxUnavailable: 0` + `preStop` 8 giây: pod cũ được gỡ khỏi Service trước khi tắt, request đang chạy không bị cắt."
Grafana bảng **Cụm Kubernetes**: khởi động lại, pod theo trạng thái.

### 3.3 Tự giãn số bản theo tải (3 phút)

```bash
PYTHONIOENCODING=utf-8 E2E_PROFILE=k8s python tests/e2e/e2e_k8s.py     # có bước HPA: k6 bơm tải vào gateway / project
```
Song song: `kubectl --context kind-datn -n datn get hpa -w` → số bản tăng từ 2 lên 4 khi CPU vượt 70 %, hết tải thì giảm.
(Bộ này chạy cả 5 phần — quay đoạn HPA, phần còn lại tua nhanh.)
**Kỹ năng:** autoscaling, kiểm thử trên cụm thật.

### 3.4 Chất lượng phần mềm (2–3 phút, phần lớn là màn hình kết quả)

| Màn hình | Nói |
|---|---|
| `dotnet test` một project (vd building-blocks) chạy trên hình; mở số tổng | "Hơn 1.200 unit test .NET, gần 300 pytest" |
| `tests/e2e/ket-qua/hoi_quy_15_12.log` — dòng tổng | "49 bộ E2E, 2.200 phép kiểm trên stack thật, 0 lỗi" |
| `python tests/e2e/e2e_tim_kiem.py` chạy trực tiếp (~1 phút, chạy trên stack compose — quay ở tập 2 nếu cụm đang bật) | "E2E gọi API thật qua gateway, không mock" |
| `spec/tla/TienVaDongDuAn.tla` + kết quả TLC | "Mô hình hoá luồng tiền và đóng dự án bằng TLA+: kiểm 250 nghìn trạng thái, 5 biến thể lỗi cố ý đều bị bắt" |
| `experiments/tai/ket-qua/nen-1-ban/bang.md` | "Đo tải bằng k6, 6 kịch bản, tăng theo bậc" |
| `experiments/du-lieu/ket-qua/tang-truong.md` | "Ước tính dung lượng tới 1 triệu người dùng: kho nào chạm trần trước" |
| `experiments/tro-ly/ket-qua.md` | "Đánh giá chatbot 30 câu: chọn đúng công cụ 29/30" |

### 3.5 Trả máy về compose

```bash
bash deploy/k8s/scripts/go-dich-vu.sh
bash deploy/k8s/scripts/bat-lai-compose.sh
```

### Kết (30 giây)

Màn hình bảng kỹ năng ở mục 4. "Cảm ơn thầy cô / người xem."

---

## 4. Bảng đối chiếu kỹ năng ↔ cảnh (dùng để kiểm đã quay đủ)

| Kỹ năng | Cảnh |
|---|---|
| Microservice, CSDL riêng mỗi dịch vụ, .NET + Python | 1.0, 3.1 |
| Xác thực JWT, 2FA, email | 1.1 |
| Thanh toán, ví, sổ cái kép, đối soát | 1.2, 1.3, 1.11, 2.4 |
| Upload file lớn qua presigned URL, xử lý media nền | 1.4, 2.8 |
| Máy trạng thái dự án, saga ký quỹ / hoàn tiền | 1.4, 1.5, 1.11 |
| Cấu hình tập trung đọc lại nóng | 1.6 |
| Gợi ý + Elasticsearch | 1.7 |
| 14 công cụ gán nhãn trên canvas, bảo vệ nội dung | 1.8 |
| Kafka, Redis Stream, chống trùng, chống gian lận | 1.9, 2.7 |
| Đồng thuận Dawid–Skene, câu vàng, uy tín, so nghĩa câu mở bằng vector nhúng | 1.11 |
| Xuất COCO / YOLO / VOC / CoNLL, PDF | 1.12 |
| ClickHouse, audit, phát hiện gian lận | 1.13 |
| LLM tool-calling, phân quyền theo vai | 1.14 |
| Thông báo realtime WebSocket | 1.3, 1.6 |
| OpenTelemetry trace qua hàng đợi | 2.2 |
| ELK | 2.3, 2.6 |
| Prometheus, Grafana, SLO, Alertmanager | 2.4, 2.5, 2.6 |
| Retry, DLQ, phát lại, idempotent | 2.6, 2.7 |
| Health check | 2.8, 3.2 |
| Kubernetes: Helm, HPA, PDB, rollout | 3.1–3.3 |
| Unit / E2E / TLA+ / đo tải / ước tính dung lượng | 3.4 |

## 5. Lỗi hay gặp khi quay

| Hiện tượng | Xử lý |
|---|---|
| RabbitMQ không lên sau `down -v` (eacces `.erlang.cookie`) | Chạy lại lệnh ghi cookie ở 0.1 rồi `up -d` |
| Gọi `localhost` bị treo | Dùng `127.0.0.1` |
| Chatbot trả lời chậm / vụng ở câu đầu | Hỏi khởi động trước khi quay; cắt đoạn chờ khi dựng video |
| Thông báo không hiện realtime | Kiểm `NOTIFICATION_TICKET_KEY` trong `.env`; F5 một lần |
| Target Prometheus DOWN | Image cũ chưa có `/metrics` → build lại image |
| Sau cảnh sự cố còn tin trong `.dlq` | Move messages hoặc seed lại trước lần quay sau |
| Cụm kind mất kết nối kho dữ liệu sau khi Docker khởi động lại | `bash deploy/k8s/scripts/ket-noi-mang.sh` |
