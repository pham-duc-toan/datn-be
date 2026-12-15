# Chuong 3 phan B: thiet ke he thong (kien truc, lop thuc the va CSDL, lop thiet ke, tuan tu).

KHOI = [
    ("h2", "3.3. Thiết kế hệ thống"),
    ("h3", "3.3.1. Thiết kế kiến trúc tổng thể"),
    ("p", "Dựa trên các dịch vụ đã phân rã, kiến trúc tổng thể của nền tảng được thiết kế như {H:kien_truc}. Trình duyệt chỉ giao "
          "tiếp với API Gateway; phía sau là mười ba dịch vụ nghiệp vụ, mỗi dịch vụ một kho dữ liệu riêng; các dịch vụ trao đổi "
          "sự kiện nghiệp vụ qua RabbitMQ, riêng hai sự kiện của cổng link (click.validated, gate.solved) và lịch sử request qua Kafka, "
          "và gọi nhau qua gRPC ở một số việc chạy nền."),
    ("img", "h3_7_kien_truc.png", 6.4, "kien_truc", "Kiến trúc tổng quan hệ thống"),
    ("p", "Chi tiết từng dịch vụ được thể hiện ở {H:kien_truc_chi_tiet} (trang sau): cổng HTTP và gRPC của mỗi dịch vụ, kho dữ liệu "
          "riêng của nó, các dịch vụ khác đọc chéo qua VIEW nào, dịch vụ nào phát hoặc nhận sự kiện qua RabbitMQ và Kafka, các lời gọi "
          "đồng bộ nội bộ (gRPC, HTTP) kèm chiều gọi, cùng các thành phần giám sát và log tập trung."),
    ("img_ngang", "h3_7b_kien_truc_chi_tiet.png", 8.9, "kien_truc_chi_tiet",
     "Sơ đồ chi tiết các dịch vụ, kho dữ liệu và giao thức giao tiếp"),
    ("lbi", "Các phương thức giao tiếp giữa các thành phần:"),
    ("lbi", "- API Gateway:"),
    ("b", "Mọi yêu cầu từ client gửi tới API Gateway bằng REST/JSON kèm access token; gateway kiểm tra chữ ký JWT bằng khoá công khai "
          "lấy từ identity-svc, giới hạn tần suất bằng bộ đếm trong Redis, chặn token phát trước mốc thu hồi phiên rồi chuyển tiếp."),
    ("b", "Thông báo thời gian thực đi qua WebSocket; trình duyệt xin một vé có chữ ký (sống 30 giây, máy chủ không phải lưu) rồi mở "
          "kết nối tới notification-svc qua gateway. Thông báo toàn hệ thống được lưu một lần cho cả nhóm người nhận và đẩy tới mọi kết "
          "nối có vai trò phù hợp; email của nó gửi dần theo giới hạn số email mỗi phút."),
    ("lbi", "- Identity Service:"),
    ("b", "Kết nối PostgreSQL riêng; công bố JWKS; phát các sự kiện người dùng (đăng ký, xác thực email, khoá, thu hồi phiên, xác minh danh tính)."),
    ("b", "Cung cấp gRPC IdentityData để project-svc tra cứu hồ sơ người gán nhãn khi mời, khi vào dự án và khi bắt đầu bài làm."),
    ("lbi", "- Project Service:"),
    ("b", "Kết nối PostgreSQL riêng và MinIO; mở REST cho client và gRPC nội bộ (QualityData, LabelerStatsData, LedgerData)."),
    ("b", "Phát sự kiện project.publish_requested, project.published, attempt.submitted, project.collection_finished, project.completed; "
          "lắng nghe escrow.reserved, escrow.rejected, project.graded và gate.solved (đọc từ Kafka, commit offset sau khi ghi xong)."),
    ("lbi", "- Ledger Service:"),
    ("b", "Kết nối PostgreSQL riêng; là nơi duy nhất ghi số dư. Lắng nghe sự kiện từ project, quality, payment, gate để giữ ký quỹ, trả "
          "thưởng, hoàn tiền, chi trả cổng link (click.validated của gate đọc từ Kafka); phát escrow.reserved, escrow.rejected, payout.requested."),
    ("lbi", "- Payment Service:"),
    ("b", "Giao tiếp với cổng thanh toán bên ngoài qua HTTP và webhook có chữ ký; phát deposit.confirmed, payout.completed, payout.failed."),
    ("lbi", "- Quality Service:"),
    ("b", "Kết nối PostgreSQL riêng; lắng nghe attempt.submitted, project.collection_finished; đọc dữ liệu chấm từ project-svc qua gRPC; "
          "gọi ml-svc lấy vector nhúng câu; phát project.graded, reputation.changed, reputation.penalized, fraud.case_confirmed."),
    ("lbi", "- Gate Service:"),
    ("b", "Đường nóng chỉ dùng Redis và bộ nhớ: dự án, mẫu, câu vàng, trần ngân sách, link được đọc từ view của project, ledger, link "
          "vào bộ nhớ lúc khởi động và đọc lại mỗi 5 giây; dữ liệu cũ quá 15 giây (cơ sở dữ liệu nguồn không đọc được) thì cổng tạm "
          "ngừng thay vì phục vụ dữ liệu sai."),
    ("b", "Trạng thái thay đổi theo từng lượt (tổng tiền đã phát của dự án, số nhãn của mỗi mẫu, chống trùng IP, phiên, token) nằm "
          "trong Redis dùng chung cho mọi instance. Mỗi lần nộp bài là một script Lua chạy nguyên tử: xoá phiên, chốt trần nhãn mỗi "
          "mẫu, giữ lượt IP, trừ ngân sách và ghi sự kiện vào Redis Stream cùng lúc, nên Redis sập ở bất kỳ đâu thì hoặc có đủ, hoặc "
          "không có gì."),
    ("b", "Hai nhóm đọc độc lập trên stream: một nhóm gửi thẳng gate.solved và click.validated sang Kafka (producer idempotent, "
          "acks=all; khoá phân vùng là mã dự án với gate.solved, mã người tạo link với click.validated) và chỉ xác nhận mục stream "
          "sau khi Kafka đã xác nhận cả lô, không qua bảng outbox của cơ sở dữ liệu; một nhóm ghi lượt click vào ClickHouse; ClickHouse "
          "sập không làm chậm phần nhãn và tiền. Mục bị bỏ dở khi instance chết được nhóm nhận lại sau 60 giây; mục lỗi mãi được để "
          "riêng và báo đội kỹ thuật bằng email. Ledger và project đọc hai topic theo nhóm, mỗi bản ghi chỉ commit offset sau khi đã ghi "
          "xong cơ sở dữ liệu; bản ghi hỏng đi sang topic lỗi (DLT, tên có đuôi .dlt) kèm một email."),
    ("lbi", "- Các dịch vụ còn lại:"),
    ("b", "notification-svc lắng nghe hầu hết sự kiện nghiệp vụ để tạo thông báo và email; admin-svc giữ lịch sử request (gateway "
          "và các lời gọi ra dịch vụ bên ngoài ghi vào Kafka, admin-svc đọc theo lô rồi ghi vào một bảng ClickHouse gồm các cột để "
          "lọc và hai cột JSON request, response giữ nguyên văn; nội dung dạng file chỉ lưu mã băm SHA-256 và kích thước; giữ 30 "
          "ngày), quản lý cài đặt mà các dịch vụ khác đọc qua view, và tổng hợp số liệu thống kê: mỗi 00:00 một job hỏi identity, "
          "project, ledger, quality qua gRPC số liệu của các ngày đã qua còn thiếu (tiền chỉ tính ngày đã khép đối soát) rồi ghi mỗi "
          "ngày một dòng vào bảng ClickHouse chỉ thêm; trang tổng quan chỉ đọc bảng này và có nút tổng hợp ngay; reco-svc đọc view "
          "dự án của project-svc để dựng feed; media-svc phát file mẫu lấy từ MinIO."),
    ("b", "assistant-svc là trợ lý trò chuyện cho ba vai. Nó gọi mô hình ngôn ngữ qua API chuẩn OpenAI (Ollama chạy ngoài cụm), và "
          "lấy số liệu bằng cách gọi các API GET công khai của identity, project, ledger, payment, link, admin, reco với chính token "
          "của người hỏi – nên người dùng không xem được qua trợ lý điều gì mà giao diện không cho xem. Trợ lý không gọi API ghi; việc "
          "cần thay đổi dữ liệu thì trả nút dẫn tới trang tương ứng. Lời gọi đồng bộ này không nằm trên đường nóng nghiệp vụ nào."),
    ("p", "Các sự kiện chính của luồng nghiệp vụ được tổng hợp trong {B:bang_su_kien}. Mọi sự kiện đi qua RabbitMQ, trừ hai sự kiện "
          "của cổng link đi qua Kafka."),
    ("tbl", "bang_su_kien", "Các sự kiện chính trao đổi giữa các dịch vụ", ["Sự kiện", "Phát", "Nhận", "Ý nghĩa"], [
        ["project.publish_requested", "project", "ledger", "Xin giữ ký quỹ khi người thuê đăng dự án"],
        ["escrow.reserved / escrow.rejected", "ledger", "project", "Đủ tiền → chờ duyệt; thiếu tiền → về nháp"],
        ["project.published", "project", "ledger, notification", "Dự án chạy, chốt điều khoản thưởng"],
        ["attempt.submitted", "project", "quality", "Có bài nộp mới (xét gian lận, nhúng câu trả lời mở)"],
        ["project.collection_finished", "project", "quality", "Đóng thu bài, yêu cầu chấm"],
        ["project.graded", "quality", "project, ledger, notification", "Kết quả chấm từng bài; trả thưởng bài đạt"],
        ["project.returned_to_draft", "project", "ledger, notification", "Từ chối / huỷ gửi duyệt: dự án về Nháp, hoàn ký quỹ lần gửi đó"],
        ["project.completed / cancelled", "project", "quality, ledger, notification", "Kết thúc dự án, hoàn ký quỹ còn dư"],
        ["deposit.confirmed", "payment", "ledger, notification", "Nạp tiền thành công"],
        ["payout.requested / completed / failed", "ledger / payment", "payment / ledger", "Chi tiền rút ra ngân hàng"],
        ["gate.solved / click.validated (Kafka)", "gate", "project / ledger", "Khách vượt link gán nhãn; trả tiền người tạo link"],
        ["user.sessions_revoked", "identity", "gateway", "Thu hồi mọi phiên của người dùng"],
    ], [2900, 1300, 2100, 3300]),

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
    ("p", "Thuật toán gợi ý chạy trong reco-svc, áp dụng các cơ sở lý thuyết ở mục 2.8. Mục tiêu: mỗi lần người gán nhãn mở chợ, trả "
          "về danh sách dự án xếp theo **khả năng kiếm tiền của chính người đó** trong vài chục mili giây, không truy vấn cơ sở dữ "
          "liệu theo từng người trên đường xử lý, và tải lên cơ sở dữ liệu của project-svc không tăng theo số người đang lướt."),

    ("lb", "a) Luồng xử lý một trang chợ"),
    ("p", "Mỗi instance reco-svc giữ trong bộ nhớ toàn bộ dự án đang mở, nạp từ view chỉ đọc của project-svc mỗi 30 giây và ngay khi có "
          "sự kiện mở / đóng dự án – một truy vấn cho mỗi instance mỗi 30 giây, bất kể bao nhiêu người đang lướt. Khi nhận yêu cầu "
          "trang đầu, reco-svc chạy bốn bước:"),
    ("b", "**Lọc** (tầng lấy ứng viên): bỏ dự án người đó không làm được hoặc không nên thấy – chưa đủ cấp độ / uy tín (đọc từ claim của "
          "access token), chưa xác minh danh tính khi dự án yêu cầu, đã nộp bài, bị người thuê chặn, đã bấm \"không quan tâm\". Tập loại "
          "trừ nằm trong Redis, cập nhật bằng sự kiện."),
    ("b", "**Chấm điểm** (tầng xếp hạng): tính vector 21 đặc trưng cho từng cặp (người, dự án) rồi tính điểm theo công thức ở mục b."),
    ("b", "**Xếp lại**: áp luật đa dạng và chèn thẻ khám phá (mục d)."),
    ("b", "**Lưu phiên lướt**: 200 mã dự án đầu tiên kèm điểm được lưu nhị phân vào Redis 15 phút. Các trang sau chỉ đọc tiếp danh "
          "sách này bằng con trỏ, không chấm lại; danh sách không bao giờ bị sửa nên không lặp và không mất thẻ. Dự án mở sau lúc tạo "
          "danh sách được chèn tối đa vài thẻ lên đầu trang kế tiếp."),

    ("lb", "b) Công thức điểm"),
    ("p", "Điểm của dự án p với người u là thu nhập kỳ vọng trên mỗi phút công sức, nhân với xác suất người đó bắt đầu làm:"),
    ("ct", "điểm(u, p) = P(bắt đầu) × [ R × P(đạt) × P(lọt suất) / m ] × h × phạt"),
    ("b", "R – tiền thưởng một bài đạt. m – **số phút công sức ước tính** = số câu × trung vị số giây mỗi câu của dự án (chưa có dữ liệu "
          "thì lấy trung vị theo loại công cụ trên toàn chợ, rồi 20 giây). m không phải giới hạn thời gian làm bài; nó chỉ dùng để quy "
          "tiền thưởng về \"đồng mỗi phút\", để dự án 5.000 đ làm 5 phút đứng trên dự án 10.000 đ làm 30 phút."),
    ("b", "P(lọt suất) = min(1, số suất còn lại / (1 + số đối thủ × 0,6)) – số đối thủ là số bài đã nộp và đang làm, 0,6 là tỉ lệ đạt "
          "trung bình ước tính. Dự án sắp hết suất bị kéo xuống trước khi người làm phí công."),
    ("b", "P(bắt đầu), P(đạt) – lấy từ mô hình (mục c). Khi chưa có mô hình học máy: P(bắt đầu) ≈ mức hợp sở thích trung bình của bốn "
          "loại thẻ; P(đạt) ≈ bộ đếm đạt / trượt theo loại công cụ với tiên nghiệm Beta(1 + 2u, 1 + 2(1 − u)), u là uy tín quy về 0–1 "
          "(người uy tín cao xuất phát từ mức đạt cao hơn)."),
    ("b", "h – hệ số dự án mới: 1,5 khi dự án chưa đủ 200 người khác nhau thật sự thấy (đếm bằng HyperLogLog); sau đó "
          "h = 0,5 + 0,5 × (tỉ lệ thấy → bắt đầu của dự án / tỉ lệ trung bình của chợ), chặn trong [0,6; 1,4]."),
    ("b", "phạt – dự án người đó đã lướt qua mà không mở: lướt qua 1 lần nhân 0,5, từ 2 lần nhân 0,25, hồi phục tuyến tính về 1 sau 3 "
          "ngày; mở, thích, bắt đầu hay nộp bài xoá phạt. Dự án không bị ẩn – hết dự án khác thì vẫn hiện."),

    ("lb", "c) Hồ sơ sở thích, bảng hành vi và học máy"),
    ("p", "Mỗi người có các bộ đếm Beta (a, b) cho từng thẻ đã chạm thuộc bốn loại – lĩnh vực, ngôn ngữ, loại dữ liệu, loại công cụ – "
          "cùng bộ đếm đạt / trượt theo loại công cụ. Mức hợp của thẻ = (a + 1) / (a + b + 2). Mỗi hành vi cộng vào **mọi thẻ của dự án** "
          "theo {B:bang_hanh_vi}; trước khi cộng, mọi bộ đếm được quên dần với chu kỳ bán rã 90 ngày (quản trị viên chỉnh được)."),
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
    ("p", "Hồ sơ lưu theo kiểu kho đặc trưng: **một dòng mỗi người** trong bảng labeler_profile, các bộ đếm đóng gói nhị phân (mỗi thẻ "
          "10 byte: chỉ số thẻ 2 byte + a 4 byte + b 4 byte) kèm một mốc cập nhật chung. Với một triệu người, mỗi người khoảng 30 thẻ, "
          "bảng chỉ có một triệu dòng (~0,4–0,5 GB) thay vì 30 triệu dòng (~4–6 GB) nếu lưu mỗi (người, thẻ) một dòng. Hành vi từ "
          "giao diện đi qua Redis Stream, tiến trình nền gom theo người rồi cộng theo lô (khoá dòng theo thứ tự mã người để không "
          "deadlock); hành vi phía backend (bắt đầu, nộp, đạt, trượt) cộng trong giao dịch của consumer sự kiện tương ứng."),
    ("p", "**\"Học\" ở đây là học cách cân 21 dấu hiệu** để đoán hai xác suất P(bắt đầu | thấy thẻ) và P(đạt | đã bắt đầu); mức hợp "
          "sở thích chỉ là một trong các dấu hiệu. Vector 21 đặc trưng được ghi vào ClickHouse đúng lúc trả thẻ (nên mô hình học trên "
          "thông tin có trước khi người đó quyết định): thưởng (log), số suất, số đối thủ, P(lọt suất), số phút ước tính, số câu, mức "
          "hợp trung bình và bốn mức hợp từng loại thẻ, P(đạt) tiên nghiệm, uy tín, cấp độ, cờ dự án mới, số giờ tới hạn chót, giờ "
          "trong ngày, vị trí thẻ, cờ cần bài kiểm tra đầu vào, tỉ lệ thấy → bắt đầu của dự án, cờ đã từng làm loại việc này. Vị trí thẻ "
          "là đặc trưng khi học (người ta hay bấm thẻ đầu) nhưng đặt bằng 0 khi xếp, để mô hình không tự củng cố thứ tự cũ."),
    ("p", "ml-svc học lại mỗi đêm và **chọn mô hình theo lượng dữ liệu**: dưới 200.000 lượt hiện hoặc 5.000 lượt bắt đầu chỉ học hồi "
          "quy logistic; trên ngưỡng học thêm LightGBM và lấy bản có AUC cao hơn trên 20 % dữ liệu mới nhất. File mô hình là JSON (trọng "
          "số hoặc các cây), reco-svc tự tính trong C#. Bản mới phải hơn bản đang chạy ít nhất 0,005 AUC mới được thử A/B trên một nửa "
          "người dùng; sau tối thiểu 14 ngày, thắng có ý nghĩa thống kê về tỉ lệ thấy → bắt đầu trong 24 giờ thì thành bản chính thức, "
          "thua có ý nghĩa thì bỏ ngay, quá 28 ngày chưa phân thắng thua cũng bỏ."),

    ("lb", "d) Luật xếp lại"),
    ("b", "Trong mỗi khung 10 thẻ, tối đa 2 dự án của cùng một người thuê – một người thuê đăng nhiều dự án không chiếm hết màn hình."),
    ("b", "Không để 3 thẻ liền nhau cùng loại dữ liệu."),
    ("b", "Cứ 10 thẻ có 1 **thẻ khám phá**: dự án còn trong giai đoạn mới hoặc loại việc người đó chưa từng làm, chọn ngẫu nhiên có "
          "trọng số theo điểm với hạt ngẫu nhiên cố định theo phiên (tải lại trang không đổi thẻ)."),

    ("lb", "e) Ví dụ số"),
    ("p", "Người gán nhãn U có uy tín 80; lúc đăng ký chọn lĩnh vực y tế, ngôn ngữ tiếng Việt, loại dữ liệu ảnh; đã nộp một bài ảnh y "
          "tế và đạt. Bộ đếm (đã quên dần): y tế a = 3,5, b = 0,3 → mức hợp (3,5 + 1) / (3,8 + 2) = 0,776; tiếng Việt a = 2, b = 0 → "
          "0,75; ảnh a = 3,5, b = 0,3 → 0,776; công cụ khung chữ nhật chưa có → 0,5. Bộ đếm đạt theo công cụ khung chữ nhật: a = 2, "
          "b = 1. So hai dự án đang mở:"),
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
    ("p", "Dù Q thưởng gấp bốn lần và tiền mỗi phút cao hơn một chút, P vẫn xếp trên vì hợp sở thích của U hơn và đang trong giai đoạn "
          "dự án mới. Nếu U lướt qua P một lần mà không mở, điểm P còn 363 × 0,5 = 181 và Q lên trước ở lần làm mới kế tiếp. Nếu bộ đếm "
          "y tế a = 3,5 không được cập nhật thêm trong 45 ngày, lần đọc sau nó còn 3,5 × 0,5^(45/90) = 2,47."),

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

    ("lb", "g) Kết quả mô phỏng"),
    ("p", "Hệ thống chưa có người dùng thật nên hiệu quả của thuật toán được đo bằng **mô phỏng** (thư mục experiments/goi-y của đồ án), "
          "không phải bằng dữ liệu vận hành. Thế giới ảo có 2.000 người gán nhãn, mỗi người có sở thích, kỹ năng, độ nhạy với tiền và "
          "tốc độ làm **ẩn** – không chính sách nào nhìn thấy, chỉ thấy qua hành vi; mỗi ngày có khoảng 100 dự án mới, luôn khoảng 300–500 dự án "
          "đang mở; mô phỏng 30 ngày, mỗi người trung bình hai lần mở chợ mỗi ngày. Xác suất một người bắt đầu làm một thẻ do ta đặt: "
          "tăng theo mức hợp ẩn và theo tiền mỗi phút, giảm theo vị trí thẻ, cộng một nhiễu riêng từng cặp (người, dự án). Mô phỏng "
          "chạy đúng mã miền của reco-svc (chấm điểm, bộ đếm Beta, xếp lại, mô hình học máy) và mã học của ml-svc. Ba chính sách chạy trên "
          "cùng một thế giới (cùng hạt ngẫu nhiên), lặp với 3 hạt khác nhau và lấy trung bình:"),
    ("b", "**Mới nhất** – xếp theo thời điểm mở dự án, không cá nhân hoá."),
    ("b", "**G1** – công thức ở mục b với tham số mặc định (thẻ khám phá mỗi 10 thẻ, ngưỡng dự án mới 200 người thấy, hồi phục phạt "
          "lướt qua 3 ngày)."),
    ("b", "**Logistic** – chạy G1 10 ngày đầu để lấy dữ liệu, học hồi quy logistic trên dữ liệu đó, từ ngày 11 dùng mô hình học được."),
    ("p", "Kết quả giai đoạn ngày 11–30, lúc Logistic thực sự khác G1, nằm ở {B:bang_mo_phong_goi_y}; diễn biến theo ngày ở {H:goi_y_ti_le}. \"Tiền thực nhận mỗi phút\" là tổng "
          "tiền thưởng các bài đạt chia cho tổng phút công sức, tính cả bài trượt và bài bỏ dở. Độ phủ dự án mới tính trên các dự án mở từ "
          "ngày 11 đến hết ngày 29; dự án đã đủ suất trong 24 giờ được coi là đã phủ."),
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
    ("p", "Hai dòng AUC tính trên các lượt hiện thật từ ngày 11 đến ngày 29 do chính sách G1 sinh ra, nên không có cột \"Mới nhất\" "
          "(chính sách này không dùng mô hình). Khoảng thấp nhất–cao nhất giữa ba hạt của từng ô nằm ở experiments/goi-y/ket-qua/bang.md."),
    ("img", "h3_30_goi_y_ti_le_bat_dau.png", 5.6, "goi_y_ti_le", "Tỉ lệ thấy → bắt đầu và tiền thực nhận mỗi phút theo ngày trong mô phỏng"),
    ("p", "Nhận xét rút ra từ kết quả:"),
    ("b", "**G1 hơn \"Mới nhất\"** ở cả tỉ lệ bắt đầu (8,9 % so với 5,9 %) lẫn tiền kiếm được mỗi phút (4.353 so với 3.037 đồng, "
          "cao hơn khoảng 43 %), hơn ngay từ ngày đầu và cả ba hạt cùng chiều. Phần lớn lợi thế đến từ việc xếp theo tiền kỳ vọng mỗi "
          "phút, trong khi thế giới ảo được đặt là người làm nhạy với tiền – nên mức hơn này phụ thuộc giả định đó. Tỉ lệ bắt đầu của G1 "
          "không đi lên theo ngày (khoảng 8,5–9,2 % suốt 30 ngày), tức phần học hồ sơ sở thích đóng góp ít trong mô phỏng này; nguyên nhân chưa "
          "được kiểm chứng."),
    ("b", "**Logistic hơn G1 ở khả năng đoán người bắt đầu, không hơn ở tiền kiếm được.** Tỉ lệ thấy → bắt đầu 11,2 % so với 8,9 % (khoảng "
          "giữa các hạt không chồng nhau), AUC 0,67–0,69 so với 0,61–0,64. Nhưng tiền mỗi phút thấp hơn khoảng 3 % (4.217 so với 4.353, "
          "khoảng giữa các hạt chồng nhau một phần): mô hình học cách đoán \"bấm làm\", còn phần \"kiếm nhiều\" vẫn do công thức tiền "
          "R × P(đạt) × P(lọt suất) / m, không được học. AUC chỉ 0,6–0,7 vì thế giới có nhiễu riêng từng cặp mà không mô hình nào "
          "thấy được. LightGBM chưa được chạy trong mô phỏng (máy chạy chưa cài thư viện), nên nhánh chọn mô hình theo lượng dữ liệu "
          "ở mục c mới được thử đến phần logistic."),
    ("b", "**Dự án mới là chỗ G1 và Logistic thua rõ.** \"Mới nhất\" cho 95 % dự án mới được ≥ 100 người thấy và 99,8 % có người "
          "bắt đầu trong 24 giờ; G1 chỉ 42 % và 63 %, Logistic 37 % và 58 %. Lý do: dự án mới chưa có số liệu nên điểm chỉ dựa vào mức "
          "hợp trung tính và tiền mỗi phút, hút người xem về các dự án trả cao đã có tiếng; chỉ hệ số dự án mới 1,5 và thẻ khám phá kéo "
          "dự án mới lên."),
    ("img", "h3_31_goi_y_do_phu_du_an_moi.png", 6.4, "goi_y_do_phu", "Độ phủ dự án mới trong 24 giờ đầu: ba chính sách và các biến thể của G1"),
    ("p", "Trong {H:goi_y_do_phu}, nửa bên phải tắt từng thành phần của G1 (số liệu tính từ ngày 4): **tắt hệ số dự án mới 1,5** làm độ phủ sụp "
          "(dự án mới được ≥ 100 người thấy trong 24 giờ giảm từ 40 % xuống 23 %, có người bắt đầu từ 61 % xuống 28 %, dự án hết hạn mà "
          "chưa ai bắt đầu tăng từ 20 % lên 58 %, trung vị số người thấy trong 24 giờ từ 27 xuống 0); **tắt thẻ khám phá** ít đổi số "
          "người thấy nhưng giảm dự án có người bắt đầu từ 61 % xuống 57 % và tăng dự án hết hạn chưa ai làm từ 20 % lên 31 %, trong khi "
          "tỉ lệ bắt đầu và tiền mỗi phút gần như không đổi; **tắt phạt lướt qua** giảm độ phủ (≥ 100 người thấy còn 33 %) và tỉ lệ "
          "bắt đầu (8,4 %). Như vậy hệ số dự án mới là tham số quyết định độ phủ của người đăng mới; đồ án giữ giá trị 1,5 và ngưỡng 200 "
          "người thấy mà chưa thử giá trị khác, chỉ thử bật / tắt. Trong sản phẩm, tab \"Mới nhất\" nằm cạnh tab \"Dành cho bạn\" nên hai kênh "
          "bù nhau; mô phỏng này cho mỗi chính sách chạy một mình để đo riêng từng cái."),
    ("p", "**Hạn chế.** Thế giới do ta đặt (sở thích, kỹ năng, độ nhạy với tiền, thiên vị vị trí đều là giả định; ba hằng số của thế giới được "
          "chỉnh một lần theo lượt chạy thử của \"Mới nhất\" rồi không chỉnh thêm), nên số tuyệt đối không dự báo hệ thống thật – chỉ chiều so "
          "sánh giữa các chính sách trong cùng thế giới là có ý nghĩa, và chỉ với 3 hạt. Quy mô nhỏ (2.000 người, ngưỡng 200 người thấy "
          "tương đương 10 % dân số ảo; ở hệ thống lớn tỉ lệ này khác). Hành vi được đơn giản hoá: chỉ trang đầu 20 thẻ, mỗi phiên tối đa một "
          "lần bắt đầu, không tìm kiếm, uy tín cố định, chấm xong ngay. Mô hình chỉ học một lần sau 10 ngày (reco-svc thật học mỗi đêm và "
          "chỉ lên bản chính thức sau thử A/B tối thiểu 14 ngày). Mô phỏng chỉ để chọn hướng trước khi có người dùng thật, không thay thế thử "
          "nghiệm A/B."),

    ("h3", "3.3.6. Xử lý lỗi của việc nền theo từng luồng nghiệp vụ"),
    ("p", "Phần lớn việc phối hợp giữa các dịch vụ là việc nền chạy theo sự kiện (mục 2.2). Mục này đi qua sáu luồng nghiệp vụ chính, "
          "mỗi luồng theo thứ tự: luồng bình thường → chỗ có thể hỏng → người dùng thấy gì → hệ thống xử lý ra sao. Nguyên tắc chung: "
          "mỗi việc nền được thử lại 5 lần giãn cách (1, 3, 9, 27, 30 giây – khoảng 70 giây); vẫn hỏng thì sự kiện vào hàng lỗi, đội "
          "kỹ thuật nhận email; sự kiện **không bao giờ mất** và chạy lại bao nhiêu lần cũng chỉ có tác dụng một lần (Idempotent "
          "Consumer, khoá duy nhất trên bút toán). Các kết quả nghiệp vụ dự kiến (ví thiếu tiền, hết ngân sách) không phải lỗi mà là "
          "nhánh bình thường."),

    ("lb", "a) Đăng dự án và ký quỹ"),
    ("p", "Luồng bình thường: người thuê bấm Đăng → project-svc chuyển dự án sang \"Đang ký quỹ\" và phát yêu cầu → ledger-svc trừ ví, "
          "giữ tiền trong két ký quỹ của lần gửi duyệt đó → project-svc nhận kết quả, chuyển sang \"Chờ duyệt\" (hoặc tự duyệt). Ví "
          "không đủ tiền là nhánh bình thường: dự án về Nháp kèm lý do. Chỗ có thể hỏng: cơ sở dữ liệu của sổ tiền sập quá 70 giây "
          "đúng lúc đó – dự án đứng ở \"Đang ký quỹ\" cho tới khi đội kỹ thuật chạy lại hàng lỗi; người thuê vẫn bấm \"Huỷ gửi duyệt\" "
          "được. Nếu kết quả giữ tiền đến sau khi người thuê đã huỷ gửi duyệt, ledger-svc tự hoàn tiền của lần gửi đó khi nhận sự kiện "
          "\"dự án về Nháp\"; mỗi lần gửi duyệt có két riêng nên tiền của lần cũ không bao giờ lẫn sang lần mới."),

    ("lb", "b) Chấm điểm và trả thưởng"),
    ("p", "Luồng bình thường: đợt thu bài đóng → quality-svc đọc bài nộp qua gRPC, chấm, phát kết quả → ledger-svc chuyển tiền từ két "
          "ký quỹ vào ví những người đạt trong số suất, project-svc ghi đạt / trượt vào từng bài. Hai bên nhận cùng một sự kiện qua hai "
          "hàng đợi riêng, nên project-svc chậm không làm người làm chậm nhận tiền. Chỗ có thể hỏng: (1) cơ sở dữ liệu của sổ tiền sập "
          "– người làm đạt mà ví chưa tăng; chạy lại thì mỗi bài chỉ được cộng một lần nhờ khoá duy nhất theo bài; (2) két đã đóng hoặc "
          "đã trả đủ suất mà còn bài đạt – không phải lỗi kỹ thuật, thử lại vô ích, nên hệ thống ghi nhận đúng một lần và báo đội kỹ "
          "thuật kiểm tra thay vì quay vòng trong hàng lỗi; (3) két không đủ tiền trả một bài – chỉ xảy ra khi sổ đã lệch vì lỗi "
          "phần mềm, hệ thống chọn dừng (vào hàng lỗi) thay vì để két âm. Thứ tự sự kiện \"trả thưởng\" và \"dự án kết thúc\" có thể "
          "đảo do đi qua hai hàng đợi; két ở trạng thái \"đang đóng\" và chỉ hoàn phần dư khi đã trả đủ."),

    ("lb", "c) Cổng link"),
    ("p", "Luồng bình thường: khách mở link rút gọn, trả lời một câu → gate-svc chấm ngay, ghi lượt hợp lệ vào Redis Stream bằng một "
          "script nguyên tử (trừ ngân sách, đếm nhãn mỗi mẫu) rồi chuyển khách tới link đích → tiến trình relay đẩy lượt sang Kafka → "
          "ledger-svc trả tiền cho người tạo link, project-svc thêm nhãn vào kết quả. Khách không bao giờ phải chờ cơ sở dữ liệu. Chỗ "
          "có thể hỏng: Kafka hoặc cơ sở dữ liệu bên nhận sập – lượt nằm lại trong stream / topic, bên nhận chỉ commit offset sau khi "
          "ghi xong, sống lại thì đọc tiếp, không mất lượt nào; một gate-svc chết giữa chừng thì instance khác nhận lại các mục chờ "
          "quá lâu. Một lượt xử lý mãi không được trong khi cơ sở dữ liệu vẫn sống (dữ liệu hỏng) được để riêng sang topic lỗi kèm "
          "email cho đội kỹ thuật, các lượt khác vẫn chạy. Gửi lại không trả tiền hai lần nhờ khoá duy nhất theo mã lượt (clickId)."),

    ("lb", "d) Thông báo"),
    ("p", "Luồng bình thường: mọi dịch vụ phát sự kiện nghiệp vụ → notification-svc ghi thông báo trong ứng dụng và ghi \"cần gửi "
          "email\" → tiến trình gửi thư chạy riêng, tự thử lại. Máy chủ email sập không làm việc nền nào kẹt. Chỗ có thể hỏng: cơ sở "
          "dữ liệu thông báo sập quá 70 giây – thông báo trong lúc đó vào hàng lỗi, kể cả thư xác thực email và đặt lại mật khẩu "
          "(người dùng bấm \"Gửi lại\" là nhận được khi cơ sở dữ liệu lên). Thông báo gửi cho cả một nhóm người dùng được lưu **một "
          "dòng** và ghép theo vai trò lúc đọc, nên gửi cho một triệu người không sinh một triệu dòng ghi trong một việc nền."),

    ("lb", "e) Hành vi gợi ý"),
    ("p", "Luồng bình thường: giao diện gom lượt hiện / mở / bỏ qua theo lô gửi lên reco-svc (mỗi lượt kèm mã sự kiện để bỏ trùng) → "
          "Redis Stream → relay cộng vào hồ sơ sở thích và ghi ClickHouse; các hành vi phía backend (bắt đầu, nộp, đạt, trượt) đi qua "
          "RabbitMQ. Chỗ có thể hỏng: cơ sở dữ liệu hoặc Redis của reco-svc sập – hồ sơ tạm thiếu vài hành vi và chợ dự án báo lỗi; "
          "giao diện tự chuyển sang danh sách dự phòng của project-svc nên người gán nhãn vẫn tìm được việc. Mất một ít tín hiệu sở "
          "thích chỉ làm gợi ý kém chính xác một chút, không ảnh hưởng tiền hay nhãn."),

    ("lb", "f) Bản xem trước dữ liệu"),
    ("p", "Luồng bình thường: dự án bắt đầu chạy → project-svc phát yêu cầu tạo bản xem trước → media-svc tạo ảnh thu nhỏ hoặc clip "
          "15 giây dùng chung cho mọi người lướt và lưu vào MinIO. Chỗ có thể hỏng: kho file sập – thư viện kho file tự thử thêm, "
          "kho phải sập quá khoảng 4–5 phút mới làm việc này vào hàng lỗi. Hậu quả nhẹ: thẻ dự án tạm không có hình xem trước; lần "
          "đầu có người xem, media-svc tự tạo tại chỗ."),

    ("p", "Ngoài sự cố hạ tầng, việc nền chỉ còn kẹt khi triển khai hai dịch vụ lệch phiên bản (bên gửi lên bản mới có thêm trường "
          "trước bên nhận). Hợp đồng sự kiện có số phiên bản và bên nhận kiểm chặt, nên tin sai khuôn vào hàng lỗi ngay thay vì bị "
          "hiểu sai; quy tắc triển khai là luôn đưa bên nhận lên trước."),
]
