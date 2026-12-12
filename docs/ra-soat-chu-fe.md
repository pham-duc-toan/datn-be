# Rà chữ mô tả ở frontend (bước 2 của tiep-tuc-cong-viec.md)

Tiêu chí: xem bước 2 trong [tiep-tuc-cong-viec.md](tiep-tuc-cong-viec.md). Mỗi đợt chỉ ghi vào phần của mình.
Loại: `nhac-lai` (nhắc lại tiêu đề / điều nhìn là thấy) · `noi-bo` (giải thích cách hệ thống làm bên trong) · `luat-thua` (luật không cần
để thao tác) · `nhat-ky` (ghi chú kiểu "không còn / giờ đã") · `liet-ke` (câu dài liệt kê) · `placeholder` (chuyển thành placeholder) ·
`rut-gon` (giữ ý, viết ngắn lại) · `sua-tieu-de` (sửa tiêu đề cho rõ thay vì mô tả).

## Đợt A — labeler

| Trang | Chữ cũ | Mới (hoặc "xoá") | Loại |
|---|---|---|---|
| `cho/[id]` | Câu hỏi của dự án — “Mỗi câu trong bài, bạn trả lời các câu hỏi này bằng công cụ tương ứng … tour hướng dẫn sẽ chỉ cách dùng.” | xoá | nhac-lai |
| `cho/[id]` | “Một bài gồm N câu (mỗi câu một mẫu, kèm vài câu kiểm tra). Làm như bài kiểm tra: được quay lại sửa, bỏ qua câu khó để làm sau — cuối cùng nộp cả bài một lần.” | “Một bài gồm N câu, kèm vài câu kiểm tra. Nộp cả bài một lần, trước đó được quay lại sửa.” | rut-gon |
| `cho/tim-kiem` | Trạng thái rỗng: “Thử từ khoá khác — gõ không dấu hay sai vài chữ vẫn tìm được.” | “Thử từ khoá khác.” | noi-bo |
| `da-thich` | Chữ phụ cạnh tiêu đề: “Sắp hết hạn xếp trước · nhắc bạn trước hạn chót” | xoá | nhac-lai |
| `da-thich` | Trạng thái rỗng: “… Dự án đã nộp bài hoặc đã đóng sẽ tự ẩn khỏi đây.” | bỏ câu cuối | luat-thua |
| `bai-test` | “Chấm tự động theo đáp án có sẵn; đáp án không được hiện. Mỗi lần làm 30 phút, tối đa 3 lần.” | “Mỗi lần làm 30 phút, tối đa 3 lần.” (giữ giới hạn lượt) | noi-bo |
| `bai-test` | Thẻ “Bạn đã là thành viên dự án”: “Không cần làm lại bài test. Vào làm bài ngay khi dự án đang nhận bài.” | xoá (nút “Vào làm bài” đã rõ) | nhac-lai |
| `bai-test` | “Bạn đã đạt bài test và đơn xin tham gia đã được gửi kèm điểm. Không cần làm lại bài — chủ dự án duyệt xong là bạn vào làm được.” | “Đơn xin tham gia đã gửi kèm điểm; không cần làm lại bài test.” | rut-gon |
| `bai-test` | “Đọc kỹ hướng dẫn của dự án trước khi bắt đầu. Bắt đầu sẽ tính một lần làm.” | “Bắt đầu sẽ tính một lần làm.” (giữ vì tốn lượt) | rut-gon |
| `lam-viec/[id]` | Khung danh sách câu: “Bấm số để chuyển câu. Bài chỉ nộp một lần cho cả dự án.” | xoá | nhac-lai |
| `lam-viec/[id]` | “Câu trả lời lưu nháp trên máy này; nộp bài mới gửi lên” | “Nháp lưu trên máy này; nộp bài mới gửi lên” | rut-gon |
| `viec-cua-toi` | Mô tả trang: “Mỗi dự án bạn làm một bài (cả dự án), nộp một lần, được chấm khi dự án đóng thu bài.” | xoá (ý chấm lúc đóng chuyển xuống thẻ “Bài làm”) | nhac-lai |
| `viec-cua-toi` | Thẻ “Bài làm”: “Thưởng trả cho cả bài khi đạt: giống đa số từ ngưỡng của dự án trở lên và không sai câu kiểm tra.” | “Chấm khi dự án đóng; thưởng cho bài giống đa số nhất.” | rut-gon |
| `bai-lam/[id]` | Chờ chấm: “Bài được chấm một lần khi dự án đóng thu bài (hết hạn chót hoặc chủ dự án kết thúc sớm). Tiền thưởng trao cho các bài đạt giống đa số nhất, mỗi suất một bài. Bạn sẽ nhận thông báo kết quả.” | “Chấm khi dự án đóng thu bài; thưởng cho các bài giống đa số nhất.” | rut-gon |
| `bai-lam/[id]` | Lấp suất: “Bài chưa tới ngưỡng đạt, nhưng dự án còn suất trống và bài của bạn nằm trong nhóm giống đa số nhất — đã nhận thưởng X vào ví.” | “Chưa tới ngưỡng đạt nhưng dự án còn suất trống — đã nhận thưởng X vào ví.” | rut-gon |
| `bai-lam/[id]` | Đạt nhưng chưa lọt suất: “Bài đạt nhưng các suất thưởng đã được trao cho những bài đạt giống đa số hơn. Kết quả vẫn được tính vào uy tín của bạn.” | “Các suất thưởng đã trao cho bài giống đa số hơn. Kết quả vẫn tính vào uy tín của bạn.” (tiêu đề “Bài đạt” đã nói phần đầu) | rut-gon |
| `cap-do` | “Cấp tính từ số câu trong các bài đạt (kênh chuyên nghiệp) và điểm uy tín; uy tín giảm có thể xuống cấp.” | “Cấp tính từ số câu trong bài đạt và điểm uy tín; uy tín giảm thì có thể xuống cấp.” (bỏ “kênh chuyên nghiệp”) | rut-gon |
| `vi` | Mô tả trang: “Số dư, nạp tiền, rút tiền và lịch sử giao dịch.” | xoá | nhac-lai |
| `vi` | Nạp tiền: “… Hạn mức mặc định 10.000 – 500.000.000đ mỗi lần.” | “… Mỗi lần nạp 10.000 – 500.000.000đ.” | rut-gon |
| `vi` | “Admin đang đối chiếu sao kê, có thể mất vài giờ. Bạn có thể rời trang.” | “Admin đang đối chiếu, có thể mất vài giờ.” | rut-gon |
| `vi` | Rút tiền: “… Bạn nhận đủ số tiền rút; mức rút tối thiểu do hệ thống đặt.” | “… Bạn nhận đủ số tiền rút.” (câu cuối không có số nên vô ích) | rut-gon |
| `vi` | Thu nhập theo ngày: “Mọi khoản thu vào thẳng số dư rút được ngay khi phát sinh.” | xoá | noi-bo |
| `join` | Mô tả trang: “Mã mời do chủ dự án chia sẻ — vào được cả dự án riêng tư.” | xoá | nhac-lai |
| `join` | Thẻ “Nhập mã”: “Gõ chữ thường, có gạch hay khoảng trắng đều được.” | xoá (ô đã có placeholder mẫu mã; bỏ luôn `CardDescription`) | placeholder |
| `join` | Hộp đồng ý: “… yêu cầu đọc và đồng ý điều khoản trước khi tham gia. Đồng ý được ghi lại cùng phiên bản văn bản.” | “… yêu cầu bạn đồng ý điều khoản trước khi tham gia.” | rut-gon |
| `g/[code]` | “Câu trả lời của bạn giúp gán nhãn dữ liệu cho AI.” | xoá | nhac-lai |

## Đợt B — người thuê + trang link của labeler

| Trang | Chữ cũ | Mới (hoặc "xoá") | Loại |
|---|---|---|---|
| du-an | “Các dự án bạn sở hữu.” | xoá | nhac-lai |
| du-an/moi | “Loại dữ liệu không đổi được sau khi tạo — nó quyết định loại file và công cụ dùng được.” | “Loại dữ liệu không đổi được sau khi tạo.” | rut-gon |
| du-an/moi | Gợi ý ô tên: “Tối đa 200 ký tự” (ô đã giới hạn sẵn) | xoá | nhac-lai |
| du-an/moi | Ai được tham gia: “Labeler thấy dự án và tự tham gia (hoặc làm đạt bài test).” / “Labeler thấy dự án nhưng phải gửi đơn, bạn duyệt.” / “Labeler không thấy; chỉ vào khi bạn mời hoặc có mã mời.” | “Labeler tự tham gia, hoặc làm đạt bài test.” / “Labeler gửi đơn, bạn duyệt.” / “Chỉ vào khi bạn mời hoặc có mã mời.” | rut-gon |
| du-an/moi | Thẻ “Bắt đầu từ gợi ý có sẵn”: “Điền sẵn cách trả lời và hướng dẫn; sửa được sau.” | xoá | nhac-lai |
| chi-tieu | “Bạn đã nạp, ký quỹ, trả thưởng và hoàn về ví bao nhiêu — theo khoảng thời gian và từng dự án.” | xoá | nhac-lai |
| chi-tieu | Cảnh báo quá 12 tháng: “… Xem trên màn hình thì không giới hạn như vậy.” | bỏ câu cuối | rut-gon |
| chi-tieu | Ô “Đã nạp”: “Tiền nạp không thuộc dự án nào nên luôn là 0 khi chọn một dự án” | “Tiền nạp không tính theo dự án” | rut-gon |
| chi-tieu | Tiêu đề “Chi theo tháng” + mô tả “12 tháng gần nhất, riêng dự án đang chọn: thưởng, cổng link và phí nền tảng.” | tiêu đề “Chi theo tháng (12 tháng gần nhất)”, bỏ mô tả | sua-tieu-de |
| chi-tieu | Thẻ “Theo dự án”: “Dự án mới phát sinh gần nhất xếp trước.” | xoá | nhac-lai |
| labeler-cua-toi | “Ưu tiên: được duyệt đơn tự động, mời cả danh sách vào dự án một lần. Chặn: …” | “Ưu tiên: được duyệt đơn tự động. Chặn: không vào được mọi dự án của bạn.” | rut-gon |
| labeler-cua-toi | Thẻ danh sách: “Đánh giá trung bình từ mọi người thuê.” | xoá | nhac-lai |
| link | “Khách mở link giải 1–3 câu gán nhãn nhỏ rồi tới đích; bạn được trả tiền theo lượt vượt hợp lệ vào cùng ví với thu nhập.” | “Bạn được trả tiền theo mỗi lượt vượt link hợp lệ, vào cùng ví với thu nhập.” (giữ vì tiền) | noi-bo |
| link | Thẻ “Rút gọn link”: “… Hệ thống kiểm duyệt link đích vài giây trước khi chạy.” | bỏ câu sau (trạng thái đã hiện ở cột Trạng thái) | noi-bo |
| link | Ô Alias: gợi ý “3–32 ký tự A-Z 0-9 _ -” | placeholder “3–32 ký tự: A-Z 0-9 _ -” | placeholder |
| link | Ô Mật khẩu: gợi ý “Từ 4 đến 100 ký tự” | placeholder “4–100 ký tự” (câu báo lỗi giữ nguyên) | placeholder |
| link/[id] | Thẻ “Sửa link”: “Link đích không sửa được — muốn đổi thì tạo link mới.” | “Link đích không sửa được.” | rut-gon |
| link/[id] | Ô “Mật khẩu mới”: gợi ý “Để trống = bỏ mật khẩu” | placeholder “Để trống để bỏ mật khẩu” | placeholder |
| link/api | “Rút gọn link từ script, plugin hay website của bạn mà không cần đăng nhập. Lượt vượt link tạo bằng API vẫn tính tiền vào ví của bạn.” | “Lượt vượt link tạo bằng API vẫn tính tiền vào ví của bạn.” | nhac-lai |
| link/api | Khung token mới: “Hệ thống chỉ lưu bản băm của token. Quên token thì tạo token mới (token cũ hết hiệu lực ngay).” | “Quên token thì tạo token mới, token cũ hết hiệu lực ngay.” | noi-bo |
| link/api | Thẻ “Rút gọn link”: “Gửi một request GET kèm API token và link đích, nhận về JSON.” | xoá (khối mã ngay dưới đã nói) | nhac-lai |
| link/api | “Link mới ở trạng thái chờ quét an toàn vài giây rồi mới hoạt động. Link đích độc hại hoặc vi phạm sẽ bị chặn ngay.” | “Link mới hoạt động sau vài giây quét an toàn; link đích độc hại hoặc vi phạm bị chặn.” | rut-gon |
| link/gioi-thieu | “… 10% doanh thu cổng link của người được mời (lấy từ phần nền tảng), sau khi họ tự kiếm đủ ngưỡng.” | bỏ “(lấy từ phần nền tảng)” | noi-bo |
| link/gioi-thieu | “Chỉ tài khoản mới (trong 7 ngày kể từ đăng ký) nhập được.” | “Chỉ nhập được trong 7 ngày đầu sau khi đăng ký.” | rut-gon |
| link/thong-ke | “Doanh thu ở đây là ước tính; số chính thức xem ở ví.” | xoá; cột “Doanh thu” đổi thành “Doanh thu ước tính” | sua-tieu-de |
| link/thong-ke | Thẻ “Theo ngày”: “Lượt chỉ sinh tiền khi đạt câu vàng, không phải chính chủ, không trùng IP trong 24 giờ, và dự án còn ngân sách cổng.” | “Chỉ tính tiền khi đạt câu vàng, không phải chính chủ, không trùng IP trong 24 giờ và dự án còn ngân sách.” | rut-gon |
| du-an/[id] · Tổng quan | “Quá thời hạn duyệt không ai xử lý thì dự án tự về Nháp và hoàn tiền ký quỹ. Muốn sửa lại thì bấm …” | “Quá hạn duyệt, dự án tự về Nháp và hoàn tiền ký quỹ. Muốn sửa thì bấm …” | rut-gon |
| du-an/[id] · Tổng quan | Chi phí dự kiến: “Danh sách cần làm trước khi đăng ghim ở đầu trang. Đăng sẽ khoá tiền ký quỹ dưới đây từ ví.” | “Đăng sẽ khoá tiền ký quỹ này từ ví.” | rut-gon |
| du-an/[id] · Tổng quan | Tiêu đề “Chi phí (sổ cái)” | “Chi phí” | sua-tieu-de |
| du-an/[id] · Tổng quan | Đang chấm: “… Chấm xong là dự án hoàn thành luôn, kết quả chấm là kết quả cuối cùng; phần ký quỹ … hoàn về ví ngay lúc đó.” | “Bài đạt được trả thưởng ngay khi chấm xong; ký quỹ của các suất không có bài đạt hoàn về ví ngay lúc đó.” | rut-gon |
| du-an/[id] · Tổng quan | Thẻ “Điều khiển dự án”: câu mô tả theo trạng thái (huỷ gửi duyệt / kết thúc sớm) | xoá; ý hoàn phần suất thừa chuyển vào hộp thoại “Kết thúc sớm” (“Phần suất thừa hoàn về ví sau khi chấm xong.”) | luat-thua |
| du-an/[id] · Tổng quan | Thẻ “Xoá dự án”: “Dự án chưa đăng: xoá hẳn được, kèm toàn bộ dữ liệu đã nạp.” / “Dự án đã kết thúc: xoá khỏi danh sách dự án của bạn. Hãy tải kết quả về trước nếu còn cần.” | “Xoá hẳn, kèm toàn bộ dữ liệu đã nạp.” / “Hãy tải kết quả về trước khi xoá.” | rut-gon |
| du-an/[id] · Tổng quan | Hộp thoại xoá: “Lịch sử thanh toán và hoá đơn của dự án vẫn được giữ.” (hoá đơn đã bỏ ở C30) | “Lịch sử thanh toán của dự án vẫn được giữ.” | nhat-ky |
| du-an/[id] · Cấu hình | Ghi chú xem trước: “Hệ thống tự lấy 1 câu thật (không phải câu kiểm tra). Câu hỏi và công cụ của bài luôn hiện trên thẻ. Gạt là lưu ngay, …” | “Gạt là lưu ngay, đổi được cả khi dự án đang chạy.” | noi-bo |
| du-an/[id] · Cấu hình | “Bấm biểu tượng ⓘ cạnh mỗi ô để xem nó làm gì với dự án và người làm thấy ở đâu.” | xoá | nhac-lai |
| du-an/[id] · Cấu hình | Công cụ gán nhãn: “Mỗi công cụ là một cách trả lời và BẮT BUỘC có câu hỏi riêng để người làm biết dùng nó để trả lời gì.” | “Mỗi công cụ bắt buộc có câu hỏi riêng.” | rut-gon |
| du-an/[id] · Cấu hình | Tiền thưởng và số suất: “Tiền tính cho CẢ DỰ ÁN: … Không giới hạn số người làm: thu bài tới hạn chót (hoặc khi bạn kết thúc sớm), mỗi suất thưởng trao cho một bài đạt.” | “Tiền tính cho cả dự án: mỗi người làm hết các câu rồi nộp một bài; mỗi suất thưởng trao cho một bài đạt.” (giữ vì tiền) | rut-gon |
| du-an/[id] · Cấu hình | Ghi chú ký quỹ: “Ký quỹ chỉ tính theo số suất thưởng — người làm thêm không tốn tiền.” | “Người làm thêm không tốn thêm tiền.” | rut-gon |
| du-an/[id] · Cấu hình | Ô tiền thưởng: “Tối thiểu X — cho cả bài, không theo câu” | “Tối thiểu X” | nhac-lai |
| du-an/[id] · Cấu hình | Cổng link: “… với đơn giá do hệ thống quy định; tiêu trong ngân sách cổng — không đụng vào tiền thưởng của người làm. Cần câu vàng mục đích “kiểm tra chất lượng”.” | bỏ “với đơn giá do hệ thống quy định” (ô đơn giá bên dưới đã nói), rút “mục đích” | rut-gon |
| du-an/[id] · Cấu hình | Ô đơn giá cổng: “Do hệ thống quy định, người thuê không đổi được. Chốt vào dự án lúc đăng.” | “Do hệ thống quy định, chốt lúc đăng.” | rut-gon |
| du-an/[id] · Cấu hình | Ô cấp độ tối thiểu: gợi ý “Trống = không yêu cầu” | placeholder “Không yêu cầu” | placeholder |
| du-an/[id] · Cấu hình | Bảo vệ nội dung & NDA: “Dự án nhạy cảm chỉ nhận người đã xác minh danh tính và đủ tuổi, phải đồng ý cảnh báo trước; nội dung được che cho tới khi bấm hiện.” | xoá (từng công tắc đã có nhãn và dấu ⓘ) | luat-thua |
| du-an/[id] · Cấu hình | Ô Văn bản NDA (chưa có phiên bản): “Người làm phải đọc và đồng ý trước khi vào dự án.” | xoá (công tắc “Yêu cầu ký thoả thuận bảo mật” đã nói) | nhac-lai |
| du-an/[id] · Cấu hình | Chủ đề: “Bộ gợi ý dùng chủ đề để đưa dự án tới người làm hay làm việc cùng loại.” | xoá (tiêu đề đã ghi “để gợi ý người làm”) | nhac-lai |
| du-an/[id] · Dữ liệu | Nạp dữ liệu: “Mỗi file (hoặc dòng) thành một câu trong bài … File lỗi được báo riêng …; file trùng nội dung … được bỏ qua.” | xoá | noi-bo |
| du-an/[id] · Dữ liệu | Tab file: “… File được đẩy thẳng lên kho; sau đó hệ thống xử lý từng file (đọc, đo thông tin, báo file hỏng, bỏ file trùng nội dung).” | giữ “Mỗi file ≤ 5 GB. Đuôi cho phép: …” | noi-bo |
| du-an/[id] · Dữ liệu | Tab ZIP: “… ảnh trùng nội dung bị bỏ. ZIP được đẩy thẳng lên kho rồi hệ thống giải nén, kiểm tra từng ảnh ở chế độ nền — có thể rời trang …” | “Chỉ nhận jpg / png / webp trong ZIP (≤ 200 MB). Có thể rời trang trong lúc chờ xử lý.” | noi-bo |
| du-an/[id] · Dữ liệu | Tab nhập tay: “Điền từng câu vào ô bên dưới — không cần biết JSON. … Văn bản được nạp ngay, không phải chờ.” | “Có nhiều câu sẵn trong file thì dùng tab “Dán JSONL”.” | nhac-lai |
| du-an/[id] · Dữ liệu | Tab JSONL: “… Nhiều hơn 1.000 dòng sẽ tự chia thành nhiều lần gửi. Văn bản được nạp ngay, không phải chờ.” | bỏ hai câu cuối | noi-bo |
| du-an/[id] · Dữ liệu | Nhập từ S3: “Khoá bí mật chỉ dùng một lần để liệt kê file và ký link tải — không được lưu lại.” | “Khoá bí mật chỉ dùng một lần, không được lưu lại.” | rut-gon |
| du-an/[id] · Dữ liệu | Tiến trình xử lý: “Mỗi file đi qua: đang upload → đã upload, chờ xử lý → đang xử lý file → đã xử lý. Chỉ file đã xử lý mới thành câu hỏi …” | “Chỉ file đã xử lý mới thành câu hỏi trong bài.” | noi-bo |
| du-an/[id] · Dữ liệu | Thẻ “Câu”: “Bản gốc của file. Câu chưa xử lý xong hoặc lỗi hiện kèm trạng thái. Mỗi câu hiện ngữ cảnh riêng … bấm biểu tượng bút …” | xoá | nhac-lai |
| du-an/[id] · Dữ liệu | Hộp thoại ngữ cảnh riêng: “Tuỳ chọn — hiện ở đầu câu, phía trên nội dung. Không thay câu hỏi của công cụ. Bỏ trống để xoá.” | “Hiện ở đầu câu. Bỏ trống để xoá.” | rut-gon |
| du-an/[id] · Dữ liệu (nhập tay) | Ô ngữ cảnh: “Hiện ở đầu câu, phía trên nội dung — vd câu hỏi gốc của cặp câu trả lời. Câu hỏi của từng công cụ đặt ở tab Cấu hình.” | “Hiện ở đầu câu, phía trên nội dung.” | luat-thua |
| du-an/[id] · Dữ liệu (nhập tay) | “Dán nhiều câu cùng lúc” + gợi ý “Mỗi dòng là một câu văn bản.” | nhãn “Dán nhiều câu cùng lúc (mỗi dòng một câu)”, bỏ gợi ý | sua-tieu-de |
| du-an/[id] · Dữ liệu (nhập tay) | “Tên để đối chiếu (tuỳ chọn)” + gợi ý “Hiện ở trang kết quả, giúp bạn nhận ra câu.” | nhãn “Tên câu (tuỳ chọn)”, bỏ gợi ý | sua-tieu-de |
| du-an/[id] · Câu vàng | “Kiểm tra chất lượng”: chen vào MỌI bài làm (người làm không phân biệt được) — sai một câu là bài không đạt. …” | bỏ “(người làm không phân biệt được)”, bỏ chữ hoa (giữ vì ảnh hưởng thưởng) | rut-gon |
| du-an/[id] · Câu vàng | Đáp án cho câu: “Gán nhãn như người làm sẽ làm — đáp án được kiểm như một nhãn thật.” | xoá | nhac-lai |
| du-an/[id] · Thành viên | Thẻ Thành viên (không chặn huỷ bài): “Chặn một người thì họ không còn vào được dự án này.” | xoá (nút “Chặn” và hộp thoại đã nói) | nhac-lai |
| du-an/[id] · Thành viên | Thẻ Thành viên (chặn huỷ bài): “… bị huỷ ngay — kể cả bài đã nộp, các bài đó không được tính.” | “… bị huỷ, kể cả bài đã nộp, và không được tính.” (giữ vì quyền lợi) | rut-gon |
| du-an/[id] · Thành viên | Ô username: “Gõ vài chữ đầu để chọn người làm gợi ý; Enter hoặc dấu phẩy để thêm nhiều người.” | “Gõ vài chữ đầu để chọn; thêm được nhiều người.” | rut-gon |
| du-an/[id] · Thành viên | Ô email: gợi ý “Mỗi dòng hoặc cách nhau dấu phẩy” | placeholder “Mỗi dòng một email, hoặc cách nhau dấu phẩy” | placeholder |
| du-an/[id] · Thành viên | Đơn xin tham gia: “Cấp độ / uy tín là số hiện tại. Duyệt kiểm lại điều kiện.” | xoá | luat-thua |
| du-an/[id] · Báo lỗi | Câu hỏi bị báo lỗi: “Người làm báo câu hỏng hoặc khó hiểu. Chỉ bạn quyết định: “Không sao” giữ câu lại, “Loại câu” bỏ câu …” | xoá (hộp thoại từng nút đã nói hậu quả) | nhac-lai |
| du-an/[id] · Kết quả | Tải kết quả: “File cho kỹ sư / mô hình học máy: … Bấm “Tạo file” — hệ thống tạo ở chế độ nền, xong thì hiện nút tải về (có thể rời trang …). Sửa kết quả … bấm “Tạo lại” …” | “Kết quả tổng hợp từ nhãn của các bài đạt, kèm những chỗ bạn đã sửa. Sửa kết quả sau khi tạo file thì bấm “Tạo lại”.” | noi-bo |
| du-an/[id] · Kết quả | Khung sửa: “Sửa trực tiếp trên câu. Công cụ bạn sửa sẽ dùng giá trị của bạn …; công cụ không sửa giữ kết quả số đông. Việc sửa không thay đổi kết quả chấm bài hay tiền thưởng …” | “Công cụ bạn sửa dùng giá trị của bạn khi tạo file kết quả. Việc sửa không đổi kết quả chấm bài hay tiền thưởng của người gán nhãn.” (giữ vì thưởng) | rut-gon |
| du-an/[id] · Kết quả | Kết quả từng câu: “Bấm ảnh để xem lớn, bấm dòng để xem nhãn … Thấy số đông chưa đúng thì mở câu và bấm “Sửa kết quả” …” | xoá | nhac-lai |
| du-an/[id] · Xem thử | Khung xem thử: “Bài xem thử dùng câu thật và cấu hình đã lưu. Làm thử không ghi gì, …” | “Làm thử không ghi gì, không tính vào người làm.” | noi-bo |
| du-an/[id] · Xem thử | “Người làm chỉ thấy số suất, tiền thưởng, hạn chót và thời gian ước tính — không thấy có bao nhiêu người đang làm.” | xoá (giữ câu nhắc bật xem trước khi thẻ chưa có câu) | luat-thua |
| du-an/[id] · Xem thử | “Bài thật có N câu; bản xem thử lấy M câu (có câu kiểm tra xen vào như bài thật — người làm không biết câu nào). Đầu trang làm bài: “Thưởng X nếu đạt”.” | “Bài thật có N câu; bản xem thử lấy M câu.” | noi-bo |

## Đợt C — admin

| Trang | Chữ cũ | Mới (hoặc "xoá") | Loại |
|---|---|---|---|
| `admin` | Mô tả: “Dữ liệu tổng hợp tới hết ngày X (không tính hôm nay).” | “Số liệu tới hết ngày X.” | rut-gon |
| `admin` | Cảnh báo thiếu ngày: “… Hệ thống tự tổng hợp lúc 00:00 và thử lại khi số liệu chưa đủ; bấm “Tổng hợp ngay” để làm ngay.” | “… Bấm “Tổng hợp ngay” để cập nhật.” | noi-bo |
| `du-an` | Mô tả trang: “Đã giữ ký quỹ. Từ chối thì dự án về Nháp … ; quá hạn không ai duyệt cũng tự về Nháp.” | “Quá hạn không ai duyệt thì dự án tự về Nháp và ký quỹ hoàn về ví người thuê.” (phần từ chối đã nằm ở tiêu đề hộp thoại) | rut-gon |
| `du-an`, `du-an/[id]` | Hộp từ chối: “Lý do bạn nhập sẽ hiện to ở đầu trang dự án của người thuê. Tiền ký quỹ hoàn về ví họ.” | “Lý do hiện ở đầu trang dự án của người thuê; ký quỹ hoàn về ví họ.” | rut-gon |
| `du-an/[id]` | Thẻ “Câu hỏi theo công cụ”: “Người làm thấy câu hỏi ngay trên từng công cụ; mẫu có ngữ cảnh riêng thì hiện thêm ở đầu câu.” | xoá | luat-thua |
| `du-an/[id]` | Thẻ “Dữ liệu đã nạp”: “… Bản gốc của file (chỉ admin và chủ dự án xem được).” | bỏ câu cuối (giữ dòng số file đã xử lý / chờ / lỗi) | noi-bo |
| `du-an/[id]` | Thẻ “Câu hỏi vàng”: “Mẫu có sẵn đáp án đúng. “Kiểm tra chất lượng” chen vào mọi bài làm; “Bài test đầu vào” dùng cho bài test trước khi tham gia.” | xoá (cột “Mục đích” đã nói) | nhac-lai |
| `du-an/[id]` | Thẻ “Thành viên”: “Chủ dự án và người đã tham gia.” | xoá (giữ link “Tra người dùng”) | nhac-lai |
| `chi-tien` | Mô tả trang: “Lệnh rút đã duyệt chờ bạn chuyển khoản. Chuyển đúng số tiền … bấm “Đã chuyển” kèm mã giao dịch. Không chuyển được … thì bấm “Không chuyển” — tiền tự về lại ví …” | xoá (nút và hộp thoại đã nói) | liet-ke |
| `chi-tien` | Hộp “Đã chuyển”: “… Mỗi mã giao dịch chỉ dùng cho một lệnh.” | “Chỉ bấm sau khi ngân hàng báo chuyển thành công.” (trùng mã sẽ báo lỗi) | luat-thua |
| `chi-tien` | Hộp “Không chuyển”: “Toàn bộ số tiền về lại ví người rút ngay.” | xoá (tiêu đề hộp thoại đã ghi “hoàn … về ví người rút”) | nhac-lai |
| `chi-tien` | Gợi ý ô lý do: “Người rút sẽ đọc lý do này trong thông báo — hãy viết bằng lời đơn giản, dễ hiểu.” | “Người rút đọc được lý do này.” | rut-gon |
| `nap-tien` | Mô tả trang: “Tìm giao dịch trong sao kê theo nội dung chuyển khoản và số tiền, nhập mã giao dịch … (một mã chỉ cho một lệnh).” | xoá | nhac-lai |
| `rut-tien` | Mô tả trang: “Lệnh vượt ngưỡng tự duyệt vào đây; tiền của labeler đã bị giữ. Duyệt xong, lệnh chuyển sang mục Chi tiền rút … Từ chối thì tiền hoàn lại ví.” | xoá; hậu quả từ chối chuyển vào hộp thoại “Từ chối lệnh rút”: “Tiền hoàn lại ví người rút.” | liet-ke |
| `gian-lan` | Mô tả trang: “Hệ thống không tự khoá ai — chỉ mở hồ sơ để admin xem. Ngưỡng phát hiện chỉnh ở Cài đặt.” | xoá | noi-bo |
| `gian-lan` | Hộp “Xác nhận gian lận”: “Có thể khoá tài khoản, trừ uy tín, hoặc cả hai. Người bị trừ uy tín nhận được thông báo kèm ghi chú.” | xoá (nhãn ô ghi chú đã nói người bị trừ đọc được) | nhac-lai |
| `gian-lan` | Gợi ý ô trừ uy tín: “Từ 1 đến 100, thấp nhất về 0. Uy tín sẽ tăng dần lại khi người đó làm tốt các bài sau.” | “Từ 1 đến 100.” | noi-bo |
| `gian-lan` | Chi tiết bài: “Hệ thống chỉ biết thời gian của cả bài, không biết thời gian từng câu. Bấm từng ô để xem …” | “Bấm từng ô để xem câu hỏi và đáp án đã chọn.” | noi-bo |
| `gian-lan` | Bảng mức trùng: “… Trùng y hệt cả vị trí khung / nội dung chữ thì …” · rỗng: “… trong khoảng này — không so được.” | rút nhẹ (giữ vì giúp quyết định): “Trùng y hệt cả khung vẽ / chữ gõ thì …”; “… không làm chung dự án nào — không so được.” | rut-gon |
| `lich-su-request` | Mô tả trang: “Mọi lần người dùng gọi vào hệ thống và mọi lần hệ thống gọi dịch vụ bên ngoài (…), giữ nguyên nội dung để làm bằng chứng … Lịch sử chỉ được thêm, không ai sửa hay xoá được; mỗi bản ghi giữ 30 ngày.” | “Mỗi bản ghi giữ 30 ngày.” | noi-bo |
| `lich-su-request` | Dải lọc: “Đang xem các request của cùng một thao tác (kể cả lời gọi ra dịch vụ bên ngoài mà thao tác đó gây ra).” | “Chỉ các request cùng một thao tác.” (giữ để nút “Bỏ lọc” có nhãn) | rut-gon |
| `lich-su-request` | “Nội dung dạng file — chỉ lưu mã băm SHA-256 để đối chiếu với file gốc:” | “… — chỉ lưu mã băm SHA-256:” | rut-gon |
| `link` | Thẻ “Vô hiệu hoá một link”: “Nhập mã link, hoặc dán cả link rút gọn (dạng .../g/mã). Link bị vô hiệu hoá ngừng hoạt động ngay.” | xoá; ô nhập có placeholder “abc123 hoặc …/g/abc123” (hậu quả đã nằm trong hộp thoại “Vô hiệu hoá link”) | placeholder |
| `link` | Mô tả trang: “Vô hiệu hoá một link, tên miền bị chặn, giới thiệu nghi lạm dụng.” | xoá (trùng 3 tab) | nhac-lai |
| `link` | Thẻ “Tên miền bị chặn”: “Chặn cả tên miền con và vô hiệu hoá ngay mọi link đang chạy tới đó.” | chuyển nguyên vào hộp thoại “Chặn tên miền” (thao tác không đảo ngược nằm ở nút của nó) | rut-gon |
| `link` | Thẻ “Giới thiệu bị gắn cờ”: “Người dùng vẫn nhập mã thành công, nhưng hoa hồng chỉ tính sau khi admin chấp nhận.” | “Hoa hồng chỉ tính sau khi bạn chấp nhận.” | rut-gon |
| `mau` | Mô tả trang: “Người thuê tạo dự án từ mẫu (chép tập nhãn + hướng dẫn); sửa mẫu không đổi dự án đã tạo.” | “Sửa mẫu không đổi dự án đã tạo.” | rut-gon |
| `mau` | Thẻ “Mẫu mới / Sửa mẫu”: “Tập nhãn được kiểm bằng chính bộ đọc tập nhãn của dự án.” | xoá (+ bỏ import `CardDescription`) | noi-bo |
| `nguoi-dung` | Mô tả trang: “Khoá có hiệu lực ngay: đăng nhập bị chặn, phiên đang dùng bị thu hồi, người bị khoá nhận email có lý do.” | xoá; chuyển vào hộp thoại “Khoá …?”: “Đăng nhập bị chặn ngay; người bị khoá nhận email kèm lý do.” | rut-gon |
| `nguoi-dung` | Thẻ “Tra mã người xem”: “Mã in mờ trên ảnh chụp màn hình bị lộ — nhập để biết ai đã chụp. Chỉ tra được mã của người có tài khoản; mã của khách vãng lai trên trang vượt link thì không.” | “Không tra được mã của khách chưa có tài khoản.” | rut-gon |
| `the` | Mô tả trang: “Labeler chọn thẻ cho hồ sơ kỹ năng, người thuê chọn thẻ cho dự án; gợi ý dự án tính theo số thẻ trùng nhau.” | xoá | noi-bo |
| `the` | Thẻ: “Đổi tên chỉ đổi chữ hiển thị. Ẩn: … Gộp: dành cho thẻ trùng nghĩa (vd “Y khoa” vào “Y tế”) — …” | xoá (+ bỏ import `CardDescription`); điều cần biết của Ẩn và Gộp đã nằm trong hộp thoại của từng nút | liet-ke |
| `the` | Hộp “Thêm thẻ”: “Mã thẻ không đổi được sau khi tạo; bỏ trống thì tự sinh từ tên (bỏ dấu, nối bằng “-”).” | “Mã không đổi được sau khi tạo; bỏ trống thì tự sinh từ tên.” | rut-gon |
| `the` | Hộp “Đổi tên thẻ”: “Mã “x” giữ nguyên — hồ sơ và dự án đã gắn tự hiện tên mới.” | xoá | noi-bo |
| `the` | Hộp “Hiện lại”: “Thẻ lại xuất hiện trong ô chọn.” | xoá (hộp “Ẩn” giữ: “Không ai chọn mới được; hồ sơ và dự án đã gắn vẫn giữ thẻ.”) | nhac-lai |
| `thong-bao` | Mô tả trang: “Người nhận thấy thông báo loại “hệ thống” sau vài giây. Gửi email thì dùng tiết kiệm.” | xoá | noi-bo |
| `thong-bao` | Công tắc: “Gửi thêm email (người không tắt email loại hệ thống)” | “Gửi thêm email (trừ người đã tắt)” | rut-gon |
| `thong-bao` | Thẻ “Đã gửi”: “Mới nhất trước.” | xoá (+ bỏ import `CardDescription`) | nhac-lai |
| `xac-minh` | Mô tả trang: “Mỗi lần mở ảnh giấy tờ đều được ghi vào nhật ký hoạt động (ai xem, của ai, lúc nào).” | xoá | noi-bo |
| `cai-dat` | Mô tả trang: “Mọi con số nghiệp vụ sửa được lúc đang chạy; có hiệu lực cho thao tác mới.” | xoá | nhac-lai |
| `cai-dat` | Nhóm “Nâng cao — dành cho đội kỹ thuật”: “Các mục này điều chỉnh cách hệ thống chạy bên trong (chu kỳ xử lý nền, giới hạn kỹ thuật). Chỉ đổi khi … — đặt sai có thể làm hệ thống chậm hoặc gián đoạn.” | “Chỉ đổi khi đội kỹ thuật yêu cầu — đặt sai có thể làm hệ thống chậm hoặc gián đoạn.” | noi-bo |

Cố ý giữ: cảnh báo “Dữ liệu còn đang xử lý … nên chờ xong rồi mới duyệt” và “Dự án còn thiếu / Đủ điều kiện” (`du-an/[id]`); mô tả hộp thoại khoá / huỷ / vô hiệu hoá (“Tiền đã trả cho người chia sẻ không thu hồi được”, “Không hoàn tác được” khi gộp thẻ, “Không chuyển … hoàn về ví”); “Hồ sơ cùng đối tượng không mở lại trong 7 ngày” (bỏ qua hồ sơ gian lận); gợi ý `StatCard` “Thưởng bài đạt + doanh thu link + hoa hồng” (cách tính tiền, không đoán được); nhãn “có hiệu lực sau khi khởi động lại hệ thống” ở cài đặt; “Đã xử lý N · chờ · đang xử lý · lỗi” ở tab Dữ liệu; hộp “Đặt lại xác thực hai lớp” (điều kiện dùng).

Chữ đến từ backend (không sửa, chờ người dùng quyết): `D:\datn\shared\settings\catalog.json`, trường `description` của các setting nghiệp vụ còn dài và giải thích cách hệ thống áp dụng: `project.pass_threshold_percent` (321 ký tự), `project.fill_slots_enabled` (338), `project.fill_slots_min_percent` (202), `project.max_duration_days` (315), `project.closed_data_retention` (332), `labeling.number_tolerance_percent` (382), `quality.consensus_min_f1` (273), `quality.freetext_similarity` (199), `gate.allowed_tools` (240), `notification.broadcast_email_per_minute` (185), `labeling.threshold.bbox` (181). Cần rút còn đơn vị + ảnh hưởng tới ai. Nhóm “Kỹ thuật” (83 mục, đã gập) giữ nguyên.


## Đợt D — chung

| Trang | Chữ cũ | Mới (hoặc "xoá") | Loại |
|---|---|---|---|
| `tai-khoan/bao-mat` | Mô tả trang “Mật khẩu, xác thực hai lớp và phiên đăng nhập.” | xoá | nhac-lai |
| `tai-khoan/bao-mat` | Ô “Mật khẩu mới”: gợi ý “8–128 ký tự” | placeholder “8–128 ký tự” | placeholder |
| `tai-khoan/bao-mat` | Thẻ “Phiên đăng nhập”: “Đăng xuất khỏi mọi thiết bị, kể cả thiết bị này.” | xoá; hộp thoại: “Mọi phiên đăng nhập sẽ bị thu hồi ngay.” → “Kể cả thiết bị này.” | nhac-lai |
| `tai-khoan/ho-so` | “Tổng quan tài khoản và hồ sơ cá nhân. Tên và ảnh hiện với chủ dự án, trên bảng xếp hạng; email không bao giờ được công khai.” | “Tên và ảnh hiện với chủ dự án và trên bảng xếp hạng; email không công khai.” | rut-gon |
| `tai-khoan/ho-so` | Username: “Tên đăng nhập không trùng — người thuê mời bạn vào dự án bằng tên này. Đăng nhập được bằng email hoặc username.” | “Người thuê mời bạn vào dự án bằng tên này.” | rut-gon |
| `tai-khoan/ho-so` | Tên hiển thị: gợi ý “1–100 ký tự” (ô đã giới hạn sẵn) | xoá | nhac-lai |
| `tai-khoan/thong-bao` | Mô tả trang “Thông báo trong ứng dụng luôn có; ở đây chọn loại nào gửi thêm email.” | xoá | nhac-lai |
| `tai-khoan/thong-bao` | Thẻ “Gửi email theo loại”: “Loại bắt buộc (bảo mật, rút tiền, xác minh danh tính…) không tắt được.” | xoá (nhãn “(bắt buộc)” và công tắc khoá đã nói) | nhac-lai |
| `tai-khoan/thong-bao` | “Áp cho thông báo và email tạo sau khi đổi.” | “Áp cho thông báo mới.” | rut-gon |
| `tai-khoan/xac-minh` | “Một số dự án (nội dung nhạy cảm, dữ liệu cần bảo mật) chỉ nhận người đã xác minh và đủ tuổi.” | “Một số dự án chỉ nhận người đã xác minh và đủ tuổi.” | rut-gon |
| `tai-khoan/xac-minh` | “Số giấy tờ được mã hoá; chỉ hiện 4 số cuối. …” | “Chỉ hiện 4 số cuối. …” | noi-bo |
| `dang-nhap` | Mô tả “Chào mừng quay lại Crowd Label.” / “Nhập mã 6 số trong ứng dụng xác thực của bạn.” | xoá cả hai (ô mã đã có placeholder 123456) | nhac-lai |
| `dang-ky` | Mô tả “Miễn phí, chọn một hoặc nhiều vai trò.” | xoá (chỉ giữ dòng khi có lời mời: “Đăng ký đúng email được mời để nhận lời mời vào dự án.”) | nhac-lai |
| `dang-ky` | Thành công: “Chúng tôi đã gửi email xác thực tới … Bạn vẫn dùng được ngay; cần xác thực email để rút tiền và đăng dự án.” | “Đã gửi email xác thực tới … Cần xác thực email để rút tiền và đăng dự án.” | rut-gon |
| `dang-ky` | Username: “Tên đăng nhập không trùng (3–30 ký tự: a-z, 0-9, dấu chấm, gạch dưới). Người thuê mời bạn vào dự án bằng tên này.” | “3–30 ký tự: a-z, 0-9, dấu chấm, gạch dưới.” | rut-gon |
| `dang-ky` | Mật khẩu: gợi ý “8–128 ký tự” | placeholder “8–128 ký tự” (gợi ý chỉ còn để hiện lỗi) | placeholder |
| `dang-ky` | Khối kỹ năng labeler: “Chọn một lần lúc đăng ký để chợ dự án gợi ý đúng hơn ngay từ đầu. Sau đó hệ thống tự học từ những bài bạn làm, bạn không cần cập nhật.” | “Để chợ dự án gợi ý đúng hơn cho bạn.” | noi-bo |
| `dang-ky` | “Mã giới thiệu: X — sẽ được áp dụng sau khi đăng ký.” | “Mã giới thiệu: X” | nhac-lai |
| `quen-mat-khau` | “Nhập email đã đăng ký, chúng tôi gửi link đặt lại mật khẩu (có hiệu lực 30 phút).” | “Link đặt lại mật khẩu có hiệu lực 30 phút.” | rut-gon |
| `dat-lai-mat-khau` | Ô “Mật khẩu mới”: gợi ý “8–128 ký tự” | placeholder “8–128 ký tự” | placeholder |
| `app/page.tsx` (trang chủ) | “Sổ cái kép, đối soát tự động, VNPay / MoMo, …” | “Nạp tiền qua VNPay / MoMo, …” | noi-bo |
| `account-summary` (đầu trang Thông tin cá nhân) | “Bạn vẫn tạo dự án, nạp dữ liệu, nạp tiền được — chỉ đăng cần ảnh CCCD đã được duyệt.” | “Chỉ việc đăng dự án cần CCCD đã được duyệt.” | rut-gon |
| `account-summary` | Thẻ “Dự án gần đây”: “Dự án của bạn và dự án bạn là thành viên.” | xoá | nhac-lai |
| `account-summary` | Thẻ “Bài đang làm”: “Làm hết các câu rồi nộp cả bài trước hạn.” | xoá (dòng đã ghi số câu và hạn) | nhac-lai |
| `feed-card` | Chi tiết: “Thưởng trả cho N bài đạt giống đa số nhất. Không giới hạn người làm — dự án nhận bài tới hạn chót.” | bỏ câu sau (giữ luật thưởng) | luat-thua |
| `luot-du-an` | Toast: “Đã ẩn dự án này. Gợi ý sau sẽ ít loại này hơn.” | “Đã ẩn dự án này.” (giải thích vẫn ở tooltip nút) | noi-bo |
| `khung-bao-ve` | Rời trang: “Nội dung được ẩn khi bạn rời trang. Bấm vào đây hoặc quay lại cửa sổ này để hiện lại. Đồng hồ làm bài vẫn chạy.” | “Nội dung được ẩn khi bạn rời trang. Đồng hồ làm bài vẫn chạy.” (giữ đồng hồ vì tốn giờ) | rut-gon |
| `khung-bao-ve` | Công cụ nhà phát triển: “Nội dung được ẩn cho tới khi bạn đóng công cụ này. Bài làm của bạn vẫn được giữ.” | “Bài làm của bạn vẫn được giữ.” | nhac-lai |
| `media-view` | “Dừng ở một khung hình rồi kéo để vẽ khung = thêm keyframe … Giữa hai keyframe khung được nội suy (nét đứt).” | bỏ câu nội suy | noi-bo |
| `param-help` (ⓘ ở cấu hình) | Công cụ — câu hỏi: “Bắt buộc trước khi đăng, mỗi công cụ một câu. Cho biết … Lưu ý cách làm (khoanh sát mép…) cũng viết luôn vào câu này.” / “… ở MỌI câu trong bài …” | “Mỗi công cụ một câu, bắt buộc trước khi đăng. Nói rõ … lưu ý cách làm cũng viết vào đây.” bỏ chữ hoa | rut-gon |
| `param-help` | Hạn chót: “Bắt buộc, có giới hạn số ngày tối đa của nền tảng. Không giới hạn người làm nên dự án chỉ đóng thu bài khi tới hạn chót … rồi chấm. …” | “Dự án nhận bài tới hạn chót (hoặc khi bạn kết thúc sớm) rồi mới chấm. Mỗi bài có hạn làm riêng, không quá hạn chót này.” | rut-gon |
| `param-help` | Cấp độ / uy tín tối thiểu — “Người làm thấy ở đâu”: “Chợ dự án chỉ hiện dự án người làm làm được ngay — người chưa đủ cấp (uy tín) không thấy dự án ở chợ.” | “Người chưa đủ cấp (uy tín) không thấy dự án ở chợ.” | noi-bo |
| `param-help` | Ngữ cảnh riêng của câu: “… Cùng nội dung nhưng ngữ cảnh riêng khác nhau là hai câu khác nhau.” | bỏ câu cuối | noi-bo |
| `tool-guide` | Hộp thoại “Hướng dẫn soạn câu hỏi”: “Mỗi công cụ là một câu hỏi người làm trả lời cho mỗi câu của dự án.” | ẩn (sr-only, giữ cho trình đọc màn hình) | nhac-lai |
| `tool-guide` | Mỗi công cụ: dòng “Dùng cho dự án: Ảnh · Video …” (danh sách đã lọc theo loại dữ liệu của dự án); hàm `usedFor` | xoá | nhac-lai |
| `tool-guide` | Công cụ Số: ví dụ “Nhỏ nhất 0, Lớn nhất 50, Số nguyên, Số nguyên.” | “… Số nguyên.” (lặp chữ) | rut-gon |
| `tool-guide` | Theo dõi đối tượng: “…, hệ thống nội suy ở giữa.” | bỏ vế sau | noi-bo |
| `tool-guide` | Trường “Loại công cụ”: “… Mỗi công cụ là một câu hỏi trên màn hình gán nhãn, theo đúng thứ tự.” | bỏ câu sau | nhac-lai |
| `schema-editor` | Dưới mỗi công cụ: “{what} Ví dụ: …” (ô câu hỏi đã có ví dụ trong placeholder) | chỉ còn “{what}” | nhac-lai |
| `schema-editor` | Ô câu hỏi: gợi ý “Người làm thấy câu này ngay trên công cụ.” | xoá (ⓘ đã nói) | nhac-lai |
| `schema-editor` | Ô “Các lớp”: gợi ý dài “Nhãn người làm được chọn — mỗi dòng một lớp, ít nhất 2 lớp. Vd: ô tô / xe máy / xe đạp” / “Nhãn gắn cho mỗi đối tượng …” | placeholder “Mỗi dòng một lớp, vd: ô tô / xe máy”; gợi ý chỉ còn “Ít nhất 2 lớp.” (Phân loại) | placeholder |
| `schema-editor` | “Tối thiểu” gợi ý “Số đối tượng ít nhất”; “Tối đa” gợi ý “Trống = không giới hạn” | xoá; placeholder “Không giới hạn” | placeholder |
| `schema-editor` | “Độ dài tối đa” gợi ý “Số ký tự” | nhãn “Độ dài tối đa (ký tự)” | sua-tieu-de |
| `schema-editor` | Cắt file dài: “5–3600. Mỗi đoạn là một câu riêng (vd file 5 phút, cắt 30 giây → 10 câu). Bỏ trống = mỗi file một câu.” | “5–3600. Mỗi đoạn là một câu riêng; bỏ trống = mỗi file một câu.” | rut-gon |
| `consent-box` | “Bạn cần đọc và đồng ý trước khi tham gia. Đồng ý được ghi lại cùng phiên bản văn bản.” | “Bạn cần đồng ý trước khi tham gia.” | rut-gon |
| `free-text-notice` | Người thuê: “… cần thêm thời gian xử lý khi dự án kết thúc — kết quả và tiền công … sẽ có muộn hơn các dạng khác.” | “… nên khi dự án kết thúc, kết quả và tiền công … có muộn hơn các dạng khác.” (giữ vì tiền) | rut-gon |
| `free-text-notice` | Người làm: “Dự án có câu trả lời mở: hệ thống phân tích ý nghĩa từng câu để chấm, nên …” | bỏ vế giải thích cách chấm; giữ “kết quả và tiền công … muộn hơn” và “câu lạc đề hoặc gõ bừa sẽ không được tính” | noi-bo |
| `free-text-notice` | Đang chờ: “Dự án có câu trả lời mở — hệ thống đang phân tích ngữ nghĩa từng câu trước khi chấm. Bước này lâu hơn …” | “Bước này lâu hơn các dạng khác; kết quả và tiền công có ngay khi phân tích xong.” (tiêu đề đã nói đang phân tích) | nhac-lai |
| `attempt-review` | Ghi chú “Giống / Khác đa số”: “… trùng / khác kết quả gộp của những người cùng làm câu này.” | “Trùng / Khác với đa số người làm câu này.” | rut-gon |
| `attempt-review` | “Không tính”: “… không có đa số rõ ràng (ý kiến chia đều, quá ít người trả lời) hoặc đã bị loại khỏi dự án …” | bỏ phần ngoặc | liet-ke |
| `attempt-review` | Câu kiểm tra: “… có đáp án chuẩn do chủ dự án đặt. Đáp án chuẩn không được công bố.” | “Khớp / Chưa khớp đáp án chuẩn của chủ dự án (đáp án không được công bố).” | rut-gon |
| `attempt-review` | “Đang tính kết quả từng câu so với đa số… (tự cập nhật)” | “Đang tính kết quả từng câu…” | noi-bo |
| `attempt-review` | Đã lưu trữ: “Dự án đã lưu trữ — không còn kết quả giống / khác đa số của từng câu. Câu kiểm tra vẫn hiện đúng / sai.” | “Dự án đã lưu trữ nên không còn kết quả giống / khác đa số của từng câu.” | rut-gon |
| `creator-tour` | 9 điểm dừng (checklist, xem như labeler, thông tin, công cụ, tiền thưởng, kênh, điều kiện, bảo vệ, bước tiếp) — mỗi điểm 2–3 câu giải thích luật / cơ chế | mỗi điểm một câu “làm gì ở đây” (vd “Làm hết các mục đỏ thì nút Đăng sáng lên.”); giữ “Thưởng × số suất (cộng phí nền tảng) được giữ ký quỹ lúc đăng.” và “Điều kiện càng cao thì càng ít người thấy dự án.” | luat-thua |
| `lam-viec/[id]` · TOUR | 9 điểm dừng. “Câu hỏi của công cụ”: “… Câu nào có dải “Về mẫu này” ở đầu thì đó là ngữ cảnh riêng của mẫu.” | “Đọc câu hỏi trên mỗi công cụ trước khi gán.” | luat-thua |
| `lam-viec/[id]` · TOUR | “Khu gán nhãn”: “Mẫu ở bên trái, các công cụ ở bên phải. Chọn lớp … công cụ vẽ … thì kéo / bấm trực tiếp trên mẫu.” | “Chọn lớp ở ô công cụ, hoặc kéo / bấm trực tiếp trên mẫu để vẽ.” | rut-gon |
| `lam-viec/[id]` · TOUR | “Tập dùng công cụ”: “… hướng dẫn từng bước, tự làm thử rồi chấm ngay … Nút báo “mới” khi …” | “Chưa quen công cụ nào thì tập thử với dữ liệu mẫu, không ảnh hưởng bài làm.” | rut-gon |
| `lam-viec/[id]` · TOUR | “Báo lỗi câu”: “… Không bị trừ uy tín; câu bị báo sai nhiều sẽ được loại khỏi chấm.” | “Mẫu hỏng thì báo lỗi, không bị trừ uy tín.” | noi-bo |
| `lam-viec/[id]` · TOUR | “Danh sách câu hỏi”, “Nháp lưu trên máy”, “Thời gian còn lại”, “Nộp cả bài” | rút còn một câu, giữ: hết giờ → bài bị huỷ; nộp xong không sửa được; câu bỏ trống tính là không giống đa số | rut-gon |
| `tool-lessons` (bài tập từng công cụ) | Bước chấm: “Xong rồi! … làm lại bao nhiêu lần cũng được.” | “Bấm “Chấm bài tập” để xem bạn làm đúng chưa. Bài tập không tính điểm.” | rut-gon |
| `tool-lessons` | Theo dõi đối tượng: mở đầu “… giữa chúng khung tự nội suy.”; bước “Xem khung nội suy” | bỏ vế nội suy; bước đổi tên “Xem khung ở giữa”, “Bấm vào giữa thanh thời gian để xem khung nét đứt. Lệch thì vẽ lại khung ở đó.” | noi-bo |
| `tool-lessons` | So sánh cặp: “… Trái / phải được xáo ngẫu nhiên để tránh thiên vị.” | bỏ câu cuối | noi-bo |
| `tool-practice` | “Dữ liệu tập có sẵn, không phải mẫu của dự án — không lưu, không tính điểm, không ảnh hưởng bài làm.” | “Dữ liệu tập không lưu, không tính điểm, không ảnh hưởng bài làm.” | rut-gon |
| `lib/labels.ts` `FRAUD_TYPE.mot_nhan_lien_tuc` | “Chọn một lớp liên tục (luật cũ, đã bỏ)” (dùng ở `admin/gian-lan`: nhãn loại hồ sơ; danh sách bộ lọc đã loại khoá này) | “Chọn một lớp liên tục” | nhat-ky |
| `lib/labels.ts` `EARNING_KIND.annotation` | “Gán nhãn (cũ)” (dùng ở `vi`: chi tiết thu nhập) | “Gán nhãn” | nhat-ky |

Cố ý giữ (đợt D): “Mọi thiết bị khác sẽ bị đăng xuất” (đổi / đặt lại mật khẩu); “Bộ cũ sẽ hết hiệu lực” (mã dự phòng 2FA); câu giải thích loại thông báo bắt buộc đã bỏ nhưng nhãn “(bắt buộc)” giữ; “Cần xác thực email để rút tiền và đăng dự án” (thanh nhắc và trang thành công); lời nhắc quyền lợi ở `ConsentBox` / hộp NDA / cảnh báo nội dung; luật thưởng ở thẻ chợ (“Các bài đạt giống đa số nhất được thưởng”, “nếu bài đạt”); giải thích điều kiện tham gia ở thẻ chợ (bài test, xác minh, điều khoản, nhạy cảm, riêng tư); “Hết giờ mà chưa nộp thì bài bị huỷ” / “không sửa được sau khi nộp” trong tour; ô hướng dẫn thao tác trên khung vẽ (kéo, bấm đỉnh, phím tắt) vì là cách dùng công cụ; từng bước và nhận xét của bài tập công cụ (mỗi bước đã là “làm gì ở đây”); khối “Tài khoản demo” ở trang đăng nhập; mô tả công cụ / ví dụ trong hộp “Hướng dẫn các loại công cụ” (người dùng tự mở); ghi chú “đáp án chuẩn không được công bố”; các nhãn trạng thái trong `lib/labels.ts` (không có chữ thừa); “Đã chọn n/max — bỏ bớt để chọn thẻ khác” ở chọn thẻ; lỗi nhập ngày giờ (cách nhập đúng). `PendingTile` / `SampleThumb` (`data-tab.tsx`): chỉ hiện nhãn trạng thái và lỗi nạp, không có mô tả.

Bỏ vai trò "sharer" (chỉ còn business / labeler / admin; tạo link là chức năng của labeler) — chữ hiển thị đã đổi:

| Trang | Chữ cũ | Mới | Loại |
|---|---|---|---|
| `app/page.tsx` (trang chủ) | “… người chia sẻ hưởng doanh thu.” | “… người tạo link hưởng doanh thu.” | sua-tieu-de |
| `admin/link` | Nhãn “Người chia sẻ” | “Người tạo link” | sua-tieu-de |
| `admin/link` | Hộp thoại: “Tiền đã trả cho người chia sẻ không thu hồi được.” | “… người tạo link …” | sua-tieu-de |

Không có chữ hiển thị nào gọi "sharer" là vai trò (chỉ là mã trong `Role`, `ROLE_PRIORITY`, menu, `roleLabel`, `identityState`, ví, tóm tắt tài khoản — đã bỏ). Giữ: gợi ý vai trò Người gán nhãn ở trang đăng ký (“… chia sẻ link rút gọn để kiếm thu nhập”, mô tả chức năng) và `errors.ts` “Chỉ tài khoản người gán nhãn mới chia sẻ link kiếm tiền.”

## Component dùng chung đợt A–C gặp (đợt D xử lý)

| Đợt nêu | File | Chữ | Đề xuất |
|---|---|---|---|
| B | `src/components/project/param-help.tsx`, `tool-guide.tsx`, `schema-editor.tsx` | Chưa rà: dùng chung với trang admin (`admin/mau`) | Đợt D / C rà → đã xử lý (đợt D) |
| B | `src/components/project/creator-tour.tsx` | Chữ tour hướng dẫn trang cấu hình, chưa rà | Đợt D rà cùng tour → đã xử lý (đợt D) |
| B | `src/components/project/consent-box.tsx`, `tool-questions.tsx`, `free-text-notice.tsx`, `attempt-review.tsx` | Dùng chung với trang labeler / admin, chưa rà | Đợt A / D rà → đã xử lý (đợt D) |
| B | `src/components/project/data-tab.tsx` (PendingTile, SampleThumb dùng ở admin) | Phần chữ của tab Dữ liệu đã rà ở đợt B; phần ô chờ / ảnh nhỏ chưa đụng | Đợt C xem nếu cần → đã xử lý (đợt D): không có mô tả, giữ nguyên |
| C | `src/components/project/schema-editor.tsx:133`, `attempt-review.tsx:76` | Dòng giải thích công cụ (“{what} Ví dụ: …”) dưới mỗi công cụ ở trang `admin/mau`; “Dự án đã lưu trữ — không còn kết quả giống / khác đa số của từng câu…” ở màn xem bài của admin (gian lận) | Đợt D rà: xoá hoặc rút còn một câu → đã xử lý (đợt D) |

Kiểm bố cục sau 4 đợt (12/12, chụp 1440×900 trên `npm run dev`): không thấy thẻ rỗng / hộp thoại mất khung. Sửa thêm:

| Trang | Chữ / bố cục cũ | Mới | Loại |
|---|---|---|---|
| `(public)/dang-ky` | Dưới ô chọn thẻ có thêm dòng “Tối đa 5” / “Tối đa 3” (trùng với “Đã chọn 0/5”) | Bỏ dòng gợi ý (vẫn hiện lỗi nếu có) | xoa-dong |
| `components/project/config-tab.tsx` | Thẻ “Lưu trữ file” kéo dài trống bằng thẻ “Chủ đề” bên cạnh | Thêm `lg:items-start` | bo-cuc |
| `tai-khoan/ho-so` | Thẻ ảnh đại diện kéo dài trống bằng thẻ “Thông tin” | Thêm `lg:items-start` | bo-cuc |

Sửa lỗi (không phải sửa chữ), 12/12: `components/protect/khung-bao-ve.tsx` — lớp chữ mờ bị vòng lặp `MutationObserver` vô hạn (so `cssText` trình duyệt trả về "inset: 0px" với hằng "inset:0" nên luôn lệch → ghi style lại → observer chạy lại → trang đứng; làm trang làm bài / bài test / `bai-lam` treo). Nay so với bản chuẩn hoá tính một lần, chỉ ghi khi lệch, bỏ bản ghi do chính mình gây ra (`takeRecords`); xoá lớp phủ / đổi `display`, `opacity`, `hidden` vẫn được dựng lại. Đo không shim: không có thay đổi nào ngoài lần vẽ lại 5 giây một lần, CPU ≈ 0,02–0,05 s mỗi 4 giây.
