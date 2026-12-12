# Mô phỏng thuật toán gợi ý (G2) — kết quả

Chạy lúc 2026-12-12T07:29:43. Toàn bộ trong bộ nhớ (không DB / Redis / ClickHouse), dùng đúng mã miền của reco-svc (`ChamDiem`, `DacTrung`, `HanhVi`, `SoThich` / `BoDem`, `XepLai`, `PhatLuotQua`, `MoHinhG1`, `MoHinhHocMay`) và `services/ml/app/reco_hoc.py` cho phần học. **Tổng thời gian chạy: 11.4 phút** (21 lượt mô phỏng, 4 tiến trình cùng lúc).

Cách chạy: `py -3.12 experiments/goi-y/chay.py` (xem README). Mỗi ô là **trung bình qua 3 hạt ngẫu nhiên**, trong ngoặc là thấp nhất–cao nhất giữa các hạt. Mỗi hạt là một thế giới khác nhau (labeler, dự án, sở thích ẩn khác); trong cùng một hạt, mọi chính sách chạy trên đúng cùng thế giới.

## 1. Tham số thế giới ảo

| Tham số | Giá trị |
|---|---|
| Labeler | 2,000, mỗi người có sở thích ẩn theo từng thẻ (12 lĩnh vực, 6 ngôn ngữ, 6 loại dữ liệu, 14 loại công cụ), kỹ năng ẩn theo loại công cụ, tốc độ làm, độ nhạy với tiền, mức hoạt động; 75% chọn sở thích lúc đăng ký (khớp một phần, có nhiễu) |
| Dự án | ~100 dự án mới mỗi ngày, sống 3–7 ngày, đóng sớm khi đủ suất; luôn khoảng 300–500 dự án đang mở (trung bình 396 dưới G1); thưởng 10.000–300.000 đồng, 3–80 câu, suất trung vị 35 |
| Thời gian | 30 ngày; mỗi labeler trung bình 2 lần mở chợ mỗi ngày (lệch theo người, cuối tuần +15%, giờ cao điểm tối) |
| Trang chợ | 20 thẻ đầu; người dùng lướt tiếp thẻ kế với xác suất 0.93, bấm một thẻ thì phiên kết thúc |
| Hành vi ẩn | logit(bắt đầu) = −3,3 + 6,0 × (mức hợp ẩn − 0,3) + 0,6 × độ nhạy tiền × ln(tiền mỗi phút / 3.500) − 0,05 × vị trí + nhiễu riêng từng cặp (độ lệch 0,5); bắt đầu → bỏ dở theo thời lượng và mức hợp; nộp → đạt theo kỹ năng ẩn so với độ khó ẩn của dự án |
| Hồ sơ | cập nhật bằng `HanhVi.ThayDoi` + `BoDem.Cong` (quên dần chu kỳ 90 ngày) cho: hiện thẻ, không quan tâm, bắt đầu, nộp, đạt / trượt, bỏ dở; phạt lướt qua (`PhatLuotQua`) như relay thật |
| Chính sách | Mới nhất (sắp theo thời điểm mở); G1 (`MoHinhG1` + `ChamDiem` + `XepLai`, tham số mặc định: khám phá mỗi 10 thẻ, ngưỡng dự án mới 200 người thấy, hồi phục lướt qua 3 ngày); Logistic = G1 10 ngày đầu, học bằng `reco_hoc.hoc_logistic`, nạp bằng `MoHinhHocMay.Doc` rồi chạy tiếp 20 ngày |
| Hạt | 20261201, 20261202, 20261203 |

## 2. So sánh ba chính sách

Độ phủ dự án mới tính trên nhóm dự án mở từ ngày 3 đến hết ngày 29 (bỏ 2 ngày khởi động nguội và ngày cuối); "thấy ≥ 100 người" coi cả dự án đã đủ suất trong 24 giờ là đã phủ. Tiền / phút = tổng tiền thưởng các bài đạt ÷ tổng phút công sức (kể cả bài trượt và bài bỏ dở giữa chừng).

### 2.1. Toàn bộ 30 ngày

| Chính sách | Thấy → bắt đầu | Phiên có bắt đầu | Tiền thực nhận / phút công sức (đồng) | Tiền thực nhận / phiên mở chợ (đồng) | Đạt / bài nộp | Bỏ dở / lượt bắt đầu | DA mới thấy ≥ 100 người trong 24 giờ | Trung vị số người thấy DA mới / 24 giờ | DA mới có ≥ 1 người bắt đầu trong 24 giờ | Trung vị giờ tới người bắt đầu đầu tiên |
|---|---|---|---|---|---|---|---|---|---|---|
| Mới nhất | 5.9% (5.8–5.9) | 43.1% (42.7–43.4) | 3,058 (2,957–3,110) | 8,421 (7,929–8,671) | 74.9% (74.5–75.2) | 8.0% (7.8–8.1) | 95.0% (94.4–95.3) | 244 (240–248) | 99.8% (99.8–99.8) | 0.2 (0.2–0.2) |
| G1 (công thức) | 8.9% (8.8–9.0) | 54.9% (54.3–55.2) | 4,477 (4,402–4,534) | 11,344 (10,746–12,307) | 75.4% (75.0–75.8) | 6.7% (6.6–6.8) | 40.3% (38.8–41.8) | 27 (22–32) | 60.9% (59.1–62.7) | 1.9 (1.5–2.5) |
| Logistic (học từ G1) | 10.3% (10.1–10.5) | 59.2% (58.4–59.6) | 4,361 (4,329–4,398) | 12,630 (11,658–13,878) | 75.0% (74.6–75.3) | 6.4% (6.3–6.5) | 37.0% (35.6–38.2) | 17 (15–19) | 57.2% (56.0–58.1) | 2.2 (2.0–2.4) |

### 2.2. Chỉ giai đoạn sau ngày học (ngày 11–30) — lúc Logistic thực sự khác G1

Độ phủ ở bảng này tính trên dự án mở từ ngày 11 đến hết ngày 29.

| Chính sách | Thấy → bắt đầu | Phiên có bắt đầu | Tiền thực nhận / phút công sức (đồng) | Tiền thực nhận / phiên mở chợ (đồng) | Đạt / bài nộp | Bỏ dở / lượt bắt đầu | DA mới thấy ≥ 100 người trong 24 giờ | Trung vị số người thấy DA mới / 24 giờ | DA mới có ≥ 1 người bắt đầu trong 24 giờ | Trung vị giờ tới người bắt đầu đầu tiên |
|---|---|---|---|---|---|---|---|---|---|---|
| Mới nhất | 5.9% (5.8–5.9) | 43.0% (42.8–43.3) | 3,037 (2,911–3,100) | 8,271 (7,704–8,566) | 74.8% (74.4–75.0) | 7.9% (7.6–8.2) | 95.3% (94.7–95.6) | 246 (244–251) | 99.8% (99.7–99.8) | 0.2 (0.2–0.2) |
| G1 (công thức) | 8.9% (8.8–9.0) | 55.0% (54.5–55.4) | 4,353 (4,259–4,441) | 11,546 (10,402–12,623) | 75.4% (75.1–75.7) | 6.8% (6.8–6.8) | 41.9% (39.8–43.9) | 35 (26–41) | 63.0% (60.9–64.8) | 1.7 (1.3–2.3) |
| Logistic (học từ G1) | 11.2% (10.9–11.3) | 61.4% (60.6–61.8) | 4,217 (4,174–4,276) | 13,463 (11,761–14,966) | 74.8% (74.6–75.1) | 6.3% (6.2–6.4) | 37.2% (35.4–38.8) | 17 (15–19) | 57.8% (56.4–58.7) | 2.1 (1.9–2.2) |

### 2.3. Theo ngày (trung bình qua các hạt)

| Ngày | Mới nhất: thấy → bắt đầu | G1 | Logistic | Mới nhất: đồng / phút | G1 | Logistic |
|---|---|---|---|---|---|---|
| 1 | 6.1% | 9.1% | 9.1% | 3,182 | 5,898 | 5,898 |
| 2 | 5.9% | 8.8% | 8.8% | 3,063 | 5,494 | 5,494 |
| 3 | 5.9% | 9.1% | 9.1% | 3,144 | 4,908 | 4,908 |
| 5 | 5.9% | 8.8% | 8.8% | 3,220 | 5,013 | 5,013 |
| 7 | 5.9% | 9.0% | 9.0% | 3,034 | 4,677 | 4,677 |
| 10 | 5.9% | 8.5% | 8.5% | 3,164 | 4,319 | 4,319 |
| 11 | 6.0% | 8.9% | 11.2% | 2,969 | 4,215 | 4,086 |
| 12 | 5.9% | 8.8% | 10.9% | 3,014 | 4,258 | 4,314 |
| 15 | 6.1% | 9.2% | 11.3% | 3,085 | 4,578 | 4,462 |
| 20 | 5.9% | 8.6% | 10.9% | 3,157 | 4,260 | 4,132 |
| 25 | 6.0% | 9.0% | 11.3% | 3,008 | 4,766 | 4,553 |
| 30 | 5.7% | 8.8% | 11.1% | 3,035 | 4,310 | 4,087 |

Số liệu đủ 30 ngày ở `ket-qua.json` (`tong_hop.*.theo_ngay_*`) và biểu đồ `ti-le-bat-dau-theo-ngay.png`.

![Tỉ lệ bắt đầu và tiền / phút theo ngày](ti-le-bat-dau-theo-ngay.png)

## 3. AUC

AUC = xác suất một mẫu dương được chấm cao hơn một mẫu âm (`reco_hoc.auc`). Câu hỏi "bắt đầu": mỗi lượt hiện của một thẻ, nhãn = bắt đầu trong 24 giờ; câu hỏi "đạt": mỗi bài đã chấm, nhãn = đạt. Dữ liệu kiểm luôn **chia theo thời gian**.

**(a) Tập kiểm = 20% mới nhất của dữ liệu 10 ngày đầu chạy G1** (đúng cách `reco_hoc.hoc_mot_cau_hoi` chia 80/20):

| Hạt | Câu hỏi | Số dòng kiểm | Tỉ lệ dương | AUC G1 (công thức) | AUC logistic |
|---|---|---|---|---|---|
| 20261201 | bắt đầu | 46,430 | 11.0% | 0.609 | 0.675 |
| 20261201 | đạt | 4,158 | 75.1% | 0.626 | 0.664 |
| 20261202 | bắt đầu | 45,549 | 10.8% | 0.627 | 0.685 |
| 20261202 | đạt | 4,231 | 76.1% | 0.617 | 0.655 |
| 20261203 | bắt đầu | 46,129 | 10.9% | 0.617 | 0.669 |
| 20261203 | đạt | 4,268 | 77.6% | 0.638 | 0.684 |

**(b) Tập kiểm = toàn bộ lượt hiện thực sự xảy ra từ ngày 11 đến ngày 29** (sau thời điểm học; lượt hiện trong 24 giờ cuối bị bỏ vì chưa đủ thời gian biết nhãn). Mỗi dòng là lượt hiện do chính sách ghi ở cột đầu tạo ra (nên bị chọn lọc theo cách chính sách đó xếp thẻ):

| Lượt hiện sinh bởi | Câu hỏi | AUC G1 (công thức) | AUC logistic | Số dòng (trung bình) |
|---|---|---|---|---|
| chạy G1 | bắt đầu | 0.636 (0.634–0.638) | 0.688 (0.684–0.694) | 494,169 |
| chạy G1 | đạt | 0.635 (0.632–0.641) | 0.669 (0.666–0.672) | 43,248 |
| chạy logistic | bắt đầu | 0.623 (0.620–0.626) | 0.678 (0.676–0.681) | 441,082 |
| chạy logistic | đạt | 0.635 (0.627–0.640) | 0.671 (0.665–0.674) | 48,496 |

Hệ số logistic học được (hạt đầu, đã chuẩn hoá; dương = tăng khả năng bắt đầu / đạt) nằm ở `ket-qua.json` mục `auc.he_so_logistic_hat_dau`.

## 4. Bảng nhạy cảm: tắt thẻ khám phá / hệ số dự án mới (G1)

Cách tắt (chỉ đổi `ThongSoGoiY`, không sửa mã sản phẩm): tắt thẻ khám phá = `KhamPhaMoi = 0`; tắt hệ số dự án mới = `NguongDuAnMoi = 0` (không dự án nào được coi là "mới" nên không có hệ số 1,5, cũng không có thẻ khám phá vì lý do dự án mới); tắt phạt lướt qua = `NgayHoiPhucLuotQua = 0`. Số liệu tính từ ngày 4 (bỏ 3 ngày khởi động).

| Biến thể G1 | Thấy → bắt đầu | Tiền / phút (đồng) | DA mới thấy ≥ 50 người / 24 giờ | DA mới thấy ≥ 100 người / 24 giờ | DA mới có ≥ 1 người bắt đầu / 24 giờ | Hết hạn mà chưa ai bắt đầu | Trung vị số người thấy / 24 giờ | Trung vị giờ tới người đầu tiên |
|---|---|---|---|---|---|---|---|---|
| G1 (công thức) | 8.9% (8.8–9.0) | 4,406 (4,317–4,468) | 44.9% (43.4–46.2) | 40.3% (38.8–41.8) | 60.9% (59.1–62.7) | 19.6% (18.1–20.9) | 27 (22–32) | 1.9 (1.5–2.5) |
| G1, tắt thẻ khám phá | 8.9% (8.7–9.0) | 4,403 (4,225–4,512) | 45.2% (44.2–46.2) | 40.8% (39.9–42.0) | 57.2% (55.5–58.6) | 31.4% (29.7–32.5) | 24 (19–28) | 1.1 (0.9–1.3) |
| G1, tắt hệ số dự án mới | 8.1% (7.8–8.4) | 4,213 (3,867–4,425) | 24.9% (23.7–26.8) | 23.0% (21.9–24.7) | 28.1% (26.9–30.1) | 57.6% (56.4–58.5) | 0 (0–0) | 7.3 (5.0–9.1) |
| G1, tắt cả hai | 8.2% (8.0–8.3) | 4,223 (4,039–4,478) | 24.1% (22.6–24.9) | 22.0% (20.8–23.0) | 27.3% (25.9–28.2) | 57.1% (56.2–57.6) | 0 (0–0) | 7.8 (6.7–9.1) |
| G1, tắt phạt lướt qua | 8.4% (8.3–8.5) | 4,488 (4,423–4,548) | 36.7% (35.6–38.8) | 32.8% (31.5–34.9) | 51.5% (49.6–54.3) | 25.2% (23.2–27.5) | 10 (8–12) | 4.3 (3.0–5.1) |

![Độ phủ dự án mới](do-phu-du-an-moi.png)

## 5. Nhận xét (đọc cùng các bảng trên)

**G1 hơn "Mới nhất" về tỉ lệ bắt đầu và tiền kiếm được.** Thấy → bắt đầu 8,9% so với 5,9%; tiền thực nhận mỗi phút công sức khoảng
4.500 so với 3.060 đồng; hơn ngay từ ngày 1 (9,1% so với 6,1%), cả ba hạt cùng chiều. Phần lớn lợi thế đến từ việc G1 xếp theo "tiền kỳ vọng mỗi phút"
trong khi thế giới ảo có độ nhạy với tiền; phần học hồ sơ sở thích đóng góp ít: đường tỉ lệ bắt đầu của G1 **không đi lên** theo ngày
(9,1% ở ngày 1, khoảng 8,5–9,2% suốt 30 ngày), chỉ có tiền / phút giảm từ ~5.900 (ngày 1) xuống ~4.300 (ngày 10) rồi dao động khoảng 4.100–4.800.
Nguyên nhân sụt chưa được kiểm chứng; hai giả thuyết: các dự án trả cao trong kho ban đầu bị lấy hết, và mỗi lượt hiện cộng b 0,05 vào mọi thẻ đã thấy
làm mức hợp của mọi thẻ nhích xuống.

**Logistic học từ dữ liệu G1 hơn G1 ở tỉ lệ bắt đầu, không hơn ở tiền / phút.** Sau ngày 10: 11,2% so với 8,9% (khoảng giữa các hạt không chồng nhau),
số phiên có bắt đầu 61,4% so với 55,0%, tiền mỗi phiên mở chợ 13.460 so với 11.550 đồng. Nhưng tiền / phút thấp hơn khoảng 3% (4.217 so với 4.353; khoảng của hai bên
chồng nhau một phần) — mô hình học cách đoán "bấm làm" tốt hơn, còn phần "kiếm được nhiều" vẫn do công thức tiền ghép ở `ChamDiem`, không được học. Hệ số học được hợp lý với thế
giới đã đặt: vị trí thẻ là hệ số âm lớn nhất (−0,37, đúng thiên vị vị trí ẩn), mức hợp lĩnh vực là hệ số dương lớn nhất trong nhóm mức hợp.

**AUC.** Cho câu hỏi "bắt đầu", công thức G1 (chỉ dùng mức hợp thẻ) đạt 0,61–0,64, logistic 0,67–0,69 (tập kiểm 20% mới nhất của 10 ngày đầu, và cả trên các lượt hiện thật
sau ngày 10); cho "đạt": 0,62–0,64 so với 0,66–0,69. Cả hai đều khiêm tốn vì thế giới có nhiễu riêng từng cặp người – dự án (độ lệch 0,5) mà không mô hình nào thấy được; đây không phải trần lý thuyết.
LightGBM **không được chạy**: dữ liệu học (≈230.000 lượt hiện, ≈25.000 lượt bắt đầu) vượt ngưỡng `nen_hoc_lightgbm` nhưng máy không cài `lightgbm`.

**Độ phủ dự án mới là chỗ G1 và logistic thua rõ.** Trong 24 giờ đầu, "Mới nhất" cho 95% dự án mới được ≥ 100 người thấy và 99,8% có người bắt đầu (trung vị 243 người thấy,
người đầu tiên bắt đầu sau ~12 phút), còn G1 chỉ 40% và 61% (trung vị 22 người thấy, ~1,9 giờ); khoảng 20% dự án mới của G1 hết hạn mà chưa ai bắt đầu (so với 0,2%).
Logistic kém G1 thêm vài điểm (37% / 57%). Lý do: dự án mới chưa có số liệu nên điểm của nó chỉ dựa vào mức hợp trung tính và tiền mỗi phút, nên hút người xem về các dự án trả cao
đã có tiếng; chỉ hệ số 1,5 và thẻ khám phá kéo dự án mới lên. Bảng nhạy cảm: **tắt hệ số dự án mới** làm độ phủ sụp (≥ 100 người thấy: 23%; có người bắt đầu: 28%; trung vị 0 người thấy;
57% hết hạn chưa ai bắt đầu); **tắt thẻ khám phá** ít đổi số người thấy nhưng giảm "có ≥ 1 người bắt đầu" từ 61% xuống 57% và tăng dự án hết hạn chưa ai làm từ 20% lên 31%
(tiền / phút và tỉ lệ bắt đầu gần như không đổi, nên thẻ khám phá gần như "miễn phí" trong thế giới này); **tắt phạt lướt qua** giảm độ phủ (33%) và tỉ lệ bắt đầu (8,4%) —
phạt giúp đẩy dự án đã thấy xuống để dự án khác lên. Trong sản phẩm tab "Mới nhất" nằm cạnh "Dành cho bạn" nên hai kênh bù nhau; mô phỏng này chạy mỗi chính sách một mình để đo riêng từng cái.

## 6. Hạn chế của mô phỏng

- **Thế giới do ta đặt.** Sở thích, kỹ năng, độ nhạy với tiền, thiên vị vị trí, nhiễu riêng từng cặp đều là giả định; phần cộng của hệ số tiền (0,6) ảnh hưởng thẳng đến kết luận "G1 kiếm nhiều hơn".
  Ba hằng số của thế giới được chỉnh một lần, chỉ dựa trên lượt chạy thử của "Mới nhất", trước khi chạy G1 và logistic: `ChanBatDau` −3,0 → −3,3 (tỉ lệ bắt đầu của "Mới nhất" từ 7% xuống khoảng 6%),
  số dự án mới mỗi ngày 80 → 100 và suất trung vị 25 → 35 (để kho dự án đang mở không tụt dưới 300). Sau đó không chỉnh thêm gì.
- **Số liệu tuyệt đối không dự báo hệ thống thật** (tỉ lệ bắt đầu, đồng / phút, số lượt). Chỉ chiều so sánh giữa chính sách trong cùng thế giới là có ý nghĩa, và chỉ với 3 hạt.
- **Quy mô nhỏ**: 2.000 labeler, ngưỡng "dự án mới" mặc định 200 người thấy tương đương 10% dân số ảo; ở hệ thống lớn tỉ lệ này khác và độ phủ cũng sẽ khác (chưa thử).
- **Khởi động nguội**: mọi labeler mới đăng ký ở ngày 0 (không có lịch sử), kho dự án ban đầu chưa ai thấy; hai ngày đầu bị loại khỏi độ phủ nhưng vẫn nằm trong bảng "toàn bộ 30 ngày".
- **Hành vi đơn giản hoá**: chỉ trang đầu 20 thẻ, mỗi phiên tối đa một lần bắt đầu, mỗi người làm một dự án tối đa một lần (bỏ dở cũng không làm lại), không "thích", không tìm kiếm, uy tín / cấp độ cố định
  (không tăng theo bài đạt), không chấm trễ (nộp là chấm ngay), không có người thuê thật (60 người thuê, không chặn).
- **Đóng suất**: dự án đóng khi (đạt + đang làm) ≥ số suất; trượt trả suất lại.
- **Làm chậm cập nhật**: ảnh chụp dự án và bài làm xong được chốt theo cửa sổ 15 phút (reco thật nạp mỗi 30 giây); HyperLogLog được thay bằng đếm chính xác số người thấy.
- **Học một lần**: logistic học đúng một lần sau 10 ngày (reco thật học mỗi đêm và chỉ lên production sau A/B ≥ 14 ngày); nhãn "bắt đầu" bỏ "thích"; lượt hiện 24 giờ cuối bị bỏ khi chấm AUC vì chưa đủ thời gian biết nhãn.
- **"Mới nhất" không cập nhật hồ sơ** (hồ sơ không ảnh hưởng thứ tự của nó; sản phẩm thật cũng không ghi dữ liệu học cho tab này).
- **Mỗi chính sách một thế giới riêng** (cùng hạt) chứ không chia người dùng trong một thế giới như A/B thật, nên không có ảnh hưởng chéo giữa các nhóm.
