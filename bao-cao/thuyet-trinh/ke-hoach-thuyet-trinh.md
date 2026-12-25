# Kế hoạch buổi thuyết trình bảo vệ đồ án

Thứ tự: **thuyết trình trước (10 phút), chiếu video demo sau**. Slide cuối chuyển sang video.
**Bài nói đầy đủ (khoảng 12 phút) nằm ở `bai-thuyet-trinh.md`; các mục [Lời nói] bên dưới chỉ là bản nháp cũ, lấy file kia làm chuẩn.**
Dòng chữ nhỏ góc trên bên trái mỗi slide là **tên của phần**, giống nhau ở mọi slide cùng phần: Phần 1 · Giới thiệu; Phần 2 · Nghiệp vụ và thuật toán; Phần 3 · Triển khai; Phần 4 · Kết luận. Chủ đề riêng của từng slide nằm ở tiêu đề lớn.
Nguyên tắc slide: ít chữ, nhiều hình. Mỗi slide có một hình chính (ảnh chụp, sơ đồ hoặc biểu đồ) và tối đa khoảng 15 chữ. Lời giải thích nằm hết trong lời nói (ghi chú người nói).
Phạm vi: chỉ nói **4 loại dữ liệu** (ảnh, văn bản, âm thanh, video) và **12 công cụ**. Không nhắc dữ liệu cặp, danh sách, so sánh cặp, xếp hạng.
Nguồn: quy tắc và số liệu lấy từ mã nguồn và cài đặt mặc định (`shared/settings/catalog.json`). Số đo tải lấy từ `experiments/tai/ket-qua/nen-1-ban/bang.md`, ước tính tải theo số người dùng lấy từ `experiments/du-lieu/ket-qua/tang-truong.json`, mô phỏng gợi ý lấy từ `experiments/goi-y`. Riêng Phần 4 lấy theo báo cáo.

Ký hiệu:
- **[Hình]**: hình chính của slide.
- **[Chữ]**: toàn bộ chữ hiện trên slide.
- **[Lời nói]**: bài nói cho slide đó.

Tổng: 16 slide, không có slide mở phần, khoảng 10 phút. Các phần phụ đã gộp vào slide chính:
- Vì sao làm → slide Khảo sát.
- Vòng đời dự án → slide Ký quỹ và trả thưởng.
- Hiệu năng + cách scale (K8s, Kafka, RabbitMQ) → một slide thang mở rộng theo chi phí, không nêu số đo và số production.
- Gian lận → slide Uy tín.
- Học máy → slide Đề xuất.
- Kubernetes, Grafana, cảnh báo, lịch sử request, truy vết → một slide Vận hành.

| Phần | Slide | Thời gian |
|---|---|---|
| Mở đầu + Phần 1. Giới thiệu | 1–3 | ~1 phút 20 |
| Phần 2. Nghiệp vụ và thuật toán | 4–11 | ~4 phút 50 |
| Phần 3. Triển khai | 12–14 | ~2 phút 50 |
| Phần 4. Kết luận | 15–16 | ~45 giây |

---

## Mở đầu + Phần 1. Giới thiệu dự án

### 1. Trang bìa (10 giây)
[Hình] Ảnh nền mờ: màn hình gán nhãn ảnh (`ss13_lam_anh.png`).
[Chữ] Tên đề tài · tên nhóm · giảng viên hướng dẫn.
[Lời nói] Kính thưa hội đồng, nhóm em xin trình bày đồ án "Xây dựng nền tảng quản lý và gán nhãn dữ liệu phân tán cho cộng đồng người dùng". Sau phần trình bày là video demo.

### 2. Bài toán (25 giây)
[Hình] Sơ đồ 3 khối có ảnh minh hoạ: ảnh thô → ảnh đã khoanh khung → biểu tượng mô hình AI.
[Chữ] Dữ liệu → **Gán nhãn** → AI
[Lời nói] Mô hình AI nào cũng cần dữ liệu đã gán nhãn: ảnh đã khoanh vật thể, câu đã phân loại, âm thanh đã chép lời. Việc này tốn công, nên cách phổ biến là chia nhỏ cho nhiều người cùng làm, gọi là gán nhãn cộng đồng. Cái khó là bảo đảm chất lượng khi người làm không quen biết nhau, và trả tiền công bằng.

### 3. Khảo sát thị trường và lý do làm đồ án (45 giây)
[Hình] Bảng tick ✓/✗ có logo. Cột: MTurk · Toloka · Label Studio · CVAT · **Đồ án** (cột cuối tô nổi, toàn ✓). Hàng:
- Có người làm
- Công cụ mạnh
- Chấm tự động
- Tiền giữ trước khi làm
- Thanh toán trong nước
- Thu nhãn từ mạng xã hội

[Chữ] Chỉ tên cột, tên hàng và dấu ✓/✗.
[Lời nói] Nhóm em khảo sát bốn nền tảng phổ biến. MTurk và Toloka có nhiều người làm nhưng hướng thị trường nước ngoài, thanh toán ở Việt Nam bất tiện. Label Studio và CVAT có công cụ mạnh nhưng chỉ là công cụ: không có người làm, không có cơ chế trả tiền. Đó là lý do nhóm em làm đồ án này: một nền tảng tiếng Việt có đủ người làm, công cụ và ví; chấm tự động thay người thuê; tiền thưởng giữ trước nên người làm đạt chắc chắn được trả; và thu thêm nhãn từ mạng xã hội qua cổng vượt link.

---

## Phần 2. Nghiệp vụ và thuật toán

### 4. Ba vai (25 giây)
[Hình] 3 ảnh chụp màn hình cạnh nhau, mỗi ảnh một nhãn: `ss03_du_an_ds.png` (người thuê) · `ss19_viec_cua_toi.png` (người gán nhãn) · `ss21_admin_tong_quan.png` (quản trị viên), đều cắt bỏ dòng dự án "So sánh cặp".
[Chữ] Người thuê · Người gán nhãn · Quản trị viên
[Lời nói] Hệ thống có ba vai. Người thuê tạo dự án, nạp dữ liệu, đặt thưởng và nhận dữ liệu đã gán nhãn. Người gán nhãn lướt chợ dự án được gợi ý riêng, làm bài, nhận thưởng, và có thể rút gọn link để kiếm thêm. Quản trị viên duyệt dự án, duyệt rút tiền, xử lý gian lận và chỉnh tham số khi hệ thống đang chạy.

### 5. 4 loại dữ liệu, 12 công cụ (35 giây)
[Hình] 3 ảnh chụp màn hình làm bài: `ss13_lam_anh.png` (ảnh) · `ss14_lam_van_ban.png` (văn bản) · `ss15_lam_am_thanh.png` (âm thanh). Dưới mỗi ảnh là các chip công cụ:
- Mọi loại: phân loại · trả lời mở · nhập số
- Ảnh: khung chữ nhật · đa giác · điểm mốc · đường gấp khúc · mặt nạ
- Văn bản: đánh dấu thực thể
- Âm thanh / video: chép lời · đoạn thời gian · theo dõi đối tượng (video)

[Chữ] Ảnh · Văn bản · Âm thanh · Video, cùng các chip tên công cụ.
[Lời nói] Nền tảng hỗ trợ bốn loại dữ liệu: ảnh, văn bản, âm thanh và video, với mười hai công cụ. Ba công cụ dùng cho mọi loại dữ liệu: phân loại, trả lời mở, nhập số. Ảnh có khung chữ nhật, đa giác, điểm mốc, đường gấp khúc và mặt nạ. Văn bản có đánh dấu thực thể. Âm thanh và video có chép lời và đánh dấu đoạn thời gian; video có thêm theo dõi đối tượng qua các khung hình. Một câu hỏi có thể kết hợp nhiều công cụ.

### 6. Cổng vượt link (30 giây)
[Hình] Luồng 4 bước bằng biểu tượng: người chia sẻ dán link → khách mở, đếm ngược 8 giây → 2 câu thật + 1 câu vàng + chống bot → mở link đích. Nhánh đỏ: sai → bộ câu mới; 3 lần sai → chặn 24 giờ.
[Chữ] 2 câu thật + 1 câu vàng · 3 lần sai → chặn 24 giờ
[Lời nói] Người gán nhãn có thể rút gọn một link bất kỳ rồi chia sẻ lên mạng xã hội. Khách mở link phải giải một bài rất ngắn: hai câu thật cần thu nhãn và một câu vàng đã biết đáp án, kèm xác minh chống bot. Đúng câu vàng mới được mở link đích. Sai thì nhận bộ câu khác; sai ba lần liên tiếp thì địa chỉ IP bị chặn 24 giờ. Cổng chỉ dùng các công cụ thao tác nhanh: phân loại, nhập số, khung chữ nhật, điểm mốc, đánh dấu thực thể.

### 7. Ký quỹ và trả thưởng (40 giây)
[Hình] Trên: dải vòng đời dự án dạng đường ray: Nháp → Ký quỹ 🔒 → Chờ duyệt → Đang chạy → Đang chấm → Hoàn thành 💰. Dưới: 2 sơ đồ dòng tiền cạnh nhau, mũi tên kèm số tiền.
- Trái, người gán nhãn: Người thuê trả R + 30 % → ký quỹ → R cho mỗi bài đạt, theo thứ tự giống đa số cao nhất.
- Phải, cổng link: Người thuê trả 1.300 đ mỗi nhãn → 1.000 đ cho người chia sẻ, 300 đ cho nền tảng. 1 lượt = 2.000 đ.

[Chữ] Tên các trạng thái, các con số và tên người nhận trên mũi tên.
[Lời nói] Người thuê bấm Đăng thì hệ thống giữ ngay tiền thưởng cộng 30 % phí vào tài khoản ký quỹ riêng của dự án; quản trị viên duyệt xong thì dự án lên chợ. Hết hạn, hệ thống chấm toàn bộ một lần. Các suất thưởng được trao cho những bài đạt có tỉ lệ giống đa số cao nhất; bằng nhau thì bài nộp trước được ưu tiên. Phần ký quỹ còn dư hoàn lại người thuê. Với cổng link, mỗi nhãn của khách giá 1.000 đồng, người chia sẻ nhận trọn, tức 2.000 đồng mỗi lượt. Mỗi IP chỉ được tính một lần cho mỗi link trong 24 giờ.

### 8. Chấm đa số và câu vàng (35 giây)
[Hình] Lưới ví dụ: 5 người × 4 câu, ô xanh là trùng đa số, ô đỏ là khác; một cột câu vàng có dấu ★. Bên phải là kết quả từng người: 100 %, 75 %, ✗ sai câu vàng…
[Chữ]
- tỉ lệ giống = số câu giống ⁄ số câu so được
- **Đạt** = ≥ 80 % **và** đúng hết câu vàng

[Lời nói] Khi dự án đóng thu bài, với từng câu, hệ thống gộp câu trả lời của mọi người để tìm đáp án đa số. Câu cần ít nhất hai người trả lời và phải có ý kiến chiếm quá nửa, không thì câu đó không tính cho ai. Mỗi bài được tính tỉ lệ giống đa số, câu bỏ trống tính là khác. Bài đạt khi tỉ lệ từ ngưỡng của dự án trở lên, mặc định 80 %, và đúng hết các câu vàng trộn lẫn trong bài. Dự án có dưới ba bài nộp thì chỉ xét câu vàng.

### 9. "Giống" đo khác nhau theo công cụ (30 giây)
[Hình] 4 hình minh hoạ nhỏ, mỗi hình một dòng ngưỡng:
- 2 khung chồng nhau, phần chung tô đậm: **IoU ≥ 0,5** (khung, đa giác, mặt nạ, đoạn thời gian, theo dõi)
- 2 điểm và vòng tròn sai số: **lệch ≤ 2 % đường chéo** (điểm mốc)
- 2 dòng chữ khác 1 ký tự: **lỗi ký tự ≤ 10 %** (chép lời)
- 2 câu khác chữ cùng nghĩa: **cosine ≥ 0,6** (trả lời mở)

[Chữ] Chỉ 4 ngưỡng in đậm và tên công cụ.
[Lời nói] "Giống" được đo khác nhau theo từng công cụ. Phân loại thì trùng lớp. Với khung hay đa giác, hệ thống ghép các hình cùng một vật của nhiều người theo IoU, tức diện tích phần chung chia phần hợp, rồi giữ những cụm có quá nửa số người. Điểm mốc so khoảng cách. Chép lời đo tỉ lệ lỗi ký tự. Trả lời mở được so theo nghĩa: dịch vụ học máy biến câu thành vector, hai câu cùng nghĩa dù khác chữ vẫn khớp. Câu vàng cũng dùng các ngưỡng này, và quản trị viên chỉnh được.

### 10. Gian lận, uy tín và cấp độ (45 giây)
[Hình] Trái: 2 biểu tượng dấu hiệu gian lận (đồng hồ chạy nhanh · nhiều tài khoản chung một IP) → quản trị viên. Giữa: đồ thị đường uy tín đi lên dần qua các bài (70 → 74 → 77…). Phải: bậc thang 5 cấp.
[Chữ]
- Làm quá nhanh · Chung IP → Quản trị viên quyết định
- uy tín mới = (1 − α) × cũ + α × (0,6 × câu vàng + 0,4 × giống đa số)
- Cấp 2: 50 nhãn / 50 · Cấp 3: 200 / 65 · Cấp 4: 1.000 / 75 · Cấp 5: 5.000 / 85

[Lời nói] Mỗi bài vừa nộp được xét hai dấu hiệu gian lận: làm quá nhanh so với trung vị của các bài khác trong dự án, và ví dụ từ ba tài khoản trở lên dùng chung một IP hoặc thiết bị trong 24 giờ. Hệ thống không tự khoá ai, chỉ mở hồ sơ để quản trị viên quyết định, tránh khoá oan. Về uy tín: người mới bắt đầu từ 70, sau mỗi bài được kéo dần về điểm của bài, tính từ câu vàng và mức giống đa số. Cấp độ đòi đủ cả số nhãn được duyệt lẫn uy tín tối thiểu, và có thể tụt khi uy tín giảm. Người thuê dùng cấp và uy tín làm điều kiện tham gia dự án.

### 11. Đề xuất dự án và học máy (45 giây)
[Hình] Trái: thẻ dự án dựng lại bằng HTML theo giao diện chợ, có các nhãn lý do ("Kiếm tốt", "Hợp sở thích", "Làm nhanh"). Không dùng `ss10_cho.png` vì ảnh đó đang hiện dự án "So sánh cặp". Phải: biểu đồ `experiments/goi-y/ket-qua/ti-le-bat-dau-theo-ngay.png`.
[Chữ]
- điểm = P(bắt đầu) × thưởng × P(đạt) × P(còn suất) ⁄ phút
- Tỉ lệ bắt đầu: 5,9 % → 8,9 % → **11,2 %**

[Lời nói] Chợ có thể có hàng nghìn dự án, nên hệ thống xếp riêng cho từng người theo thu nhập kỳ vọng trên mỗi phút: thưởng nhân xác suất làm đạt, xác suất còn suất, xác suất người đó muốn bắt đầu, chia cho số phút ước tính. Mỗi thẻ hiện kèm lý do được gợi ý. Khi có dữ liệu, dịch vụ học máy học lại mỗi đêm hai xác suất bắt đầu và đạt: hồi quy logistic, đủ dữ liệu thì thêm LightGBM, chọn theo AUC rồi thử A/B. Trong mô phỏng, xếp theo thời gian đăng cho tỉ lệ bắt đầu 5,9 %, công thức đạt 8,9 %, mô hình logistic đạt 11,2 %.

---

## Phần 3. Triển khai

### 12. Toàn bộ hệ thống (Hình 3.8) (35 giây)
[Hình] Hình 3.8 gần toàn khung.
[Chữ] Chỉ tiêu đề.
[Lời nói] Đây là toàn bộ hệ thống. Web, Android và trang vượt link đều đi qua một API Gateway, nơi xác thực, giới hạn tần suất và ghi lịch sử request. Phía sau là 13 dịch vụ, mỗi dịch vụ có kho dữ liệu riêng: PostgreSQL, Redis, ClickHouse, MinIO. RabbitMQ chở sự kiện nghiệp vụ như ký quỹ, chấm bài, trả thưởng; Kafka chở hai luồng khối lượng lớn là lịch sử request và lượt vượt link. Sự kiện được ghi kèm dữ liệu trong cùng giao dịch nên không mất, bên nhận chống xử lý trùng nên không trả tiền hai lần.

### 13. Lên production: scale theo chi phí tăng dần (50 giây)
[Hình] Thang 4 bậc cao dần, thanh "rẻ → đắt" bên dưới. Không có con số đo và không có số production, chỉ ghi **n** pod để thể hiện tăng giảm động.
1. Thêm pod: Kubernetes HPA 2 → **n** pod theo CPU, tự tăng giảm; gateway, project, gate, reco; dịch vụ không giữ trạng thái.
2. CSDL mạnh hơn (điểm nghẽn: nộp bài tranh khoá CSDL project): máy CSDL mạnh hơn, bản đọc cho báo cáo và xuất kết quả, kho lạnh cho dự án đã đóng.
3. Thêm nút: Kafka **n** phân vùng = **n** pod đọc song song, cụm nhiều nút có nhân bản; Elasticsearch, Redis thêm nút, chia cụm; RabbitMQ queue quorum.
4. Chia CSDL theo dự án: CSDL project chia theo mã dự án; đắt nhất vì phải đổi truy vấn chéo.

Dải dưới: "Đo trên 1 máy: 16 luồng, 28 GB RAM, mỗi dịch vụ 1 pod → chỉ ra điểm nghẽn để biết tăng phần nào trước".
[Chữ] Chỉ tên bậc, các gạch ngắn và dải cấu hình máy đo.
[Lời nói] Nhóm em đo tải bằng k6 trên một máy 16 luồng, 28 GB RAM, vừa phát tải vừa chạy cả hệ thống, mỗi dịch vụ một pod. Con số tuyệt đối vì vậy thấp hơn máy chủ thật; giá trị của phép đo là chỉ ra điểm nghẽn, tức là biết nên tăng phần nào trước. Thiết kế cho phép mở rộng theo thứ tự chi phí tăng dần. Một: thêm pod, Kubernetes tự tăng giảm số pod theo CPU vì các dịch vụ không giữ trạng thái. Hai: nâng cơ sở dữ liệu, thêm bản đọc, chuyển dự án đã đóng sang kho lạnh. Ba: thêm nút cho Kafka, Elasticsearch, Redis; Kafka chia phân vùng nên thêm pod đọc song song, production chạy cụm nhiều nút có nhân bản. Bốn, đắt nhất: chia cơ sở dữ liệu project theo mã dự án.

### 14. Vận hành và giám sát (50 giây)
[Hình] Lưới 2 × 2 ảnh chụp, mỗi ảnh một nhãn ngắn:
- `ss27_grafana_cum.png`: Kubernetes
- `ss24_grafana_tong_quan.png`: Grafana
- `ss29_email_canh_bao.png`: cảnh báo
- `ss23_admin_lich_su_request.png`: lịch sử request

Góc dưới: dải nhỏ Kibana → `ss28_trace_nop_bai.png` (truy vết). Thêm ảnh Kibana nếu chụp kịp.
[Chữ] K8s 3 nút, 2–4 bản · 30 luật cảnh báo · Lịch sử 30 ngày · Log → trace
[Lời nói] Hệ thống chạy trên cụm Kubernetes ba nút, cài bằng Helm. Gateway, project, gate và reco tự tăng từ hai lên bốn bản theo CPU và bộ nhớ. Prometheus lấy số liệu mỗi 15 giây, Grafana có bốn bảng: dịch vụ, nghiệp vụ, dòng tiền và tài nguyên cụm. Khi có sự cố, Alertmanager gửi email theo 30 luật, ví dụ dịch vụ ngừng quá 2 phút, hàng đợi tồn đọng, sổ cái lệch khi đối soát. Mọi request qua gateway được ghi vào ClickHouse, giữ 30 ngày. Log gom về Elasticsearch, xem trên Kibana; mỗi dòng có mã truy vết để mở Tempo, thấy request đi qua những dịch vụ nào, mỗi bước mất bao lâu.

---

## Phần 4. Kết luận (lấy theo báo cáo)

### 15. Kết luận và hướng phát triển (35 giây)
[Hình] 2 cột biểu tượng.
- Trái, kết quả: 13 dịch vụ + web + Android · chấm tự động 12 công cụ · gợi ý + học máy · K8s + giám sát.
- Phải, hướng phát triển: đám mây + CI/CD · watermark truy vết · chợ dữ liệu · gán nhãn cộng tác thời gian thực.

[Chữ] Chỉ nhãn dưới mỗi biểu tượng.
[Lời nói] Nhóm em đã xây dựng nền tảng gán nhãn cộng đồng cho ba vai trên web và Android, chấm tự động cho cả mười hai công cụ, gợi ý dự án có học máy, chạy trên Kubernetes với giám sát, cảnh báo và truy vết. Hạn chế là cụm mới chạy trên một máy và cổng thanh toán còn ở môi trường thử nghiệm. Hướng phát triển: đưa lên đám mây với CI/CD, nhúng watermark để truy ra người làm lộ dữ liệu, mở chợ bộ dữ liệu đã gán nhãn, và cho nhiều người cùng gán nhãn một bài theo thời gian thực.

### 16. Cảm ơn → video demo (10 giây)
[Hình] Nền tối, biểu tượng nút phát video.
[Chữ] Cảm ơn hội đồng · Tiếp theo: video demo
[Lời nói] Phần trình bày của nhóm em đến đây là hết. Xin mời hội đồng xem video demo các chức năng chính của hệ thống.

---

## Cần chuẩn bị thêm
- Ảnh Kibana (slide 14) chưa có. Cần chạy stack giám sát rồi chụp màn hình tìm log theo trace_id. Nếu không kịp, slide 14 chỉ dùng ảnh trace Tempo.
- Ảnh đã có sẵn:
  - `ss03`, `ss10`, `ss13`, `ss14`, `ss15`, `ss21`, `ss23`, `ss24`, `ss27`, `ss28`, `ss29` trong `bao-cao/anh-giao-dien/`;
  - biểu đồ `experiments/goi-y/ket-qua/ti-le-bat-dau-theo-ngay.png`;
  - Hình 3.8.
- Hình vẽ mới khi dựng slide:
  - sơ đồ bài toán (2);
  - bảng ✓/✗ (3);
  - luồng cổng link (6);
  - vòng đời + 2 dòng tiền (7);
  - lưới chấm đa số (8);
  - 4 minh hoạ "giống" (9);
  - gian lận + đồ thị uy tín + bậc cấp (10);
  - thang 4 bậc scale theo chi phí + thanh rẻ → đắt (13).
