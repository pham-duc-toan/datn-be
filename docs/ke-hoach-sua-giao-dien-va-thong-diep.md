# Kết quả test lại các tình huống lỗi + kế hoạch sửa giao diện và thông điệp

Lập 10/12/2026. Trạng thái: Q7–Q9 **đã chốt**; **B1–B12 đã làm** (chi tiết mục 5); B9–B12 chốt 11/12/2026 (Q10–Q13) — Q10–Q12 ở [tong-hop-dlq.md](tong-hop-dlq.md) mục 7. Riêng việc đổi menu admin “Ít dùng” → “Khác” đã sửa xong.

---

## 1. Test lại từng tình huống tin nhắn bị kẹt (chạy thật trên stack demo)

> **Bản tổng hợp đầy đủ cho toàn dự án** (78 hàng lỗi, ca nào xảy ra thật, ca nào chỉ là chốt chặn, câu nào trước đây nói sai): [tong-hop-dlq.md](tong-hop-dlq.md). Mục này chỉ giữ kết quả lần test lại.

Cách test: tắt **thật** từng thành phần (container) đúng lúc người dùng đang thao tác, rồi bật lại. Với các tình huống không thể gây ra bằng thao tác thật thì gửi **tin giả** để kiểm tra chốt chặn. Kết quả: `tests/e2e/e2e_dlq_tung_case.py` được 38 PASS, 4 FAIL (cả 4 đều do giả định của bài test, xem 1.3); bài riêng cho case 15 được 7/7 PASS.

### 1.1 Gây ra được bằng thao tác thật

| # | Tình huống (bình thường → hỏng ở đâu) | Người dùng thấy gì | Hệ thống tự xử lý / cần làm gì |
|---|---|---|---|
| 1 | Người thuê ví 0 đ bấm Đăng; cần ký quỹ 39.000 đ | Dự án quay về Nháp kèm lý do | Không phải lỗi, không kẹt. **Lý do đang viết không dấu**: “So du kha dung 0d, can ky quy 39000d…” → sửa (B3) |
| 2 | Admin bấm Duyệt đúng lúc CSDL sổ tiền sập (~25 giây) | Dự án vẫn chạy, labeler vẫn làm và nộp. Labeler được chấm ĐẠT nhưng **ví không tăng** | Sổ tiền chưa biết “thưởng mỗi suất bao nhiêu” → khoản trả thưởng cũng kẹt theo. Đội kỹ thuật được email báo, trang “Tình trạng hệ thống” báo lỗi. Chạy lại theo đúng thứ tự (điều khoản trước, trả thưởng sau) → labeler nhận **đúng 10.000 đ một lần**, kể cả khi cố tình chạy lại hai lần |
| 3 | Labeler bấm Làm bài đúng lúc CSDL gợi ý sập | Làm bài bình thường. **Trang Chợ dự án lỗi 500** trong lúc sập | Chỉ phần “ghi nhận sở thích” bị kẹt. Chạy lại hai lần thì sở thích chỉ cộng một lần (0,2 mỗi thẻ, không thành 0,4) |
| 4 | Labeler tham gia rồi bấm Làm bài đúng lúc Redis của gợi ý sập | Như case 3: **Chợ dự án lỗi 500** | Kẹt **hai** việc: “ghi nhận tham gia” và “ghi nhận bắt đầu làm” (bài test chỉ chạy lại việc thứ hai nên FAIL; chạy lại nốt việc thứ nhất thì sạch) |
| 5 | Kho file (MinIO) sập lúc đang cắt video vừa nạp | Người thuê thấy “1 video đang xử lý”, chưa bấm Đăng được | Mỗi lượt xử lý, thư viện kho file tự thử 5 lần (~50 giây/lượt); hệ thống còn thử 5 lượt cách nhau 1–27 giây → **kho sập dưới ~4–5 phút thì tự lành**, không kẹt. Lần test này kho sập ~3 phút nên lượt thứ 4 cắt xong (bài test chờ kẹt nên FAIL). **Lỗi phụ**: bấm Đăng lúc này hiện “Chưa thể publish, còn thiếu: video_dang_chuan_bi” (B3) |
| 6 | Người thuê tải file âm thanh đổi đuôi .mp4 | Mẫu bị đánh dấu lỗi: “file không có hình ảnh (không phải video)” | Không kẹt, đúng thiết kế |
| 7 | Admin gửi thông báo cho nhóm người nhận không tồn tại | Bị chặn ngay | Không kẹt. Câu báo lỗi là “audience: all \| business \| labeler.” → sửa (B3) |
| 13 | Két ký quỹ của dự án bị lệch sổ (giả lập bug: sửa số dư két về 0), rồi chấm | Labeler ĐẠT nhưng chưa có tiền | Sổ tiền **từ chối trả** thay vì để két âm → kẹt chờ đội kỹ thuật. Sửa số dư rồi chạy lại → trả đúng một lần |
| 15 | **Huỷ / xoá dự án đúng lúc đang giữ tiền** (câu bạn hỏi) | — | Xem 1.2 |

### 1.2 Case 15: “dự án bị huỷ/xoá đúng lúc đang giữ tiền” KHÔNG xảy ra được

Bài test: tắt dịch vụ sổ tiền để dự án đứng yên ở bước “Đang ký quỹ”, rồi thử mọi đường:

| Thao tác trong lúc “Đang ký quỹ” | Kết quả |
|---|---|
| Người thuê bấm huỷ (gọi thẳng API vì giao diện không có nút) | Từ chối: “Không thể huỷ khi dự án đang ở trạng thái Chờ ký quỹ” |
| Người thuê xoá dự án | Từ chối: “Dự án chưa kết thúc — hãy huỷ hoặc kết thúc dự án trước khi xoá” |
| Admin từ chối duyệt | Từ chối: “Không thể từ chối duyệt khi … Chờ ký quỹ” |
| Admin duyệt | Từ chối tương tự |

Bật lại sổ tiền → giữ 39.000 đ → “Chờ duyệt”. Admin từ chối → huỷ và **hoàn đủ 39.000 đ**, không phát sinh việc tay. Người thuê tự huỷ lúc “Chờ duyệt” (API cho phép, **giao diện không có nút**) → cũng hoàn đủ.

Như bạn nói, huỷ đi qua admin thì luôn tự hoàn tiền. Chốt chặn “Kiểm tra tiền ký quỹ của dự án đã huỷ” chỉ chạm được bằng **tin giả**. Khi chạm, nó còn là **báo động nhầm**: tiền đã được hoàn ở bước trên mà admin vẫn được bảo “mở ví kiểm tra”. Trong lần giải thích trước tôi xếp case này vào nhóm “có thể xảy ra”; như vậy là sai. Nó là chốt phòng hờ, ví dụ khi đội kỹ thuật chạy lại nhầm một tin cũ.

### 1.3 Chỉ gây ra được bằng tin giả (chốt chặn phòng hờ)

| # | Tình huống | Vì sao thực tế không xảy ra | Kết quả |
|---|---|---|---|
| 8 | Kết quả chấm gửi cho dự án chưa từng mở thu bài | Chỉ dịch vụ chấm gửi, và nó chỉ chấm dự án đã đóng thu bài | Thử lại 5 lần (~22 giây) rồi kẹt, ghi log, email đội kỹ thuật |
| 9 | “Đã thu xong” tới cho dự án đang chạy | Đổi trạng thái và gửi tin nằm trong cùng một lần ghi | Như trên |
| 10 | Nhãn rỗng từ cổng link | Cổng kiểm từng câu trả lời, thiếu thì trả lỗi cho khách | Như trên |
| 11 | Thông báo toàn hệ thống cho nhóm lạ | Trang admin chỉ cho chọn 3 nhóm; chỉ xảy ra khi triển khai lệch phiên bản | Như trên |
| 12 | Tin thừa một trường (lệch phiên bản) | Như trên | Kẹt **ngay**, không thử lại |
| 14 | Kết quả chấm cho dự án không có ký quỹ | Mọi dự án được chấm đều đã qua bước ký quỹ | Thành “việc cần xử lý tay” cho admin. FAIL của bài test là do bộ đếm của RabbitMQ cập nhật trễ (~5 giây); lần kiểm cuối thì mọi hàng chờ lỗi đều trống |

### 1.4 Sửa lại câu tôi nói sai trước đây

Trước đây tôi nói “gợi ý sập thì Chợ dự án vẫn chạy”. **Sai.** Khi CSDL gợi ý hoặc Redis của gợi ý sập, trang Chợ dự án trả lỗi 500 (labeler vẫn làm bài được). Cách sửa ở B6.

---

## 2. Rà soát: chỗ cho sửa mà thực ra không sửa được, và chữ người dùng không hiểu / không cần

Cách rà: đọc code giao diện và dịch vụ, cộng một script trình duyệt đăng nhập ba vai trò, mở từng trang và từng tab dự án ở mọi trạng thái, rồi lọc chữ hiển thị (mã UUID, mã tài khoản sổ cái, mã_gạch_dưới, câu không dấu, JSON, từ kỹ thuật). Trên các tab sửa, script đếm thêm số ô gõ được, công tắc bật được và nút Lưu.

### 2.1 Gốc rễ

Mỗi quy tắc “trạng thái nào được làm gì” đang nằm **hai nơi**: dịch vụ (đúng) và giao diện (tự chép lại, chép thiếu). Hai bản lệch nhau nên giao diện cho gõ, cho bấm, rồi dịch vụ mới từ chối.

| Chỗ | Giao diện đang làm | Dịch vụ thật sự cho phép |
|---|---|---|
| Thông tin dự án (tên, mô tả) | Sửa được ở **mọi** trạng thái | Chỉ khi Nháp |
| Tập nhãn, giá, kênh, cổng link, điều kiện, bảo vệ | Nút Lưu mờ nhưng **ô vẫn gõ được, công tắc vẫn bật được** | Chỉ khi Nháp |
| Câu hỏi vàng | Sửa được khi Nháp **và Tạm dừng** | Chỉ khi Nháp |
| Nút “Huỷ dự án” | Hiện khi Đang chạy và Tạm dừng | Đang chạy → phải tạm dừng trước; có bài nộp → không huỷ được. Ngược lại, **Chờ duyệt thì được huỷ nhưng không có nút** |
| Thêm thành viên / mã mời | Mở khi dự án đã duyệt | Dự án đã kết thúc → từ chối |
| Nút Tham gia / Làm bài test (labeler) | Chỉ kiểm cấp độ, uy tín | Còn kiểm: xác minh danh tính, đủ tuổi (nội dung nhạy cảm), kênh chuyên nghiệp, tài khoản bị khoá |
| Nút “Làm bài test đầu vào” | Làm mờ nhưng **vẫn bấm chuyển trang được** (nút bọc link) | — |

### 2.2 Chữ người dùng không hiểu / không cần (đã xác nhận)

| Nơi | Đang hiện | Nên là |
|---|---|---|
| Ví → Giao dịch | Cột “Tài khoản” với `business:…:available`, `escrow:project:…`; dòng phụ `escrowReserve`, `rewardPayout`, `gateClickPayout`… | Không có cột tài khoản; chỉ các dòng **chạm ví của chính người đó**; nội dung đầy đủ: “Ký quỹ dự án *Tên*”, “Hoàn ký quỹ dự án *Tên* (bị huỷ)”, “Thưởng dự án *Tên*”, “Rút về ngân hàng ****1234” |
| Ví → Giao dịch (người thuê) | Ký quỹ hiện hai dòng (−39.000 trừ ví, +39.000 cộng két); mỗi lượt vượt link hiện **hai dòng trừ két** (−2.000 người chia sẻ, −600 phí); mỗi lần trả thưởng labeler một dòng trừ két. Tài khoản mẫu nguoithue1 có 191 dòng, phần lớn là dòng nội bộ của két | Chỉ một dòng “Ký quỹ dự án X −39.000 đ” và khi kết thúc một dòng “Hoàn phần ký quỹ chưa dùng của dự án X +…”. Tiền đã chi từ két (thưởng, lượt link) xem ở tab Kết quả của dự án |
| Dự án Nháp sau khi Đăng thiếu tiền | “So du kha dung 0d, can ky quy 39000d. Hay nap them tien.” | “Số dư khả dụng 0 đ, cần ký quỹ 39.000 đ. Hãy nạp thêm tiền.” |
| Bấm Đăng khi chưa đủ điều kiện | “Chưa thể publish, còn thiếu: video_dang_chuan_bi, chua_cau_hinh_gia” | “Chưa đăng được: video đang được chuẩn bị; chưa đặt giá” |
| Dự án của người thuê (Tổng quan, Cấu hình) | “Checklist publish”, “Publish dự án”, “Ký quỹ khi publish”, “Publish lúc”, “Dự án chưa publish…”, và **lúc đang chờ duyệt** vẫn ghi “Dự án đã publish: … không sửa được nữa” | “Cần làm trước khi đăng”, “Đăng dự án”, “Ký quỹ khi đăng”, “Đăng lúc”; dải đầu tab ghi đúng trạng thái: “Đang chờ admin duyệt — cấu hình đã khoá” |
| Tổng quan dự án Nháp | “Số câu một bài: 3 câu thật” nhưng ô “Số câu: 0 câu” ngay bên dưới (ô dưới chỉ có số sau khi đăng) | Một con số; trước khi đăng thì ghi “3 câu (chốt khi đăng)” |
| Câu vàng trùng / câu trả lời lỗi | “Mẫu 01a2…-… đã là câu hỏi vàng.”, “Câu 01a2… không thuộc bài làm này.” | Không lộ mã: “Mẫu *tên file* đã là câu hỏi vàng.” |
| Nhập từ S3 / Drive / link ngoài | “S3 từ chối: AccessDenied …(thông báo gốc tiếng Anh)” | “Kho S3 từ chối quyền đọc — kiểm tra khoá truy cập và quyền của bucket.”; bản gốc đưa vào log |
| Rút tiền không đủ | “Số dư khả dụng 1500000đ, không đủ rút 2000000đ.” | “… 1.500.000 đ, không đủ rút 2.000.000 đ.” |
| Lỗi 500 | “… (mã tra cứu 00-ea2faf84…-2163f7b3…-00)” 55 ký tự | Mã ngắn 8 ký tự, bấm để sao chép |
| Lỗi dữ liệu gửi lên (khung ASP.NET chặn trước khi tới quy tắc) | “Dữ liệu gửi lên chưa hợp lệ: Thiếu “*tên trường kỹ thuật*”.” | Tên trường bằng tiếng Việt, hoặc câu chung |
| Admin gửi thông báo sai nhóm | “audience: all \| business \| labeler.” | “Nhóm người nhận phải là: tất cả, người thuê hoặc labeler.” |
| Thành viên dự án | Trạng thái lạ rơi về mã thô (`messageForCode(...) ?? r.status`) | Rơi về “Không rõ” |
| Kết quả / Câu vàng / xem nhãn / trang dự án của admin | “Phân bố lớp — an_toan”, “loai: ngoai_troi” — in **khoá công cụ** tự sinh (người thuê không đặt, chỉ dùng làm tên cột file xuất) | Hiện câu hỏi của công cụ (hoặc “Phân loại 1”, “Khung 2” khi trống) |
| Chợ dự án, câu vàng (dữ liệu mẫu) | Lớp “meo_ba_tu”, “cho_shiba”, “ngoai_troi” | Dữ liệu mẫu đặt tên lớp dễ đọc: “Mèo Ba Tư”, “Chó Shiba”, “Ngoài trời” (người thuê thật tự gõ tên lớp nên không mắc) |
| Thông báo “Dự án đã bị huỷ” | “Lý do: Qua han cho duyet, tu dong huy va hoan ky quy..” (không dấu, hai dấu chấm) | “Lý do: quá hạn chờ duyệt — đã tự huỷ và hoàn ký quỹ.” |
| Dự án đã huỷ (người thuê xem) | Không thấy lý do huỷ (lý do chỉ hiện khi dự án ở Nháp) | Hiện lý do: “Admin từ chối: …” / “Quá hạn chờ duyệt, đã hoàn tiền” |

### 2.3 Thông báo bấm vào bị nhảy trang

| Thông báo | Hiện tại | Đúng |
|---|---|---|
| Không có link (ví dụ “Thu toc do fc951c”) | Nhảy về `/thong-bao`, mất `?page=2` | Chỉ đánh dấu đã đọc, **đứng yên** |
| “Dự án bạn đã thích sắp hết hạn” (link `/cho/{id}`) | Giao diện không nhận ra → nhảy về `/thong-bao` | Mở trang dự án |
| “Đơn xin tham gia bị từ chối / hết hạn” (link `/projects/join-requests/mine`) | Không nhận ra → `/thong-bao` | Mở “Việc của tôi” (mục đơn xin) |
| “Đăng nhập lạ” (link `/me/security`) | Rơi vào quy tắc `/me` → trang Hồ sơ | Trang Bảo mật |

Gốc rễ: dịch vụ thông báo ghi link lẫn lộn hai kiểu (đường dẫn API như `/projects/…` và đường dẫn web như `/cho/…`), còn giao diện tự dịch bằng một bảng chép tay không đủ.

### 2.4 Kết quả script trình duyệt

Kết quả: 109 trang (người thuê 76, labeler 21, admin 21), 278 dấu hiệu. Không tính chữ do dữ liệu e2e sinh ra (“Chon dap an dung cho mau nay”), trang “API rút gọn” (tài liệu cho lập trình viên nên có mã là đúng), và watermark “nguồn: …” trên video (cố ý, để truy người làm lộ).

**Ô sửa theo trạng thái dự án**, đếm trên tab Cấu hình và Thành viên. Dịch vụ chỉ cho sửa ở cột “được phép”:

| Trạng thái | Ô gõ được | Công tắc bật được | Nút Lưu bấm được / đang hiện | Dịch vụ cho phép |
|---|---|---|---|---|
| Nháp | 10 | 14 | 8 / 8 | tất cả |
| **Chờ admin duyệt** | **10** | **9** | **3 / 8** | chủ đề, lưu trữ file, công tắc xem trước mẫu |
| Đang chạy | 16 | 9 | 3 / 8 | chủ đề, lưu trữ file, xem trước mẫu, thành viên |
| Tạm dừng | 11 | 9 | 3 / 8 | như Đang chạy |
| Đang chấm | 20 | 9 | 3 / 8 | như Đang chạy |
| Hoàn thành | 11 (+2 ô mời thành viên) | 8 | 3 / 8 | chỉ lưu trữ file |
| Đã huỷ | 10 | 8 | 3 / 8 | chỉ lưu trữ file |

Ở mọi trạng thái sau Nháp, nút Lưu của “Thông tin dự án” vẫn bấm được nhưng dịch vụ luôn từ chối. Đã thử thật lúc Chờ duyệt: 409 “Không thể sửa thông tin khi dự án đang ở trạng thái Chờ duyệt”. Dự án đã Hoàn thành thì nút Lưu “Chủ đề” và ô mời thành viên cũng bị từ chối.

**Chữ lộ ra**, bổ sung cho 2.2:

| Vai | Trang | Đang hiện |
|---|---|---|
| Người thuê | Ví → Giao dịch | 71 dấu hiệu: mã tài khoản, mã loại (`escrowReserve`, `gateClickPayout`, `refund`) |
| Labeler | Ví → Giao dịch | 27 dấu hiệu: `labeler:…:available`, `rewardPayout` |
| Labeler | Chợ dự án, chi tiết dự án, trang làm bài | Khoá công cụ “canh”, “su_kien”, “xe_qua” làm **tiêu đề ô trả lời**; lớp dạng mã của dữ liệu mẫu |
| Người thuê | Thông báo | “Lý do: Qua han cho duyet, tu dong huy va hoan ky quy..” |
| Người thuê | 20 trang dự án | “publish / Publish / Checklist publish” |
| Admin | Bảng điều khiển, Cài đặt, Chi tiết dự án | “Dự án publish”, “Chốt vào dự án lúc publish”, “Publish lúc”; mã dự án UUID nằm ngay trong bảng thông tin |
| Admin | “Lịch sử request” | Tên trang tiếng Anh; danh sách là đường dẫn API thô (trang này bản chất là nhật ký kỹ thuật → đổi tên “Nhật ký truy cập”, đường dẫn thu vào phần “dành cho đội kỹ thuật”) |
| — | Hạn chót (ô chọn ngày) | Ô ngày giờ gốc của trình duyệt hiện “12/30/2026 07:00 AM” khi trình duyệt để tiếng Anh → dùng ô chọn ngày của giao diện (dd/mm/yyyy, 24 giờ) |

Không có trang nào lỗi khi mở, và không có toast lỗi nào lúc chỉ mở trang. Script: `ra_soat_giao_dien.py` (sẽ chuyển vào repo ở B7).

---

## 3. Quyết định cần chốt

### Q7. Cách để giao diện biết “được làm gì” (gốc của 2.1) — đã chốt: B (cờ tính trong code, không lưu CSDL; giao diện chỉ đọc cờ)

| Phương án | Cách làm | Được | Mất |
|---|---|---|---|
| A. Giữ như hiện tại, sửa từng chỗ | Giao diện chép lại quy tắc cho đúng | Ít việc nhất | Quy tắc vẫn ở hai nơi, sửa dịch vụ lại lệch tiếp |
| **B. Dịch vụ trả về “quyền thao tác” (đề xuất)** | `GET /projects/{id}` trả thêm khối `can`: `editInfo`, `editSchema`, `editPricing`, `editGold`, `upload`, `cancel`, `pause`, `finish`, `delete`, `addMembers`, `editTags`, `editRetention`; mỗi mục `false` kèm lý do đọc được. Dự án cho labeler trả thêm `joinBlockedReason`. Các giá trị tính bằng **chính hàm** dịch vụ dùng để chặn | Một nguồn sự thật; giao diện chỉ đọc cờ; đã có tiền lệ `previewBlockedReason` | Thêm trường vào phản hồi; phải viết test để cờ và lệnh chặn luôn khớp |
| C. Hỏi thử trước khi hiện | Mỗi thao tác có endpoint “thử” | Chính xác tuyệt đối | Nhiều lần gọi, chậm, thừa |

Hiển thị theo B: mục nào `false` thì hiện **dạng chỉ đọc** (chữ thường, không ô nhập, không công tắc, **không có nút Lưu**), kèm một dòng xám ở đầu tab: “Dự án đang chờ admin duyệt — cấu hình đã khoá.” Nút không dùng được thì **ẩn**, không làm mờ. Riêng nút có thể dùng được sau một bước (ví dụ “Huỷ” khi đang chạy) thì hiện kèm hướng dẫn “Tạm dừng trước để huỷ”.

### Q8. Có thêm nút “Huỷ dự án” khi đang chờ duyệt không — đã chốt: thêm nút

Dịch vụ cho phép và hoàn đủ tiền (đã test ở 1.2). **Đề xuất: thêm nút**. Người thuê đổi ý trong lúc chờ duyệt thì khỏi phải đợi admin từ chối hoặc đợi hết hạn duyệt mới được trả tiền.

### Q9. Link trong thông báo — đã chốt: A (giữ link, bổ sung bảng dịch; link null hoặc lạ thì đứng yên)

| Phương án | Cách làm |
|---|---|
| A. Giữ link dạng API, bổ sung bảng dịch ở giao diện | Ít việc; vẫn lệch khi thêm loại thông báo |
| **B. Thông báo mang “đích” có nghĩa (đề xuất)** | Lưu `target = {loai: "du_an" \| "bai_lam" \| "rut_tien" \| "don_xin" \| "bao_mat" …, id}`; giao diện ánh xạ `loai` → trang theo vai trò. Thêm loại mới mà giao diện chưa biết thì **đứng yên**, không nhảy |
| C. Dịch vụ ghi thẳng đường dẫn web | Đơn giản nhưng dịch vụ phụ thuộc đường dẫn web |

---

## 4. Kế hoạch sửa (sau khi chốt)

| Bước | Việc | Phạm vi |
|---|---|---|
| B1 | Quyền thao tác (Q7-B): project-svc tính khối `can` + `joinBlockedReason` từ đúng các hàm đang chặn; test đối chiếu “cờ false ⇔ lệnh bị chặn” cho mọi trạng thái × mọi thao tác | project-svc |
| B2 | Giao diện dự án đọc `can`: tab Cấu hình / Dữ liệu / Câu vàng / Thành viên hiện chỉ đọc khi bị khoá, ẩn nút Lưu; Tổng quan chỉ hiện nút được phép; thêm nút Huỷ khi Chờ duyệt (Q8); trang Chợ dự án dùng `joinBlockedReason`, bỏ nút bọc link | fe-datn |
| B2b | Khoá công cụ không bao giờ hiện ra: tiêu đề ô trả lời, Kết quả, Câu vàng, xem nhãn, trang admin dùng câu hỏi của công cụ (trống thì “Phân loại 1”…); đổi “publish/checklist” → “đăng / cần làm trước khi đăng” ở cả người thuê và admin; ô chọn hạn chót theo dd/mm/yyyy 24 giờ; mã dự án ở trang admin thu vào phần “dành cho đội kỹ thuật” | fe-datn |
| B2c | Dữ liệu mẫu: tên lớp dễ đọc (“Mèo Ba Tư” thay “meo_ba_tu”) — drop + seed lại | shared/seeding |
| B3 | Thông điệp: viết lại các câu ở 2.2 (có dấu, số có dấu chấm, không mã thô, không tiếng Anh gốc); thiếu điều kiện Đăng trả **danh sách mã** để giao diện hiện bằng nhãn sẵn có, câu chi tiết có dấu; quy tắc chung: chi tiết kỹ thuật vào log, người dùng nhận câu ngắn | project, ledger, payment, notification, admin |
| B4 | Ví: lịch sử chỉ lấy dòng chạm ví của chính người dùng (bỏ danh sách két dự án → hết luôn việc truy vấn phình theo số dự án); mỗi dòng có nội dung đầy đủ kèm tên dự án; bỏ cột Tài khoản và dòng mã loại | ledger, fe-datn |
| B5 | Thông báo: không có link / link lạ → đánh dấu đã đọc và đứng yên; sửa ba link sai ở 2.3; theo Q9-B nếu chốt | notification, fe-datn |
| B6 | Chợ dự án khi gợi ý sập: đọc hồ sơ sở thích lỗi thì trả danh sách **không cá nhân hoá** (mới nhất + phổ biến) thay vì 500; ghi cảnh báo cho đội kỹ thuật | reco-svc |
| B7 | Đưa script trình duyệt vào repo (`tests/ui/ra_soat_giao_dien.py`) làm bước kiểm hồi quy: có dấu hiệu mới thì báo | tests |
| B8 | Bài test tình huống lỗi: sửa 4 giả định sai (case 4 chạy lại cả hai việc kẹt; case 5 ghi nhận “tự lành” khi kho sập ngắn và thêm biến thể sập > 5 phút; case 14 chờ bộ đếm cập nhật); thêm case 15; thêm case 16 (tên dự án dài + mời email) và 17 (email dài) theo [tong-hop-dlq.md](tong-hop-dlq.md) mục 1 | tests |
| B9 | Chặn từ ô nhập để thư mời không tràn chỗ lưu: tên dự án tối đa 150 ký tự; mời người chưa có tài khoản thì để trống tên người nhận (Q10 ở [tong-hop-dlq.md](tong-hop-dlq.md)) | project, notification, fe-datn |
| B10 | Nhận video mọi độ dài; cắt + in chữ chìm quá hạn thì phần còn lại cắt nhanh không chữ chìm (watermark một phần), không kẹt (Q11) | media |
| B11 | Gộp thẻ bằng một câu lệnh cập nhật trong CSDL, không nạp mọi người vào bộ nhớ (Q12) | identity, project |
| B12 | Nạp mẫu gặp lỗi hạ tầng → về hàng chờ, thử lại giãn dần; hết lượt mới báo lỗi (Q13) | project |

Sau mỗi bước: chạy lại script trình duyệt + bộ hồi quy.

## 5. Đã làm (10/12/2026)

| Bước | Đã làm |
|---|---|
| B1 | `LabelingProject` có hàm chặn `Chan…()` cho từng thao tác; lệnh gọi `Nem(Chan…())`, khối `can` gọi cùng hàm. `GET /projects/{id}/join-check` cho labeler. Test `QuyenThaoTacTests` (11 trạng thái × 18 thao tác) — kiến trúc 3.59 |
| B2 | Tab Cấu hình / Dữ liệu / Câu vàng / Thành viên đọc cờ: bị khoá thì hiện chữ thường, không ô nhập, không nút Lưu; dải xám ghi đúng trạng thái. Tổng quan chỉ hiện nút được phép; Chờ duyệt có nút Huỷ; Đang chạy hiện lời dặn “tạm dừng trước”. Chợ dự án dùng `join-check`, bỏ nút bọc link |
| B2b | Khoá công cụ không hiện nữa (`toolTitle`: câu hỏi của công cụ, trống thì “Phân loại 1”…) ở ô trả lời, Kết quả, Câu vàng, xem nhãn, admin. “publish / checklist” → “đăng / cần làm trước khi đăng”. Ô ngày giờ dd/mm/yyyy 24 giờ (hạn chót, hạn link). Mã dự án ở admin thu vào “dành cho đội kỹ thuật”; “Lịch sử request” → “Nhật ký truy cập” |
| B2c | `TenLopMau`: dữ liệu mẫu tên lớp dễ đọc; đã drop + seed lại stack demo |
| B3 | Câu có dấu, số có dấu chấm: thiếu tiền ký quỹ, rút tiền, tự huỷ quá hạn, “Chưa đăng được: …” (không lộ mã), nhóm người nhận thông báo. Câu vàng trùng ghi tên file; câu trả lời lạ không lộ mã. Lỗi S3 / Drive / tải link: câu ngắn, bản gốc vào log. Giao diện: mã lỗi 8 ký tự, lỗi ràng buộc không lộ tên trường, trạng thái lạ → “Không rõ”, dự án đã huỷ hiện lý do |
| B4 | Lịch sử ví chỉ dòng chạm ví của chính người dùng, có tên dự án; bỏ cột Tài khoản và dòng mã loại (nguoithue1: 191 → 8 dòng) |
| B5 | Bảng dịch link thông báo: đường dẫn web mở thẳng, thêm `/projects/join-requests/mine` → Việc của tôi, `/me/security` → Bảo mật; không có link / link lạ → đánh dấu đã đọc, đứng yên |
| B6 | Chợ dự án chế độ giảm khi CSDL / Redis của gợi ý sập (đã thử tắt `redis-reco`: 200, trước là 500) |
| B7 | `tests/ui/ra_soat_giao_dien.py` + mốc `tests/ui/moc.json`: có dấu hiệu mới thì exit 1 |
| B8 | `e2e_dlq_tung_case.py`: case 3/4 kiểm Chợ dự án 200 lúc sập; case 4 chạy lại mọi hàng lỗi của reco; case 5 tách 5a (sập ngắn → tự lành) và 5b (sập > 5 phút → kẹt); case 14 chờ bộ đếm; thêm case 15, 16, 17 (16/17 là lỗi đã biết, chờ B9) |
| B9 | `project.name_max_length` mặc định và trần 150 (API trả 400 nếu dài hơn; ô nhập fe-datn `maxLength=150`). Mời email chưa có tài khoản: tên người nhận để trống (email chỉ còn `<địa chỉ>`). `NoiDungVuaCotTests`: mọi mẫu thông báo vi / en với tham số dài nhất thực tế đều vừa cột (43 test). E2E case 16 / 17 viết lại: tên 151 → 400; tên 150 + email 111 ký tự → có thư, không vào DLQ |
| B10 | Bỏ giới hạn thời lượng. Pha 1 cắt + chữ chìm trong `clamp(3 × độ dài, 10 phút, 1 giờ)`; quá hạn giữ các mảnh đã đóng, pha 2 cắt phần còn lại `ultrafast` không chữ chìm, đánh số mảnh nối tiếp. Lỗi gửi người thuê bằng câu dễ hiểu. `test_han_cat.py` (5 test, có một test ffmpeg thật) |
| B11 | Gộp thẻ ở identity / project: một câu `UPDATE … CASE … array_remove / array_replace`. `e2e_gop_the.py`: 200.000 labeler giả, đo thời gian + bộ nhớ identity, kiểm từng trường hợp |
| B12 | `samples.ingest_attempts` / `ingest_next_at`; `Sample.ThuLaiNap` (30 giây × 2ⁿ, tối đa × 8, hết `dataset.ingest_retry_max` = 5 lượt mới báo lỗi); worker chỉ nhận mẫu tới hạn. Unit `SampleThuLaiNapTests` (5), e2e case 5c (tắt MinIO lúc nạp) |
| Thêm | Nạp mẫu lỗi vì kho file chập chờn: người thuê thấy câu dễ hiểu (“Hệ thống gặp sự cố khi xử lý file này — xoá mẫu rồi tải lại file.”), bản gốc chỉ ở log. Ghim `Microsoft.Bcl.Cryptography`, `Microsoft.AspNetCore.Mvc.NewtonsoftJson` 10.0.16 (NU1903 chặn build Docker) |

Kiểm: unit project 212, ledger 55, reco 29, seeding 15 — đều qua. Hồi quy `chay_hoi_quy.py`: mọi nhóm qua (sửa 1 test ví vì mô tả nay kèm tên dự án); DLQ / outbox trống, đối soát lành. `e2e_dlq_tung_case.py`: 54/54.

### Q13 — nạp mẫu khi kho file chập chờn — đã chốt: tự thử lại (B12)

Case 5a phát hiện: người thuê thêm video đúng lúc kho file (MinIO) gián đoạn vài giây → bước đọc file lỗi → mẫu **hỏng luôn**, không thử lại; người thuê phải xoá và tải lại. Đề xuất: lỗi hạ tầng (kho file / CSDL không trả lời) thì đưa mẫu về hàng chờ, thử lại giãn dần (vd 5 lần trong ~10 phút, cột đếm lần thử + thời điểm thử tiếp), hết lượt mới báo lỗi; lỗi do file (hỏng, sai loại, trùng) vẫn báo ngay như cũ.
