# Tổng hợp: khi nào một việc nền bị kẹt (vào hàng lỗi) — toàn dự án

Lập 10/12/2026. Phạm vi: **78 hàng lỗi** của 9 dịch vụ (danh sách đầy đủ ở Phụ lục A).

Cách làm:
1. Đọc cách xử lý của **mọi** nơi nhận tin.
2. Với mỗi chỗ có thể ném lỗi, lần ngược lên **giao diện** để xem người dùng có tạo ra được dữ liệu đó không (ô nhập cho tối đa bao nhiêu ký tự, nút nào hiện ở trạng thái nào, dịch vụ chặn gì).
3. Chạy thật trên stack demo những ca còn nghi ngờ.

Mỗi ca ghi rõ mức kiểm chứng:
- **[ĐÃ CHẠY THẬT]**: làm bằng thao tác thật hoặc tắt thật thành phần hạ tầng, đã thấy tin vào hàng lỗi.
- **[CÙNG CƠ CHẾ]**: chưa chạy riêng, nhưng đi qua đúng đoạn code của một ca đã chạy thật.
- **[CHƯA CHẠY]**: có ghi lý do.

---

## 0. Một việc nền bị kẹt khi nào

Ví dụ một việc nền: “admin duyệt dự án → sổ tiền ghi điều khoản thưởng vào két ký quỹ”. Khi nhận việc, có ba khả năng:

| Gặp gì | Xử lý | Vào hàng lỗi? |
|---|---|---|
| Kết quả nghiệp vụ dự kiến (ví thiếu tiền khi đăng, hết ngân sách cổng link, file video hỏng) | Đi nhánh bình thường: báo người dùng, dự án quay về Nháp… | Không |
| Việc cần người quyết (két đã hoàn về người thuê mà vẫn còn bài đạt cần trả) | Mở “việc cần xử lý tay” cho admin | Không |
| Mọi lỗi khác | Thử lại 5 lần, cách nhau 1, 3, 9, 27, 30 giây (khoảng 70 giây). Vẫn lỗi thì vào hàng lỗi: đội kỹ thuật nhận email, trang “Tình trạng hệ thống” báo đỏ | **Có** |
| Tin sai khuôn (hai dịch vụ lệch phiên bản) | Không thử lại | **Có, ngay lập tức** |

Tin vào hàng lỗi **không mất**. Đội kỹ thuật sửa nguyên nhân rồi đẩy tin về hàng cũ. Chạy lại bao nhiêu lần thì việc cũng chỉ được làm một lần (đã kiểm: trả thưởng chạy lại hai lần vẫn chỉ cộng 10.000 đ một lần).

Từ bảng trên, việc nền chỉ thật sự kẹt vì bốn nguồn:

| Nhóm | Nguồn | Mục |
|---|---|---|
| A | Người dùng nhập dữ liệu hợp lệ ở giao diện, nhưng chỗ nhận lưu không vừa (hoặc xử lý quá lâu) | 1 |
| B | Một thành phần hạ tầng sập lâu hơn thời gian thử lại | 2 |
| C | Triển khai hai dịch vụ lệch phiên bản | 3 |
| D | Dữ liệu quá lớn: là rủi ro, chưa xảy ra với dữ liệu hiện tại | 4 |

Ngoài bốn nhóm này chỉ còn các **chốt chặn phòng hờ** (mục 5): đúng luồng thì không chạm tới, chỉ chạm được bằng tin giả.

---

## 1. Nhóm A — người dùng tự gây ra được bằng giao diện, không cần gì sập

### 1.1 Mời người chưa có tài khoản vào dự án có tên dài — [ĐÃ CHẠY THẬT]

**Bình thường**
1. Người thuê tạo dự án. Ô “Tên dự án” cho tối đa 200 ký tự, dịch vụ cũng cho 200.
2. Admin duyệt.
3. Người thuê vào tab Thành viên, mời theo email.
4. Email chưa có tài khoản thì hệ thống soạn thư “Lời mời tham gia dự án “‹tên›” trên Crowd Label”, kèm link đăng ký.
5. Người được mời đăng ký bằng đúng email đó thì lời mời tự gắn vào tài khoản.

**Hỏng ở đâu**
- Tiêu đề thư = 42 ký tự cố định + tên dự án, nhưng chỗ lưu tiêu đề chỉ chứa 200 ký tự. Vì vậy **tên từ 159 ký tự trở lên** là tràn.
- Lần thử nào cũng tràn y như nhau, nên sau 5 lần thì vào hàng lỗi.

**Chạy thật**
- Tên 192 ký tự (“Gán nhãn cảm xúc bình luận khách hàng về dịch vụ giao hàng nhanh trong khu vực nội thành Hà Nội…”): hàng lỗi 0 → 1, **không có thư nào được tạo**. Log ghi “value too long for type character varying(200)”.
- Đối chứng tên 22 ký tự: thư được tạo và gửi (tiêu đề 64 ký tự).

**Hậu quả**
- Người thuê vẫn thấy lời mời “Đang chờ” như thường, không biết thư không đi.
- Người được mời không nhận được gì, nên không biết mà đăng ký, và lời mời hết hạn.
- Mời người **đã có** tài khoản thì không sao, vì thông báo trong ứng dụng có tiêu đề cố định.
- **Chạy lại không giúp được**: tin vẫn tràn y như cũ. Phải sửa code trước (Q10).

### 1.2 Mời một địa chỉ email dài hơn 100 ký tự — [ĐÃ CHẠY THẬT]

**Bình thường**: như 1.1.

**Hỏng ở đâu**: thư mời lưu “tên người nhận” bằng chính địa chỉ email. Chỗ lưu tên chỉ chứa 100 ký tự, trong khi ô mời cho tới 320 ký tự.

**Chạy thật**: dự án tên ngắn, mời `nguyen.thi.thanh.huong.phong.ke.toan.tong.hop.chi.nhanh.xxxxxxxx@cong-ty-tnhh-thuong-mai-dich-vu-van-tai.com.vn` (111 ký tự): hàng lỗi 1 → 2, không có thư.

**Hậu quả**: như 1.1. Hiếm gặp hơn, nhưng là email hợp lệ.

(Hai tin thử nghiệm đã được xoá khỏi hàng lỗi sau khi kiểm. Hiện mọi hàng lỗi đều trống.)

### 1.3 Video rất dài — [CHƯA CHẠY: cần một video vài giờ, mỗi lần thử mất hơn 5 giờ]

**Bình thường**
1. Người thuê tải video lên (mỗi file tối đa 5 GB, **không giới hạn thời lượng**).
2. Trước khi cho bấm Đăng, hệ thống cắt sẵn từng đoạn mẫu thành các mảnh phát có chữ chìm.
3. Cắt xong thì mẫu “sẵn sàng”. Video hỏng thì mẫu báo lỗi; bỏ mẫu đó đi là đăng được.

**Hỏng ở đâu**
- Mỗi đoạn có hạn cắt **1 giờ**.
- Quá hạn thì hệ thống không coi là “video hỏng” mà coi là lỗi kỹ thuật. Vì vậy nó cắt lại từ đầu, lần nào cũng quá hạn, và sau 5 lần thì vào hàng lỗi.
- Đoạn càng dài, độ phân giải càng cao thì càng dễ quá 1 giờ. Ngưỡng cụ thể phụ thuộc tốc độ máy cắt, nên tôi không đưa ra con số.

**Hậu quả**
- Người thuê thấy “1 video đang xử lý” mãi, và nút Đăng báo còn thiếu “video đang chuẩn bị”.
- Đội kỹ thuật chạy lại thì cũng quá hạn y như cũ. Phải sửa code trước (Q11).

### 1.4 Nghi vấn đã kiểm và loại

| Nghi vấn | Vì sao không xảy ra |
|---|---|
| Admin xác nhận gian lận, ghi chú gần 1000 ký tự, tích “khoá tài khoản” → lý do khoá = “Gian lan (ho so ‹mã›): ‹ghi chú›” vượt 1000 ký tự | Hàm khoá của hệ thống **tự cắt** lý do còn 1000 ký tự trước khi lưu |
| Lý do khoá, từ chối rút tiền, từ chối CCCD, từ chối đơn tham gia, ghi chú khiếu nại, lý do huỷ dự án dài → thông báo tràn | Các lý do này tối đa 500–1000 ký tự, còn nội dung thông báo chứa được 2000 |
| Thông báo toàn hệ thống có tiêu đề hoặc nội dung dài | Trang admin giới hạn đúng bằng chỗ lưu (200 / 2000) |
| Tóm tắt đối soát dài → thư báo đội kỹ thuật tràn | Đã cắt còn 1500 ký tự trước khi gửi |
| Việc cần xử lý tay có tiêu đề hoặc mô tả dài | Admin tự cắt trước khi lưu |
| Admin từ chối dự án rồi người thuê đăng lại → ký quỹ cũ chặn lần giữ tiền mới | Từ chối đưa dự án sang “Đã huỷ” nên không đăng lại được. Thiếu tiền thì dự án về Nháp và chưa có két, nên đăng lại bình thường |
| Khoá tài khoản đúng lúc labeler đang nộp bài | Hai bên xếp hàng theo dòng dữ liệu; bên đến sau thấy trạng thái mới, không ném lỗi |

---

## 2. Nhóm B — thành phần hạ tầng sập lâu hơn thời gian thử lại

Quy tắc chung: mỗi nơi nhận tin đều ghi vào CSDL riêng của nó, kể cả việc chỉ đánh dấu “đã xử lý tin này”. CSDL đó sập quá khoảng 70 giây thì **mọi tin tới trong lúc sập** vào hàng lỗi. Chỉ những tin tới trong khoảng 70 giây cuối là tự xong khi CSDL lên lại.

Không mất tin. Bật lại thành phần đó rồi chạy lại là xong. Bảng dưới là những gì người dùng thấy **cho tới khi đội kỹ thuật chạy lại**.

| Sập | Đúng lúc người dùng đang… | Thấy gì cho tới khi chạy lại | Kiểm chứng |
|---|---|---|---|
| **CSDL sổ tiền** | Admin duyệt dự án | Dự án vẫn chạy, labeler vẫn làm. Nhưng két chưa có điều khoản thưởng, nên **sau này chấm xong labeler ĐẠT mà ví không tăng** (kẹt dây chuyền; chạy lại phải đúng thứ tự: điều khoản trước, trả thưởng sau) | [ĐÃ CHẠY THẬT] sập ~25 giây đúng lúc duyệt |
| | Admin duyệt lệnh nạp | Ví không tăng | [CÙNG CƠ CHẾ] |
| | Người thuê bấm Đăng | Dự án đứng ở “Đang ký quỹ” (không huỷ, không xoá được, xem mục 6 câu 1) | [ĐÃ CHẠY THẬT] (case 15) |
| | Đóng thu bài và chấm xong | Labeler đạt nhưng chưa có tiền | [CÙNG CƠ CHẾ] |
| | Admin chấp nhận khiếu nại | Bài thành đạt nhưng chưa có tiền | [CÙNG CƠ CHẾ] |
| | Khách vượt cổng link | Người chia sẻ chưa được trả | [CÙNG CƠ CHẾ] |
| | Dự án kết thúc hoặc bị huỷ | Ký quỹ còn dư chưa về ví người thuê | [CÙNG CƠ CHẾ] |
| | Chuyển khoản rút tiền xong hoặc thất bại | Lệnh rút đứng ở “đang chuyển”; chuyển thất bại thì tiền chưa về lại ví | [CÙNG CƠ CHẾ] |
| **CSDL dự án** | Sổ tiền vừa giữ ký quỹ | **Ví đã trừ tiền** mà dự án vẫn đứng “Đang ký quỹ” | [CÙNG CƠ CHẾ] |
| | Chấm xong | Bài không hiện đạt/trượt, chưa mở được khiếu nại (tiền thưởng vẫn trả, vì sổ tiền nhận tin riêng) | [CÙNG CƠ CHẾ] |
| | Khách vượt cổng link | Nhãn của lượt đó không vào kết quả dự án (người chia sẻ vẫn được trả) | [CÙNG CƠ CHẾ] |
| | Video vừa cắt xong | Người thuê vẫn thấy “video đang xử lý”, chưa đăng được | [CÙNG CƠ CHẾ] |
| | Admin khoá tài khoản | Bài đang làm của người bị khoá chưa bị thu hồi (suất vẫn bị giữ) | [CÙNG CƠ CHẾ] |
| | Người được mời bằng email vừa xác thực email | Không thấy lời mời trong tài khoản | [CÙNG CƠ CHẾ] |
| | Admin gộp thẻ chủ đề | Dự án vẫn mang thẻ cũ | [CÙNG CƠ CHẾ] |
| **CSDL chấm** | Đợt thu bài đóng | **Dự án đứng “Đang chấm” mãi, không ai được trả.** Không có việc nền nào tự quét lại; đã tìm trong cả dịch vụ dự án lẫn dịch vụ chấm | [CÙNG CƠ CHẾ] |
| | Labeler nộp bài | Bài không vào hàng kiểm gian lận và chấm câu trả lời mở | [CÙNG CƠ CHẾ] |
| | Dự án kết thúc hoặc huỷ | Mốc đóng dự án chưa được ghi, nên dữ liệu chấm chưa được lưu trữ và dọn đúng hạn (người dùng không thấy gì khác) | [CÙNG CƠ CHẾ] |
| **CSDL tài khoản** | Admin xác nhận gian lận và tích khoá | **Tài khoản chưa bị khoá**: vẫn đăng nhập, vẫn làm bài | [CÙNG CƠ CHẾ] |
| | Chấm xong, khiếu nại xong, uy tín đổi | Cấp độ và huy hiệu chưa cập nhật | [CÙNG CƠ CHẾ] |
| | Admin gộp thẻ chủ đề | Hồ sơ labeler vẫn mang thẻ cũ | [CÙNG CƠ CHẾ] |
| **Dịch vụ tài khoản** (không phải CSDL) | Người được mời bằng email đăng ký rồi xác thực email | Lời mời không tự gắn vào tài khoản | [CÙNG CƠ CHẾ] |
| **CSDL thông báo** | Bất cứ việc gì có thông báo | Thông báo không hiện, thư không đi, **kể cả thư xác thực email và thư đặt lại mật khẩu** (người dùng bấm “Gửi lại” sau khi CSDL lên thì nhận được). Chính thư báo động hàng lỗi cho đội kỹ thuật cũng không đi; trang “Tình trạng hệ thống” vẫn báo | [CÙNG CƠ CHẾ] |
| **CSDL thanh toán** | Admin duyệt lệnh rút | Lệnh rút không vào danh sách chờ chuyển khoản; người dùng thấy “đang xử lý” mãi | [CÙNG CƠ CHẾ] |
| **CSDL admin** | Bất cứ việc gì sinh “việc cần xử lý tay” | Admin **không thấy việc đó**, không có gì báo | [CÙNG CƠ CHẾ] |
| **CSDL gợi ý** | Labeler bắt đầu, nộp, bỏ dở bài; dự án được chấm; tài khoản mới đăng ký | Sở thích thiếu các hành vi đó; **trang Chợ dự án lỗi 500** trong lúc sập | [ĐÃ CHẠY THẬT] |
| **Redis gợi ý** | Labeler tham gia dự án, bắt đầu làm; chủ dự án chặn hoặc bỏ chặn labeler | Kẹt **cả** “ghi nhận tham gia” lẫn “ghi nhận bắt đầu làm”; Chợ dự án lỗi 500 trong lúc sập | [ĐÃ CHẠY THẬT] |
| **Kho file** | Người thuê vừa tải video; bật xem trước | Mỗi lượt xử lý, thư viện kho file tự thử thêm (~50 giây), nên **kho phải sập quá khoảng 4–5 phút** mới kẹt. Kẹt thì “video đang xử lý” mãi, bản xem trước không có | [ĐÃ CHẠY THẬT] sập ~3 phút thì tự lành |

Các thành phần sập mà **không** làm việc nền vào hàng lỗi:

| Sập | Vì sao |
|---|---|
| RabbitMQ | Tin nằm trong hộp thư đi của từng dịch vụ; RabbitMQ lên lại thì gửi tiếp |
| Máy chủ email | Gửi thư là việc riêng, tự thử lại; việc nền chỉ ghi “cần gửi” vào CSDL |
| Dịch vụ dự án (khi dịch vụ chấm hỏi dữ liệu) | Dịch vụ chấm ghi “cần chấm” trước, rồi tự hỏi lại ở vòng sau |
| Dịch vụ phân tích câu trả lời mở | Chấm chờ; quá hạn thì so khớp theo chữ |

---

## 3. Nhóm C — triển khai lệch phiên bản

**Bình thường**: hai dịch vụ dùng chung một khuôn tin.

**Hỏng**: bên gửi lên bản mới có thêm trường hoặc thêm giá trị, trong khi bên nhận chưa lên bản mới. Khi đó **mọi tin loại đó vào hàng lỗi ngay**, không thử lại.

Ví dụ thật: thêm nhóm người nhận thứ tư cho thông báo toàn hệ thống mà dịch vụ thông báo chưa cập nhật. Trang admin chỉ cho chọn 3 nhóm, nên người dùng không tự gây ra được.

**Cách tránh**: luôn triển khai bên nhận trước. Tin kẹt thì chạy lại sau khi bên nhận đã lên bản mới.

---

## 4. Nhóm D — rủi ro khi dữ liệu lớn (chưa xảy ra, chưa thử)

**Admin gộp thẻ chủ đề** (ví dụ gộp hai thẻ “Tiếng Việt” trùng nhau):
- Dịch vụ tài khoản nạp **mọi** người dùng có thẻ đó vào bộ nhớ rồi sửa từng người trong một lần ghi. Dịch vụ dự án làm tương tự với mọi dự án có thẻ.
- Với vài trăm nghìn labeler, lần ghi này có thể hết bộ nhớ hoặc chạy quá lâu. Thử lại thì hỏng y như cũ, rồi vào hàng lỗi.
- Với dữ liệu hiện tại thì chạy bình thường. Cách sửa ở Q12.

---

## 5. Chốt chặn phòng hờ: chỉ chạm được bằng tin giả

Các chỗ dưới đây có ném lỗi, nhưng đúng luồng thì không có cách nào tới được. Cột “Vì sao không xảy ra” đã đối chiếu với cả giao diện lẫn dịch vụ.

| Chốt chặn | Vì sao không xảy ra | Chạm thì sao |
|---|---|---|
| Két ký quỹ không đủ tiền trả một bài hoặc một lượt link | Sổ tiền đã chặn việc trả quá số suất và quá ngân sách cổng ngay từ trước; thiếu nghĩa là sổ đã lệch do bug | Hàng lỗi: thà dừng còn hơn để két âm. Đã giả lập bằng cách sửa số dư két về 0, rồi sửa lại và chạy lại thì trả đúng một lần |
| Kết quả chấm cho dự án chưa từng mở thu bài | Chỉ dịch vụ chấm gửi kết quả, và nó chỉ chấm dự án đã đóng thu bài | Hàng lỗi |
| “Đã thu xong” mà dịch vụ dự án trả lời dự án chưa đóng thu bài, hoặc không tìm thấy dự án | Đổi trạng thái và gửi tin nằm trong cùng một lần ghi; không có thao tác mở lại thu bài; dự án đã chạy thì không xoá được | Hàng lỗi |
| Nhãn rỗng từ cổng link | Cổng kiểm từng câu trả lời, thiếu thì trả lỗi cho khách ngay | Hàng lỗi (chỉ mất nhãn lượt đó) |
| Thông báo toàn hệ thống cho nhóm người nhận lạ | Như mục 3 | Hàng lỗi |
| Giữ ký quỹ xong (hoặc thiếu tiền) mà dự án đã rời “Đang ký quỹ” | Ở trạng thái này không ai huỷ, xoá, duyệt hay từ chối được (đã chạy thật: case 15) | Hàng lỗi |
| Kết quả chấm hoặc khiếu nại cho dự án không có két | Mọi dự án được chấm đều đã qua ký quỹ | Thành việc cần xử lý tay (không phải hàng lỗi) |
| Kết quả chấm hoặc khiếu nại khi két đã đóng hoặc đã trả đủ suất | Tài liệu này không xét: dù xảy ra thì cũng thành việc cần xử lý tay, **không bao giờ vào hàng lỗi** | Việc cần xử lý tay |
| Lượt vượt link cho dự án không có két | Cổng chỉ phục vụ dự án đã duyệt, tức là đã ký quỹ | Thành việc cần xử lý tay |
| Báo chuyển khoản xong hoặc thất bại cho lệnh rút không tồn tại | Lệnh chuyển luôn sinh ra từ một lệnh rút có thật | Thành việc cần xử lý tay |
| Video cắt xong cho dự án không còn mẫu nào | Có thể xảy ra (người thuê xoá mẫu trong lúc cắt) | **Bỏ qua**, không phải lỗi |

---

## 6. Những câu tôi nói trước đây: đúng hay sai

Đối chiếu từng câu trong lần giải thích “6 luồng” trước đây:

| # | Câu đã nói | Thực tế | Bằng chứng |
|---|---|---|---|
| 1 | “Người thuê huỷ dự án đúng lúc ledger đang giữ tiền → admin hoàn tiền tay” | **Sai, không xảy ra được.** Lúc “Đang ký quỹ”, giao diện không có nút huỷ; gọi thẳng API thì bị từ chối; xoá, admin duyệt và admin từ chối đều bị từ chối. Mọi đường huỷ hợp lệ (admin từ chối, người thuê huỷ lúc chờ duyệt) đều tự hoàn đủ tiền | Chạy thật (case 15, 7/7) |
| 2 | “Ledger lỗi ở bước ghi điều khoản → luồng trả thưởng kẹt theo” | **Đúng**, nhưng chỉ khi CSDL sổ tiền sập quá 70 giây đúng lúc admin duyệt (mục 2) | Chạy thật |
| 3 | “Két không đủ tiền trả một bài → hàng lỗi” | **Chỉ là chốt chặn**; không thao tác nào làm ra được (mục 5) | Giả lập bằng sửa số dư |
| 4 | “Kết quả chấm cho dự án chưa từng có đợt thu bài → hàng lỗi” | **Không xảy ra được** (mục 5) | Tin giả |
| 5 | “Dịch vụ chấm nhận ‘đã thu xong’ nhưng dịch vụ dự án trả lời ‘chưa đăng / chưa đóng’ → hàng lỗi” | **Không xảy ra được** (mục 5) | Tin giả |
| 6 | “Dịch vụ dự án tạm không trả lời khi chấm → không kẹt, tự thử lại” | **Đúng** | Đọc code |
| 7 | “Câu trả lời từ cổng link rỗng → hàng lỗi” | **Không xảy ra được**: cổng chặn trước | Tin giả |
| 8 | “Dự án không có két → việc tay ‘không trả được tiền lượt vượt link’” | **Không xảy ra từ giao diện**: cổng chỉ phục vụ dự án đã ký quỹ | Đọc code |
| 9 | “Thông báo toàn hệ thống cho nhóm lạ → hàng lỗi” | **Chỉ khi triển khai lệch phiên bản** (mục 3). Gửi nhóm lạ từ admin thì bị chặn ngay, không kẹt | Chạy thật (bị chặn) + tin giả |
| 10 | “CSDL hoặc Redis gợi ý sập quá 70 giây → hàng lỗi; **feed vẫn chạy**” | Nửa đầu đúng. **Nửa sau sai**: trang Chợ dự án lỗi 500 trong lúc sập | Chạy thật |
| 11 | “Redis gợi ý sập chỉ kẹt việc bắt đầu làm” | **Thiếu**: kẹt cả “ghi nhận tham gia” | Chạy thật |
| 12 | “File hỏng hoặc không tìm thấy → đánh dấu lỗi, không kẹt” | **Đúng** | Chạy thật (âm thanh đổi đuôi .mp4) |
| 13 | “Kho file hoặc ffmpeg sập quá 70 giây → hàng lỗi” | **Sai hai chỗ.** (1) Kho file phải sập quá khoảng 4–5 phút; sập 3 phút thì tự lành. (2) Không có chuyện “ffmpeg sập”: ffmpeg chạy ngay trên máy đó, nó báo lỗi nghĩa là video hỏng, và video hỏng thì không kẹt. Ca có thật là **cắt quá 1 giờ** (1.3) | Chạy thật (kho sập 3 phút) |
| 14 | “Két không tồn tại, đã hoàn tiền hoặc đã trả đủ suất → việc tay” | **Đúng là không vào hàng lỗi.** “Két không tồn tại” thì không xảy ra từ giao diện; hai ý còn lại không xét ở đây vì không liên quan hàng lỗi (mục 5) | Đọc code |

**Những ca trước đây tôi bỏ sót** (nay đã có ở trên):
- Lời mời qua email bị kẹt vì tên dự án dài hoặc email dài (1.1, 1.2). Đây là hai ca duy nhất người dùng tự gây ra được mà không cần gì sập; cả hai đã chạy thật.
- Video cắt quá 1 giờ (1.3).
- Gần hết bảng ở mục 2: lần trước tôi chỉ nói về sổ tiền, gợi ý và kho file. Các ca nặng nhất bị bỏ sót là: **CSDL chấm sập lúc đóng thu bài thì dự án đứng “Đang chấm” mãi**, **CSDL tài khoản sập thì kẻ gian lận chưa bị khoá**, và **CSDL admin sập thì việc cần xử lý tay biến mất mà không ai biết**.
- Lệch phiên bản (mục 3) và gộp thẻ khi dữ liệu lớn (mục 4).

---

## 7. Quyết định (chốt 11/12/2026)

### Q10. Sửa lời mời kẹt (1.1, 1.2) — đã chốt: chặn từ ô nhập (không tự cắt chữ)

**Đã chốt (11/12/2026), khác cả A lẫn B dưới đây:**
- Tên dự án tối đa **150 ký tự** (cài đặt `project.name_max_length`, mặc định và trần đều 150). Tiêu đề thư mời = 42 ký tự cố định + tên dự án ≤ 192, vừa ô 200.
- Tên người nhận = tên đăng ký, tối đa 100 ký tự (đã chặn sẵn lúc đăng ký và sửa hồ sơ). Người được mời **chưa có tài khoản**: để trống tên (thư mở đầu “Xin chào,”).
- Test `NoiDungVuaCotTests` chạy **mọi** mẫu thông báo / thư (cả bản tiếng Anh) với mọi chữ ở độ dài tối đa thật của nó (tên dự án 150, tên người 100, tiêu đề thông báo admin 200…) và đối chiếu sức chứa đọc từ mô hình CSDL. Mẫu thêm sau mà tràn thì test đỏ.

Các phương án đã cân nhắc:

| Phương án | Cách làm | Được | Mất |
|---|---|---|---|
| A | Chỉ sửa mẫu thư mời: cắt tên dự án cho vừa tiêu đề (thêm “…”); tên người nhận lấy phần trước @ | Ít việc nhất | Mẫu thông báo khác thêm sau này lại có thể tràn |
| **B (đề xuất)** | Chặn chung ở chỗ ghi thông báo và thư: tiêu đề, nội dung, tên người nhận đều tự cắt theo sức chứa (thêm “…”), giống cách admin đang làm với việc cần xử lý tay. Thêm test chạy **mọi** mẫu với tên dự án 200 ký tự và email 320 ký tự | Dịch vụ thông báo nhận chữ từ mọi dịch vụ khác; chặn ở một chỗ thì hết cả loại lỗi này, kể cả mẫu thêm sau | Tiêu đề rất dài bị cắt (vẫn đọc được) |

### Q11. Video cắt quá 1 giờ (1.3) — đã chốt: nhận mọi video, quá hạn thì in chữ chìm một phần

**Đã chốt (11/12/2026), thay cho A / B dưới đây:** không giới hạn thời lượng video. Mỗi đoạn mẫu:
1. Cắt + in chữ chìm dùng chung trong tối đa `max(10 phút, 3 × độ dài đoạn)`, trần 1 giờ.
2. Quá hạn: giữ các mảnh đã cắt xong (có chữ chìm), phần còn lại cắt nhanh **không in chữ chìm dùng chung**, nối tiếp đúng mốc thời gian. Mảnh đầu / cuối của đoạn vẫn có chữ riêng từng người xem lúc phát. Lý do: dữ liệu bị lấy cắp đã mang chữ chìm một phần thì cũng hết giá trị.
3. Chỉ khi cả phần cắt nhanh cũng quá `max(10 phút, 3 × phần còn lại)` mới báo mẫu lỗi bằng câu dễ hiểu. Không còn trường hợp cắt lại 5 lần rồi vào hàng lỗi.

Các phương án đã cân nhắc:

| Phương án | Cách làm | Được | Mất |
|---|---|---|---|
| A | Giới hạn thời lượng video lúc nạp (cài đặt mới), quá thì báo ngay “video dài quá X phút” | Người thuê biết ngay lúc tải | Phải chọn X; video dài hợp lệ bị chặn |
| **B (đề xuất)** | Hạn cắt tính theo độ dài đoạn thay vì cố định 1 giờ; nếu vẫn quá hạn thì coi như “không xử lý được video này”, giống video hỏng: mẫu báo lỗi rõ ràng, bỏ mẫu đó là đăng được | Không bao giờ vào hàng lỗi; không chặn video dài nếu máy cắt kịp | Video quá dài chỉ biết lỗi sau khi cắt thử |

Có thể làm cả hai.

### Q12. Gộp thẻ khi dữ liệu lớn (mục 4) — đã chốt: một câu lệnh trong CSDL

Đề xuất: thay “nạp mọi người vào bộ nhớ rồi sửa” bằng **một câu lệnh cập nhật chạy thẳng trong CSDL** (thay mã thẻ cũ bằng mã mới ngay trong mảng). Làm như vậy ở cả dịch vụ tài khoản lẫn dịch vụ dự án: bộ nhớ không phình theo số người. Thêm test với số người lớn.

### Q13. Nạp mẫu khi kho file chập chờn (phát hiện ở case 5a) — đã chốt: tự thử lại

- **Bình thường**: người thuê thêm mẫu → hệ thống đọc file, kiểm tra, đánh dấu sẵn sàng.
- **Hỏng ở đâu**: kho file hoặc CSDL không trả lời vài giây đúng lúc đọc → mẫu bị đánh dấu lỗi vĩnh viễn, dù file không hỏng.
- **Đã sửa**: lỗi hạ tầng → mẫu về hàng chờ, thử lại giãn dần 30 giây, 1, 2, 4 phút (cài đặt `dataset.ingest_retry_max` = 5 lần, `dataset.ingest_retry_delay` = 30 giây); hết lượt mới báo lỗi bằng câu dễ hiểu. Lỗi do file (hỏng, sai loại, trùng) vẫn báo ngay.

### Kèm theo (không cần chốt)

- Bài test tình huống lỗi (`tests/e2e/e2e_dlq_tung_case.py`): thêm case 16 (tên dự án dài + mời email) và case 17 (email dài). Trước khi sửa thì hai case này phải vào hàng lỗi, sau khi sửa thì phải có thư.
- Có thể thêm các ca “CSDL chấm / tài khoản / admin sập” (mục 2) vào bài test để chuyển từ [CÙNG CƠ CHẾ] sang [ĐÃ CHẠY THẬT].

---

## Phụ lục A — 78 hàng lỗi (dành cho đội kỹ thuật)

Nhóm: A = người dùng gây ra được · B = hạ tầng sập · C = lệch phiên bản · D = dữ liệu lớn · chốt = chỉ tin giả. Mọi hàng đều thuộc C khi đổi khuôn tin; cột chỉ ghi C cho hàng có ví dụ cụ thể.

| Dịch vụ nhận | Hàng đợi (`<dịch vụ>.<tên>`) | Việc nghiệp vụ | Nhóm |
|---|---|---|---|
| admin (1) | manual-action-required | Mở việc cần xử lý tay | B |
| identity (5) | fraud-case-confirmed | Khoá tài khoản gian lận | B |
| | project-grading-applied · attempt-appeal-resolved · reputation-changed | Xếp hàng tính cấp độ, huy hiệu | B |
| | tag-merged | Gộp thẻ trên hồ sơ | B, D |
| ledger (10) | deposit-confirmed | Cộng tiền nạp | B |
| | project-publish-requested | Giữ ký quỹ (thiếu tiền thì báo từ chối, không kẹt) | B, chốt |
| | project-published | Ghi điều khoản thưởng vào két | B (kéo theo project-graded) |
| | project-graded · attempt-appeal-resolved | Trả thưởng bài đạt | B, chốt |
| | click-validated | Trả tiền lượt vượt link | B, chốt |
| | project-completed · project-cancelled | Hoàn ký quỹ còn dư | B |
| | payout-completed · payout-failed | Chốt lệnh rút | B, chốt |
| media (3) | chuan-hoa | Cắt video thành mảnh phát | **A (1.3)**, B (kho file > 4–5 phút) |
| | preview-requested | Tạo bản xem trước | B (kho file) |
| | samples-ingested | Chỉ xếp việc cắt vào hàng | Thực tế không kẹt |
| notification (31) | invitation-created | Thông báo / thư mời | **A (1.1, 1.2)**, B |
| | system-announcement | Thông báo toàn hệ thống | B, C |
| | email-verification-requested · password-reset-requested | Thư xác thực / đặt lại mật khẩu | B |
| | 27 hàng còn lại: attempt-appeal-resolved, badge-awarded, deposit-confirmed, escrow-rejected, escrow-released, funds-earned, identity-rejected, identity-verification-submitted, identity-verified, join-request-decided, join-request-submitted, level-changed, liked-project-deadline-soon, member-added, ops-dlq-alert, ops-reconciliation-alert, payout-completed, payout-failed, project-cancelled, project-graded, project-published, refund-issued, reputation-penalized, two-factor-changed, user-blocked, user-unblocked, withdrawal-rejected | Thông báo trong ứng dụng / thư | B |
| payment (1) | payout-requested | Ghi lệnh chuyển khoản cho lệnh rút đã duyệt | B |
| project (8) | escrow-reserved · escrow-rejected | Chuyển dự án khỏi “Đang ký quỹ” | B, chốt |
| | project-graded | Ghi đạt/trượt, mở khiếu nại | B, chốt |
| | gate-solved | Lưu nhãn từ cổng link | B, chốt |
| | video-prepared | Đánh dấu video sẵn sàng | B |
| | user-blocked | Thu hồi bài đang làm | B |
| | user-email-verified | Gắn lời mời qua email | B (kể cả dịch vụ tài khoản sập) |
| | tag-merged | Gộp thẻ trên dự án | B, D |
| quality (4) | collection-finished | Chấm dự án | B (**dự án đứng “Đang chấm”**), chốt |
| | attempt-submitted | Xếp bài vào hàng kiểm gian lận / câu mở | B |
| | project-completed · project-cancelled | Lưu trữ dữ liệu chấm | B |
| reco (15) | attempt-started · attempt-submitted · attempt-abandoned · project-graded · user-registered | Ghi hành vi, sở thích (hành vi sang ClickHouse qua Redis, nên ClickHouse sập không kẹt) | B (CSDL + Redis gợi ý; project-graded đọc thêm CSDL dự án) |
| | member-added · member-removed · member-blocked · member-unblocked · owner-blocklist-changed | Loại trừ dự án khỏi gợi ý | B (Redis gợi ý) |
| | project-published · project-paused · project-resumed · project-cancelled · project-collection-finished | Nạp lại danh mục ngay (vẫn tự nạp mỗi 30 giây) | B; kẹt cũng không ảnh hưởng người dùng |

## Phụ lục B — cách chạy lại hai ca mới

- Ca 1.1 / 1.2: script `C:\Users\LENOVO\AppData\Local\Temp\claude\s\444911633774\scratchpad\e2e_ten_dai_moi_email.py` và `C:\Users\LENOVO\AppData\Local\Temp\claude\s\444911633774\scratchpad\e2e_email_dai.py` (thư mục tạm, có thể bị dọn). Chạy bằng `E2E_PROFILE=demo E2E_GATEWAY=http://127.0.0.1:18080 E2E_RABBIT_MGMT=http://127.0.0.1:25672 PYTHONIOENCODING=utf-8`. Khi làm bước “Kèm theo” ở mục 7 thì chuyển hai script này vào `tests/e2e/e2e_dlq_tung_case.py`.
- Chạy một mình trên stack demo.
