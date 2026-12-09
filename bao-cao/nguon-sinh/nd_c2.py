# Chuong 2: Mot so co so de xay dung nen tang gan nhan du lieu cong dong.

KHOI = [
    ("h1", "Chương 2: Một số cơ sở để xây dựng nền tảng gán nhãn dữ liệu cộng đồng"),
    ("h2", "2.1. Kiến trúc microservice và các thành phần sử dụng trong hệ thống"),
    ("h3", "2.1.1. Giới thiệu kiến trúc microservice"),
    ("p", "Microservice [5] là phương pháp tổ chức phần mềm thành tập hợp các dịch vụ nhỏ, liên kết lỏng lẻo, mỗi dịch vụ đảm nhận "
          "một khả năng nghiệp vụ, sở hữu dữ liệu riêng, được phát triển và triển khai độc lập, giao tiếp với nhau qua các giao diện "
          "được định nghĩa rõ ràng (API đồng bộ hoặc thông điệp bất đồng bộ). Ranh giới mỗi dịch vụ thường trùng với một bounded "
          "context trong thiết kế hướng miền (Domain-Driven Design)."),
    ("li", "Ưu điểm của kiến trúc microservice:"),
    ("b", "Tính linh hoạt: mỗi dịch vụ do một nhóm nhỏ phụ trách, làm việc trong một phạm vi hẹp và được hiểu rõ, nên chu kỳ phát triển ngắn."),
    ("b", "Khả năng mở rộng độc lập: dịch vụ chịu tải cao được nhân bản riêng, không kéo theo các dịch vụ khác."),
    ("b", "Triển khai dễ dàng: đơn vị triển khai nhỏ, phù hợp tích hợp và phân phối liên tục, lỗi dễ khoanh vùng và khôi phục."),
    ("b", "Tự do công nghệ: mỗi dịch vụ chọn ngôn ngữ, framework và kho dữ liệu phù hợp nhất với bài toán của nó."),
    ("b", "Khả năng phục hồi: một dịch vụ gặp sự cố chỉ làm suy giảm một phần chức năng thay vì làm sập toàn bộ ứng dụng."),
    ("p", "Trong đồ án, kiến trúc microservice được áp dụng theo sáu nguyên tắc: mỗi dịch vụ một máy chủ cơ sở dữ liệu riêng; không "
          "gọi đồng bộ giữa các dịch vụ trên đường xử lý nóng; tiền không bao giờ đi qua giao dịch phân tán; đường ghi nóng phải mỏng, "
          "việc nặng đẩy sang tiến trình nền; học máy chỉ gợi ý, không tự quyết định nhãn cuối; mọi sự kiện đi qua outbox và mọi "
          "consumer đều idempotent."),

    ("h3", "2.1.2. Các thành phần và mẫu thiết kế microservice sử dụng trong hệ thống"),
    ("lb", "a) API Gateway"),
    ("p", "API Gateway là thành phần trung gian giữa client và các dịch vụ phía sau, đóng vai trò cửa vào duy nhất của hệ thống. "
          "Client chỉ biết một địa chỉ; gateway định tuyến yêu cầu tới đúng dịch vụ và xử lý các mối quan tâm xuyên suốt trước khi "
          "yêu cầu chạm tới nghiệp vụ."),
    ("li", "Chức năng chính của API Gateway:"),
    ("b", "Routing: chuyển tiếp yêu cầu tới dịch vụ tương ứng dựa trên đường dẫn và phương thức HTTP."),
    ("b", "Authentication: kiểm tra token của người dùng, từ chối sớm các yêu cầu không hợp lệ."),
    ("b", "Rate limiting: giới hạn số yêu cầu của mỗi người dùng hoặc mỗi địa chỉ IP trong một khoảng thời gian."),
    ("b", "Logging và tracing: gắn mã truy vết (correlation ID) để theo dõi một yêu cầu qua nhiều dịch vụ."),
    ("b", "CORS và các chính sách bảo mật chung cho mọi dịch vụ."),
    ("p", "Hệ thống dùng thư viện Ocelot làm API Gateway. Mỗi yêu cầu đi qua một chuỗi middleware cố định trước khi được định tuyến "
          "{H:gateway}: CORS, gắn correlation ID, giới hạn tần suất (bộ đếm dùng chung trong Redis để nhiều instance gateway đếm "
          "cùng nhau), chặn access token đã bị thu hồi, xác thực JWT và cuối cùng là định tuyến theo bảng ocelot.json."),
    ("img", "h2_1_gateway.png", 3.4, "gateway", "Chuỗi xử lý yêu cầu tại API Gateway của hệ thống"),

    ("lb", "b) Cơ sở dữ liệu riêng cho từng dịch vụ (database per service)"),
    ("p", "Mẫu database per service yêu cầu mỗi dịch vụ sở hữu dữ liệu của mình; dịch vụ khác không được đọc ghi trực tiếp vào bảng "
          "của nó. Có nhiều mức cô lập: dùng chung bảng, chung cơ sở dữ liệu khác schema, mỗi dịch vụ một cơ sở dữ liệu trên chung máy "
          "chủ, và mức cao nhất là mỗi dịch vụ một máy chủ cơ sở dữ liệu riêng. Hệ thống áp dụng mức cao nhất: mỗi dịch vụ có container "
          "PostgreSQL riêng với tài khoản riêng, nên một dịch vụ không có thông tin đăng nhập để chạm vào dữ liệu của dịch vụ khác."),
    ("p", "Khi một dịch vụ cần dữ liệu của dịch vụ khác, hệ thống dùng ba cách thay cho truy vấn chéo: (1) sự thật một chiều về chính "
          "người đang gọi (đã xác thực email, đã được duyệt xác minh danh tính) được đưa vào claim của access token; (2) dữ liệu cần đọc "
          "nhiều được chủ dữ liệu mở dưới dạng view chỉ đọc, bên đọc nạp vào bộ nhớ lúc khởi động; (3) việc chạy nền ít khi xảy ra "
          "thì hỏi thẳng chủ dữ liệu qua gRPC."),

    ("lb", "c) Transactional Outbox và Idempotent Consumer"),
    ("p", "Một dịch vụ thường phải vừa ghi dữ liệu vừa phát sự kiện cho dịch vụ khác. Nếu ghi xong mà phát sự kiện thất bại (hoặc "
          "ngược lại) thì hệ thống mất nhất quán. Mẫu Transactional Outbox [7] giải quyết bằng cách ghi sự kiện vào một bảng outbox "
          "trong **cùng giao dịch** với dữ liệu nghiệp vụ; một tiến trình nền đọc bảng outbox và gửi sang message broker, gửi thành "
          "công mới đánh dấu đã gửi {H:outbox}. Vì broker giao thông điệp theo kiểu ít nhất một lần, phía nhận dùng mẫu Idempotent "
          "Consumer: chèn mã sự kiện vào bảng processed_events trong cùng giao dịch xử lý, nếu trùng khoá thì sự kiện đã được xử lý "
          "và bỏ qua."),
    ("img", "h2_2_outbox.png", 6.5, "outbox", "Mẫu Transactional Outbox và Idempotent Consumer"),

    ("lb", "d) Saga"),
    ("p", "Saga [8] là chuỗi các giao dịch cục bộ trên nhiều dịch vụ, mỗi bước phát sự kiện kích hoạt bước tiếp theo; khi một bước thất "
          "bại, các bước bù trừ (compensating transaction) được chạy để đưa hệ thống về trạng thái nhất quán. Hệ thống dùng saga dạng "
          "biên đạo (choreography) – không có bộ điều phối trung tâm, mỗi dịch vụ phản ứng với sự kiện của dịch vụ khác. Ví dụ điển hình "
          "là saga đăng dự án: dự án chuyển sang chờ ký quỹ, sổ cái giữ tiền nếu đủ số dư, ngược lại trả dự án về trạng thái nháp "
          "{H:saga}."),
    ("img", "h2_3_saga.png", 6.4, "saga", "Saga đăng dự án và ký quỹ giữa project-svc và ledger-svc"),

    ("lb", "e) Khám phá dịch vụ"),
    ("p", "Trong kiến trúc microservice, vị trí các instance dịch vụ thay đổi liên tục nên cần cơ chế khám phá dịch vụ (service "
          "discovery). Hệ thống dùng khám phá phía máy chủ dựa trên DNS nội bộ của môi trường container: mỗi dịch vụ được gọi bằng tên "
          "(ví dụ project-svc), gateway ánh xạ tên này qua cấu hình DownstreamHosts. Khi triển khai lên Kubernetes, vai trò này do "
          "Service và DNS của cụm đảm nhận mà không phải sửa mã nguồn."),

    ("h3", "2.1.3. Giao tiếp giữa các thành phần trong kiến trúc microservice"),
    ("lb", "a) Giao tiếp đồng bộ"),
    ("p", "Giao tiếp đồng bộ xảy ra khi một bên gửi yêu cầu và chờ phản hồi trước khi xử lý tiếp. Hệ thống dùng hai phương thức "
          "đồng bộ:"),
    ("d", "**HTTP/REST**: là kiến trúc phổ biến để xây dựng dịch vụ web dựa trên giao thức HTTP. Mọi API mà frontend gọi đều là "
          "REST qua API Gateway, dữ liệu trao đổi dạng JSON, lỗi trả về theo chuẩn ProblemDetails kèm mã lỗi."),
    ("li", "Đặc điểm chính:"),
    ("b", "Stateless: mỗi yêu cầu mang đủ thông tin (kèm access token), máy chủ không giữ trạng thái phiên của client."),
    ("b", "Resource-based: dữ liệu và chức năng được tổ chức thành tài nguyên định danh bằng URI, ví dụ /projects/{id}/samples."),
    ("b", "HTTP methods: dùng GET, POST, PUT, PATCH, DELETE cho các thao tác trên tài nguyên."),
    ("d", "**gRPC** [9]: là framework gọi thủ tục từ xa hiệu năng cao, chạy trên HTTP/2 và dùng Protocol Buffers để tuần tự hoá dữ "
          "liệu. Hệ thống dùng gRPC cho các lời gọi nội bộ giữa dịch vụ ở việc chạy nền, ví dụ quality-svc (Python) đọc đề bài, bài "
          "nộp và nhãn của project-svc (C#) khi chấm {H:grpc}; mỗi lời gọi mang khoá nội bộ trong metadata."),
    ("li", "Đặc điểm chính:"),
    ("b", "Hiệu năng cao: HTTP/2 hỗ trợ nhiều luồng trên một kết nối, dữ liệu nhị phân gọn hơn JSON."),
    ("b", "Hợp đồng chặt: giao diện khai báo trong file .proto, sinh mã cho cả C# và Python, sai kiểu là lỗi biên dịch."),
    ("b", "Hỗ trợ streaming: dùng để trả toàn bộ nhãn của một dự án theo luồng mà không giữ hết trong bộ nhớ."),
    ("img", "h2_5_grpc.png", 6.0, "grpc", "Lời gọi gRPC nội bộ giữa quality-svc và project-svc"),

    ("lb", "b) Giao tiếp bất đồng bộ"),
    ("p", "Giao tiếp bất đồng bộ xảy ra khi một dịch vụ gửi thông điệp mà không chờ phản hồi. Cách này giảm phụ thuộc thời gian giữa "
          "các dịch vụ: dịch vụ nhận đang tắt thì thông điệp vẫn nằm trong hàng đợi và được xử lý khi nó khởi động lại. Hai hình thức "
          "thường gặp là hàng đợi thông điệp (message queue) và kiến trúc hướng sự kiện (event-driven), trong đó dịch vụ phát ra sự "
          "kiện \"điều gì đã xảy ra\" và các dịch vụ quan tâm tự đăng ký lắng nghe."),
    ("lbi", "- Giới thiệu RabbitMQ:"),
    ("p", "RabbitMQ [10] là message broker mã nguồn mở triển khai giao thức AMQP. Producer gửi thông điệp tới exchange; exchange định "
          "tuyến thông điệp vào các hàng đợi theo quy tắc binding; consumer nhận thông điệp từ hàng đợi và xác nhận (ack) sau khi xử "
          "lý xong. Hệ thống dùng một exchange kiểu topic tên datn.events; mỗi dịch vụ quan tâm tới một sự kiện có hàng đợi riêng tên "
          "dạng <dịch vụ>.<sự kiện>, thông điệp lỗi lặp lại được chuyển sang hàng đợi lỗi (dead-letter queue) {H:rabbitmq}."),
    ("li", "RabbitMQ bao gồm các thành phần chính:"),
    ("b", "Producer: thành phần gửi thông điệp, trong hệ thống là tiến trình OutboxPublisher của mỗi dịch vụ."),
    ("b", "Exchange: nhận thông điệp và định tuyến tới các hàng đợi; exchange kiểu topic định tuyến theo khoá (routing key) là tên sự kiện."),
    ("b", "Queue và Binding: hàng đợi lưu thông điệp cho tới khi được tiêu thụ; binding nối exchange với hàng đợi theo khoá định tuyến."),
    ("b", "Consumer: thành phần nhận và xử lý thông điệp, xác nhận sau khi giao dịch xử lý đã commit."),
    ("img", "h2_4_rabbitmq.png", 6.3, "rabbitmq", "Định tuyến sự kiện qua exchange datn.events của RabbitMQ"),
    ("lbi", "- Giới thiệu Apache Kafka:"),
    ("p", "Apache Kafka [34] là nền tảng lưu và truyền dòng sự kiện phân tán. Khác với RabbitMQ (thông điệp bị xoá khỏi hàng đợi khi "
          "consumer đã xác nhận), Kafka ghi thông điệp nối đuôi vào log trên đĩa, chia thành nhiều phân vùng (partition) và giữ trong "
          "một khoảng thời gian cấu hình; mỗi nhóm consumer tự ghi nhớ vị trí đã đọc (offset), nên consumer dừng rồi chạy lại vẫn đọc "
          "tiếp đúng chỗ. Hệ thống dùng Kafka cho một việc có khối lượng rất lớn là lịch sử request: gateway và các dịch vụ gọi ra bên "
          "ngoài ghi mỗi lần trao đổi vào topic request-log mà không chờ; admin-svc đọc topic theo lô và chỉ xác nhận offset sau khi "
          "đã ghi vào ClickHouse, nên ClickHouse tạm dừng thì bản ghi nằm lại ở Kafka chứ không mất. Sự kiện nghiệp vụ cần định "
          "tuyến tới từng dịch vụ vẫn đi qua RabbitMQ."),

    ("h2", "2.2. Ngôn ngữ và framework sử dụng xây dựng Frontend"),
    ("h3", "2.2.1. Giới thiệu về HTML, CSS và Tailwind CSS"),
    ("p", "HTML (HyperText Markup Language) là ngôn ngữ đánh dấu dùng để tạo và cấu trúc nội dung trang web; CSS (Cascading Style "
          "Sheets) mô tả cách hiển thị các phần tử HTML như màu sắc, font chữ, bố cục. Tailwind CSS [14] là framework CSS theo hướng "
          "utility-first: thay vì viết lớp CSS riêng cho từng thành phần, lập trình viên ghép các lớp tiện ích nhỏ (ví dụ flex, gap-4, "
          "text-sm) ngay trong mã giao diện."),
    ("li", "Các đặc điểm chính của Tailwind CSS:"),
    ("b", "Giao diện nhất quán nhờ hệ thống khoảng cách, màu sắc, cỡ chữ được định nghĩa sẵn."),
    ("b", "Chỉ sinh CSS cho các lớp thực sự được dùng, file CSS cuối cùng nhỏ."),
    ("b", "Hỗ trợ responsive và chế độ tối (dark mode) bằng tiền tố, ví dụ md:grid-cols-2, dark:bg-muted."),
    ("h3", "2.2.2. Giới thiệu về TypeScript"),
    ("p", "TypeScript [11] là ngôn ngữ lập trình mã nguồn mở do Microsoft phát triển, là tập cha của JavaScript có bổ sung hệ thống "
          "kiểu tĩnh. Mã TypeScript được biên dịch sang JavaScript để chạy trên trình duyệt. Trong đồ án, toàn bộ frontend viết bằng "
          "TypeScript, các kiểu dữ liệu trao đổi với backend (dự án, bài làm, tập nhãn) được khai báo thành type để trình biên dịch "
          "phát hiện sai sót từ sớm."),
    ("li", "Các tính năng chính của TypeScript:"),
    ("b", "Kiểm tra kiểu tĩnh cho biến, tham số, giá trị trả về; hỗ trợ kiểu hợp (union), kiểu tổng quát (generic)."),
    ("b", "Hỗ trợ lớp, interface, mô-đun và các tính năng ECMAScript mới nhất."),
    ("b", "Gợi ý mã và tái cấu trúc an toàn trong trình soạn thảo nhờ thông tin kiểu."),
    ("h3", "2.2.3. Giới thiệu về thư viện ReactJS"),
    ("p", "React [12] là thư viện JavaScript mã nguồn mở do Meta phát triển, dùng để xây dựng giao diện người dùng theo mô hình thành "
          "phần (component). Đồ án dùng React 19."),
    ("li", "Các đặc điểm chính của React:"),
    ("b", "Component-based: giao diện được chia thành các thành phần tái sử dụng, ví dụ khung làm bài, bảng câu hỏi, thẻ dự án."),
    ("b", "Virtual DOM: React so sánh cây giao diện mới với cây cũ và chỉ cập nhật phần thay đổi trên DOM thật."),
    ("b", "Luồng dữ liệu một chiều: dữ liệu truyền từ component cha xuống con qua props, giúp dễ theo dõi trạng thái."),
    ("b", "Hooks (useState, useEffect, useMemo...) để quản lý trạng thái và vòng đời trong component dạng hàm."),
    ("h3", "2.2.4. Giới thiệu về framework NextJS"),
    ("p", "Next.js [13] là framework dựa trên React do Vercel phát triển, cung cấp sẵn định tuyến, render phía máy chủ và tối ưu hoá "
          "build. Đồ án dùng Next.js 16 với App Router: mỗi thư mục trong src/app là một route, ví dụ /du-an/[id] là trang chi tiết dự "
          "án, /lam-viec/[id] là trang làm bài."),
    ("li", "Các tính năng chính của NextJS:"),
    ("b", "File-based routing: route được tạo bằng cách thêm thư mục và file page.tsx; hỗ trợ nhóm route và route động."),
    ("b", "Server-Side Rendering và Static Site Generation cho trang cần tải nhanh, kết hợp component phía client cho trang tương tác."),
    ("b", "Tự động chia mã (code splitting): mỗi trang chỉ tải phần JavaScript cần thiết."),
    ("b", "Hot Module Replacement và trình biên dịch Turbopack giúp phát triển nhanh."),
    ("h3", "2.2.5. Thư viện giao diện shadcn/ui và Radix UI"),
    ("p", "shadcn/ui [15] là bộ thành phần giao diện được sao chép trực tiếp vào mã nguồn dự án thay vì cài như một thư viện đóng gói; "
          "các thành phần được xây dựng trên Radix UI – thư viện thành phần không định kiểu, bảo đảm khả năng truy cập (accessibility) "
          "và điều khiển bằng bàn phím – và được định kiểu bằng Tailwind CSS. Nhờ đó giao diện của hệ thống (hộp thoại, bảng, menu, "
          "tab, thông báo) thống nhất mà vẫn tuỳ biến được hoàn toàn."),
    ("h3", "2.2.6. Một số thư viện hỗ trợ giao diện gán nhãn"),
    ("b", "*Konva và react-konva* [16]: thư viện vẽ trên canvas HTML5, dùng cho công cụ gán nhãn ảnh: vẽ khung bao (kể cả khung xoay), "
          "đa giác, đường gấp khúc, điểm mốc, mặt nạ; hỗ trợ phóng to, kéo thả và chọn đối tượng."),
    ("b", "*hls.js*: phát video theo chuẩn HLS trên trình duyệt; video mẫu được phát theo từng đoạn có watermark do media-svc chuẩn bị."),
    ("b", "*TanStack Query*: quản lý dữ liệu lấy từ server (cache, tải lại, đồng bộ trạng thái) cho các trang danh sách và chi tiết."),
    ("b", "*Recharts*: vẽ biểu đồ tiến độ, chất lượng, doanh thu; *dnd-kit*: kéo thả cho công cụ xếp hạng."),

    ("h2", "2.3. Ngôn ngữ và framework sử dụng xây dựng Backend"),
    ("h3", "2.3.1. Ngôn ngữ C# và nền tảng .NET 10"),
    ("p", "C# là ngôn ngữ lập trình hướng đối tượng, kiểu tĩnh do Microsoft phát triển; .NET là nền tảng mã nguồn mở, đa nền tảng để "
          "chạy ứng dụng C#. ASP.NET Core [17] là framework xây dựng ứng dụng web và API trên .NET. Đồ án dùng .NET 10 (bản hỗ trợ dài "
          "hạn) cho API Gateway và chín dịch vụ nghiệp vụ, tổ chức API theo kiểu Controller."),
    ("li", "Các đặc điểm chính của ASP.NET Core:"),
    ("b", "Dependency Injection có sẵn: các service, DbContext, client gRPC được đăng ký tập trung trong Program.cs và tiêm vào controller."),
    ("b", "Pipeline middleware: xác thực, phân quyền, xử lý lỗi được ghép thành chuỗi xử lý yêu cầu."),
    ("b", "Hosted service (BackgroundService) để chạy tiến trình nền: gửi outbox, nhận sự kiện RabbitMQ, worker chấm điểm, dọn dữ liệu."),
    ("b", "Hiệu năng cao với máy chủ Kestrel tích hợp, hỗ trợ gRPC trên cùng tiến trình."),
    ("p", "Dịch vụ có quy tắc nghiệp vụ phức tạp (project, ledger, payment, gate) được tách thành bốn project: Api, Domain, "
          "Infrastructure và Tests theo thiết kế hướng miền; Domain không tham chiếu thư viện hạ tầng nào nên kiểm thử được mà không "
          "cần cơ sở dữ liệu. Dịch vụ chủ yếu là CRUD tổ chức theo lớp Controllers – Services – Helpers."),
    ("h3", "2.3.2. Entity Framework Core"),
    ("p", "Entity Framework Core [18] là ORM của .NET, ánh xạ lớp C# thành bảng cơ sở dữ liệu, sinh câu SQL từ truy vấn LINQ và quản lý "
          "thay đổi lược đồ bằng migration. Hệ thống dùng EF Core với Npgsql cho PostgreSQL."),
    ("li", "Các đặc điểm chính của Entity Framework Core được sử dụng trong đề tài:"),
    ("b", "Code-first và migration: mỗi dịch vụ tự chạy migration của mình khi khởi động."),
    ("b", "Change tracking và Unit of Work: SaveChanges ghi mọi thay đổi (kể cả dòng outbox) trong một giao dịch."),
    ("b", "Khoá lạc quan bằng cột hệ thống xmin của PostgreSQL để chống ghi đè đồng thời; truy vấn SQL thô cho khoá dòng FOR UPDATE."),
    ("b", "Ánh xạ cột JSONB cho tập nhãn và nhãn đa hình."),
    ("h3", "2.3.3. Ocelot"),
    ("p", "Ocelot [6] là thư viện API Gateway mã nguồn mở cho .NET. Bảng định tuyến được khai báo trong file ocelot.json (đường dẫn "
          "ngoài, dịch vụ đích, phương thức, yêu cầu xác thực); Ocelot tích hợp với cơ chế xác thực của ASP.NET Core để kiểm tra JWT "
          "trước khi chuyển tiếp, và cho phép chèn middleware riêng của hệ thống (giới hạn tần suất, thu hồi phiên) vào pipeline."),
    ("h3", "2.3.4. Xác thực và phân quyền bằng JWT"),
    ("p", "JSON Web Token [19] là chuẩn mở để truyền thông tin xác thực dưới dạng chuỗi JSON đã ký số. Hệ thống phát access token "
          "sống 15 phút ký bằng thuật toán RS256: khoá riêng chỉ nằm ở identity-svc, khoá công khai được công bố qua tài liệu JWKS "
          "nên mọi dịch vụ tự kiểm tra chữ ký mà không phải hỏi lại identity-svc. Refresh token được xoay vòng mỗi lần làm mới; dùng "
          "lại một refresh token cũ bị coi là bị đánh cắp và cả phiên bị thu hồi."),
    ("li", "Các đặc điểm chính:"),
    ("b", "Xác thực (Authentication): đăng nhập bằng email hoặc username, xác thực hai lớp bằng mã TOTP, khoá ký RSA."),
    ("b", "Phân quyền dọc (RBAC): vai trò người thuê, người gán nhãn, người chia sẻ link, quản trị viên nằm trong claim role."),
    ("b", "Phân quyền ngang: quyền trên từng dự án kiểm tra theo bảng thành viên dự án, chống truy cập trái phép dữ liệu của người khác (BOLA)."),
    ("h3", "2.3.5. Ngôn ngữ Python và framework FastAPI"),
    ("p", "Python là ngôn ngữ có hệ sinh thái mạnh nhất cho xử lý dữ liệu và học máy. FastAPI [20] là framework xây dựng API hiệu năng "
          "cao trên chuẩn ASGI, khai báo kiểu dữ liệu bằng Pydantic và hỗ trợ lập trình bất đồng bộ (async/await). Đồ án dùng Python "
          "3.12 và FastAPI cho ba dịch vụ: quality-svc (chấm bài, uy tín, gian lận), ml-svc (nhúng câu, học mô hình gợi ý) và "
          "media-svc (phát file mẫu có watermark)."),
    ("li", "Các đặc điểm chính của FastAPI:"),
    ("b", "Kiểm tra dữ liệu vào ra tự động theo kiểu khai báo, sinh tài liệu OpenAPI."),
    ("b", "Hỗ trợ bất đồng bộ đầy đủ, phù hợp với các worker đọc RabbitMQ (aio-pika) và cơ sở dữ liệu (SQLAlchemy, asyncpg)."),
    ("h3", "2.3.6. Các thư viện xử lý dữ liệu và học máy"),
    ("b", "*NumPy và scikit-learn*: tính toán hình học cho thuật toán gộp nhãn (IoU đa giác, bỏ phiếu từng điểm ảnh của mặt nạ); mô hình hồi quy logistic cho gợi ý dự án."),
    ("b", "*LightGBM* [21]: mô hình cây tăng cường gradient học xác suất người gán nhãn bắt đầu và làm đạt một dự án, dùng xếp hạng chợ dự án."),
    ("b", "*fastembed*: chạy mô hình nhúng câu đa ngôn ngữ trên CPU để chấm câu trả lời mở theo nghĩa."),
    ("b", "*OpenCV, Pillow, PyAV*: xử lý ảnh, video và âm thanh để gắn watermark nổi và watermark chìm."),

    ("h2", "2.4. Cơ sở dữ liệu và lưu trữ"),
    ("h3", "2.4.1. PostgreSQL"),
    ("p", "PostgreSQL [23] là hệ quản trị cơ sở dữ liệu quan hệ mã nguồn mở, tuân thủ chuẩn SQL và nổi tiếng về độ tin cậy. Hệ thống "
          "dùng PostgreSQL 16 làm kho dữ liệu chính của mười một dịch vụ, mỗi dịch vụ một container riêng."),
    ("li", "Các đặc điểm chính của PostgreSQL được khai thác trong đề tài:"),
    ("b", "Giao dịch ACID, khoá dòng (SELECT … FOR UPDATE, SKIP LOCKED) và khoá tư vấn (advisory lock) để tránh xử lý trùng giữa nhiều worker."),
    ("b", "Kiểu JSONB lưu tập nhãn và nhãn đa hình; phân vùng HASH bảng mẫu và bảng nhãn theo dự án."),
    ("b", "Trigger chặn sửa, xoá lịch sử chuyển tiền của sổ cái; view kèm vai trò chỉ đọc để dịch vụ khác đọc dữ liệu được phép."),
    ("b", "Phần mở rộng pgvector lưu vector nhúng câu của ml-svc."),
    ("h3", "2.4.2. Redis"),
    ("p", "Redis [24] là kho dữ liệu khoá–giá trị lưu trên bộ nhớ, tốc độ truy xuất rất nhanh, hỗ trợ nhiều cấu trúc dữ liệu (string, "
          "hash, set, sorted set, stream, HyperLogLog) và thời gian sống cho từng khoá. Hệ thống dùng ba instance Redis tách biệt: bộ "
          "đếm giới hạn tần suất của gateway; phiên vượt link, mã token dùng một lần và chống trùng IP của gate-svc; bộ nhớ đệm feed "
          "gợi ý và hành vi người dùng của reco-svc."),
    ("h3", "2.4.3. ClickHouse"),
    ("p", "ClickHouse [25] là hệ quản trị cơ sở dữ liệu hướng cột, tối ưu cho truy vấn phân tích trên lượng dữ liệu lớn. Bảng lượt "
          "click của cổng vượt link chỉ ghi thêm hàng triệu dòng mỗi ngày và mọi truy vấn đều là thống kê theo thời gian, nên hệ thống "
          "lưu ở ClickHouse (bảng ReplacingMergeTree phân vùng theo tháng) thay vì PostgreSQL; hành vi người dùng trên chợ dự án dùng "
          "để học mô hình gợi ý cũng được lưu ở đây. Lịch sử request (mọi request người dùng gửi vào và mọi lần hệ thống gọi dịch vụ "
          "bên ngoài, giữ nguyên nội dung làm bằng chứng) và bảng thống kê theo ngày đã chốt cũng nằm ở đây. Hai bảng này chỉ được thêm: "
          "ClickHouse không có trigger, nên tài khoản của ứng dụng chỉ được cấp quyền đọc và thêm dòng, mọi lệnh sửa, xoá đều bị từ "
          "chối; lịch sử request tự hết hạn sau 30 ngày nhờ TTL của bảng, ClickHouse bỏ nguyên phần dữ liệu quá hạn chứ không xoá từng dòng."),
    ("h3", "2.4.4. MinIO"),
    ("p", "MinIO [26] là hệ thống lưu trữ đối tượng mã nguồn mở tương thích giao diện Amazon S3. Hệ thống lưu file mẫu (ảnh, âm thanh, "
          "video), file kết quả xuất, ảnh giấy tờ xác minh danh tính, ảnh đại diện và file mô hình học máy trong các bucket riêng. "
          "Client tải file lên thẳng MinIO bằng đường dẫn ký sẵn (presigned URL) nên dữ liệu lớn không đi qua các dịch vụ."),

    ("h2", "2.5. Công nghệ triển khai và vận hành"),
    ("h3", "2.5.1. Docker và Docker Compose"),
    ("p", "Docker [27] đóng gói ứng dụng cùng toàn bộ phụ thuộc thành image chạy được ở mọi môi trường; Docker Compose mô tả và khởi "
          "động một hệ thống nhiều container bằng một file cấu hình. Toàn bộ nền tảng – mười ba dịch vụ ứng dụng cùng PostgreSQL, "
          "Redis, ClickHouse, RabbitMQ, Kafka, MinIO, Mailpit và bộ ELK – được dựng bằng một lệnh docker compose. Một Dockerfile chung build "
          "mọi dịch vụ .NET trong một bước, các dịch vụ Python có Dockerfile riêng."),
    ("h3", "2.5.2. GitHub Actions"),
    ("p", "GitHub Actions [28] là dịch vụ tích hợp liên tục (CI) của GitHub. Mỗi lần đẩy mã, pipeline của đồ án build và chạy toàn bộ "
          "kiểm thử đơn vị .NET và Python, chạy bộ kiểm chứng mô hình TLA+, sau đó dựng cả hệ thống bằng Docker Compose và chạy toàn "
          "bộ kiểm thử đầu-cuối qua API thật; kết quả và log được lưu lại dưới dạng artifact."),
    ("h3", "2.5.3. Bộ công cụ ELK"),
    ("p", "Bộ công cụ Elastic [29] gồm Filebeat thu thập log từ các container, Elasticsearch lưu trữ và đánh chỉ mục, Kibana tìm kiếm và "
          "trực quan hoá. Mọi dịch vụ ghi log dạng JSON có kèm correlation ID, nhờ đó có thể lần theo một yêu cầu hoặc một sự kiện lỗi "
          "đi qua nhiều dịch vụ; thông điệp rơi vào hàng đợi lỗi cũng được ghi log mức Error để đội kỹ thuật tra cứu."),
    ("h3", "2.5.4. TLA+"),
    ("p", "TLA+ [30] là ngôn ngữ đặc tả hình thức do Leslie Lamport phát triển, dùng để mô tả và kiểm chứng các hệ thống đồng thời, phân "
          "tán; bộ kiểm chứng mô hình TLC duyệt mọi trạng thái có thể xảy ra để tìm vi phạm bất biến. Đồ án đặc tả dòng tiền khi đóng "
          "dự án bằng TLA+, nhờ đó phát hiện một kịch bản sự kiện đến lệch thứ tự khiến người gán nhãn có thể không được trả tiền và "
          "bổ sung trạng thái ký quỹ \"đang đóng\" để khắc phục."),

    ("h2", "2.6. Cơ sở lý thuyết về đảm bảo chất lượng nhãn"),
    ("h3", "2.6.1. Gộp nhãn theo đa số và câu hỏi vàng"),
    ("p", "Khi một mẫu được nhiều người gán nhãn độc lập, nhãn cuối được chọn theo đa số (majority vote): với công cụ phân loại là lớp "
          "được quá nửa số người chọn; với công cụ hình học, các khung hoặc đa giác của nhiều người được ghép cặp theo IoU rồi lấy kết "
          "quả đại diện; với chép lời, độ giống được đo bằng tỉ lệ lỗi ký tự CER; với câu trả lời mở, độ giống được đo bằng cosine giữa "
          "các vector nhúng câu. Câu hỏi vàng là câu đã biết đáp án, được trộn lẫn vào bài để người làm không phân biệt được; sai câu "
          "vàng là dấu hiệu làm ẩu hoặc gian lận."),
    ("p", "Hệ thống chấm mỗi bài làm theo công thức: tỉ lệ giống = ⌊100 × số câu giống đa số / số câu so được⌋; bài **đạt** khi tỉ lệ "
          "giống không nhỏ hơn ngưỡng t do người thuê chọn và trả lời đúng hết câu vàng kiểm tra. Khi dự án có ít hơn ba bài nộp, "
          "khái niệm đa số không còn ý nghĩa thống kê nên chỉ xét câu vàng."),
    ("h3", "2.6.2. Điểm uy tín của người gán nhãn"),
    ("p", "Mỗi người gán nhãn có một điểm uy tín thang 0–100, cập nhật dần sau mỗi bài được chấm bằng trung bình trượt có hệ số "
          "(exponential moving average). Trước hết tính điểm của riêng bài vừa chấm từ hai nguồn bằng chứng: tỉ lệ đúng câu vàng "
          "(đo trực tiếp) và tỉ lệ câu giống đa số; điểm bài = 100 × (w × tỉ lệ câu vàng + (1 − w) × tỉ lệ giống đa số) với w = 0,6, "
          "thiếu một nguồn thì dùng nguồn còn lại. Câu bỏ trống được tính là không giống đa số, nên bỏ qua câu khó không làm tăng điểm."),
    ("p", "Sau đó điểm mới = (1 − α) × điểm cũ + α × điểm bài; người mới bắt đầu từ điểm khởi đầu 70. Hệ số α phụ thuộc số câu được "
          "tính trong bài (câu vàng cộng câu so được với đa số): bài dưới 10 câu α = 0,1, từ 10 câu α = 0,2, từ 50 câu α = 0,3. Bài ít "
          "câu cho kết quả kém tin cậy nên chỉ kéo điểm một chút; bài nhiều câu kéo mạnh hơn; bài gần đây nặng hơn bài cũ nên điểm phản "
          "ánh phong độ hiện tại. Cách cập nhật này chỉ cần điểm cũ và kết quả của bài vừa chấm, không phải đọc lại toàn bộ lịch sử bài "
          "làm. Trọng số w, điểm khởi đầu, ba hệ số α và hai mốc số câu là cài đặt hệ thống quản trị viên chỉnh được."),
    ("h3", "2.6.3. Các mô hình đã cân nhắc nhưng không dùng"),
    ("p", "Mô hình Dawid–Skene [31] ước lượng đồng thời nhãn đúng của từng mẫu và ma trận nhầm lẫn của từng người gán nhãn bằng thuật "
          "toán Expectation–Maximization; thư viện Crowd-Kit [22] có sẵn cài đặt. Hệ số Krippendorff's alpha [32] α = 1 − Do / De đo mức "
          "đồng thuận đã trừ phần trùng hợp ngẫu nhiên. Đồ án đã cài đặt thử cả hai cùng Fleiss' kappa và STAPLE, sau đó bỏ khỏi bản "
          "cuối vì: (1) chúng không ảnh hưởng tới việc chấm và trả thưởng, chỉ để báo cáo; (2) Dawid–Skene chỉ áp dụng cho công cụ chọn "
          "một giá trị và cần mỗi người có đủ nhãn mới ước lượng ổn định, trong khi một bài làm thường ngắn; (3) các con số này khó "
          "giải thích cho người thuê và người gán nhãn so với tỉ lệ câu có đa số, tỉ lệ đúng câu vàng và tỉ lệ giống đa số."),

    ("h2", "2.7. Kết luận chương"),
    ("p", "Chương 2 đã trình bày các cơ sở lý thuyết và công nghệ để xây dựng nền tảng gán nhãn dữ liệu cộng đồng theo kiến trúc "
          "microservice. Đầu tiên là kiến trúc microservice cùng các thành phần và mẫu thiết kế được áp dụng: API Gateway, cơ sở dữ "
          "liệu riêng cho từng dịch vụ, Transactional Outbox, Idempotent Consumer, Saga và khám phá dịch vụ; các phương thức giao tiếp "
          "đồng bộ (REST, gRPC) và bất đồng bộ qua RabbitMQ và Kafka."),
    ("p", "Tiếp theo, chương đã giới thiệu các công nghệ frontend (HTML, CSS, Tailwind CSS, TypeScript, React, Next.js, shadcn/ui, Konva) "
          "và backend (C#, .NET 10, ASP.NET Core, Entity Framework Core, Ocelot, JWT, Python, FastAPI cùng các thư viện học máy). So với "
          "một hệ thống thông thường, đồ án sử dụng thêm nhiều loại kho dữ liệu theo đúng đặc điểm truy cập (PostgreSQL, Redis, "
          "ClickHouse, MinIO), các công cụ triển khai và vận hành (Docker, GitHub Actions, ELK) và kiểm chứng hình thức bằng TLA+. "
          "Cuối cùng là cơ sở lý thuyết về đảm bảo chất lượng nhãn: gộp đa số, câu hỏi vàng, điểm uy tín trung bình trượt và các mô "
          "hình đã cân nhắc. Đây là nền tảng để phân tích, thiết kế và cài đặt hệ thống ở chương tiếp theo."),
]
