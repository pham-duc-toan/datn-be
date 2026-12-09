# Sinh file PlantUML phan A: chuong 1, 2, use case, kien truc tong the.
import os

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "hinh", "puml")
os.makedirs(OUT, exist_ok=True)

KIEU = r"""
!pragma layout smetana
skinparam dpi 180
skinparam defaultFontName "Times New Roman"
skinparam defaultFontSize 14
skinparam shadowing false
skinparam backgroundColor white
skinparam ArrowColor #2F2F2F
skinparam ArrowFontSize 13
skinparam roundCorner 8
skinparam actorBorderColor #2F2F2F
skinparam actorBackgroundColor #FFFFFF
skinparam usecaseBorderColor #2F2F2F
skinparam usecaseBackgroundColor #F2F7FC
skinparam rectangleBorderColor #2F2F2F
skinparam rectangleBackgroundColor #FFFFFF
skinparam componentBorderColor #2F2F2F
skinparam componentBackgroundColor #F2F7FC
skinparam databaseBorderColor #2F2F2F
skinparam databaseBackgroundColor #FFF7E6
skinparam queueBorderColor #2F2F2F
skinparam queueBackgroundColor #EEF7EE
skinparam nodeBorderColor #2F2F2F
skinparam nodeBackgroundColor #FAFAFA
skinparam packageBorderColor #555555
skinparam packageBackgroundColor #FCFCFC
skinparam classBorderColor #2F2F2F
skinparam classBackgroundColor #FFFFFF
skinparam classHeaderBackgroundColor #E4EDF7
skinparam classAttributeFontSize 13
skinparam noteBorderColor #999999
skinparam noteBackgroundColor #FFFDE7
skinparam sequenceLifeLineBorderColor #666666
skinparam sequenceParticipantBorderColor #2F2F2F
skinparam sequenceParticipantBackgroundColor #E4EDF7
skinparam sequenceGroupBorderColor #777777
skinparam sequenceArrowFontSize 13
skinparam sequenceMessageAlign left
"""

HINH = {}

HINH["h1_1_nguyen_khoi"] = r"""
actor "Người dùng" as U
rectangle "Ứng dụng nguyên khối (một tiến trình, triển khai một lần)" as APP {
  rectangle "Giao diện người dùng" as UI
  rectangle "Logic nghiệp vụ\nTài khoản · Dự án · Gán nhãn · Thanh toán · Chấm điểm" as BL
  rectangle "Tầng truy cập dữ liệu" as DAL
}
database "Cơ sở dữ liệu dùng chung" as DB
U --> UI
UI --> BL
BL --> DAL
DAL --> DB
"""

HINH["h1_2_soa"] = r"""
actor "Người dùng" as U
rectangle "Ứng dụng web" as WEB
rectangle "Ứng dụng di động" as MOB
rectangle "Enterprise Service Bus (ESB)\nđịnh tuyến · chuyển đổi thông điệp · điều phối" as ESB
rectangle "Dịch vụ\ntài khoản" as S1
rectangle "Dịch vụ\ndự án" as S2
rectangle "Dịch vụ\nthanh toán" as S3
database "Cơ sở dữ liệu\ndùng chung" as DB
U --> WEB
U --> MOB
WEB --> ESB
MOB --> ESB
ESB --> S1
ESB --> S2
ESB --> S3
S1 --> DB
S2 --> DB
S3 --> DB
"""

HINH["h1_3_microservice"] = r"""
actor "Người dùng" as U
rectangle "Ứng dụng web / di động" as C
rectangle "API Gateway" as GW
rectangle "Dịch vụ\ntài khoản" as S1
rectangle "Dịch vụ\ndự án" as S2
rectangle "Dịch vụ\nsổ cái" as S3
database "CSDL\ntài khoản" as D1
database "CSDL\ndự án" as D2
database "CSDL\nsổ cái" as D3
queue "Message broker (sự kiện)" as MQ
U --> C
C --> GW
GW --> S1
GW --> S2
GW --> S3
S1 --> D1
S2 --> D2
S3 --> D3
S1 ..> MQ
S2 ..> MQ
S3 ..> MQ
"""

HINH["h2_1_gateway"] = r"""
rectangle "Web app (Next.js)" as FE
rectangle "Trang vượt link (khách)" as KH
rectangle "API Gateway — Ocelot (cổng 8080)" as GW {
  rectangle "1. CORS" as A1
  rectangle "2. Gắn Correlation ID" as A2
  rectangle "3. Giới hạn tần suất" as A3
  rectangle "4. Chặn phiên đã thu hồi" as A4
  rectangle "5. Xác thực JWT (RS256)" as A5
  rectangle "6. Định tuyến theo ocelot.json" as A6
}
database "redis-gateway\n(bộ đếm tần suất)" as R
rectangle "identity-svc\n(JWKS)" as I
rectangle "project-svc" as P
rectangle "ledger-svc" as L
rectangle "... các dịch vụ khác" as O
FE --> A1
KH --> A1
A1 --> A2
A2 --> A3
A3 --> A4
A4 --> A5
A5 --> A6
A3 ..> R
A5 ..> I : tải khoá công khai
A6 --> P
A6 --> L
A6 --> O
"""

HINH["h2_2_outbox"] = r"""
participant "Dịch vụ phát" as S
database "CSDL phát\n(nghiệp vụ + outbox)" as DB
participant "OutboxPublisher" as OP
queue "RabbitMQ" as MQ
participant "Dịch vụ nhận" as C
database "CSDL nhận\n(processed_events)" as DB2
S -> DB : BEGIN
S -> DB : ghi thay đổi nghiệp vụ
S -> DB : ghi sự kiện vào outbox
S -> DB : COMMIT
loop định kỳ
  OP -> DB : đọc sự kiện chưa gửi
  OP -> MQ : publish (persistent)
  OP -> DB : ghi published_at
end
MQ -> C : giao sự kiện (ít nhất một lần)
C -> DB2 : BEGIN; INSERT processed_events
alt chưa xử lý
  C -> DB2 : xử lý nghiệp vụ; COMMIT
  C -> MQ : ack
else đã xử lý (trùng khoá)
  C -> MQ : ack, bỏ qua
end
"""

HINH["h2_3_saga"] = r"""
actor "Người thuê" as DN
participant "project-svc" as P
queue "RabbitMQ" as MQ
participant "ledger-svc" as L
actor "Quản trị viên" as AD
DN -> P : POST /projects/{id}/publish
P -> P : Nháp → Chờ ký quỹ (ghi outbox)
P -> MQ : project.publish_requested
MQ -> L : project.publish_requested
L -> L : khoá sổ cái, đọc số dư khả dụng
alt đủ tiền
  L -> L : bút toán business:available → escrow:project
  L -> MQ : escrow.reserved
  MQ -> P : escrow.reserved
  P -> P : Chờ ký quỹ → Chờ duyệt
  AD -> P : POST /projects/{id}/approve
  P -> P : Chờ duyệt → Đang chạy, mở đợt thu bài
  P -> MQ : project.published
else thiếu tiền
  L -> MQ : escrow.rejected
  MQ -> P : escrow.rejected
  P -> P : về Nháp kèm lý do (bước bù trừ)
end
note over P, L : Quá 72 giờ chưa duyệt → project.cancelled → ledger hoàn toàn bộ ký quỹ
"""

HINH["h2_4_rabbitmq"] = r"""
left to right direction
rectangle "project-svc" as P1
rectangle "quality-svc" as P3
rectangle "ledger-svc" as P2
rectangle "Exchange datn.events\n(kiểu topic)" as EX
queue "quality-svc.attempt-submitted" as Q1
queue "ledger-svc.project-graded" as Q2
queue "project-svc.escrow-reserved" as Q3
queue "Hàng đợi lỗi (.dlq)" as DLQ
rectangle "quality-svc\n(consumer)" as C1
rectangle "ledger-svc\n(consumer)" as C2
rectangle "project-svc\n(consumer)" as C3
P1 --> EX : attempt.submitted
P3 --> EX : project.graded
P2 --> EX : escrow.reserved
EX --> Q1
EX --> Q2
EX --> Q3
Q1 --> C1
Q2 --> C2
Q3 --> C3
Q2 ..> DLQ : lỗi lặp lại
"""

HINH["h2_5_grpc"] = r"""
left to right direction
rectangle "quality-svc (Python)\nworker chấm bài\n—\nstub sinh từ quality_data.proto\n(grpcio)" as C
rectangle "project-svc (C#)\nGrpc.AspNetCore — cổng 9102\n—\nQualityDataService\nInternalKeyInterceptor" as S
database "project_db" as DB
C --> S : HTTP/2 + Protocol Buffers\nGetProject · ListSubmittedAttempts\nStreamLabels (server streaming)\nmetadata x-internal-key
S --> DB
"""

# ------------------------------------------------------------------ use case
HINH["h3_1_uc_tong_quat"] = r"""
left to right direction
actor "Khách" as KHACH
actor "Thành viên" as TV
actor "Người thuê" as DN
actor "Người gán nhãn" as LB
actor "Người chia sẻ link" as SH
actor "Quản trị viên" as AD
actor "Khách vượt link" as KV
actor "Cổng thanh toán" as CTT
DN -|> TV
LB -|> TV
SH -|> TV
AD -|> TV
rectangle "Nền tảng gán nhãn dữ liệu cộng đồng" {
  usecase "Đăng ký tài khoản" as UC1
  usecase "Khôi phục mật khẩu" as UC3
  usecase "Đăng nhập / đăng xuất" as UC2
  usecase "Quản lý hồ sơ và bảo mật" as UC4
  usecase "Xem thông báo" as UC5
  usecase "Xác minh danh tính (CCCD)" as UC6
  usecase "Quản lý dự án gán nhãn" as UC7
  usecase "Nạp tiền, ví và hoá đơn" as UC8
  usecase "Xem kết quả, xuất dữ liệu" as UC9
  usecase "Lướt chợ dự án" as UC10
  usecase "Làm bài gán nhãn" as UC11
  usecase "Khiếu nại kết quả bài" as UC12
  usecase "Rút tiền" as UC13
  usecase "Quản lý link rút gọn" as UC14
  usecase "Vượt link (gán nhãn nhanh)" as UC15
  usecase "Duyệt dự án, xác minh,\nrút tiền, khiếu nại" as UC16
  usecase "Quản lý người dùng\nvà cài đặt hệ thống" as UC17
}
KHACH --> UC1
KHACH --> UC3
TV --> UC2
TV --> UC4
TV --> UC5
DN --> UC6
DN --> UC7
DN --> UC8
DN --> UC9
LB --> UC10
LB --> UC11
LB --> UC12
LB --> UC13
SH --> UC14
SH --> UC13
KV --> UC15
AD --> UC16
AD --> UC17
UC8 --> CTT
"""

HINH["h3_2_uc_du_an"] = r"""
left to right direction
actor "Người thuê" as DN
rectangle "Module Quản lý dự án gán nhãn" {
  usecase "Đăng nhập" as DNH
  usecase "Quản lý dự án" as QL
  usecase "Tạo dự án" as T1
  usecase "Cấu hình tập nhãn\n(công cụ, lớp, câu hỏi)" as T2
  usecase "Nạp dữ liệu mẫu\n(file, ZIP, JSON, nguồn ngoài)" as T3
  usecase "Tạo câu vàng và\nbài kiểm tra đầu vào" as T4
  usecase "Cấu hình thưởng, số suất,\nngưỡng đạt, hạn chót" as T5
  usecase "Đặt điều kiện tham gia,\nkênh phân phối, bảo vệ dữ liệu" as T6
  usecase "Quản lý thành viên\n(mời, mã mời, duyệt đơn)" as T7
  usecase "Đăng dự án (publish)" as T8
  usecase "Kiểm tra sẵn sàng" as T8A
  usecase "Ký quỹ" as T8B
  usecase "Tạm dừng, tiếp tục,\nkết thúc sớm, huỷ" as T9
  usecase "Theo dõi tiến độ và chất lượng" as T10
  usecase "Xem kết quả gộp,\nsửa kết quả cuối" as T11
  usecase "Xuất dữ liệu\n(JSON, CSV, COCO, YOLO...)" as T12
}
DN --> QL
QL ..> DNH : <<include>>
T1 ..> QL : <<extend>>
T2 ..> QL : <<extend>>
T3 ..> QL : <<extend>>
T4 ..> QL : <<extend>>
T5 ..> QL : <<extend>>
T6 ..> QL : <<extend>>
T7 ..> QL : <<extend>>
T8 ..> QL : <<extend>>
T9 ..> QL : <<extend>>
T10 ..> QL : <<extend>>
T11 ..> QL : <<extend>>
T12 ..> QL : <<extend>>
T8 ..> T8A : <<include>>
T8 ..> T8B : <<include>>
"""

HINH["h3_3_uc_lam_bai"] = r"""
actor "Người gán nhãn" as LB
rectangle "Module Làm bài gán nhãn" {
  usecase "Đăng nhập" as DNH
  usecase "Làm bài gán nhãn" as LBN
  usecase "Lướt chợ dự án\n(gợi ý cá nhân hoá)" as U1
  usecase "Xem chi tiết và\nmẫu xem trước" as U2
  usecase "Tham gia dự án\n(công khai, mã mời, xin duyệt)" as U3
  usecase "Ký cam kết NDA" as U4
  usecase "Làm bài kiểm tra đầu vào" as U5
  usecase "Bắt đầu bài làm" as U6
  usecase "Gán nhãn từng câu\n(phân loại, khung, span,\nchép lời, so sánh cặp...)" as U7
  usecase "Lưu nháp, bỏ qua câu" as U8
  usecase "Báo lỗi mẫu" as U9
  usecase "Nộp bài" as U10
  usecase "Xem kết quả bài" as U11
  usecase "Khiếu nại bài" as U12
}
LB --> LBN
LBN ..> DNH : <<include>>
U1 ..> LBN : <<extend>>
U2 ..> LBN : <<extend>>
U3 ..> LBN : <<extend>>
U6 ..> LBN : <<extend>>
U11 ..> LBN : <<extend>>
U3 ..> U4 : <<include>>
U5 ..> U3 : <<extend>>
U7 ..> U6 : <<include>>
U8 ..> U7 : <<extend>>
U9 ..> U7 : <<extend>>
U10 ..> U6 : <<include>>
U12 ..> U11 : <<extend>>
"""

HINH["h3_4_uc_tai_chinh"] = r"""
left to right direction
actor "Người thuê" as DN
actor "Người gán nhãn" as LB
actor "Quản trị viên" as AD
actor "Cổng thanh toán\n(VNPay, MoMo, ZaloPay)" as CTT
rectangle "Module Ví và thanh toán" {
  usecase "Nạp tiền vào ví" as N1
  usecase "Xem số dư khả dụng\nvà số dư ký quỹ" as N2
  usecase "Xem lịch sử giao dịch" as N3
  usecase "Xuất hoá đơn phí dịch vụ" as N4
  usecase "Xem thống kê thu nhập" as N5
  usecase "Yêu cầu rút tiền" as N6
  usecase "Duyệt nạp chuyển khoản" as N7
  usecase "Duyệt lệnh rút tiền" as N8
  usecase "Đối soát sổ cái" as N9
}
DN --> N1
DN --> N2
DN --> N3
DN --> N4
LB --> N2
LB --> N3
LB --> N5
LB --> N6
AD --> N7
AD --> N8
AD --> N9
N1 --> CTT
N8 --> CTT
"""

HINH["h3_5_uc_quan_tri"] = r"""
left to right direction
actor "Quản trị viên" as AD
rectangle "Module Quản trị hệ thống" {
  usecase "Đăng nhập" as DNH
  usecase "Quản trị hệ thống" as QT
  usecase "Duyệt dự án trước khi chạy" as A1
  usecase "Duyệt xác minh danh tính" as A3
  usecase "Khoá / mở tài khoản, gỡ 2FA" as A4
  usecase "Phân xử khiếu nại bài làm" as A5
  usecase "Xử lý hồ sơ nghi gian lận" as A6
  usecase "Quản lý cài đặt hệ thống" as A7
  usecase "Quản lý mẫu bài toán và thẻ" as A8
  usecase "Xử lý việc cần làm tay" as A9
  usecase "Xem lịch sử request, thống kê" as A10
  usecase "Gửi thông báo toàn hệ thống" as A11
  usecase "Kiểm duyệt link, tên miền cấm" as A12
  usecase "Giải mã watermark tìm nguồn rò rỉ" as A13
}
AD --> QT
QT ..> DNH : <<include>>
A1 ..> QT : <<extend>>
A3 ..> QT : <<extend>>
A4 ..> QT : <<extend>>
A5 ..> QT : <<extend>>
A6 ..> QT : <<extend>>
A7 ..> QT : <<extend>>
A8 ..> QT : <<extend>>
A9 ..> QT : <<extend>>
A10 ..> QT : <<extend>>
A11 ..> QT : <<extend>>
A12 ..> QT : <<extend>>
A13 ..> QT : <<extend>>
"""

HINH["h3_6_uc_cong_link"] = r"""
actor "Người chia sẻ link" as SH
actor "Khách vượt link" as KV
rectangle "Module Cổng vượt link" {
  usecase "Rút gọn link\n(đơn, hàng loạt, Quick Link, API)" as L1
  usecase "Quản lý link và chiến dịch" as L2
  usecase "Xem thống kê doanh thu" as L3
  usecase "Mời giới thiệu" as L4
  usecase "Mở link rút gọn" as K1
  usecase "Giải bài gán nhãn ngắn\n(câu thật + câu vàng)" as K2
  usecase "Xác minh chống bot" as K3
  usecase "Nhận link đích" as K4
  usecase "Báo cáo link vi phạm" as K5
}
SH --> L1
SH --> L2
SH --> L3
SH --> L4
KV --> K1
KV --> K5
K1 ..> K2 : <<include>>
K2 ..> K3 : <<include>>
K4 ..> K2 : <<extend>>
"""

HINH["h3_7_kien_truc"] = r"""
top to bottom direction
rectangle "Trình duyệt" as CL {
  rectangle "Web app (Next.js)" as FE
  rectangle "Trang vượt link (khách)" as KH
}
rectangle "API Gateway (Ocelot)\nJWT · giới hạn tần suất · thu hồi phiên" as GW
database "redis-gateway" as RGW
rectangle "Dịch vụ nghiệp vụ (mỗi dịch vụ một CSDL riêng)" as SVC {
  rectangle "identity\n(C#)" as ID
  rectangle "project\n(C#)" as PR
  rectangle "ledger\n(C#)" as LE
  rectangle "payment\n(C#)" as PA
  rectangle "link\n(C#)" as LI
  rectangle "gate\n(C#)" as GA
  rectangle "notification\n(C#)" as NO
  rectangle "admin\n(C#)" as AD
  rectangle "reco\n(C#)" as RE
  rectangle "quality\n(Python)" as QU
  rectangle "ml\n(Python)" as ML
  rectangle "media\n(Python)" as ME
  ID -[hidden]right- PR
  PR -[hidden]right- LE
  LE -[hidden]right- PA
  LI -[hidden]right- GA
  GA -[hidden]right- NO
  NO -[hidden]right- AD
  RE -[hidden]right- QU
  QU -[hidden]right- ML
  ML -[hidden]right- ME
  ID -[hidden]down- LI
  LI -[hidden]down- RE
}
queue "RabbitMQ — exchange datn.events" as MQ
queue "Kafka — topic request-log\n(lịch sử request)" as KF
rectangle "Lưu trữ" as ST {
  database "PostgreSQL" as PG
  database "Redis" as RD
  database "ClickHouse" as CH
  database "MinIO" as MI
  PG -[hidden]right- RD
  RD -[hidden]right- CH
  CH -[hidden]right- MI
}
rectangle "Cổng thanh toán\nVNPay · MoMo · ZaloPay" as CTT
rectangle "ELK\nFilebeat → Elasticsearch\n→ Kibana" as ELK
CL -down-> GW
GW .right.> RGW
GW -down-> SVC
SVC <-down-> MQ
MQ -[hidden]down- ST
MQ -[hidden]right- KF
GW .down.> KF
SVC .down.> KF
KF .down.> CH
SVC -down-> ST
SVC <-right-> CTT
SVC .left.> ELK : log JSON
"""

for ten, noi_dung in HINH.items():
    with open(os.path.join(OUT, ten + ".puml"), "w", encoding="utf-8") as f:
        f.write("@startuml\n" + KIEU + noi_dung + "@enduml\n")
with open(os.path.join(OUT, "_kieu.txt"), "w", encoding="utf-8") as f:
    f.write(KIEU)
print("A:", len(HINH))
