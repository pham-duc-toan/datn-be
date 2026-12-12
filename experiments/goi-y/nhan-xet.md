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
