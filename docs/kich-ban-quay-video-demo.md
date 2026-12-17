# Kịch bản quay video demo — bản 20 phút

Mục tiêu: **một video khoảng 19–20 phút** vẫn cho thấy đủ tính năng của ba vai và các kỹ năng chính của nhóm.
Bản đầy đủ (khoảng 1 giờ, chia 3 tập, có lệnh dựng máy và bảng lỗi hay gặp) ở `docs/kich-ban-quay-video-demo-day-du.md` —
phần chuẩn bị máy, tài khoản, cửa sổ trình duyệt dùng lại nguyên từ đó (mục 0).

## Vì sao rút được từ 1 giờ xuống 20 phút

| Bản đầy đủ | Bản 20 phút |
|---|---|
| 3 tập riêng | **Một video liền**; Kubernetes và Android quay riêng thành đoạn ngắn rồi ghép vào |
| Mở đầu bằng sơ đồ kiến trúc, quay đăng ký → xác thực email → đăng nhập → bật xác thực hai bước | **Không quay sơ đồ, không quay đăng nhập**: mọi cửa sổ đã đăng nhập sẵn; màn đăng ký chỉ mở ra cho thấy |
| Làm mọi thứ từ đầu trên hình (tạo dự án, tải dữ liệu, đặt câu vàng…) | **Dữ liệu chuẩn bị sẵn tới ngay trước bước cần quay**; trên hình chỉ làm bước tạo ra kết quả |
| Chờ trên hình (chấm bài, chatbot trả lời) | **Cắt mọi đoạn chờ khi dựng**; thao tác lặp tua 2× |
| Phần kỹ thuật là tập riêng, quay lại thao tác | **Màn kỹ thuật bám ngay sau hành động nghiệp vụ vừa làm** (nộp bài → xem trace của chính lượt nộp đó; tải ảnh lên → xem file trong MinIO) |
| Mỗi công cụ vận hành một cảnh riêng, kèm các ca cố tình gây lỗi (tắt CSDL, tắt Kafka, xoá pod, bơm tải) | **Không quay ca gây lỗi**; mỗi công cụ chỉ lướt ở trạng thái đang chạy bình thường |
| Phần kiểm thử, TLA+, đo tải, ước tính dung lượng | **Bỏ khỏi video** (đã có trong báo cáo) |

**Dữ liệu chỉ dùng seed thật** (14 dự án lấy từ bộ dữ liệu công khai, xem `shared/seeding/du-lieu-that/NGUON-DU-LIEU.md`): trên hình không gõ chữ thử, không tải ảnh lạ, không tạo bản ghi giả; chỗ nào cần nhập thì nhập nội dung thật ghi sẵn trong kịch bản. Quay xong thì seed lại (drop + reseed) như mọi lần.

Quy tắc khi quay: **nói trong lúc tay đang làm**, không dừng lại giải thích; mỗi cảnh một câu nói về kỹ năng là đủ.
Thời gian ghi hình thực tế khoảng 30 phút (vì chờ), sau khi cắt còn khoảng 18 phút.

---

## 0. Chuẩn bị (làm trước khi bấm quay)

Dựng máy, tài khoản, cửa sổ trình duyệt: như mục 0.1 – 0.3 bản đầy đủ. Làm thêm các việc sau để trên hình không phải chờ:

| # | Việc chuẩn bị | Dùng ở cảnh |
|---|---|---|
| 1 | **Đăng nhập sẵn** mọi cửa sổ: Chrome 1 `nguoithue2` (tab 2 `nguoithue1`), Chrome 2 admin, Edge `labeler3` (tab 2 `labeler1`); cửa sổ ẩn danh để trống | toàn bộ |
| 2 | Hỏi trợ lý một câu ở mỗi vai để mô hình đã nạp sẵn | D |
| 3 | Có sẵn trong seed, **không tạo thêm**: dự án nháp "Khoanh vùng vật thể rác thải…" của `nguoithue2` (6 ảnh TrashNet + tập nhãn, chưa có câu vàng) và lệnh chuyển khoản 1.000.000 đ chưa báo | A1, A2 |
| 3b | Chép `shared/seeding/du-lieu-that/anh/rac-thai/metal101.jpg` (ảnh TrashNet thật, chưa thuộc dự án này) ra Desktop, đổi tên `rac-thai-07.jpg` (tên gốc lộ đáp án) | A2 |
| 4 | Mở sẵn tab: một bài ghi âm và một bài tiêu đề báo của `labeler3` (để cắt nhanh 2 công cụ) | B3 |
| 5 | Đoạn **Kubernetes** quay riêng (cấu hình Docker 20 GB, tắt Ollama) — mục "Đoạn quay riêng" cuối file | E4 |
| 6 | Đoạn **Android** do bạn làm Android quay màn hình điện thoại | F |
| 7 | Ghim tab công cụ (Chrome hồ sơ 3): Grafana, Kibana, Prometheus, Alertmanager, RabbitMQ, MinIO (đã đăng nhập), `127.0.0.1:18107/health/ready` | A2, E |

---

## Phân bổ thời gian

| Phần | Nội dung | Thời lượng |
|---|---|---|
| 0 | Màn đăng ký | 0:15 |
| A | Người thuê + admin: nạp tiền, đăng dự án, file trong MinIO, duyệt, cài đặt, thông báo | 4:20 |
| B | Labeler: chợ, bài test, làm bài, bảo vệ nội dung, cổng link | 4:10 |
| C | Chấm, chặn labeler, trả thưởng, rút tiền, xuất dữ liệu, gian lận, lịch sử request | 3:15 |
| D | Trợ lý trò chuyện 3 vai | 1:15 |
| E | Góc kỹ thuật: trace, log, Grafana, kiểm tra sống, Prometheus, Alertmanager, RabbitMQ, Kubernetes | 3:45 |
| F | Ứng dụng Android | 0:45 |
| | **Tổng** | **khoảng 17:45** (còn dư khoảng 2 phút cho chỗ nói chậm) |

---

## 0. Màn đăng ký (0:15)

- Cửa sổ ẩn danh → `/dang-ky`: lướt form (chọn vai người thuê / người gán nhãn, email, mật khẩu). **Không bấm tạo** — chuyển ngay sang cảnh A.
- **Nói:** "Đăng ký có xác thực email và xác thực hai bước; các tài khoản trong video đã đăng nhập sẵn."

## A. Người thuê và admin (4:20)

### A1. Thiếu tiền → nạp → admin duyệt (1:00)
- Chrome 1 (`nguoithue2`): dự án nháp → **Đăng** → báo thiếu tiền ký quỹ → **Ví** → lệnh chuyển khoản 1.000.000 đ **có sẵn** đang chờ → "Đã chuyển" (không tạo lệnh mới).
- Chrome 2 (admin): `/admin/nap-tien` → Duyệt. Quay lại Chrome 1: **ví tăng + thông báo hiện ngay**, không tải lại trang.
- **Nói:** "Tiền đi qua sổ cái ghi kép; thông báo đẩy về trình duyệt qua WebSocket. VNPay, MoMo, ZaloPay đã tích hợp ở môi trường thử."

### A2. Đăng dự án + file trong MinIO (2:05)
- Chrome 1: mở lại dự án nháp, **lướt nhanh** từng tab (mỗi tab 5–10 giây): loại dữ liệu → tập nhãn (mở danh sách **14 công cụ**) →
  dữ liệu (kéo thả `rac-thai-07.jpg`, thấy tự chuyển "đã xử lý") → câu vàng: đánh dấu 2 ảnh, vẽ đáp án đúng theo vật thể trong ảnh (tua 2×) → bật **cổng link** → màn tóm tắt ký quỹ + phí → **Gửi duyệt** → ví giảm.
- Tab MinIO: bucket dữ liệu dự án → thư mục của dự án → **file gốc vừa tải + bản xem trước** đã tạo tự động (20 giây).
- **Nói:** "File tải thẳng lên kho đối tượng bằng link ký sẵn, dịch vụ xử lý nền tạo bản xem trước; tiền ký quỹ bị giữ ngay, từ chối hay huỷ thì tự hoàn."

### A3. Admin duyệt + vận hành (1:15)
- Chrome 2: `/admin/du-an` → mở dự án vừa gửi (dữ liệu, câu vàng, tài chính) → **Duyệt**.
- `/admin/cai-dat` đổi một tham số (ngưỡng đạt) — "dịch vụ tự đọc lại, không khởi động lại" — rồi đổi lại giá trị cũ.
- `/admin/thong-bao` gửi thông báo toàn hệ thống, nội dung thật: "Dự án Khoanh vùng vật thể rác thải đã mở nhận người làm." → hiện ngay ở cửa sổ labeler (Edge đặt cạnh).
- 5 giây lướt `/admin/the`, `/admin/mau`.

## B. Người gán nhãn (4:10)

### B1. Chợ dự án (0:40)
- Edge (`labeler3`): `/cho` danh sách gợi ý → `/cho/tim-kiem` gõ **"rac thai"** (không dấu) ra kết quả có dấu → mở một dự án xem **mẫu xem trước** → thả tim.
- **Nói:** "Gợi ý xếp theo thu nhập kỳ vọng mỗi phút và sở thích; tìm kiếm Elasticsearch hiểu tiếng Việt không dấu."

### B2. Bài test đầu vào + làm bài + bảo vệ nội dung (1:30)
- Dự án "Phân loại rác thải – yêu cầu bài kiểm tra đầu vào" → làm bài test (tua 2×) → đạt → vào làm.
- Đổi sang dự án "Khoanh vùng…" vừa duyệt ở A3.
- Bắt buộc **toàn màn hình** mới hiện nội dung; nhấn Esc → nội dung bị che; chuột phải không mở được "Kiểm tra".
- Vẽ **khung chữ nhật, khung xoay, đa giác, điểm** trên ảnh (tua 2×).
- **Nói:** "Câu trả lời lưu nháp liên tục; dữ liệu của người thuê chỉ hiện khi toàn màn hình, rời trang hay mở công cụ nhà phát triển là bị che."

### B3. Hai công cụ khác (0:30)
- Tab đã mở sẵn: ghi âm (sóng âm, chép lời, đánh dấu đoạn) 15 giây; tiêu đề báo (bôi thực thể) 15 giây.

### B4. Nộp bài (0:15)
- Quay lại bài "Khoanh vùng…" → **Nộp bài**. Ghi nhớ giờ nộp để tìm trace ở E1.

### B5. Link rút gọn và cổng link (1:15)
- Edge (tab `labeler1`): `/link` → tạo link tới một trang thật (ví dụ trang chủ một báo điện tử) → copy.
- Cửa sổ ẩn danh: mở link → chống bot → trả lời 2–3 câu gán nhãn → tới trang đích.
- Edge: `/link/thong-ke` lượt tăng, `/vi` tiền tăng.
- **Nói:** "Khách vượt link chỉ chạm Redis và bộ nhớ; lượt hợp lệ đi qua Kafka sang sổ cái trả tiền và sang dự án lưu nhãn — không mất, không trả trùng."

## C. Chấm, tiền, xuất dữ liệu, gian lận (3:15)

### C1. Kết thúc dự án → chấm → kết quả (1:00)
- Chrome 1 (tab `nguoithue1`): dự án "Phân loại rác thải sinh hoạt tại nguồn" → **Kết thúc sớm** → (cắt đoạn chờ) → Hoàn thành.
- Mở dự án "So sánh câu trả lời của trợ lý AI" (đã chấm sẵn): đạt / trượt từng người, tỉ lệ giống đa số, câu vàng.
- **Xuất** COCO hoặc CSV (5 giây) → `/chi-tieu` → **PDF bảng kê** (5 giây).
- **Nói:** "Chấm theo đa số kết hợp câu vàng, uy tín cập nhật sau mỗi bài; ký quỹ dư tự trả về người thuê."

### C2. Người thuê chặn labeler (0:30)
- Chrome 1: `/labeler-cua-toi` → chọn một labeler seed đã làm dự án của `nguoithue1` → **Chặn** → hộp thoại nói rõ bài đã nộp bị huỷ, không tính → xác nhận.
- **Nói:** "Người thuê là chủ dữ liệu nên được chặn người làm; người bị chặn không còn thấy dự án trong gợi ý."

### C3. Nhận thưởng và rút tiền (1:00)
- Edge (tab `labeler1`): kết quả bài → `/cap-do` uy tín, huy hiệu → `/vi` → **Rút tiền**.
- Chrome 2 (admin): `/admin/rut-tien` duyệt → `/admin/chi-tien` đánh dấu đã chi → Edge hiện thông báo.

### C4. Gian lận + lịch sử request (0:45)
- Chrome 2: `/admin/gian-lan` — seed không có ca nào nên trang trống; **không cố tình làm bài nhanh để tạo ca**, chỉ nói cách hệ thống tự gắn cờ.
- `/admin/lich-su-request` lọc theo `labeler1`: thấy đúng các request vừa làm trong video (tạo link, rút tiền).
- **Nói:** "Bài nộp nhanh bất thường so với trung vị của dự án, hoặc nhiều tài khoản nộp từ cùng IP / cùng thiết bị, sẽ tự mở hồ sơ để admin xem bằng chứng rồi bỏ qua hoặc xác nhận khoá — hệ thống không tự khoá ai. Lịch sử request đi qua Kafka vào ClickHouse, giữ 30 ngày, lọc hàng triệu dòng vẫn nhanh."

## D. Trợ lý trò chuyện (1:15)

Mỗi vai một câu, **cắt thời gian chờ** khi dựng:
- Labeler (đứng ở trang Ví): "Số dư của tôi bao nhiêu?" → số thật + nút mở trang.
- Người thuê (trang dự án): "Dự án này còn bao nhiêu suất?" → số thật.
- Admin: "Duyệt giúp tôi lệnh rút" → trợ lý **không làm**, chỉ đưa nút dẫn tới trang.
- **Nói:** "Mô hình chạy tại máy, chỉ được gọi API đọc bằng chính quyền của người hỏi — không làm thay thao tác ghi."

## E. Góc kỹ thuật (3:45)

### E1. Trace lượt nộp bài ở B4 + log (1:15)
- Grafana → Explore → Tempo → trace `POST …/submit` lúc B4 → chỉ: gateway → project → SQL → outbox → RabbitMQ → quality / reco / notification nhận, **cùng một trace**.
- Bấm sang log cùng `trace_id` (Kibana / nguồn Elasticsearch).
- **Nói:** "Mã trace được lưu cùng sự kiện nên đi qua hàng đợi vẫn nối được; log mọi dịch vụ gom về ELK."

### E2. Grafana (0:45)
- Lướt 3 bảng: Tổng quan dịch vụ (p95, lỗi) → Luồng nghiệp vụ (cột bài nộp tăng đúng lúc vừa quay, Kafka lag) → Tiền (đối soát).

### E3. Kiểm tra sống, Prometheus, Alertmanager, RabbitMQ (1:00)
1. Tab `127.0.0.1:18107/health/live` và `/health/ready` → 200; gõ nhanh `127.0.0.1:18080/health/ready` → **404**: đường kiểm tra không mở ra ngoài.
2. Prometheus → **Status → Targets**: mọi dịch vụ + exporter UP → **Alerts**: 30 luật chia nhóm dịch vụ / nghiệp vụ / hạ tầng / cụm / SLO.
3. Alertmanager: trang cảnh báo (đang trống) + **Status** thấy cảnh báo gửi email cho quản trị → mở `docs/runbook-canh-bao.md`, chỉ một luật có hướng dẫn xử lý.
4. RabbitMQ → **Queues**: mỗi hàng chính đi kèm một hàng lỗi `.dlq` (đang 0 tin).
- **Nói:** "Kiểm tra còn sống và sẵn sàng tách riêng cho Kubernetes; mỗi luật cảnh báo có hướng dẫn xử lý; tin xử lý lỗi nhiều lần thì vào hàng lỗi và báo đội kỹ thuật, không mất."

### E4. Kubernetes (0:30, đoạn quay riêng ghép vào)
- `kubectl get pods -o wide` (mỗi dịch vụ 2 bản, chia trên các node) → `kubectl get hpa` (ngưỡng tự giãn 2 → 4 bản) → giao diện web vẫn chạy qua cụm.

## F. Ứng dụng Android (0:45, đoạn quay riêng ghép vào)
- Đăng nhập → chợ dự án → làm bài ảnh bằng ngón tay → thử chụp màn hình bị chặn → ví.
- **Nói:** "App Kotlin dùng chung backend qua API Gateway, không phải sửa dịch vụ nào."

---

## Đoạn quay riêng: Kubernetes (khoảng 1 phút ghi, dùng 30 giây)

Cấu hình máy và lệnh dựng cụm: như Tập 3 bản đầy đủ. Chỉ xem trạng thái, không xoá pod, không bơm tải:
```bash
kubectl --context kind-datn -n datn get pods -o wide
kubectl --context kind-datn -n datn get hpa
```

## Đối chiếu tính năng ↔ cảnh (kiểm đã quay đủ)

| Tính năng / kỹ năng | Cảnh |
|---|---|
| Màn đăng ký | 0 |
| Nạp tiền, ví, sổ cái, ký quỹ, hoàn tiền | A1, A2, C1 |
| Dự án: tập nhãn 14 công cụ, câu vàng, bài test, tải dữ liệu | A2, B2, B3 |
| Kho file MinIO, xử lý file nền | A2 |
| Duyệt dự án, cài đặt đọc lại nóng, thông báo toàn hệ thống | A3 |
| Gợi ý, tìm kiếm tiếng Việt | B1 |
| Làm bài trên canvas, bảo vệ nội dung toàn màn hình | B2 |
| Cổng link, Kafka, chống trùng | B5, E2 (Kafka lag) |
| Chấm đa số + câu vàng, uy tín, xuất dữ liệu, PDF | C1, C3 |
| Người thuê chặn labeler | C2 |
| Rút tiền có duyệt, thông báo realtime | C3, A1 |
| Gian lận, ClickHouse, lịch sử request | C4 |
| Trợ lý LLM theo vai | D |
| Trace, log, Grafana | E1, E2 |
| Kiểm tra sống / sẵn sàng, Prometheus targets + luật, Alertmanager, runbook, hàng lỗi RabbitMQ | E3 |
| Kubernetes: nhiều bản, tự giãn | E4 |
| App Android | F |

Bỏ khỏi bản 20 phút (vẫn có trong bản đầy đủ): sơ đồ kiến trúc, thao tác đăng ký / xác thực email / đăng nhập / bật xác thực hai bước,
các ca cố tình gây lỗi (tắt CSDL, tắt Kafka, xoá pod, bơm tải), phần kiểm thử và số liệu đo.
