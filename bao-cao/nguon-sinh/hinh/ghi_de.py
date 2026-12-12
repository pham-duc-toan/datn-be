# Ghi de mot so so do qua rong bang ban gon hon (chay SAU sinh_a/b/c).
import os

GOC = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(GOC, "..", "..", "hinh", "puml")
KIEU = open(os.path.join(OUT, "_kieu.txt"), encoding="utf-8").read()
LOP = KIEU + "\nset separator none\nhide empty members\nhide circle\nskinparam classAttributeIconSize 0\nskinparam classFontStyle bold\nskinparam packageStyle rectangle\n"
CSDL = KIEU + "\nset separator none\nhide circle\nhide empty methods\nskinparam classAttributeIconSize 0\n"
TT = KIEU + "\nskinparam responseMessageBelowArrow true\nautonumber \"0.\"\nskinparam maxMessageSize 120\nskinparam ParticipantPadding 2\n"
UC = KIEU

H = {}

H["h3_6_uc_cong_link"] = UC + r"""
left to right direction
actor "Người chia sẻ link" as SH
actor "Khách vượt link" as KV
rectangle "Module Cổng vượt link" {
  usecase "Rút gọn link (đơn, hàng loạt,\nQuick Link, API)" as L1
  usecase "Quản lý link và chiến dịch" as L2
  usecase "Xem thống kê doanh thu" as L3
  usecase "Mời giới thiệu" as L4
  usecase "Mở link rút gọn" as K1
  usecase "Giải bài gán nhãn ngắn\n(câu thật + câu vàng)" as K2
  usecase "Xác minh chống bot" as K3
  usecase "Nhận link đích" as K4
}
SH --> L1
SH --> L2
SH --> L3
SH --> L4
KV --> K1
K1 ..> K2 : <<include>>
K2 ..> K3 : <<include>>
K4 ..> K2 : <<extend>>
"""

H["h3_20_tk_dang_nhap_identity"] = LOP + r"""
left to right direction
class AuthController <<controller>> {
  +DangNhap(body)
  +XacThucHaiLop(body)
  +LamMoi(body)
  +DangXuat(body)
}
class AuthRequestValidator <<helper>> {
  +LaDangNhapHopLe(body)
}
class AuthService <<service>> {
  +DangNhapAsync(body)
  +XacThucHaiLopAsync(...)
  +LamMoiAsync(token)
  +DangXuatAsync(token)
  +MoPhienAsync(user)
}
class MatKhauService <<service>> {
  +Bam(user, mk)
  +Kiem(user, mk)
  +KiemGia(mk)
}
class TokenIssuer <<service>> {
  +TaoAccessToken(user)
  +TaoRefreshToken(phienId)
  +BamRefreshToken(token)
}
class SigningKeyProvider {
  +KhoaKy
  +KeyId
}
class MaTaiKhoanService <<service>> {
  +PhatThuThachHaiLopAsync()
}
class IdentityDbContext <<persistence>> {
  +Users
  +PhienDangNhaps
  +HaiLops
}
class LoginRequest <<dto>> {
  +Email
  +Password
}
class TokenResponse <<dto>> {
  +AccessToken
  +RefreshToken
  +ExpiresIn
}
AuthController --> AuthRequestValidator
AuthController --> AuthService
AuthController ..> LoginRequest
AuthController ..> TokenResponse
AuthService --> MatKhauService
AuthService --> TokenIssuer
AuthService --> MaTaiKhoanService
AuthService --> IdentityDbContext
TokenIssuer --> SigningKeyProvider
"""

H["h3_21_tt_dang_nhap"] = TT + r"""
actor "Người\ndùng" as U
participant "Client" as FE
participant "Gateway" as GW
participant "Auth\nController" as AC
participant "Auth\nService" as AS
participant "MatKhau\nService" as MK
participant "Token\nIssuer" as TI
database "Identity\nDb" as DB
U -> FE : nhập email, mật khẩu
FE -> GW : POST /auth/login
GW -> GW : correlationId,\nhạn mức theo IP
GW -> AC : chuyển tiếp
AC -> AC : LaDangNhapHopLe()
AC -> AS : DangNhapAsync()
AS -> DB : tìm User
DB --> AS : user
AS -> MK : Kiem(user, mk)
MK --> AS : kết quả
alt sai thông tin
  AS --> AC : SaiThongTin
  AC --> FE : 401
else bật 2FA
  AS --> AC : CanHaiLop
  AC --> FE : 200 challengeToken
else hợp lệ
  AS -> TI : TaoRefreshToken()
  AS -> DB : thêm PhienDangNhap
  AS -> TI : TaoAccessToken()
  TI --> AS : JWT RS256
  AS -> DB : SaveChanges()
  AS --> AC : TokenResponse
  AC --> FE : 200 token
end
FE -> FE : writeTokens()
FE -> GW : GET /me
GW --> FE : hồ sơ
FE --> U : trang tổng quan
"""

H["h3_24b_tt_ky_quy"] = TT + r"""
participant "project-svc\n(outbox)" as P
queue "Rabbit\nMQ" as MQ
participant "MoneyFlow\nService" as MF
database "Ledger\nDb" as LDB
participant "Escrow\nReserved\nProcessor" as EP
participant "Labeling\nProject" as LP
actor "Quản trị\nviên" as AD
P -> MQ : publish_requested
MQ -> MF : DatKyQuyAsync()
MF -> LDB : khoá ví người thuê\n(SELECT … FOR UPDATE)
MF -> LDB : SoDuAsync()
alt đủ tiền
  MF -> LDB : GhiAsync(DatKyQuy)
  MF -> LDB : ProjectEscrow,\nescrow.reserved
  LDB -> MQ : escrow.reserved
  MQ -> EP : XuLyAsync()
  EP -> LP : XacNhanDaKyQuy()
  LP -> LP : → Chờ duyệt
  AD -> LP : approve → Duyet()
  LP -> LP : → Đang chạy
  LP -> MQ : project.published
else thiếu tiền
  MF -> LDB : escrow.rejected
  LDB -> MQ : escrow.rejected
  MQ -> LP : về Nháp + lý do
end
"""

H["h3_26_tk_lam_bai_server"] = LOP + r"""
left to right direction
package "project-svc" {
  class TasksController <<controller>> {
    +BatDau(projectId)
    +Lay(attemptId)
    +Nop(attemptId, body)
    +BoBai(attemptId)
  }
  class LamBaiService <<service>> {
    +BatDauAsync(projectId)
    +LayAsync(attemptId)
    +NopAsync(attemptId, body)
    +BoBaiAsync(attemptId)
  }
  class LamBaiQueries <<helper>> {
    +KhoaDotAsync()
    +KhoaBaiAsync()
  }
  class IdentityDataClient <<gRPC client>> {
    +LookupUsers(ids)
  }
  class Attempt <<aggregate>> {
    +BatDau(...)
    +Nop(...)
    +HetHan()
  }
  class CollectionRound <<aggregate>> {
    +ConNhanBai()
  }
  class LabelAnnotation <<entity>> {
    +TaoTuBaiNop(...)
  }
  class ProjectEventPublisher {
    +Phat(AttemptSubmitted)
  }
  class ProjectDbContext <<persistence>>
}
package "Crowd.Labeling" {
  class LabelPayload {
    +Tao(schema, json)
    +KhopDapAn(...)
  }
  class LabelSchema {
    +Tools
  }
}
TasksController --> LamBaiService
LamBaiService --> LamBaiQueries
LamBaiService --> IdentityDataClient
LamBaiService --> Attempt
LamBaiService --> CollectionRound
LamBaiService --> LabelAnnotation
LamBaiService --> LabelPayload
LamBaiService --> ProjectEventPublisher
LamBaiService --> ProjectDbContext
LabelPayload --> LabelSchema
"""

H["h3_28_tk_cham_diem"] = LOP + r"""
left to right direction
package "project-svc" as PS {
  class ProjectService <<service>> {
    +KetThucSomAsync()
  }
  class BaiLamWorker <<background>>
  class ThuBaiService <<service>> {
    +DongThuBaiAsync()
    +GhiKetQuaChamAsync()
    +ThuChotAsync()
  }
  class "ProjectGradedProcessor" as PGP <<consumer>>
  class QualityDataService <<gRPC server>>
}
package "quality-svc (Python)" as QS {
  class processors <<module>> {
    +collection_finished()
    +thu_cham()
  }
  class project_client <<gRPC client>>
  class cham <<module>> {
    +cham_du_an()
    +chon_duoc_thuong()
  }
  class consensus <<module>> {
    +danh_gia()
  }
}
package "ledger-svc" as LS {
  class "ProjectGradedProcessor " as LGP <<consumer>>
  class MoneyFlowService <<service>> {
    +ChiThuongDuAnAsync()
  }
  class Earning <<entity>> {
    +ChoBaiDat()
  }
}
ProjectService --> ThuBaiService
BaiLamWorker --> ThuBaiService
PGP --> ThuBaiService
processors --> project_client
processors --> cham
cham --> consensus
project_client ..> QualityDataService : gRPC
LGP --> MoneyFlowService
MoneyFlowService --> Earning
ThuBaiService ..> processors : collection_finished
processors ..> LGP : project.graded
processors ..> PGP : project.graded
"""

H["h3_17_csdl_link_gate"] = CSDL + r"""
package "link_db (PostgreSQL)" as LDB {
  entity links {
    * id : uuid <<PK>>
    --
    owner_id : uuid
    code : varchar <<UQ>>
    destination_url, domain : varchar
    campaign_id : uuid <<FK>>
    password_hash : varchar
    expires_at : timestamptz
    status, status_reason : varchar
    creator_ip_hash : varchar
  }
  entity campaigns {
    * id : uuid <<PK>>
    --
    owner_id : uuid
    name : varchar
  }
  entity blocked_domains {
    * domain : varchar <<PK>>
    --
    reason : varchar
  }
  entity referrals {
    * referred_id : uuid <<PK>>
    --
    referrer_id : uuid
    status, flag_reasons : varchar
    claim_ip_hash : varchar
    decided_at : timestamptz
  }
  entity referral_codes {
    * user_id : uuid <<PK>>
    --
    code : varchar <<UQ>>
    created_at : timestamptz
  }
  entity api_keys {
    * user_id : uuid <<PK>>
    --
    prefix, key_hash : varchar
    created_at : timestamptz
  }
}
package "gate (ClickHouse + Redis + PostgreSQL)" as GDB {
  entity click_events {
    click_id : UUID
    event_time : DateTime
    kind, outcome : String
    link_id, owner_id, campaign_id, project_id : UUID
    label_count : UInt16
    revenue_vnd : Int64
    ip_hash_day, referrer_host : String
  }
  entity "Redis gate (AOF mỗi giây)" as redis_gate {
    gate:session:* : phiên vượt link
    gate:jti:* : token dùng một lần
    gate:ip:* : chống trùng IP
    gate:sample:*:n : số nhãn của mẫu, có trần
    gate:issued:* : tiền đã phát của dự án
    gate:events : stream, 2 nhóm đọc: Kafka và ClickHouse
  }
  entity "gate_db (PostgreSQL)" as gate_pg {
    outbox : chỉ cảnh báo kỹ thuật
    processed_events
  }
}
campaigns ||--o{ links
LDB -[hidden]down- GDB
"""

H["h3_18_csdl_notification_admin"] = CSDL + r"""
package "notification_db" as NDB {
  entity notifications {
    * id : uuid <<PK>>
    --
    user_id : uuid
    type, title, body, link : varchar
    amount_vnd : bigint
    merged_count : int
    read_at : timestamptz
    email_state : varchar
    email_cursor : uuid
  }
  entity email_preferences {
    * user_id : uuid <<PK>>
    * type : varchar <<PK>>
    --
    email_enabled : bool
  }
  entity transactional_emails {
    * id : uuid <<PK>>
    --
    to_email, subject : varchar
    body : varchar
    state : varchar
  }
  entity language_preferences {
    * user_id : uuid <<PK>>
    --
    language : varchar
    updated_at : timestamptz
  }
  entity broadcast_cursors {
    * user_id : uuid <<PK>>
    --
    read_upto : timestamptz
  }
}
package "admin_db" as ADB {
  entity settings {
    * key : varchar <<PK>>
    --
    value : jsonb
    version : int
  }
  entity setting_history {
    * id : bigint <<PK>>
    --
    key : varchar <<FK>>
    old_value, new_value : jsonb
    reason : varchar
  }
  entity workspace_templates {
    * id : uuid <<PK>>
    --
    code, name, modality : varchar
    description : varchar
    label_schema : jsonb
    suggested_redundancy : int
    suggested_unit_price_vnd : bigint
    active : bool
  }
  entity tags {
    * id : uuid <<PK>>
    --
    code, name, kind : varchar
    hidden : bool
    merged_into : varchar
  }
  entity announcements {
    * id : uuid <<PK>>
    --
    title, body, audience : varchar
    send_email : bool
    created_by : uuid
    created_at : timestamptz
  }
}
package "ClickHouse admin" as CHR {
  entity request_log {
    * id : UUID
    --
    time : DateTime64
    direction : String
    user_id, correlation_id : String
    status : Int32
    request : JSON
    response : JSON
  }
  entity thong_ke_ngay {
    * ngay : Date
    --
    12 chỉ số : Int64
    tong_hop_luc : DateTime64
    tong_hop_boi : String
    lan_tong_hop : UUID
  }
}
settings ||--o{ setting_history
NDB -[hidden]down- ADB
NDB -[hidden]right- CHR
"""

for ten, noi in H.items():
    with open(os.path.join(OUT, ten + ".puml"), "w", encoding="utf-8") as f:
        f.write("@startuml\n" + noi + "@enduml\n")
print("ghi de:", len(H))
