# Kịch bản quay video demo — bản 20 phút

Mục tiêu: **một video khoảng 20 phút**. Phía giao diện: đi qua **mọi màn hình** của ba vai (người thuê, labeler, admin).
Phía backend / vận hành: **Kibana + Elasticsearch, Grafana (kèm trace), hàng lỗi (DLQ), Prometheus, Alertmanager**, cộng MinIO và kiểm tra sống.
Bản đầy đủ (khoảng 1 giờ, chia 3 tập, có lệnh dựng máy và bảng lỗi hay gặp) ở `docs/kich-ban-quay-video-demo-day-du.md` —
phần chuẩn bị máy, tài khoản, cửa sổ trình duyệt dùng lại nguyên từ đó (mục 0).

## Vì sao rút được từ 1 giờ xuống 20 phút

| Bản đầy đủ | Bản 20 phút |
|---|---|
| 3 tập riêng | **Một video liền**; app Android quay riêng thành đoạn ngắn rồi ghép vào |
| Mở đầu bằng sơ đồ kiến trúc, quay đăng ký → xác thực email → đăng nhập → bật xác thực hai bước | **Không quay sơ đồ, không quay đăng nhập**: mọi cửa sổ đã đăng nhập sẵn; màn đăng ký, quên mật khẩu, bảo mật chỉ mở ra cho thấy |
| Làm mọi thứ từ đầu trên hình (tạo dự án, tải dữ liệu…) | **Dữ liệu seed có sẵn tới ngay trước bước cần quay**; trên hình chỉ làm bước tạo ra kết quả |
| Chờ trên hình (chấm bài, chatbot trả lời) | **Cắt mọi đoạn chờ khi dựng**; thao tác lặp tua 2× |
| Phần kỹ thuật là tập riêng, quay lại thao tác | **Màn kỹ thuật bám ngay sau hành động vừa làm** (nộp bài → trace + log của chính lượt nộp đó; tải ảnh → file trong MinIO) |
| Các ca cố tình gây lỗi (tắt CSDL, tắt Kafka, xoá pod, bơm tải), Kubernetes | **Không quay**; mỗi công cụ vận hành xem ở trạng thái chạy bình thường. Kubernetes là hướng phát triển trong báo cáo nên không đưa vào video |
| Phần kiểm thử, TLA+, đo tải, ước tính dung lượng | **Bỏ khỏi video** (đã có trong báo cáo) |

**Dữ liệu chỉ dùng seed thật** (37 dự án lấy từ bộ dữ liệu công khai, xem `shared/seeding/du-lieu-that/NGUON-DU-LIEU.md`):
trên hình không gõ chữ thử, không tải ảnh lạ, không tạo bản ghi giả; màn nào cần nhập thông tin cá nhân (đăng ký, CCCD, mã mời)
thì **chỉ mở cho thấy, không gửi**. Chỗ nào cần nhập thì nhập nội dung thật ghi sẵn trong kịch bản. Quay xong thì seed lại (drop + reseed).

Quy tắc khi quay: **nói trong lúc tay đang làm**, không dừng lại giải thích; mỗi cảnh một câu nói về kỹ năng là đủ.
Màn chỉ "cho thấy" thì lướt 5–10 giây, không nói riêng. Ghi hình thực tế khoảng 35 phút, sau khi cắt còn khoảng 20 phút.

---

## 0. Chuẩn bị (làm trước khi bấm quay)

Dựng máy, tài khoản, cửa sổ trình duyệt: như mục 0.1 – 0.3 bản đầy đủ. Làm thêm:

| # | Việc chuẩn bị | Dùng ở cảnh |
|---|---|---|
| 1 | **Đăng nhập sẵn** mọi cửa sổ: Chrome 1 `nguoithue2` (tab 2 `nguoithue1`), Chrome 2 admin, Edge `labeler3` (tab 2 `labeler1`); cửa sổ ẩn danh để trống | toàn bộ |
| 2 | Edge `labeler3` **chưa từng mở trang làm bài** trên trình duyệt này (để tour hướng dẫn tự bật ở B3); nếu đã mở thì xoá dữ liệu trang web của `127.0.0.1:5173` | B3 |
| 3 | Hỏi trợ lý một câu ở mỗi vai để mô hình đã nạp sẵn | E |
| 4 | Có sẵn trong seed, **không tạo thêm**: dự án nháp "Khoanh vùng vật thể rác thải…" của `nguoithue2` (6 ảnh TrashNet + tập nhãn, chưa có câu vàng) và lệnh chuyển khoản 1.000.000 đ chưa báo | A1, A2 |
| 5 | Chép `shared/seeding/du-lieu-that/anh/rac-thai/metal101.jpg` (ảnh TrashNet thật, chưa thuộc dự án này) ra Desktop, đổi tên `rac-thai-07.jpg` (tên gốc lộ đáp án) | A2 |
| 6 | Mở sẵn tab: một bài ghi âm và một bài tiêu đề báo của `labeler3` | B4 |
| 7 | Đoạn **Android** do bạn làm Android quay màn hình điện thoại | G |
| 8 | Ghim tab công cụ (Chrome hồ sơ 3): Grafana, Kibana, Prometheus, Alertmanager, RabbitMQ, MinIO (đã đăng nhập), `127.0.0.1:18107/health/ready` | A2, F |

---

## Phân bổ thời gian

| Phần | Nội dung | Thời lượng |
|---|---|---|
| 0 | Màn công khai: đăng ký, quên mật khẩu | 0:20 |
| A | Người thuê + admin: nạp tiền, đăng dự án, MinIO, admin duyệt và vận hành | 4:30 |
| B | Labeler: chợ, bài test, tour + tập công cụ, làm bài, bảo vệ nội dung, việc của tôi, link | 5:30 |
| C | Chấm, chặn labeler, cấp độ, rút tiền, thông báo, tài khoản, gian lận, lịch sử request | 3:30 |
| E | Trợ lý trò chuyện 3 vai | 1:00 |
| F | Backend / vận hành: trace, Kibana + ES, Grafana, Prometheus, Alertmanager, DLQ | 4:30 |
| G | Ứng dụng Android | 0:45 |
| | **Tổng** | **khoảng 20:00** |

---

## 0. Màn công khai (0:20)

- Cửa sổ ẩn danh → `/dang-ky`: lướt form (chọn vai người thuê / người gán nhãn) → `/quen-mat-khau`. **Không gửi**.
- **Nói:** "Đăng ký có xác thực email, quên mật khẩu gửi link qua email; các tài khoản trong video đã đăng nhập sẵn."

## A. Người thuê và admin (4:30)

### A1. Thiếu tiền → nạp → admin duyệt (1:00)
- Chrome 1 (`nguoithue2`): `/du-an` danh sách dự án → dự án nháp → **Đăng** → báo thiếu tiền ký quỹ → **Ví** (lướt các kênh nạp: chuyển khoản, VNPay, MoMo, ZaloPay)
  → lệnh chuyển khoản 1.000.000 đ **có sẵn** đang chờ → "Đã chuyển" (không tạo lệnh mới).
- Chrome 2 (admin): `/admin/nap-tien` → Duyệt. Quay lại Chrome 1: **ví tăng + thông báo hiện ngay**, không tải lại trang.
- **Nói:** "Tiền đi qua sổ cái ghi kép; thông báo đẩy về trình duyệt qua WebSocket. Cổng VNPay, MoMo, ZaloPay chạy ở môi trường thử."

### A2. Đăng dự án + file trong MinIO (2:00)
- Chrome 1: `/du-an/moi` lướt 5 giây (form tạo mới) → quay lại dự án nháp, **lướt nhanh** từng phần:
  loại dữ liệu → tập nhãn: mở **"Hướng dẫn các loại công cụ"** (14 công cụ, mỗi loại có mô tả + ví dụ) →
  dữ liệu (kéo thả `rac-thai-07.jpg`, thấy tự chuyển "đã xử lý") → câu vàng: đánh dấu 2 ảnh, vẽ đáp án đúng theo vật thể trong ảnh (tua 2×) →
  bật **cổng link** → màn tóm tắt ký quỹ + phí → **Gửi duyệt** → ví giảm.
- Tab MinIO: bucket dữ liệu dự án → thư mục của dự án → **file gốc vừa tải + bản xem trước** đã tạo tự động.
- **Nói:** "File tải thẳng lên kho đối tượng bằng link ký sẵn, dịch vụ xử lý nền tạo bản xem trước; tiền ký quỹ bị giữ ngay, từ chối hay huỷ thì tự hoàn."

### A3. Admin duyệt + vận hành (1:30)
- Chrome 2: `/admin` bảng thống kê (lọc theo khoảng ngày) → `/admin/du-an` → mở dự án vừa gửi (dữ liệu, câu vàng, tài chính) → **Duyệt**.
- `/admin/cai-dat` đổi ngưỡng đạt — "dịch vụ tự đọc lại, không khởi động lại" — rồi đổi lại giá trị cũ.
- `/admin/thong-bao` gửi thông báo toàn hệ thống, nội dung thật: "Dự án Khoanh vùng vật thể rác thải đã mở nhận người làm." → hiện ngay ở cửa sổ labeler (Edge đặt cạnh).
- Lướt mỗi trang 5 giây: `/admin/nguoi-dung` → `/admin/xac-minh` (hồ sơ CCCD chờ duyệt) → `/admin/link` (tên miền bị chặn) → `/admin/the` → `/admin/mau`.

## B. Người gán nhãn (5:30)

### B1. Chợ dự án (0:50)
- Edge (`labeler3`): `/cho` gợi ý → `/cho/tim-kiem` gõ **"rac thai"** (không dấu) ra kết quả có dấu → `/cho/[id]` xem **mẫu xem trước** + điều khoản → thả tim → `/da-thich`.
- `/join` lướt 5 giây: "dự án riêng tư thì vào bằng mã mời".
- **Nói:** "Gợi ý xếp theo thu nhập kỳ vọng mỗi phút và sở thích; tìm kiếm Elasticsearch hiểu tiếng Việt không dấu."

### B2. Bài test đầu vào (0:40)
- Dự án "Phân loại rác thải – yêu cầu bài kiểm tra đầu vào" → bài test (tua 2×) → đạt → được vào làm.

### B3. Tour hướng dẫn + tập công cụ (0:50)
- Mở dự án "Khoanh vùng…" vừa duyệt ở A3 → **tour hướng dẫn tự bật** lần đầu: danh sách câu, câu hỏi, khu gán nhãn, tập công cụ, đánh dấu xem lại, báo lỗi, nháp, đồng hồ, nộp bài (bấm Tiếp, tua 2×).
- Nút **"Tập dùng công cụ"** → bài tập khung xoay / đa giác / điểm với dữ liệu tập riêng (không tính điểm) → làm một bài → đóng (nút hết chữ "mới").

### B4. Làm bài + bảo vệ nội dung (1:30)
- Bắt buộc **toàn màn hình** mới hiện nội dung; nhấn Esc → nội dung bị che; chuột phải không mở được "Kiểm tra".
- Vẽ **khung xoay, đa giác, điểm** trên ảnh (tua 2×); dùng phím tắt (Delete xoá, Esc huỷ vẽ); chuyển câu bằng danh sách số; **đánh dấu xem lại** một câu;
  mở hộp **"Báo lỗi câu"** cho thấy rồi **huỷ** (ảnh không hỏng); chỉ dòng "Đã lưu nháp trên máy lúc…" và đồng hồ.
- 15 giây mỗi tab: ghi âm (sóng âm, chép lời, đánh dấu đoạn), tiêu đề báo (bôi thực thể).
- **Nói:** "Một bài gồm mọi câu của dự án, nộp một lần; dữ liệu của người thuê chỉ hiện khi toàn màn hình, rời trang hay mở công cụ nhà phát triển là bị che."

### B5. Nộp bài → việc của tôi (0:20)
- **Nộp bài** "Khoanh vùng…" → chuyển sang `/bai-lam/[id]` xem lại bài đã nộp → `/viec-cua-toi` trạng thái "Chờ chấm". Ghi nhớ giờ nộp để tìm trace ở F1.

### B6. Link rút gọn, cổng link, giới thiệu (1:20)
- Edge (tab `labeler1`): `/link` → tạo link tới một trang thật (ví dụ trang chủ một báo điện tử) → copy.
- Cửa sổ ẩn danh: mở link → chống bot → trả lời 2–3 câu gán nhãn → tới trang đích.
- Edge: `/link/[id]` chi tiết link → `/link/thong-ke` lượt tăng → `/vi` tiền tăng → `/link/gioi-thieu` link mời + người đã giới thiệu → `/link/api` (tài liệu API, bảng mã lỗi; **không tạo token**).
- **Nói:** "Khách vượt link chỉ chạm Redis và bộ nhớ; lượt hợp lệ đi qua Kafka sang sổ cái trả tiền và sang dự án lưu nhãn — không mất, không trả trùng."

## C. Chấm, tiền, tài khoản, gian lận (3:30)

### C1. Kết thúc dự án → chấm → kết quả (1:00)
- Chrome 1 (tab `nguoithue1`): dự án "Phân loại rác thải sinh hoạt tại nguồn" → **Kết thúc sớm** → (cắt đoạn chờ) → Hoàn thành.
- Mở dự án "So sánh câu trả lời của trợ lý AI" (đã chấm sẵn): đạt / trượt từng người, tỉ lệ giống đa số, câu vàng.
- **Xuất** COCO hoặc CSV → `/chi-tieu` → **PDF bảng kê**.
- **Nói:** "Chấm theo đa số kết hợp câu vàng, uy tín cập nhật sau mỗi bài; ký quỹ dư tự trả về người thuê."

### C2. Người thuê chặn labeler (0:25)
- Chrome 1: `/labeler-cua-toi` → chọn một labeler seed đã làm dự án của `nguoithue1` → **Chặn** → hộp thoại nói rõ bài đã nộp bị huỷ, không tính → xác nhận.

### C3. Cấp độ, rút tiền, thông báo, tài khoản (1:20)
- Edge (tab `labeler1`): `/cap-do` uy tín, huy hiệu → `/vi` → **Rút tiền**.
- Chrome 2 (admin): `/admin/rut-tien` duyệt → `/admin/chi-tien` đánh dấu đã chi → Edge hiện thông báo → `/thong-bao` danh sách thông báo.
- Lướt mỗi trang 5 giây, **chỉ xem**: `/tai-khoan/ho-so` → `/tai-khoan/bao-mat` (xác thực hai bước) → `/tai-khoan/thong-bao` (chọn loại thông báo nhận qua email) → `/tai-khoan/xac-minh` (form CCCD, không gửi).

### C4. Gian lận + lịch sử request (0:45)
- Chrome 2: `/admin/gian-lan` — seed không có ca nào nên trang trống; **không cố tình làm bài nhanh để tạo ca**.
- `/admin/lich-su-request` lọc theo `labeler1`: thấy đúng các request vừa làm trong video (tạo link, rút tiền).
- **Nói:** "Bài nộp nhanh bất thường so với trung vị của dự án, hoặc nhiều tài khoản nộp từ cùng IP / cùng thiết bị, sẽ tự mở hồ sơ để admin xem bằng chứng rồi bỏ qua hoặc xác nhận khoá — hệ thống không tự khoá ai. Lịch sử request đi qua Kafka vào ClickHouse, giữ 30 ngày, lọc hàng triệu dòng vẫn nhanh."

## E. Trợ lý trò chuyện (1:00)

Mỗi vai một câu, **cắt thời gian chờ** khi dựng:
- Labeler (đứng ở trang Ví): "Số dư của tôi bao nhiêu?" → số thật + nút mở trang.
- Người thuê (trang dự án): "Dự án này còn bao nhiêu suất?" → số thật.
- Admin: "Duyệt giúp tôi lệnh rút" → trợ lý **không làm**, chỉ đưa nút dẫn tới trang.
- **Nói:** "Mô hình chạy tại máy, chỉ được gọi API đọc bằng chính quyền của người hỏi — không làm thay thao tác ghi."

## F. Backend và vận hành (4:30)

### F1. Trace lượt nộp bài ở B5 (1:00)
- Grafana → Explore → Tempo → trace `POST …/submit` lúc B5 → chỉ: gateway → project → SQL → outbox → RabbitMQ → quality / reco / notification nhận, **cùng một trace**.
- **Nói:** "Mã trace được lưu cùng sự kiện nên đi qua hàng đợi vẫn nối được."

### F2. Kibana + Elasticsearch (1:00)
- Từ trace bấm sang log cùng `trace_id` → Kibana **Discover**, data view `crowd-logs*`: log của mọi dịch vụ cho lượt nộp đó.
- Lọc nhanh: `container.name` một dịch vụ → `app.LogLevel : Error` (trống là tốt).
- **Stack Management → Index Lifecycle Policies** `crowd-logs`: xoay chỉ mục mỗi ngày (hoặc 2 GB), tự xoá log sau 7 ngày.
- **Nói:** "Filebeat gom log JSON của mọi container về Elasticsearch; một cụm Elasticsearch khác phục vụ tìm kiếm dự án ở chợ."

### F3. Grafana (0:45)
- Lướt 3 bảng: Tổng quan dịch vụ (lượt gọi, p95, tỉ lệ lỗi) → Luồng nghiệp vụ (cột bài nộp tăng đúng lúc vừa quay, Kafka lag, cột tin vào hàng lỗi = 0) → Tiền (đối soát).

### F4. Prometheus, Alertmanager, kiểm tra sống (1:00)
- Prometheus → **Status → Targets**: mọi dịch vụ + exporter UP → **Alerts**: 30 luật chia nhóm dịch vụ / nghiệp vụ / hạ tầng / SLO; mở luật `KhoDuLieuMatKetNoi`.
- Alertmanager: trang cảnh báo (đang trống) → **Status**: định tuyến theo mức độ, gửi email cho quản trị → mở `docs/runbook-canh-bao.md` đúng mục luật vừa xem.
- Tab `127.0.0.1:18107/health/live` và `/health/ready` → 200; `127.0.0.1:18080/health/ready` qua gateway → **404**: đường kiểm tra không mở ra ngoài.
- **Nói:** "Mỗi luật cảnh báo có hướng dẫn xử lý; kiểm tra còn sống và sẵn sàng tách riêng."

### F5. Hàng lỗi DLQ (0:45)
- RabbitMQ → **Queues**, lọc `dlq`: mỗi hàng chính có một hàng lỗi `.dlq` đi kèm (đang 0 tin); bỏ lọc thấy hàng chính và số tin đang chờ.
- `/admin/cai-dat`: "Giãn cách thử lại event lỗi tối đa", "Ngưỡng báo lỗi hệ thống", "Chu kỳ kiểm tra lỗi hệ thống", email nhận cảnh báo — hệ thống tự kiểm hàng lỗi theo chu kỳ, vượt ngưỡng thì gửi email.
- Prometheus: luật hàng đợi chính tồn đọng (không tính `.dlq`) — bên nhận xử lý không kịp hoặc đã dừng.
- **Nói:** "Xử lý lỗi thì thử lại giãn cách, hết lượt thì cô lập vào hàng lỗi và báo đội kỹ thuật; sửa xong phát lại bằng Move messages, xử lý lặp lại vẫn chỉ tính một lần."

## G. Ứng dụng Android (0:45, đoạn quay riêng ghép vào)
- Đăng nhập → chợ dự án → làm bài ảnh bằng ngón tay → thử chụp màn hình bị chặn → ví.
- **Nói:** "App Kotlin dùng chung backend qua API Gateway, không phải sửa dịch vụ nào."

---

## Đối chiếu màn hình ↔ cảnh (kiểm đã quay đủ)

**Giao diện web — mọi trang:**

| Vai | Trang | Cảnh |
|---|---|---|
| Công khai | `/dang-ky`, `/quen-mat-khau`, `/g/[mã]` (cổng link) | 0, B6 |
| Người thuê | `/du-an`, `/du-an/moi`, `/du-an/[id]` (tập nhãn + hướng dẫn công cụ, dữ liệu, câu vàng, cổng link, ký quỹ, kết quả, xuất), `/chi-tieu`, `/labeler-cua-toi`, `/vi` | A1, A2, C1, C2 |
| Labeler | `/cho`, `/cho/tim-kiem`, `/cho/[id]`, `/da-thich`, `/join`, `/cho/[id]/bai-test`, `/lam-viec/[id]` (tour, tập công cụ, canvas, bảo vệ, báo lỗi, nháp), `/bai-lam/[id]`, `/viec-cua-toi`, `/cap-do`, `/vi` | B1–B5, C3 |
| Labeler — link | `/link`, `/link/[id]`, `/link/thong-ke`, `/link/gioi-thieu`, `/link/api` | B6 |
| Chung | `/thong-bao`, `/tai-khoan/ho-so`, `/tai-khoan/bao-mat`, `/tai-khoan/thong-bao`, `/tai-khoan/xac-minh`, trợ lý trò chuyện | C3, E |
| Admin | `/admin`, `/admin/nap-tien`, `/admin/du-an`, `/admin/cai-dat`, `/admin/thong-bao`, `/admin/nguoi-dung`, `/admin/xac-minh`, `/admin/link`, `/admin/the`, `/admin/mau`, `/admin/rut-tien`, `/admin/chi-tien`, `/admin/gian-lan`, `/admin/lich-su-request` | A1, A3, C3, C4 |

Không quay riêng: `/dang-nhap` (đã đăng nhập sẵn), `/xac-thuc-email`, `/dat-lai-mat-khau` (mở từ link trong email),
`/nap-tien/ket-qua` (trang trả về của VNPay / MoMo — muốn có phải nạp tiền thật qua cổng thử, tạo thêm giao dịch).

**Backend / vận hành:**

| Công cụ | Cảnh |
|---|---|
| Trace phân tán (Tempo trong Grafana) | F1 |
| Kibana + Elasticsearch (log tập trung, ILM) · Elasticsearch tìm kiếm | F2 · B1 |
| Grafana (3 bảng) | F3 |
| Prometheus (targets, luật), Alertmanager (định tuyến, email), runbook, kiểm tra sống | F4 |
| Hàng lỗi DLQ, thử lại, email báo hàng lỗi | F5 |
| MinIO, xử lý file nền | A2 |
| Kafka (cổng link, lịch sử request), ClickHouse | B6, C4, F3 |
| App Android | G |

Bỏ khỏi bản 20 phút (vẫn có trong bản đầy đủ): sơ đồ kiến trúc, thao tác đăng nhập / xác thực email / bật xác thực hai bước,
các ca cố tình gây lỗi (tắt CSDL, tắt Kafka, xoá pod, bơm tải), Kubernetes, phần kiểm thử và số liệu đo.
