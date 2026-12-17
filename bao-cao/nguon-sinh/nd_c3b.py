# Chuong 3 phan B: thiet ke he thong (kien truc, lop thuc the va CSDL, lop thiet ke, tuan tu).

KHOI = [
    ("h2", "3.3. Thiết kế hệ thống"),
    ("h3", "3.3.1. Thiết kế kiến trúc tổng thể"),
    ("p", "Kiến trúc tổng thể của nền tảng được thể hiện ở {H:kien_truc}. Trình duyệt và ứng dụng Android chỉ giao tiếp với hệ "
          "thống qua API Gateway; phía sau là các dịch vụ nghiệp vụ, mỗi dịch vụ có kho dữ liệu riêng và trao đổi với nhau chủ yếu "
          "bằng sự kiện qua hàng đợi thông điệp."),
    ("img", "h3_7_kien_truc.png", 6.4, "kien_truc", "Kiến trúc tổng quan hệ thống"),
    ("p", "{H:kien_truc_chi_tiet} (trang sau) thể hiện chi tiết hơn: kho dữ liệu của từng dịch vụ, chiều trao đổi giữa các dịch vụ "
          "và các thành phần giám sát, log tập trung."),
    ("img_ngang", "h3_7b_kien_truc_chi_tiet.png", 8.9, "kien_truc_chi_tiet",
     "Sơ đồ chi tiết các dịch vụ, kho dữ liệu và giao thức giao tiếp"),
    ("lbi", "Các phương thức giao tiếp giữa các thành phần:"),
    ("lbi", "- Ứng dụng khách và API Gateway:"),
    ("b", "Trình duyệt và ứng dụng Android gửi mọi yêu cầu tới API Gateway bằng REST/JSON. Gateway kiểm tra đăng nhập, giới hạn tần "
          "suất (dùng Redis) rồi chuyển yêu cầu tới dịch vụ phụ trách."),
    ("b", "Thông báo thời gian thực đi qua kết nối WebSocket từ trình duyệt hoặc ứng dụng Android, qua gateway tới Notification service."),
    ("lbi", "- Identity Service:"),
    ("b", "Lưu tài khoản trong PostgreSQL riêng; báo các thay đổi của người dùng (đăng ký, khoá tài khoản, thu hồi phiên, xác minh "
          "danh tính) cho các dịch vụ khác qua RabbitMQ."),
    ("b", "Trả lời Project service qua gRPC khi cần tra cứu thông tin người gán nhãn."),
    ("lbi", "- Project Service:"),
    ("b", "Lưu dự án, dữ liệu mẫu và bài làm trong PostgreSQL riêng, tệp mẫu trong MinIO."),
    ("b", "Trao đổi với Ledger service qua RabbitMQ để giữ ký quỹ khi đăng dự án; gửi bài nộp và yêu cầu chấm sang Quality service "
          "qua RabbitMQ rồi nhận lại kết quả chấm; nhận nhãn của khách vượt link từ Gate service qua Kafka."),
    ("b", "Cung cấp dữ liệu chấm và số liệu thống kê cho Quality service, Ledger service, Admin service qua gRPC."),
    ("lbi", "- Ledger Service:"),
    ("b", "Lưu sổ cái trong PostgreSQL riêng và là nơi duy nhất ghi số dư. Nhận sự kiện từ Project, Quality, Payment qua RabbitMQ để "
          "giữ ký quỹ, trả thưởng, hoàn tiền; nhận lượt vượt link hợp lệ từ Gate service qua Kafka để trả tiền người tạo link; gửi "
          "lệnh rút tiền sang Payment service qua RabbitMQ."),
    ("lbi", "- Payment Service:"),
    ("b", "Giao tiếp với cổng thanh toán bên ngoài qua HTTP; báo kết quả nạp tiền, chi tiền rút cho Ledger service và Notification "
          "service qua RabbitMQ."),
    ("lbi", "- Quality Service:"),
    ("b", "Nhận bài nộp và yêu cầu chấm từ Project service qua RabbitMQ; đọc dữ liệu cần chấm từ Project service qua gRPC; gọi ML "
          "service để so nghĩa các câu trả lời mở; gửi kết quả chấm và thay đổi uy tín cho Project, Ledger, Notification qua RabbitMQ."),
    ("lbi", "- Gate Service:"),
    ("b", "Phục vụ khách vượt link chỉ bằng Redis và dữ liệu nạp sẵn trong bộ nhớ (đọc định kỳ dữ liệu của Project, Ledger, Link), "
          "nên chịu được lượng truy cập lớn mà không truy vấn cơ sở dữ liệu ở mỗi lượt."),
    ("b", "Mỗi lượt giải thành công được ghi vào Redis rồi chuyển sang Kafka: phần nhãn đi tới Project service, phần tiền đi tới "
          "Ledger service; lượt click được ghi vào ClickHouse để thống kê. ClickHouse gặp sự cố không ảnh hưởng tới phần nhãn và tiền."),
    ("lbi", "- Các dịch vụ còn lại:"),
    ("b", "Notification service nhận hầu hết sự kiện nghiệp vụ qua RabbitMQ để tạo thông báo và gửi email."),
    ("b", "Admin service nhận lịch sử request từ gateway và các dịch vụ qua Kafka rồi lưu vào ClickHouse; giữ cài đặt hệ thống cho các "
          "dịch vụ khác đọc; mỗi ngày hỏi Identity, Project, Ledger, Quality qua gRPC để tổng hợp số liệu thống kê."),
    ("b", "Reco service dựng chợ dự án và tìm kiếm từ dữ liệu dự án của Project service; Media service phát tệp mẫu từ MinIO; Link "
          "service quản lý link rút gọn và chiến dịch."),
    ("b", "Assistant service (trợ lý trò chuyện) gọi mô hình ngôn ngữ chạy riêng và lấy số liệu qua các API chỉ đọc của các dịch vụ "
          "khác bằng chính quyền của người hỏi, nên người dùng không xem được qua trợ lý điều gì mà giao diện không cho xem."),
    ("p", "Các luồng sự kiện chính giữa các dịch vụ được tổng hợp trong {B:bang_su_kien}."),
    ("tbl", "bang_su_kien", "Các luồng sự kiện chính giữa các dịch vụ", ["Sự kiện nghiệp vụ", "Dịch vụ gửi", "Dịch vụ nhận", "Kênh"], [
        ["Người thuê đăng dự án, xin giữ ký quỹ", "Project", "Ledger", "RabbitMQ"],
        ["Kết quả giữ ký quỹ (đủ tiền thì chờ duyệt, thiếu tiền thì về nháp)", "Ledger", "Project", "RabbitMQ"],
        ["Dự án được duyệt và bắt đầu chạy", "Project", "Ledger, Notification", "RabbitMQ"],
        ["Có bài nộp mới", "Project", "Quality", "RabbitMQ"],
        ["Dự án đóng thu bài, yêu cầu chấm", "Project", "Quality", "RabbitMQ"],
        ["Kết quả chấm từng bài, trả thưởng bài đạt", "Quality", "Project, Ledger, Notification", "RabbitMQ"],
        ["Dự án bị từ chối hoặc huỷ gửi duyệt, hoàn ký quỹ", "Project", "Ledger, Notification", "RabbitMQ"],
        ["Dự án kết thúc hoặc bị huỷ, hoàn ký quỹ còn dư", "Project", "Quality, Ledger, Notification", "RabbitMQ"],
        ["Nạp tiền thành công", "Payment", "Ledger, Notification", "RabbitMQ"],
        ["Yêu cầu rút tiền và kết quả chi tiền", "Ledger, Payment", "Payment, Ledger", "RabbitMQ"],
        ["Thu hồi mọi phiên đăng nhập của người dùng", "Identity", "API Gateway", "RabbitMQ"],
        ["Khách vượt link gán nhãn thành công (nhãn và tiền cho người tạo link)", "Gate", "Project, Ledger", "Kafka"],
        ["Lịch sử request", "API Gateway và các dịch vụ", "Admin", "Kafka"],
    ], [3900, 1900, 2500, 1300]),

    ("h3", "3.3.2. Thiết kế lớp thực thể và cơ sở dữ liệu cho từng dịch vụ"),
    ("p", "Mọi dịch vụ phát sự kiện đều có thêm hai bảng hạ tầng: outbox (sự kiện chờ gửi, ghi cùng giao dịch nghiệp vụ) và "
          "processed_events (mã sự kiện đã xử lý, chống xử lý trùng). Hai bảng này giống nhau ở mọi dịch vụ nên không lặp lại trong các "
          "biểu đồ dưới đây. Dịch vụ có việc chạy nền (Project, Quality) có thêm bảng jobs cùng một khuôn: mỗi dòng là một việc với loại "
          "việc, trạng thái (chờ, đang làm, xong, lỗi), số lần thử, hạn thử lại, đầu vào và kết quả dạng JSON; bộ chạy việc dùng chung "
          "nhận việc bằng SELECT … FOR UPDATE SKIP LOCKED, thử lại lỗi tạm thời với giãn cách tăng dần và lấy lại việc bị kẹt."),
    ("lbi", "a) Biểu đồ lớp thực thể và cơ sở dữ liệu của Identity service"),
    ("p", "Identity service quản lý tài khoản, xác thực và hồ sơ người dùng ⇒ xác định được các đối tượng cần quản lý:"),
    ("b", "Người dùng ⇒ lớp User: email, username, tên hiển thị, mật khẩu đã băm, danh sách vai trò, trạng thái, thời điểm xác thực email, "
          "thời điểm bị khoá, ảnh đại diện, sở thích (lĩnh vực, ngôn ngữ, loại dữ liệu)."),
    ("b", "Phiên đăng nhập ⇒ lớp PhienDangNhap: người dùng, băm của refresh token hiện tại, số lần xoay, hạn dùng, thời điểm thu hồi."),
    ("b", "Mã dùng một lần ⇒ lớp MaTaiKhoan: mục đích (xác thực email, đặt lại mật khẩu, thử thách hai lớp), băm của mã, số lần nhập sai, hạn dùng."),
    ("b", "Xác thực hai lớp ⇒ lớp HaiLop: khoá TOTP đã mã hoá, thời điểm bật, bước thời gian đã dùng gần nhất, mã dự phòng đã băm."),
    ("b", "Hồ sơ xác minh danh tính (căn cước công dân, dùng cho cả người thuê và người gán nhãn) ⇒ lớp XacMinhDanhTinh; cấp độ ⇒ lớp ThongKeLabeler; "
          "huy hiệu ⇒ lớp UserBadge; mốc thu hồi phiên ⇒ lớp MocThuHoiPhien."),
    ("li", "Quan hệ giữa các lớp thực thể:"),
    ("b", "Một người dùng có nhiều phiên đăng nhập và nhiều mã dùng một lần ⇒ User – PhienDangNhap 1-n, User – MaTaiKhoan 1-n."),
    ("b", "Một người dùng có tối đa một cấu hình hai lớp, một hồ sơ xác minh danh tính, một bản ghi cấp độ, một mốc thu hồi ⇒ quan hệ 1-0..1."),
    ("b", "Một người dùng có nhiều huy hiệu ⇒ User – UserBadge 1-n."),
    ("img", "h3_8_lop_identity.png", 6.0, "lop_identity", "Biểu đồ lớp thực thể cho Identity service"),
    ("img", "h3_9_csdl_identity.png", 6.2, "csdl_identity", "Biểu đồ cơ sở dữ liệu cho Identity service"),

    ("lbi", "b) Biểu đồ lớp thực thể và cơ sở dữ liệu của Project service"),
    ("p", "Project service quản lý vòng đời dự án, dữ liệu mẫu, thành viên và toàn bộ phần làm bài, nhãn – vì bài làm và nhãn có cùng "
          "vòng đời với dự án nên nằm chung một cơ sở dữ liệu. Các đối tượng cần quản lý:"),
    ("b", "Dự án ⇒ lớp LabelingProject (aggregate root): chủ dự án, tên, mô tả, loại dữ liệu, trạng thái, chế độ hiển thị, tập nhãn, số "
          "suất, thưởng mỗi suất, phần trăm phí, ngưỡng đạt, hạn chót, điều kiện tham gia, kênh phân phối, cấu hình bảo vệ dữ liệu."),
    ("b", "Tập nhãn ⇒ đối tượng giá trị LabelSchema: loại dữ liệu, độ dài đoạn cắt (âm thanh, video), danh sách công cụ."),
    ("b", "Mẫu dữ liệu ⇒ lớp Sample: khoá file trên MinIO hoặc nội dung JSON, dấu vân tay SHA-256, metadata (kích thước ảnh, thời lượng, "
          "độ dài văn bản), trạng thái nạp, câu hỏi riêng; câu hỏi vàng ⇒ lớp GoldItem: mẫu, mục đích (kiểm tra hay bài test), đáp án."),
    ("b", "Thành viên, lời mời, mã mời, đơn xin tham gia, lượt kiểm tra đầu vào ⇒ các lớp ProjectMember, "
          "ProjectInvitation, InviteCode, JoinRequest, EntranceAttempt; việc chạy nền (giải nén ZIP ảnh, tạo file kết quả) ⇒ lớp "
          "BackgroundJob dùng chung: loại việc, khoá chống trùng, trạng thái, số lần thử, đầu vào và kết quả dạng JSON."),
    ("b", "Đợt thu bài ⇒ lớp CollectionRound; bài làm ⇒ lớp Attempt: người làm, trạng thái, hạn làm, thứ tự câu đã trộn, kết quả câu vàng, "
          "kết quả chấm (số câu so được, số câu giống, tỉ lệ, đạt, được thưởng)."),
    ("b", "Nhãn ⇒ lớp LabelAnnotation: bài làm, mẫu, người làm, nguồn (chuyên nghiệp, cổng link), nội dung nhãn; kết quả gộp ⇒ "
          "SampleResult; kết quả do người thuê sửa ⇒ SampleOverride; báo lỗi mẫu ⇒ SampleReport."),
    ("li", "Quan hệ giữa các lớp thực thể:"),
    ("b", "Một dự án có nhiều mẫu, nhiều câu vàng, nhiều thành viên, nhiều bài làm ⇒ LabelingProject – Sample 1-n, LabelingProject – GoldItem 1-n, "
          "LabelingProject – ProjectMember 1-n, LabelingProject – Attempt 1-n; một mẫu có tối đa một câu vàng."),
    ("b", "Một dự án có tối đa một đợt thu bài đang mở ⇒ LabelingProject – CollectionRound 1-0..1."),
    ("b", "Một bài làm có nhiều nhãn, một mẫu có nhiều nhãn của nhiều người ⇒ Attempt – LabelAnnotation 1-n, Sample – LabelAnnotation 1-n."),
    ("img", "h3_10_lop_project_du_an.png", 6.0, "lop_project_du_an", "Biểu đồ lớp thực thể cho Project service – phần dự án và dữ liệu"),
    ("img", "h3_11_lop_project_lam_bai.png", 5.6, "lop_project_lam_bai", "Biểu đồ lớp thực thể cho Project service – phần làm bài và nhãn"),
    ("img", "h3_12_csdl_project.png", 5.2, "csdl_project", "Biểu đồ cơ sở dữ liệu cho Project service – dự án, dữ liệu và bài làm"),
    ("p", "Các bảng còn lại của project_db nằm ở {H:csdl_project_tv}; mọi bảng đều có cột project_id trỏ về projects. Thành viên và lời mời: "
          "invite_codes (mã mời có số lần dùng và hạn), join_requests (đơn xin tham gia, kèm điểm bài kiểm tra đầu vào), project_invitations "
          "(lời mời theo tài khoản hoặc email), project_consents (lúc nào người làm ký NDA hoặc chấp nhận cảnh báo nội dung). Đánh giá giữa "
          "hai bên: labeler_ratings (người thuê chấm sao người làm) và owner_labeler_lists (danh sách ưu tiên / chặn của người thuê, áp cho "
          "mọi dự án của họ). Kết quả: sample_overrides (kết quả do người thuê sửa của từng câu) và sample_reports (báo lỗi câu). "
          "ingest_duplicate_counters ở {H:csdl_project} đếm số file trùng đã bỏ khi nạp dữ liệu."),
    ("img", "h3_12b_csdl_project_thanh_vien.png", 5.2, "csdl_project_tv", "Biểu đồ cơ sở dữ liệu cho Project service – thành viên, đánh giá và hiệu chỉnh kết quả"),
    ("p", "Trạng thái của dự án đi theo một máy trạng thái khai báo trong lớp LabelingProject {B:bang_trang_thai}; mọi lần chuyển trạng "
          "thái dùng khoá lạc quan để hai thao tác đồng thời không ghi đè nhau. Bảng samples và annotations được phân vùng HASH theo "
          "mã dự án thành 64 phần vì đây là hai bảng lớn nhất của hệ thống."),
    ("tbl", "bang_trang_thai", "Các trạng thái trong vòng đời dự án", ["Trạng thái", "Ý nghĩa", "Chuyển tiếp"], [
        ["Draft (Nháp)", "Đang cấu hình", "Đăng dự án → PendingEscrow"],
        ["PendingEscrow", "Chờ sổ cái giữ ký quỹ", "Đủ tiền → PendingApproval; thiếu tiền → Draft"],
        ["PendingApproval", "Chờ quản trị viên duyệt", "Duyệt → Running; từ chối hoặc quá 72 giờ → Cancelled"],
        ["Running", "Đang nhận bài", "Tạm dừng → Paused; hết hạn hoặc kết thúc sớm → Grading"],
        ["Paused", "Tạm dừng nhận bài", "Chạy tiếp → Running; huỷ (khi chưa có bài nộp) → Cancelled"],
        ["Grading", "Đã đóng thu bài, đang chấm", "Có kết quả chấm → Completed"],
        ["Completed / Cancelled", "Đã kết thúc", "Sổ cái hoàn phần ký quỹ còn dư"],
    ], [2100, 3300, 4200]),

    ("lbi", "c) Biểu đồ lớp thực thể và cơ sở dữ liệu của Ledger service"),
    ("p", "Ledger service là dịch vụ duy nhất ghi số dư, quản lý tiền theo phương pháp ghi kép. Các đối tượng cần quản lý:"),
    ("b", "Tài khoản ⇒ lớp Account: mã tài khoản (ví dụ business:{id}:available, escrow:project:{id}, labeler:{id}:available, platform:fee) và số dư."),
    ("b", "Lần chuyển tiền ⇒ lớp Transfer: số thứ tự ghi sổ, loại, mã tham chiếu sự việc gốc, tài khoản nguồn, tài khoản đích và số tiền "
          "luôn dương. Các lần chuyển của cùng một sự việc (ví dụ thưởng một bài: ký quỹ sang ví người gán nhãn và ký quỹ sang phí nền "
          "tảng) chung loại và mã tham chiếu, được gói trong lớp Posting để ghi cùng lúc."),
    ("b", "Ký quỹ dự án ⇒ lớp ProjectEscrow, mỗi lần gửi duyệt một két (khoá dự án + lần gửi): số suất, thưởng mỗi suất, phí, số tiền đã giữ, "
          "ngân sách cổng link, trạng thái (đang giữ, đã hoàn khi về Nháp, đang đóng, đã đóng); khoản thu đã vào ví (thưởng bài đạt, doanh thu cổng link, hoa hồng) ⇒ lớp Earning; lệnh rút tiền ⇒ lớp Withdrawal; lượt click cổng link ⇒ GateClick; tổng chi tiêu theo (người thuê, ngày, dự án) ⇒ BusinessSpendingDaily."),
    ("li", "Quan hệ giữa các lớp thực thể:"),
    ("b", "Mỗi lần chuyển đi từ một tài khoản tới một tài khoản ⇒ Account – Transfer 1-n (theo nguồn và theo đích); "
          "một sự việc gồm một hoặc vài lần chuyển ⇒ Posting – Transfer 1-n."),
    ("b", "Một ký quỹ dự án sinh nhiều khoản thu cho người gán nhãn (thưởng làm bài và doanh thu link) ⇒ ProjectEscrow – Earning 1-n."),
    ("img", "h3_13_lop_ledger.png", 5.0, "lop_ledger", "Biểu đồ lớp thực thể cho Ledger service"),
    ("img", "h3_14_csdl_ledger.png", 6.0, "csdl_ledger", "Biểu đồ cơ sở dữ liệu cho Ledger service"),
    ("p", "Sổ cái gồm hai bảng: transfers là lịch sử, mỗi hàng một lần chuyển tiền; accounts là số dư hiện tại, bằng tổng chuyển vào trừ "
          "tổng chuyển ra và được cập nhật trong cùng giao dịch. Ràng buộc CHECK buộc số tiền dương và tài khoản nguồn khác tài khoản đích, "
          "nên mỗi hàng tự cân bằng; trigger chặn mọi lệnh UPDATE, DELETE trên transfers. Mỗi lần ghi chỉ khoá đúng các dòng tài khoản nó "
          "chạm tới (SELECT … FOR UPDATE, theo thứ tự mã tài khoản để không vòng chờ) và trừ tiền bằng câu lệnh có điều kiện số dư không âm, "
          "nhờ đó không thể chi vượt số dư khi nhiều sự kiện tới đồng thời, còn các giao dịch không chung tài khoản chạy song song. Để đối soát mà không đè lên cơ sở dữ liệu chính, ledger giữ trong ClickHouse một bản sao của transfers, số dư cuối ngày của từng tài khoản (so_du_ngay) và kết quả từng lần đối soát (doi_soat); pg_bien_dong và pg_so_du là bảng tạm (giữ 3 ngày) chứa số liệu lấy từ PostgreSQL để so với bản sao. Bảng gate_clicks theo dõi từng lượt vượt link đã nhận và đã chi trả cho người tạo link. Lệnh rút đã duyệt mà quá hạn chưa chuyển được đánh dấu một lần trong cột payout_overdue_notified_at của withdrawals (cùng giao dịch với sự kiện báo quản trị viên); bảng reconciliation_alerts (khoá \"ngày:loại lỗi\") lưu lần báo cuối của từng lỗi đối soát để mỗi lỗi chỉ nhắc đội kỹ thuật tối đa một lần mỗi 24 giờ."),

    ("lbi", "d) Cơ sở dữ liệu của Payment service và Quality service"),
    ("p", "Payment service lưu lệnh nạp tiền (payment_intents) và lệnh chi tiền ra ngân hàng (payouts); lệnh chi chạy ba pha: ghi ý định, "
          "commit, gọi cổng thanh toán, rồi ghi kết quả trong giao dịch mới để không bao giờ gọi ra ngoài khi đang giữ giao dịch; bảng gateway_reconciliations "
          "lưu kết quả đối chiếu mỗi ngày với từng cổng thanh toán (số giao dịch và tổng tiền hai bên, số khoản lệch) {H:csdl_payment}."),
    ("img", "h3_15_csdl_payment.png", 4.6, "csdl_payment", "Biểu đồ cơ sở dữ liệu cho Payment service"),
    ("p", "Quality service không giữ bản sao dữ liệu của project-svc; nó chỉ lưu kết quả tự tính và hàng chờ công việc của mình {H:csdl_quality}: "
          "project_gradings theo dõi chuỗi chấm – uy tín của từng dự án; sample_majorities lưu kết quả đa số của từng câu; "
          "reputations lưu điểm uy tín, cập nhật sau mỗi bài theo điểm mới = (1 − α) × điểm cũ + α × điểm bài (cột score giữ số "
          "thực, cột reputation là số làm tròn công bố); fraud_cases lưu hồ sơ nghi gian lận; jobs (loại review) và review_results là việc nền "
          "và kết quả tạm của chức năng xem lại bài theo từng câu: lần đầu có người mở thì tính lại cho cả dự án với tham số lúc chấm "
          "(project_gradings.params), giữ trong vài giờ rồi xoá; pending_attempts là hàng chờ bài vừa nộp (xét gian lận, nhúng câu trả lời mở), freetext_vectors lưu vector nhúng của câu trả lời mở; project_archives và project_reports đánh dấu dự án đã đóng và giữ bản chụp báo cáo tóm tắt để dọn dữ liệu trung gian."),
    ("img", "h3_16_csdl_quality.png", 6.0, "csdl_quality", "Biểu đồ cơ sở dữ liệu cho Quality service"),

    ("lbi", "e) Cơ sở dữ liệu của Link service, Gate service, Notification service và Admin service"),
    ("p", "Link service lưu link rút gọn, chiến dịch, tên miền cấm, khoá API (api_keys), mã giới thiệu (referral_codes) và quan hệ giới thiệu trong PostgreSQL; "
          "Gate service lưu lượt click trong ClickHouse; Redis của gate (bật ghi nhật ký AOF mỗi giây) giữ phiên vượt link, token "
          "dùng một lần, chống trùng IP, số nhãn của mỗi mẫu, tổng tiền đã phát của mỗi dự án và stream sự kiện; PostgreSQL của gate "
          "chỉ còn bảng outbox dành cho cảnh báo kỹ thuật (ops.technical_alert) và bảng processed_events – gate.solved, click.validated "
          "đi thẳng từ Redis Stream sang Kafka, không qua outbox {H:csdl_link_gate}. Notification "
          "service lưu thông báo (thông báo toàn hệ thống chỉ là một dòng cho cả nhóm người nhận), mốc đã đọc thông báo toàn hệ thống "
          "của từng người, tuỳ chọn email, ngôn ngữ nhận thông báo và email giao dịch; Admin service lưu cài đặt và lịch sử thay đổi, "
          "mẫu bài toán, danh mục thẻ (tags) và thông báo toàn hệ thống đã gửi (announcements) trong PostgreSQL, còn lịch sử request và thống kê ngày nằm ở ClickHouse, chỉ được thêm "
          "{H:csdl_notification_admin}."),
    ("img", "h3_17_csdl_link_gate.png", 6.2, "csdl_link_gate", "Biểu đồ cơ sở dữ liệu cho Link service và Gate service"),
    ("img", "h3_18_csdl_notification_admin.png", 6.2, "csdl_notification_admin", "Biểu đồ cơ sở dữ liệu cho Notification service và Admin service"),
    ("p", "Reco service giữ trong PostgreSQL hồ sơ sở thích một dòng mỗi người (labeler_profile), từ điển thẻ (tag_dictionary) để đánh chỉ số thẻ trong hồ sơ, "
          "danh sách dự án đã ẩn và đã thích (hidden_projects, liked_projects) và bản ghi các phiên bản mô hình học máy đang dùng (model_versions); "
          "ClickHouse giữ nhật ký hành vi (reco_events), các thẻ đã trả kèm vector đặc trưng làm dữ liệu học (feed_served) và bảng đếm theo ngày "
          "(reco_daily) phục vụ thử nghiệm A/B. ML service chỉ có một bảng embedding_cache, bộ đệm vector nhúng câu theo nguyên văn {H:csdl_reco_ml}."),
    ("img", "h3_18b_csdl_reco_ml.png", 6.2, "csdl_reco_ml", "Biểu đồ cơ sở dữ liệu cho Reco service và ML service"),
    ("p", "Assistant service có hai bảng PostgreSQL. Bảng conversations giữ mỗi cuộc trò chuyện một dòng: chủ cuộc (user_id), vai lúc tạo, "
          "tiêu đề, thời điểm tin cuối, số thứ tự tin cuối (last_seq), hạn giữ lượt (busy_until) và ba cột chống gửi trùng "
          "(last_client_message_id, last_question_seq, last_reply_seq). Bảng messages giữ từng tin (người gửi, nội dung, trang đang "
          "đứng, các thẻ hành động dạng jsonb, tên công cụ đã gọi) và được **chia phân vùng theo ngày** của created_at, khoá chính "
          "(id, created_at), không có khoá ngoại. Nhờ đó việc xoá lịch sử quá hạn giữ (mặc định 30 ngày) chỉ là bỏ cả phân vùng cũ, "
          "không phải xoá từng dòng; một tiến trình nền tạo trước phân vùng cho ba ngày tới và bỏ phân vùng quá hạn."),

    ("h3", "3.3.3. Biểu đồ lớp thiết kế của một số chức năng"),
    ("lbi", "a) Chức năng Đăng nhập"),
    ("d", "Biểu đồ lớp thiết kế của khối client và API Gateway {H:tk_dang_nhap_client}:"),
    ("b", "Giao diện chính có lớp LoginPage; lớp ngữ cảnh AuthProvider giữ trạng thái đăng nhập và cung cấp các hàm login, verifyTwoFactor, logout."),
    ("b", "Lớp ApiClient (lib/api.ts) gửi yêu cầu, tự làm mới token khi gặp lỗi 401; lớp TokenStore (lib/tokens.ts) lưu cặp token trong "
          "localStorage và đồng bộ giữa các tab qua BroadcastChannel."),
    ("b", "Khối API Gateway gồm chuỗi middleware CorrelationIdMiddleware, GioiHanTanSuat, ThuHoiPhienMiddleware (tra ThuHoiPhienStore) và bộ định tuyến Ocelot."),
    ("img", "h3_19_tk_dang_nhap_client.png", 4.4, "tk_dang_nhap_client", "Biểu đồ lớp thiết kế của client và API Gateway chức năng Đăng nhập"),
    ("p", "Trên ứng dụng Android, các lớp tương ứng gồm: LogInFragment (màn hình đăng nhập) và LogInViewModel (trạng thái của màn "
          "hình); AuthRepository gọi API qua AuthApi (khai báo bằng Retrofit); TokenStore lưu cặp token đã được mã hoá bằng khoá trong "
          "Android Keystore; TokenAuthenticator của OkHttp tự làm mới token khi nhận lỗi 401. Phía API Gateway và Identity service giữ "
          "nguyên như với giao diện web."),
    ("d", "Biểu đồ lớp thiết kế của khối Identity service {H:tk_dang_nhap_identity}:"),
    ("b", "Tầng controller gồm lớp AuthController; tầng helper gồm AuthRequestValidator kiểm tra hình dạng dữ liệu vào."),
    ("b", "Tầng service gồm AuthService (nghiệp vụ đăng nhập, làm mới, đăng xuất), MatKhauService (băm và so khớp mật khẩu), TokenIssuer "
          "(phát access token, refresh token) dùng SigningKeyProvider giữ khoá RSA, MaTaiKhoanService (phát mã thử thách hai lớp)."),
    ("b", "Tầng persistence gồm IdentityDbContext quản lý các thực thể User, PhienDangNhap, HaiLop; tầng dto gồm LoginRequest, TokenResponse."),
    ("img", "h3_20_tk_dang_nhap_identity.png", 6.5, "tk_dang_nhap_identity", "Biểu đồ lớp thiết kế Identity service chức năng Đăng nhập"),

    ("lbi", "b) Chức năng Tạo và đăng dự án"),
    ("d", "Biểu đồ lớp thiết kế của khối client {H:tk_du_an_client}:"),
    ("b", "Giao diện chính có các lớp NewProjectPage (tạo dự án) và ProjectDetailPage (chi tiết dự án gồm nhiều tab)."),
    ("b", "Các lớp là component của trang chi tiết: ConfigTab (cấu hình thưởng, điều kiện, kênh), SchemaEditor (soạn tập nhãn), DataTab "
          "(nạp dữ liệu), GoldTab (câu vàng), PublishChecklist (kiểm tra sẵn sàng và đăng dự án)."),
    ("b", "Hook useProject đọc và cập nhật dự án theo từng nhóm cấu hình; lớp ApiClient gửi yêu cầu tới gateway."),
    ("img", "h3_22_tk_du_an_client.png", 3.6, "tk_du_an_client", "Biểu đồ lớp thiết kế của client chức năng Tạo và đăng dự án"),
    ("d", "Biểu đồ lớp thiết kế của khối Project service và Ledger service {H:tk_du_an_server}:"),
    ("b", "Tầng controller gồm ProjectsController (tạo, cập nhật, kiểm tra sẵn sàng, đăng), MauController (xin link tải lên, thêm mẫu, nạp ZIP), "
          "AdminProjectsController (duyệt, từ chối)."),
    ("b", "Tầng service gồm ProjectService, ProjectAccessService (kiểm quyền chủ dự án), SampleIngestor (đọc file đã tải lên thành mẫu); tầng "
          "domain gồm aggregate LabelingProject giữ toàn bộ luật nghiệp vụ và máy trạng thái."),
    ("b", "ProjectEventPublisher ghi sự kiện vào outbox; EscrowReservedProcessor nhận kết quả ký quỹ từ sổ cái."),
    ("b", "Ở ledger-svc: ProjectPublishRequestedProcessor nhận yêu cầu ký quỹ, MoneyFlowService thực hiện nghiệp vụ tiền qua LedgerWriter "
          "(khoá tài khoản, đọc số dư, ghi các lần chuyển) với các lần chuyển dựng sẵn trong Postings, tạo aggregate ProjectEscrow."),
    ("img", "h3_23_tk_du_an_server.png", 6.2, "tk_du_an_server", "Biểu đồ lớp thiết kế Project service và Ledger service chức năng Tạo và đăng dự án"),

    ("lbi", "c) Chức năng Làm bài gán nhãn"),
    ("d", "Biểu đồ lớp thiết kế của khối client {H:tk_lam_bai_client}:"),
    ("b", "Giao diện chính có các lớp MarketplacePage (chợ dự án), LabelerProjectPage (chi tiết dự án phía người gán nhãn), ExamPage (trang làm bài)."),
    ("b", "Lớp Workspace là khung làm việc dựng theo tập nhãn, ghép các component công cụ: ImageCanvas (vẽ khung, đa giác, điểm mốc), "
          "ClassificationPanel, TextSpanView (bôi đen thực thể), MediaView (phát âm thanh, video), PairwisePanel (so sánh cặp)."),
    ("b", "Lớp AttemptDraft (lib/attempt-draft.ts) lưu nháp từng câu trong localStorage; ApiClient gửi yêu cầu bắt đầu và nộp bài."),
    ("img", "h3_25_tk_lam_bai_client.png", 4.4, "tk_lam_bai_client", "Biểu đồ lớp thiết kế của client chức năng Làm bài gán nhãn"),
    ("p", "Trên ứng dụng Android, mỗi loại dữ liệu có một màn hình gán nhãn riêng (ảnh, văn bản, âm thanh và video, so sánh cặp câu "
          "trả lời, danh sách), cùng kế thừa một lớp ViewModel cơ sở giữ câu đang làm. AttemptRepository gọi API bắt đầu và nộp bài; "
          "AnswerDraftStore lưu nháp từng câu thành tệp trong bộ nhớ riêng của ứng dụng (thay cho localStorage trên trình duyệt); khi "
          "nộp bài lúc mất mạng, bài làm được đưa vào hàng đợi và SubmitOutboxWorker (WorkManager) gửi lại khi có mạng. Trình tự gọi "
          "API giống như trên giao diện web."),
    ("d", "Biểu đồ lớp thiết kế của khối Project service {H:tk_lam_bai_server}:"),
    ("b", "Tầng controller gồm TasksController; tầng service gồm LamBaiService (bắt đầu, lấy, nộp, bỏ bài) và LamBaiQueries (các câu khoá "
          "dòng FOR UPDATE theo thứ tự cố định đợt thu bài → bài làm)."),
    ("b", "IdentityDataClient gọi gRPC tới identity-svc để kiểm tra người làm có bị khoá, đủ cấp độ và uy tín."),
    ("b", "Tầng domain gồm Attempt, CollectionRound, LabelAnnotation; thư viện dùng chung Crowd.Labeling cung cấp LabelSchema và "
          "LabelPayload để kiểm tra từng câu trả lời theo tập nhãn và chấm câu vàng."),
    ("img", "h3_26_tk_lam_bai_server.png", 6.3, "tk_lam_bai_server", "Biểu đồ lớp thiết kế Project service chức năng Làm bài gán nhãn"),

    ("lbi", "d) Chức năng Chấm điểm và trả thưởng"),
    ("p", "Chức năng này chạy hoàn toàn bằng sự kiện giữa ba dịch vụ {H:tk_cham_diem}. Ở project-svc, ProjectService (người thuê kết "
          "thúc sớm) hoặc BaiLamWorker (dự án hết hạn chót) gọi ThuBaiService để đóng thu bài; QualityDataService cung cấp dữ liệu chấm qua "
          "gRPC. Ở quality-svc, mô-đun processors nhận sự kiện, project_client đọc dữ liệu, cham và consensus thực hiện thuật toán chấm. "
          "Ở ledger-svc, ProjectGradedProcessor và MoneyFlowService trả thưởng thẳng vào ví khả dụng và ghi khoản thu Earning; ProjectGradedProcessor của "
          "project-svc ghi kết quả vào từng bài."),
    ("img", "h3_28_tk_cham_diem.png", 6.3, "tk_cham_diem", "Biểu đồ lớp thiết kế chức năng Chấm điểm và trả thưởng"),

    ("h3", "3.3.4. Biểu đồ tuần tự một số chức năng"),
    ("lbi", "a) Chức năng Đăng nhập"),
    ("li", "Kịch bản:"),
    ("n", [
        "Người dùng nhập email (hoặc username) và mật khẩu tại trang đăng nhập rồi bấm Đăng nhập.",
        "Client gửi yêu cầu POST /auth/login tới API Gateway.",
        "Gateway gắn correlation ID và kiểm tra hạn mức yêu cầu xác thực theo địa chỉ IP.",
        "Gateway chuyển tiếp yêu cầu tới identity-svc (đường dẫn /auth/* không yêu cầu token).",
        "AuthController gọi AuthRequestValidator kiểm tra hình dạng dữ liệu vào.",
        "AuthController gọi AuthService.DangNhapAsync.",
        "AuthService tìm người dùng theo email hoặc username trong IdentityDbContext.",
        "IdentityDbContext trả về người dùng.",
        "AuthService gọi MatKhauService so khớp mật khẩu (nếu không tìm thấy người dùng vẫn chạy một lần băm giả để thời gian phản hồi như nhau).",
        "MatKhauService trả kết quả so khớp.",
        "Nếu sai thông tin, AuthService trả kết quả SaiThongTin.",
        "AuthController trả 401 với một thông báo chung cho mọi trường hợp sai, tránh lộ email nào đã đăng ký.",
        "Nếu tài khoản bật xác thực hai lớp, AuthService trả kết quả cần mã hai lớp kèm mã thử thách.",
        "AuthController trả 200 kèm challengeToken; client hiển thị ô nhập mã TOTP và gọi tiếp POST /auth/2fa/verify.",
        "Nếu hợp lệ, AuthService gọi TokenIssuer tạo refresh token mới gắn mã phiên.",
        "AuthService thêm bản ghi PhienDangNhap chỉ lưu băm SHA-256 của refresh token.",
        "AuthService gọi TokenIssuer tạo access token chứa các claim (mã người dùng, vai trò, đã xác thực email, đã xác minh danh tính, cấp độ).",
        "TokenIssuer trả access token ký RS256 bằng khoá riêng.",
        "AuthService lưu thay đổi xuống cơ sở dữ liệu.",
        "AuthService trả TokenResponse cho AuthController.",
        "AuthController trả 200 kèm access token, refresh token và thời hạn.",
        "Client lưu cặp token vào localStorage và báo cho các tab khác.",
        "Client gọi GET /me kèm Bearer token để lấy hồ sơ.",
        "Gateway kiểm tra token rồi trả về hồ sơ người dùng.",
        "Client chuyển người dùng tới trang tổng quan theo vai trò.",
    ]),
    ("img", "h3_21_tt_dang_nhap.png", 6.5, "tt_dang_nhap", "Biểu đồ tuần tự chức năng Đăng nhập"),

    ("lbi", "b) Chức năng Tạo và đăng dự án"),
    ("li", "Kịch bản (sau khi người thuê đã tạo dự án, cấu hình tập nhãn, nạp dữ liệu mẫu và cấu hình thưởng):"),
    ("n", [
        "Người thuê bấm \"Đăng dự án\" trên bảng kiểm tra sẵn sàng.",
        "Client gửi GET /projects/{id}/readiness tới gateway.",
        "Gateway (đã kiểm tra JWT) chuyển tiếp tới ProjectsController.SanSang.",
        "ProjectsController gọi ProjectService.KiemTraSanSangAsync.",
        "ProjectService trả về ready = true cùng danh sách điều kiện đã đạt (có mẫu sẵn sàng, mọi công cụ có câu hỏi, cấu hình giá hợp lệ...).",
        "Client gửi POST /projects/{id}/publish.",
        "Gateway chuyển tiếp tới ProjectsController.Publish.",
        "ProjectsController gọi ProjectService.YeuCauPublishAsync.",
        "ProjectService kiểm tra người gọi là chủ dự án, đã được xác minh danh tính và đã xác thực email (đọc từ claim của token).",
        "ProjectService gọi LabelingProject.YeuCauPublish với số câu, phần trăm phí hiện hành.",
        "LabelingProject kiểm tra luật nghiệp vụ và chuyển trạng thái Nháp → Chờ ký quỹ.",
        "ProjectService ghi sự kiện project.publish_requested (kèm số tiền ký quỹ = số suất × (thưởng + phí)) vào outbox.",
        "ProjectService lưu dự án và dòng outbox trong cùng một giao dịch.",
        "Cơ sở dữ liệu xác nhận đã lưu.",
        "ProjectService trả thông tin dự án cho controller.",
        "Controller trả 200 với trạng thái \"Chờ ký quỹ\".",
        "Client hiển thị trạng thái mới cho người thuê.",
    ]),
    ("img", "h3_24_tt_du_an.png", 6.5, "tt_du_an", "Biểu đồ tuần tự chức năng Đăng dự án"),
    ("li", "Kịch bản saga ký quỹ và duyệt dự án:"),
    ("n", [
        "OutboxPublisher của project-svc gửi sự kiện project.publish_requested lên RabbitMQ.",
        "ledger-svc nhận sự kiện, MoneyFlowService.DatKyQuyAsync được gọi.",
        "MoneyFlowService khoá dòng tài khoản ví của người thuê (SELECT … FOR UPDATE) để không giao dịch nào chen giữa đọc và ghi số dư.",
        "MoneyFlowService đọc số dư khả dụng của người thuê.",
        "Nếu đủ tiền: ghi một lần chuyển số tiền ký quỹ từ business:{id}:available sang escrow:project:{id}.",
        "Tạo bản ghi ProjectEscrow và ghi sự kiện escrow.reserved vào outbox trong cùng giao dịch.",
        "Sự kiện escrow.reserved được gửi lên RabbitMQ.",
        "EscrowReservedProcessor của project-svc nhận sự kiện.",
        "Processor gọi LabelingProject.XacNhanDaKyQuy.",
        "Dự án chuyển sang Chờ duyệt.",
        "Quản trị viên xem dự án và gửi POST /projects/{id}/approve; ProjectService.DuyetAsync gọi LabelingProject.Duyet.",
        "Dự án chuyển sang Đang chạy và mở đợt thu bài trong cùng giao dịch.",
        "project-svc phát project.published để ledger chốt điều khoản thưởng và notification báo cho người thuê.",
        "Nếu thiếu tiền: MoneyFlowService ghi sự kiện escrow.rejected kèm lý do vào outbox.",
        "Sự kiện escrow.rejected được gửi lên RabbitMQ.",
        "project-svc nhận sự kiện và đưa dự án về Nháp kèm lý do (bước bù trừ của saga); người thuê được thông báo nạp thêm tiền.",
    ]),
    ("img", "h3_24b_tt_ky_quy.png", 6.5, "tt_ky_quy", "Biểu đồ tuần tự saga ký quỹ và duyệt dự án"),

    ("lbi", "c) Chức năng Làm bài gán nhãn"),
    ("li", "Kịch bản:"),
    ("n", [
        "Người gán nhãn bấm \"Bắt đầu làm bài\" trên trang dự án đã tham gia.",
        "Client gửi POST /tasks/projects/{p}/attempt.",
        "TasksController gọi LamBaiService.BatDauAsync.",
        "LamBaiService hỏi identity-svc qua gRPC để kiểm tra người làm không bị khoá, đủ cấp độ, uy tín, xác minh theo điều kiện dự án.",
        "LamBaiService khoá đợt thu bài, kiểm tra dự án còn nhận bài rồi gọi Attempt.BatDau với danh sách câu thật trộn lẫn câu vàng, hạn làm bài 48 giờ.",
        "LamBaiService lưu bài làm.",
        "Client nhận danh sách câu hỏi, tập nhãn và đường dẫn xem file có hạn.",
        "Người gán nhãn gán nhãn từng câu bằng công cụ tương ứng.",
        "Client lưu nháp câu vừa sửa vào localStorage (không gọi API).",
        "Người gán nhãn bấm \"Nộp bài\".",
        "Client đọc toàn bộ nháp của bài.",
        "Client gửi POST /tasks/attempts/{a}/submit với mọi câu trả lời.",
        "TasksController gọi LamBaiService.NopAsync.",
        "LamBaiService mở giao dịch, khoá đợt thu bài rồi khoá bài làm theo thứ tự cố định để tránh deadlock.",
        "Mỗi câu trả lời được kiểm tra bằng LabelPayload.Tao theo tập nhãn và metadata của mẫu (lớp hợp lệ, toạ độ trong ảnh, đoạn văn bản trong độ dài...).",
        "Câu vàng được chấm ngay bằng KhopDapAn; chỉ số câu đúng / tổng được lưu, không lộ câu nào là câu vàng.",
        "Câu thật được ghi thành các bản ghi LabelAnnotation.",
        "Attempt.Nop chuyển bài sang Đã nộp (khoá lạc quan chống nộp hai lần).",
        "Sự kiện attempt.submitted được ghi vào outbox, giao dịch được commit.",
        "Client nhận phản hồi 200.",
        "Client xoá nháp của bài.",
        "Client thông báo đã nộp bài; quality-svc sẽ nhận attempt.submitted để xét gian lận.",
    ]),
    ("img", "h3_27_tt_lam_bai.png", 6.0, "tt_lam_bai", "Biểu đồ tuần tự chức năng Làm bài gán nhãn"),

    ("lbi", "d) Chức năng Chấm điểm và trả thưởng"),
    ("li", "Kịch bản:"),
    ("n", [
        "Người thuê bấm \"Kết thúc sớm\" (POST /projects/{id}/finish) hoặc BaiLamWorker phát hiện dự án đã quá hạn chót.",
        "ThuBaiService khoá đợt thu bài và đóng thu bài; dự án chuyển sang Đang chấm.",
        "Các bài đang làm dở chuyển sang Hết hạn.",
        "Sự kiện project.collection_finished (danh sách bài cần chấm, câu bị loại) được ghi outbox và gửi lên RabbitMQ.",
        "quality-svc nhận sự kiện, ghi yêu cầu chấm vào project_gradings.",
        "quality-svc giữ khoá tư vấn theo dự án và gọi gRPC tới project-svc để đọc đề bài, bài nộp và nhãn.",
        "project-svc trả dữ liệu chấm (nhãn được trả theo luồng).",
        "processors gọi hàm cham_du_an.",
        "Với từng câu thật, nhãn của mọi bài được gộp theo đa số cho từng công cụ.",
        "Mỗi bài được tính tỉ lệ giống đa số; bài đạt khi tỉ lệ không nhỏ hơn ngưỡng và đúng hết câu vàng.",
        "Trong các bài đạt, các bài nộp sớm nhất được chọn nhận thưởng cho tới khi hết số suất.",
        "Kết quả từng bài được trả về processors.",
        "quality-svc phát project.graded.",
        "ledger-svc nhận sự kiện, MoneyFlowService.ChiThuongDuAnAsync được gọi.",
        "Với mỗi bài được thưởng: ghi lần chuyển từ ký quỹ sang ví người gán nhãn và từ ký quỹ sang phí nền tảng; chặn chi vượt số suất.",
        "project-svc nhận project.graded, ThuBaiService.GhiKetQuaChamAsync ghi kết quả vào từng bài.",
        "Nhãn của bài đạt được đưa vào kết quả gộp, bài trượt bị loại; dự án chuyển sang Hoàn thành.",
        "notification-svc gửi thông báo kết quả và tiền thưởng cho người thuê và người gán nhãn.",
    ]),
    ("img", "h3_29_tt_cham_diem.png", 6.4, "tt_cham_diem", "Biểu đồ tuần tự chức năng Chấm điểm và trả thưởng"),
    ("p", "Ghi xong kết quả chấm, project-svc phát project.completed kèm số bài được thưởng cuối cùng; "
          "ledger-svc đối chiếu số bài đã trả với số này rồi hoàn phần ký quỹ còn dư cho người thuê. Nếu sự kiện trả thưởng tới sau sự "
          "kiện kết thúc (do đi qua hai hàng đợi khác nhau), ký quỹ ở trạng thái \"đang đóng\" và chỉ hoàn tiền khi đã trả đủ."),

    ("lbi", "e) Chức năng Hỏi trợ lý"),
    ("li", "Kịch bản (người gán nhãn đang ở trang Ví hỏi \"số dư của tôi bao nhiêu\"):"),
    ("n", [
        "Client gửi câu hỏi kèm mã tin do client sinh (clientMessageId) và đường dẫn trang đang đứng.",
        "API Gateway kiểm token rồi chuyển tiếp nguyên header Authorization tới assistant-svc.",
        "HoiThoaiService kiểm người gọi là chủ cuộc; nếu mã tin trùng tin vừa gửi thì trả lại câu trả lời cũ, không hỏi lại mô hình.",
        "HoiThoaiService giữ lượt bằng một câu UPDATE đặt busy_until; nếu cuộc đang trả lời câu khác thì trả lỗi 409.",
        "Câu hỏi được ghi vào phân vùng của ngày hôm nay.",
        "TroLyService được gọi với hạn tổng 75 giây cho cả câu.",
        "TroLyService khớp trang /vi với kiến thức của vai người gán nhãn (mẫu dài nhất thắng) và dựng lời dặn.",
        "Mô hình nhận lời dặn, sáu tin gần nhất và chín công cụ của vai.",
        "Mô hình chọn gọi công cụ xem_so_du.",
        "Công cụ gọi API GET của ledger-svc bằng chính token của người dùng, nên chỉ đọc được dữ liệu của người đó.",
        "ledger-svc trả số dư.",
        "Kết quả được lọc chỉ giữ các trường được phép (bỏ email, số điện thoại, mã nội bộ) và gắn thẻ dẫn tới trang Ví.",
        "Kết quả công cụ được gửi lại cho mô hình.",
        "Mô hình viết câu trả lời.",
        "TroLyService trả chữ, thẻ hành động và tên công cụ đã dùng.",
        "Câu trả lời được ghi, lượt được nhả.",
        "assistant-svc trả cặp câu hỏi và câu trả lời.",
        "Client hiện câu trả lời và thẻ; bấm thẻ thì chuyển tới trang Ví, khung trò chuyện vẫn mở.",
    ]),
    ("img", "h3_29c_tt_tro_ly.png", 6.4, "tt_tro_ly", "Biểu đồ tuần tự chức năng Hỏi trợ lý"),
    ("p", "Nếu người dùng nhờ làm một việc thay đổi dữ liệu (rút tiền, tạo dự án, đổi cài đặt), mô hình gọi công cụ mo_trang để trả "
          "về thẻ dẫn tới đúng trang; người dùng tự thao tác ở đó. Trợ lý không có công cụ nào ghi dữ liệu."),

    ("h3", "3.3.5. Thiết kế thuật toán gợi ý dự án"),
    ("p", "Thuật toán gợi ý được cài đặt trong dịch vụ Reco, áp dụng các cơ sở lý thuyết ở mục 2.8. Thuật toán cần đáp ứng ba yêu "
          "cầu sau:"),
    ("b", "Xếp các dự án theo thu nhập kỳ vọng của từng người gán nhãn, kết hợp với mức phù hợp sở thích của người đó."),
    ("b", "Trả kết quả trong vài chục mili giây, không truy vấn cơ sở dữ liệu theo từng người dùng khi xử lý yêu cầu."),
    ("b", "Tải lên cơ sở dữ liệu của dịch vụ Project không tăng theo số người đang xem chợ dự án."),

    ("lb", "a) Luồng xử lý một trang chợ dự án"),
    ("p", "Mỗi bản chạy của dịch vụ Reco giữ danh sách các dự án đang mở trong bộ nhớ. Danh sách được nạp lại từ dữ liệu của dịch vụ "
          "Project mỗi 30 giây và ngay khi có dự án mở hoặc đóng. Nhờ đó, số truy vấn tới dịch vụ Project chỉ phụ thuộc số bản chạy "
          "của Reco, không phụ thuộc số người dùng. Khi người gán nhãn mở chợ dự án, yêu cầu được xử lý qua bốn bước:"),
    ("b", "**Bước 1 – Lọc ứng viên:** loại các dự án người dùng không được làm hoặc không cần hiển thị, gồm dự án yêu cầu cấp độ hoặc "
          "điểm uy tín cao hơn, dự án yêu cầu xác minh danh tính khi người dùng chưa xác minh, dự án đã nộp bài, dự án của người thuê "
          "đã chặn người dùng và dự án người dùng đã chọn \"Không quan tâm\"."),
    ("b", "**Bước 2 – Chấm điểm:** với mỗi dự án còn lại, tính 21 đặc trưng của cặp (người dùng, dự án) và tính điểm theo công thức ở "
          "mục b."),
    ("b", "**Bước 3 – Xếp lại:** sắp xếp theo điểm giảm dần, sau đó áp dụng các luật đa dạng và chèn thẻ khám phá (mục d)."),
    ("b", "**Bước 4 – Lưu phiên xem:** lưu 200 dự án đầu tiên cùng điểm vào Redis trong 15 phút. Các trang tiếp theo đọc tiếp từ danh "
          "sách đã lưu, không chấm điểm lại, nên dự án không bị lặp hoặc bị mất giữa các trang. Dự án mở sau thời điểm tạo danh sách "
          "được chèn vào đầu trang kế tiếp."),

    ("lb", "b) Công thức tính điểm"),
    ("p", "Điểm của dự án p đối với người gán nhãn u bằng thu nhập kỳ vọng trên một phút làm việc, nhân với xác suất người đó bắt đầu "
          "làm dự án:"),
    ("ct", "điểm(u, p) = P(bắt đầu) × [ R × P(đạt) × P(lọt suất) / m ] × h × phạt"),
    ("p", "Trong đó:"),
    ("b", "*R* là tiền thưởng cho một bài đạt."),
    ("b", "*m* là số phút làm bài ước tính, bằng số câu nhân với trung vị số giây làm một câu của dự án. Khi dự án chưa có dữ liệu, "
          "hệ thống dùng trung vị theo loại công cụ trên toàn chợ; nếu vẫn chưa có thì lấy 20 giây một câu. Đại lượng m chỉ dùng để "
          "quy đổi tiền thưởng về thu nhập trên một phút, không phải giới hạn thời gian làm bài. Ví dụ, dự án thưởng 5.000 đ làm trong "
          "5 phút được xếp trên dự án thưởng 10.000 đ làm trong 30 phút."),
    ("b", "*P(lọt suất)* là xác suất bài làm còn suất thưởng: P(lọt suất) = min(1, số suất còn lại / (1 + số người cạnh tranh × 0,6)). "
          "Số người cạnh tranh gồm số bài đã nộp và số người đang làm; 0,6 là tỉ lệ đạt trung bình ước tính. Đại lượng này làm giảm "
          "điểm của dự án sắp hết suất."),
    ("b", "*P(bắt đầu)* và *P(đạt)* là xác suất người dùng bắt đầu làm dự án và xác suất bài làm đạt, do mô hình ở mục c dự đoán. "
          "Khi chưa có mô hình học máy, P(bắt đầu) lấy bằng mức phù hợp sở thích trung bình của bốn loại thẻ dự án; P(đạt) được ước "
          "lượng từ số bài đạt và trượt của người dùng theo loại công cụ, với phân phối tiên nghiệm Beta(1 + 2u, 1 + 2(1 − u)), trong "
          "đó u là điểm uy tín quy về khoảng 0–1."),
    ("b", "*h* là hệ số ưu tiên dự án mới. h = 1,5 khi dự án có dưới 200 người khác nhau đã thấy (đếm bằng HyperLogLog); sau ngưỡng "
          "này, h = 0,5 + 0,5 × (tỉ lệ thấy → bắt đầu của dự án / tỉ lệ trung bình của chợ), giới hạn trong khoảng [0,6; 1,4]."),
    ("b", "*phạt* là hệ số giảm điểm cho dự án người dùng đã lướt qua mà không mở: lướt qua một lần nhân 0,5, từ hai lần trở lên "
          "nhân 0,25; hệ số tăng dần về 1 trong 3 ngày. Khi người dùng mở, thích, bắt đầu làm hoặc nộp bài, hệ số phạt được xoá. "
          "Dự án bị phạt vẫn được hiển thị nhưng ở vị trí thấp hơn."),

    ("lb", "c) Hồ sơ sở thích và mô hình học máy"),
    ("li", "- Hồ sơ sở thích:"),
    ("p", "Mỗi dự án được gắn thẻ thuộc bốn loại: lĩnh vực, ngôn ngữ, loại dữ liệu và loại công cụ. Với mỗi thẻ người dùng đã tiếp "
          "xúc, hệ thống lưu một cặp bộ đếm Beta (a, b), trong đó a tích luỹ tín hiệu tích cực, b tích luỹ tín hiệu tiêu cực. Mức phù "
          "hợp của thẻ được tính bằng (a + 1) / (a + b + 2). Mỗi hành vi của người dùng được cộng vào bộ đếm của tất cả các thẻ của "
          "dự án theo {B:bang_hanh_vi}. Trước mỗi lần cộng, các bộ đếm được giảm dần theo thời gian với chu kỳ bán rã 90 ngày (quản "
          "trị viên có thể thay đổi), để sở thích gần đây có trọng số lớn hơn sở thích cũ."),
    ("tbl", "bang_hanh_vi", "Hành vi của người gán nhãn và lượng cộng vào bộ đếm sở thích", ["Hành vi", "Cộng vào", "Ý nghĩa"], [
        ["Chọn sở thích lúc đăng ký", "a + 2", "Tiên nghiệm ban đầu, mức hợp 0,75"],
        ["Thẻ hiện trên màn hình ≥ 60 %", "b + 0,05", "Thấy mà không làm gì – tín hiệu rất yếu"],
        ["Mở thẻ", "(không đổi)", "Chỉ xoá phạt đã lướt qua"],
        ["Không quan tâm", "b + 1", "Tín hiệu tiêu cực rõ, dự án bị loại khỏi chợ của người đó"],
        ["Thích / bỏ thích", "a + 0,3 / b + 0,3", "Lưu để làm sau"],
        ["Bắt đầu làm", "a + 0,2", "Quan tâm thật"],
        ["Nộp bài", "a + 0,5", "Đi hết bài"],
        ["Bỏ dở", "b + 0,5", "Bắt đầu rồi bỏ – việc không hợp"],
        ["Bài đạt", "a + 1; đạt theo công cụ a + 1", "Làm được loại việc này"],
        ["Bài trượt", "b + 1; đạt theo công cụ b + 1", "Chưa làm tốt loại việc này"],
    ], [2900, 2600, 4100]),
    ("p", "Hồ sơ của mỗi người dùng được lưu thành một dòng duy nhất, các bộ đếm được đóng gói dạng nhị phân. Với một triệu người "
          "dùng, mỗi người khoảng 30 thẻ, bảng chỉ có một triệu dòng (khoảng 0,5 GB) thay vì 30 triệu dòng (khoảng 4–6 GB) nếu lưu mỗi "
          "cặp (người dùng, thẻ) thành một dòng. Hành vi trên giao diện được gửi qua Redis Stream và được cộng vào hồ sơ theo lô ở "
          "tiến trình nền; hành vi phát sinh ở backend (bắt đầu, nộp bài, đạt, trượt) được cộng khi dịch vụ Reco nhận sự kiện tương ứng."),
    ("li", "- Mô hình học máy:"),
    ("p", "Mô hình học máy dự đoán hai xác suất P(bắt đầu | thấy thẻ) và P(đạt | đã bắt đầu) từ 21 đặc trưng của cặp (người dùng, dự "
          "án). Mức phù hợp sở thích là một trong các đặc trưng này. Các đặc trưng gồm ba nhóm:"),
    ("b", "*Về dự án:* tiền thưởng, số suất, số người cạnh tranh, P(lọt suất), số phút ước tính, số câu, số giờ còn lại tới hạn chót, "
          "có yêu cầu bài kiểm tra đầu vào hay không, có phải dự án mới hay không, tỉ lệ thấy → bắt đầu của dự án."),
    ("b", "*Về người dùng:* mức phù hợp trung bình và mức phù hợp của từng loại thẻ, P(đạt) ước lượng ban đầu, điểm uy tín, cấp độ, "
          "đã từng làm loại việc này hay chưa."),
    ("b", "*Về ngữ cảnh:* giờ trong ngày và vị trí của thẻ trên trang."),
    ("p", "Vector đặc trưng được ghi vào ClickHouse tại thời điểm trả thẻ cho người dùng, nên mô hình chỉ học trên thông tin có trước "
          "khi người dùng ra quyết định. Vị trí thẻ được dùng khi huấn luyện vì người dùng có xu hướng chọn thẻ ở đầu trang, nhưng được "
          "đặt bằng 0 khi xếp hạng để mô hình không tự củng cố thứ tự cũ."),
    ("p", "Dịch vụ ML huấn luyện lại mô hình hằng đêm và chọn loại mô hình theo lượng dữ liệu: khi có dưới 200.000 lượt hiển thị hoặc "
          "dưới 5.000 lượt bắt đầu, chỉ huấn luyện hồi quy logistic; khi vượt ngưỡng, huấn luyện thêm LightGBM và chọn mô hình có AUC "
          "cao hơn trên 20 % dữ liệu mới nhất. Mô hình được lưu dạng JSON để dịch vụ Reco tự tính điểm. Mô hình mới được đưa vào thử "
          "nghiệm A/B trên một nửa số người dùng nếu AUC cao hơn mô hình hiện tại ít nhất 0,005. Sau tối thiểu 14 ngày, mô hình mới "
          "được dùng chính thức nếu tỉ lệ thấy → bắt đầu trong 24 giờ cao hơn có ý nghĩa thống kê; mô hình bị loại nếu thấp hơn có ý "
          "nghĩa thống kê hoặc sau 28 ngày vẫn chưa có kết luận."),

    ("lb", "d) Luật xếp lại"),
    ("b", "Trong mỗi nhóm 10 thẻ liên tiếp có tối đa 2 dự án của cùng một người thuê, để một người thuê đăng nhiều dự án không chiếm "
          "hết danh sách."),
    ("b", "Không có 3 thẻ liền nhau cùng loại dữ liệu."),
    ("b", "Cứ 10 thẻ có 1 **thẻ khám phá**, là dự án mới hoặc loại việc người dùng chưa từng làm. Thẻ khám phá được chọn ngẫu nhiên "
          "có trọng số theo điểm, với giá trị khởi tạo ngẫu nhiên cố định theo phiên xem để tải lại trang không làm đổi thẻ."),

    ("lb", "e) Ví dụ tính điểm"),
    ("p", "Xét người gán nhãn U có điểm uy tín 80. Khi đăng ký, U chọn lĩnh vực y tế, ngôn ngữ tiếng Việt và loại dữ liệu ảnh; sau "
          "đó U đã nộp một bài gán nhãn ảnh y tế và bài đạt. Các bộ đếm của U sau khi giảm theo thời gian:"),
    ("b", "Thẻ y tế: a = 3,5, b = 0,3, mức phù hợp (3,5 + 1) / (3,8 + 2) = 0,776."),
    ("b", "Thẻ tiếng Việt: a = 2, b = 0, mức phù hợp 0,75."),
    ("b", "Thẻ ảnh: a = 3,5, b = 0,3, mức phù hợp 0,776."),
    ("b", "Thẻ công cụ khung chữ nhật: chưa có dữ liệu, mức phù hợp 0,5; bộ đếm đạt / trượt với công cụ này là a = 2, b = 1."),
    ("p", "{B:bang_vi_du_goi_y} tính điểm của hai dự án đang mở đối với U."),
    ("tbl", "bang_vi_du_goi_y", "Ví dụ tính điểm gợi ý cho hai dự án", ["Đại lượng", "Dự án P (ảnh y tế, khung chữ nhật)", "Dự án Q (văn bản, phân loại)"], [
        ["Thưởng R", "5.000 đ", "20.000 đ"],
        ["Số câu × giây mỗi câu → m", "20 × 15 s → 5 phút", "100 × 20 s → 33,3 phút"],
        ["Suất còn / đối thủ → P(lọt suất)", "10 / 30 → 10 / (1 + 18) = 0,526", "100 / 10 → 1"],
        ["P(bắt đầu) = mức hợp trung bình", "(0,776 + 0,75 + 0,776 + 0,5) / 4 = 0,70", "(0,5 + 0,75 + 0,5 + 0,5) / 4 = 0,5625"],
        ["P(đạt), tiên nghiệm Beta(2,6; 1,4)", "(2,6 + 2) / (4 + 3) = 0,657", "2,6 / 4 = 0,65"],
        ["Tiền mỗi phút R × P(đạt) × P(lọt suất) / m", "5.000 × 0,657 × 0,526 / 5 = 346 đ", "20.000 × 0,65 × 1 / 33,3 = 390 đ"],
        ["Hệ số h", "1,5 (mới có 120 người thấy)", "1,0 (tỉ lệ bắt đầu bằng trung bình chợ)"],
        ["Điểm", "0,70 × 346 × 1,5 = 363", "0,5625 × 390 × 1,0 = 219"],
    ], [3000, 3300, 3300]),
    ("p", "Dự án Q có tiền thưởng gấp bốn lần và thu nhập mỗi phút cao hơn một chút, nhưng dự án P được xếp trên vì phù hợp với sở "
          "thích của U hơn và đang được ưu tiên dự án mới. Nếu U lướt qua P một lần mà không mở, điểm của P giảm còn 363 × 0,5 = 181 "
          "và Q được xếp trên P ở lần tải tiếp theo. Nếu bộ đếm thẻ y tế (a = 3,5) không được cộng thêm trong 45 ngày, giá trị của "
          "bộ đếm giảm còn 3,5 × 0,5^(45/90) = 2,47."),

    ("lb", "f) Mã giả"),
    ("ma", [
        'hàm TrangĐầu(u, phiên):',
        '    S ← SởThích(u)     // khoá Redis; thiếu thì đọc dòng labeler_profile',
        '    L ← { p ∈ DựÁnTrongRAM : LàmĐược(u, p) và p ∉ LoạiTrừ(u) }',
        '    m ← MôHình(u)',
        '    cho mỗi p ∈ L:',
        '        x ← ĐặcTrưng(u, S, p)                       // 21 số',
        '        p.điểm ← m.PBắtĐầu(x) × R(p) × m.PĐạt(x) × x.pLọtSuất',
        '                 / x.phút × h(p) × phạt(u, p)',
        '    D ← XếpLại(sắp_xếp_giảm(L, điểm), hạt = phiên)',
        '    LưuRedis(feed:u:phiên, 200 phần tử đầu của D, 15 phút)',
        '    // dữ liệu học cho mô hình, ghi không chờ',
        '    GhiClickHouse(feed_served, các thẻ trả về kèm x)',
        '    trả trang đầu, con trỏ = vị trí sau thẻ cuối đã trả',
    ]),

    ("lb", "g) Đánh giá bằng mô phỏng"),
    ("p", "Do hệ thống chưa có người dùng thật, hiệu quả của thuật toán được đánh giá bằng mô phỏng với các thiết lập sau:"),
    ("b", "Có 2.000 người gán nhãn ảo, mỗi người có sở thích, kỹ năng, mức quan tâm tới tiền thưởng và tốc độ làm bài riêng. Các "
          "thuộc tính này bị ẩn với thuật toán; thuật toán chỉ biết được qua hành vi của người dùng."),
    ("b", "Mỗi ngày có khoảng 100 dự án mới, luôn có khoảng 300–500 dự án đang mở. Mô phỏng kéo dài 30 ngày, mỗi người mở chợ dự án "
          "trung bình hai lần mỗi ngày."),
    ("b", "Xác suất một người bắt đầu làm một dự án tăng theo mức phù hợp sở thích và thu nhập mỗi phút, giảm theo vị trí thẻ, cộng "
          "thêm nhiễu ngẫu nhiên riêng cho từng cặp (người dùng, dự án)."),
    ("b", "Mô phỏng chạy đúng mã nguồn chấm điểm, cập nhật hồ sơ, xếp lại của dịch vụ Reco và mã huấn luyện của dịch vụ ML."),
    ("p", "Ba chính sách được so sánh trên cùng một môi trường mô phỏng; mỗi chính sách chạy với 3 giá trị khởi tạo ngẫu nhiên khác "
          "nhau và lấy trung bình:"),
    ("b", "**Mới nhất:** xếp theo thời điểm mở dự án, không cá nhân hoá."),
    ("b", "**G1:** dùng công thức ở mục b với tham số mặc định (thẻ khám phá mỗi 10 thẻ, ngưỡng dự án mới 200 người thấy, hệ số phạt "
          "hồi phục sau 3 ngày)."),
    ("b", "**Logistic:** dùng G1 trong 10 ngày đầu để thu dữ liệu, huấn luyện hồi quy logistic trên dữ liệu đó và dùng mô hình này từ "
          "ngày thứ 11."),
    ("p", "Kết quả từ ngày 11 đến ngày 30, giai đoạn chính sách Logistic khác G1, được trình bày ở {B:bang_mo_phong_goi_y}; diễn biến "
          "theo ngày được thể hiện ở {H:goi_y_ti_le}. Thu nhập thực nhận mỗi phút bằng tổng tiền thưởng của các bài đạt chia cho tổng "
          "số phút làm bài, kể cả bài trượt và bài bỏ dở. Độ phủ dự án mới tính trên các dự án mở từ ngày 11 đến ngày 29; dự án đã đủ "
          "suất trong 24 giờ được tính là đã phủ."),
    ("tbl", "bang_mo_phong_goi_y", "Kết quả mô phỏng ba chính sách gợi ý, ngày 11–30 (trung bình 3 hạt ngẫu nhiên)",
     ["Chỉ số", "Mới nhất", "G1", "Logistic"], [
        ["Thấy → bắt đầu", "5,9 %", "8,9 %", "11,2 %"],
        ["Tiền thực nhận mỗi phút công sức (đồng)", "3.037", "4.353", "4.217"],
        ["Tiền thực nhận mỗi phiên mở chợ (đồng)", "8.271", "11.546", "13.463"],
        ["Dự án mới được ≥ 100 người thấy trong 24 giờ", "95,3 %", "41,9 %", "37,2 %"],
        ["Dự án mới có ≥ 1 người bắt đầu trong 24 giờ", "99,8 %", "63,0 %", "57,8 %"],
        ["AUC dự đoán \"bắt đầu\"", "–", "0,636", "0,688"],
        ["AUC dự đoán \"đạt\"", "–", "0,635", "0,669"],
    ], [4200, 1800, 1800, 1800], [1, 2, 3]),
    ("p", "Chỉ số AUC được tính trên dữ liệu do chính sách G1 sinh ra từ ngày 11 đến ngày 29. Chính sách \"Mới nhất\" không dùng mô "
          "hình nên không có giá trị AUC."),
    ("img", "h3_30_goi_y_ti_le_bat_dau.png", 5.6, "goi_y_ti_le", "Tỉ lệ thấy → bắt đầu và tiền thực nhận mỗi phút theo ngày trong mô phỏng"),
    ("p", "Từ kết quả mô phỏng rút ra các nhận xét sau:"),
    ("b", "**G1 tốt hơn \"Mới nhất\"** ở cả tỉ lệ bắt đầu (8,9 % so với 5,9 %) và thu nhập mỗi phút (4.353 so với 3.037 đồng, cao "
          "hơn khoảng 43 %); kết quả nhất quán ở cả ba lần chạy. Phần lớn chênh lệch đến từ việc xếp theo thu nhập kỳ vọng mỗi phút, "
          "nên mức chênh lệch phụ thuộc vào giả định người dùng quan tâm tới tiền thưởng. Tỉ lệ bắt đầu của G1 gần như không đổi trong "
          "30 ngày (8,5–9,2 %), cho thấy phần học hồ sơ sở thích đóng góp ít trong mô phỏng này."),
    ("b", "**Logistic dự đoán việc bắt đầu làm tốt hơn G1 nhưng không tăng thu nhập.** Tỉ lệ thấy → bắt đầu đạt 11,2 % so với 8,9 %, "
          "AUC đạt 0,67–0,69 so với 0,61–0,64. Tuy nhiên thu nhập mỗi phút thấp hơn khoảng 3 % (4.217 so với 4.353 đồng), vì mô hình "
          "chỉ học dự đoán việc bắt đầu làm, còn phần thu nhập vẫn tính theo công thức. AUC chỉ ở mức 0,6–0,7 do môi trường có nhiễu "
          "riêng từng cặp mà không mô hình nào quan sát được. LightGBM chưa được đánh giá trong mô phỏng."),
    ("b", "**Độ phủ dự án mới là điểm yếu của G1 và Logistic.** Với \"Mới nhất\", 95 % dự án mới có ít nhất 100 người thấy và 99,8 % "
          "có người bắt đầu làm trong 24 giờ; con số tương ứng của G1 là 42 % và 63 %, của Logistic là 37 % và 58 %. Nguyên nhân là "
          "dự án mới chưa có số liệu nên có điểm thấp hơn các dự án trả thưởng cao đã có lịch sử; chỉ hệ số ưu tiên dự án mới và thẻ "
          "khám phá giúp dự án mới được hiển thị."),
    ("img", "h3_31_goi_y_do_phu_du_an_moi.png", 6.4, "goi_y_do_phu", "Độ phủ dự án mới trong 24 giờ đầu: ba chính sách và các biến thể của G1"),
    ("p", "{H:goi_y_do_phu} còn so sánh các biến thể của G1 khi tắt từng thành phần (số liệu tính từ ngày 4):"),
    ("b", "*Tắt hệ số ưu tiên dự án mới:* độ phủ giảm mạnh. Tỉ lệ dự án mới có ít nhất 100 người thấy trong 24 giờ giảm từ 40 % "
          "xuống 23 %, tỉ lệ có người bắt đầu giảm từ 61 % xuống 28 %, tỉ lệ dự án hết hạn mà chưa ai làm tăng từ 20 % lên 58 %."),
    ("b", "*Tắt thẻ khám phá:* số người thấy ít thay đổi, nhưng tỉ lệ dự án có người bắt đầu giảm từ 61 % xuống 57 %, tỉ lệ dự án hết "
          "hạn chưa ai làm tăng từ 20 % lên 31 %; tỉ lệ bắt đầu và thu nhập mỗi phút gần như không đổi."),
    ("b", "*Tắt hệ số phạt:* tỉ lệ dự án mới có ít nhất 100 người thấy giảm còn 33 %, tỉ lệ bắt đầu giảm còn 8,4 %."),
    ("p", "Như vậy, hệ số ưu tiên dự án mới là tham số quyết định khả năng tiếp cận người làm của các dự án mới đăng. Đồ án dùng giá "
          "trị 1,5 và ngưỡng 200 người thấy, chưa thử nghiệm các giá trị khác. Trên giao diện, tab \"Mới nhất\" được đặt cạnh tab "
          "\"Dành cho bạn\" để hai cách xếp bổ sung cho nhau."),
    ("li", "- Hạn chế của mô phỏng:"),
    ("b", "Môi trường mô phỏng dựa trên các giả định về sở thích, kỹ năng, mức quan tâm tới tiền thưởng và thói quen chọn thẻ đầu "
          "trang, nên các con số tuyệt đối không dự báo được hệ thống thật; kết quả chỉ có ý nghĩa khi so sánh giữa các chính sách."),
    ("b", "Quy mô nhỏ: 2.000 người dùng và 3 lần chạy. Ngưỡng 200 người thấy tương đương 10 % số người dùng, tỉ lệ này sẽ khác ở hệ "
          "thống lớn."),
    ("b", "Hành vi được đơn giản hoá: chỉ xét trang đầu 20 thẻ, mỗi phiên bắt đầu tối đa một dự án, không có tìm kiếm, điểm uy tín "
          "cố định, bài được chấm ngay."),
    ("b", "Mô hình chỉ được huấn luyện một lần sau 10 ngày, trong khi hệ thống thật huấn luyện hằng đêm và thử nghiệm A/B tối thiểu 14 "
          "ngày. Vì vậy mô phỏng chỉ dùng để chọn hướng thiết kế, không thay thế thử nghiệm A/B với người dùng thật."),

    ("h3", "3.3.6. Xử lý lỗi của việc nền theo từng luồng nghiệp vụ"),
    ("p", "Phần lớn việc phối hợp giữa các dịch vụ là việc nền chạy theo sự kiện (mục 2.2). Mục này trình bày sáu luồng nghiệp vụ "
          "chính; với mỗi luồng, trình bày luồng xử lý bình thường, các sự cố có thể xảy ra và cách hệ thống xử lý. Các nguyên tắc "
          "chung áp dụng cho mọi luồng:"),
    ("b", "Việc nền bị lỗi được thử lại 5 lần với khoảng cách tăng dần (1, 3, 9, 27 và 30 giây, tổng khoảng 70 giây). Nếu vẫn lỗi, "
          "sự kiện được chuyển vào hàng lỗi và đội kỹ thuật nhận email cảnh báo."),
    ("b", "Sự kiện không bị mất. Một sự kiện được xử lý lại nhiều lần vẫn chỉ có tác dụng một lần (mẫu Idempotent Consumer), nên "
          "không xảy ra trường hợp cộng hoặc trừ tiền hai lần."),
    ("b", "Các kết quả nghiệp vụ dự kiến như ví không đủ tiền hoặc hết ngân sách không được coi là lỗi mà là một nhánh xử lý bình "
          "thường."),
    ("b", "Khi hai dịch vụ được triển khai lệch phiên bản, sự kiện sai định dạng được chuyển ngay vào hàng lỗi thay vì bị xử lý sai; "
          "quy tắc triển khai là luôn cập nhật dịch vụ nhận trước dịch vụ gửi."),

    ("lb", "a) Đăng dự án và ký quỹ"),
    ("li", "- Luồng bình thường:"),
    ("p", "Người thuê bấm Đăng dự án; dịch vụ Project chuyển dự án sang trạng thái \"Đang ký quỹ\" và gửi yêu cầu giữ tiền. Dịch vụ "
          "Ledger trừ ví người thuê, giữ tiền trong tài khoản ký quỹ riêng của lần gửi duyệt đó và gửi kết quả. Dịch vụ Project nhận "
          "kết quả và chuyển dự án sang \"Chờ duyệt\". Nếu ví không đủ tiền, dự án trở về trạng thái Nháp kèm lý do."),
    ("li", "- Sự cố và cách xử lý:"),
    ("b", "Cơ sở dữ liệu của dịch vụ Ledger ngừng hoạt động quá 70 giây: dự án dừng ở trạng thái \"Đang ký quỹ\" cho tới khi đội kỹ "
          "thuật xử lý lại hàng lỗi; trong thời gian đó người thuê vẫn huỷ gửi duyệt được."),
    ("b", "Kết quả giữ tiền đến sau khi người thuê đã huỷ gửi duyệt: dịch vụ Ledger tự hoàn lại tiền của lần gửi duyệt đó. Mỗi lần "
          "gửi duyệt có tài khoản ký quỹ riêng nên tiền của các lần không bị lẫn với nhau."),

    ("lb", "b) Chấm điểm và trả thưởng"),
    ("li", "- Luồng bình thường:"),
    ("p", "Khi đợt thu bài kết thúc, dịch vụ Quality đọc các bài nộp, chấm điểm và gửi kết quả. Dịch vụ Ledger nhận kết quả và chuyển "
          "tiền từ tài khoản ký quỹ vào ví những người đạt trong số suất thưởng; dịch vụ Project ghi kết quả đạt hoặc trượt vào từng "
          "bài. Hai dịch vụ nhận kết quả qua hai hàng đợi riêng, nên dịch vụ Project xử lý chậm không làm chậm việc trả tiền."),
    ("li", "- Sự cố và cách xử lý:"),
    ("b", "Cơ sở dữ liệu của dịch vụ Ledger ngừng hoạt động: người làm đã đạt nhưng ví chưa được cộng tiền. Khi xử lý lại, mỗi bài "
          "chỉ được cộng tiền một lần."),
    ("b", "Tài khoản ký quỹ đã đóng hoặc đã trả đủ suất nhưng vẫn còn bài đạt: đây không phải lỗi kỹ thuật nên thử lại không có tác "
          "dụng; hệ thống ghi nhận một lần và báo đội kỹ thuật kiểm tra."),
    ("b", "Tài khoản ký quỹ không đủ tiền trả một bài: trường hợp này chỉ xảy ra khi sổ cái bị sai lệch do lỗi phần mềm; hệ thống "
          "dừng xử lý và chuyển sự kiện vào hàng lỗi thay vì để số dư ký quỹ bị âm."),
    ("b", "Sự kiện trả thưởng và sự kiện kết thúc dự án đến không đúng thứ tự: tài khoản ký quỹ chuyển sang trạng thái \"đang đóng\" "
          "và chỉ hoàn phần tiền dư cho người thuê sau khi đã trả thưởng đủ."),

    ("lb", "c) Cổng link"),
    ("li", "- Luồng bình thường:"),
    ("p", "Khách mở link rút gọn và trả lời một câu hỏi. Dịch vụ Gate chấm ngay, ghi nhận lượt hợp lệ trong Redis (trừ ngân sách, đếm "
          "nhãn) rồi chuyển khách tới link đích. Sau đó lượt hợp lệ được gửi qua Kafka tới dịch vụ Ledger để trả tiền cho người tạo "
          "link và tới dịch vụ Project để thêm nhãn vào kết quả. Khách không phải chờ cơ sở dữ liệu ở bất kỳ bước nào."),
    ("li", "- Sự cố và cách xử lý:"),
    ("b", "Kafka hoặc cơ sở dữ liệu của dịch vụ nhận ngừng hoạt động: các lượt được giữ lại trong Redis hoặc Kafka; dịch vụ nhận chỉ "
          "đánh dấu đã đọc sau khi ghi xong, nên khi hoạt động trở lại sẽ đọc tiếp mà không mất lượt nào."),
    ("b", "Một bản chạy của dịch vụ Gate dừng giữa chừng: bản chạy khác nhận lại các lượt đã chờ quá lâu."),
    ("b", "Một lượt không xử lý được do dữ liệu hỏng: lượt đó được tách sang hàng lỗi riêng kèm email cho đội kỹ thuật, các lượt "
          "khác vẫn được xử lý bình thường. Gửi lại một lượt không làm trả tiền hai lần."),

    ("lb", "d) Thông báo"),
    ("li", "- Luồng bình thường:"),
    ("p", "Các dịch vụ gửi sự kiện nghiệp vụ; dịch vụ Notification ghi thông báo trong ứng dụng và đánh dấu các thông báo cần gửi "
          "email; tiến trình gửi email chạy riêng và tự thử lại, nên máy chủ email ngừng hoạt động không làm kẹt việc nền nào. Thông "
          "báo gửi cho cả một nhóm người dùng chỉ được lưu một dòng và được ghép theo vai trò khi đọc, nên gửi cho một triệu người "
          "không sinh ra một triệu dòng dữ liệu."),
    ("li", "- Sự cố và cách xử lý:"),
    ("b", "Cơ sở dữ liệu của dịch vụ Notification ngừng hoạt động quá 70 giây: các thông báo trong thời gian đó vào hàng lỗi, kể cả "
          "email xác thực và email đặt lại mật khẩu; người dùng bấm \"Gửi lại\" để nhận email khi cơ sở dữ liệu hoạt động trở lại."),

    ("lb", "e) Hành vi gợi ý"),
    ("li", "- Luồng bình thường:"),
    ("p", "Giao diện gom các hành vi xem, mở, bỏ qua thẻ dự án theo lô và gửi lên dịch vụ Reco; mỗi hành vi có mã riêng để loại bản "
          "trùng. Dịch vụ Reco cộng hành vi vào hồ sơ sở thích và lưu vào ClickHouse. Các hành vi phát sinh ở backend (bắt đầu, nộp "
          "bài, đạt, trượt) được nhận qua RabbitMQ."),
    ("li", "- Sự cố và cách xử lý:"),
    ("b", "Cơ sở dữ liệu hoặc Redis của dịch vụ Reco ngừng hoạt động: hồ sơ sở thích tạm thiếu một số hành vi và danh sách gợi ý báo "
          "lỗi; giao diện tự chuyển sang danh sách dự phòng do dịch vụ Project cung cấp nên người gán nhãn vẫn tìm được việc. Thiếu "
          "một số hành vi chỉ làm gợi ý kém chính xác hơn, không ảnh hưởng tới tiền hay nhãn."),

    ("lb", "f) Bản xem trước dữ liệu"),
    ("li", "- Luồng bình thường:"),
    ("p", "Khi dự án bắt đầu chạy, dịch vụ Project gửi yêu cầu tạo bản xem trước; dịch vụ Media tạo ảnh thu nhỏ hoặc đoạn video 15 "
          "giây dùng chung cho mọi người xem và lưu vào MinIO."),
    ("li", "- Sự cố và cách xử lý:"),
    ("b", "Kho file MinIO ngừng hoạt động: việc tạo bản xem trước tự thử lại và chỉ vào hàng lỗi khi kho ngừng quá khoảng 4–5 phút. "
          "Trong thời gian đó thẻ dự án tạm thời không có hình xem trước; khi có người mở xem lần đầu, dịch vụ Media tự tạo bản xem "
          "trước."),
]
