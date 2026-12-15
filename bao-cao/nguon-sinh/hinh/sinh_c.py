# Sinh file PlantUML phan C: bieu do lop thiet ke va bieu do tuan tu cua 4 chuc nang.
import os

GOC = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(GOC, "..", "..", "hinh", "puml")
KIEU = open(os.path.join(OUT, "_kieu.txt"), encoding="utf-8").read()
LOP = KIEU + "\nset separator none\nhide empty members\nhide circle\nskinparam classAttributeIconSize 0\nskinparam classFontStyle bold\nskinparam packageStyle rectangle\n"
TT = KIEU + "\nskinparam responseMessageBelowArrow true\nautonumber \"0.\"\nskinparam maxMessageSize 150\nskinparam ParticipantPadding 4\n"

HINH = {}

# ====================================================================== 1. DANG NHAP
HINH["h3_19_tk_dang_nhap_client"] = LOP + r"""
top to bottom direction
package "Client (Next.js)" {
  class LoginPage <<page>> {
    -identifier: string
    -password: string
    -challenge: TwoFactorChallenge?
    +onSubmit()
    +onVerifyCode()
  }
  class AuthProvider <<context>> {
    -status: string
    -me: Me
    -accessToken: string
    +login(email, password)
    +verifyTwoFactor(challengeToken, code, recoveryCode)
    +logout()
    +loadMe()
  }
  class ApiClient <<lib/api.ts>> {
    +api(path, options)
    +refreshTokens()
  }
  class TokenStore <<lib/tokens.ts>> {
    +readTokens(): TokenPair
    +writeTokens(pair)
    +onTokensChange(listener)
    +decodeClaims(token)
  }
}
package "API Gateway (Ocelot)" {
  class CorrelationIdMiddleware {
    +InvokeAsync(context)
  }
  class GioiHanTanSuat <<middleware>> {
    -LaDuongXacThuc(path): bool
    -Ip(context): string
    +UseGioiHanTanSuat()
  }
  class ThuHoiPhienMiddleware {
    +InvokeAsync(context)
  }
  class ThuHoiPhienStore {
    +DaThuHoi(userId, issuedAt): bool
  }
  class OcelotRouter <<framework>> {
    +ChuyenTiep(route)
  }
}
LoginPage --> AuthProvider
AuthProvider --> ApiClient
AuthProvider --> TokenStore
ApiClient --> TokenStore
ApiClient ..> CorrelationIdMiddleware : HTTP
CorrelationIdMiddleware --> GioiHanTanSuat
GioiHanTanSuat --> ThuHoiPhienMiddleware
ThuHoiPhienMiddleware --> ThuHoiPhienStore
ThuHoiPhienMiddleware --> OcelotRouter
"""

HINH["h3_20_tk_dang_nhap_identity"] = LOP + r"""
left to right direction
class AuthController <<controller>> {
  +DangNhap(LoginRequest)
  +XacThucHaiLop(TwoFactorVerifyRequest)
  +LamMoi(RefreshRequest)
  +DangXuat(RefreshRequest)
}
class AuthRequestValidator <<helper>> {
  +LaDangNhapHopLe(body, settings): bool
}
class AuthService <<service>> {
  +DangNhapAsync(body): DangNhapKetQua
  +XacThucHaiLopAsync(challenge, code, recovery)
  +LamMoiAsync(refreshToken): TokenResponse
  +DangXuatAsync(refreshToken)
  +MoPhienAsync(user): TokenResponse
  -TaoResponseAsync(user, refreshToken)
}
class MatKhauService <<service>> {
  +Bam(user, password): string
  +Kiem(user, password): PasswordVerificationResult
  +KiemGia(password)
}
class TokenIssuer <<service>> {
  +TaoAccessToken(user, claims...): string
  +TaoRefreshToken(phienId): string
  +BamRefreshToken(token): string
  +DocPhien(token, out phienId): bool
}
class SigningKeyProvider {
  +KhoaKy: RsaSecurityKey
  +KeyId: string
}
class MaTaiKhoanService <<service>> {
  +PhatThuThachHaiLopAsync(userId, ttl): string
}
class IdentityDbContext <<persistence>> {
  +Users: DbSet<User>
  +PhienDangNhaps: DbSet<PhienDangNhap>
  +HaiLops: DbSet<HaiLop>
}
class LoginRequest <<dto>> {
  +Email: string
  +Password: string
}
class TokenResponse <<dto>> {
  +AccessToken: string
  +RefreshToken: string
  +ExpiresIn: int
}
class User <<entity>>
class PhienDangNhap <<entity>>
class HaiLop <<entity>>
AuthController --> AuthRequestValidator
AuthController --> AuthService
AuthController ..> LoginRequest
AuthController ..> TokenResponse
AuthService --> MatKhauService
AuthService --> TokenIssuer
AuthService --> MaTaiKhoanService
AuthService --> IdentityDbContext
TokenIssuer --> SigningKeyProvider
IdentityDbContext --> User
IdentityDbContext --> PhienDangNhap
IdentityDbContext --> HaiLop
"""

HINH["h3_21_tt_dang_nhap"] = TT + r"""
actor "Người dùng" as U
participant "Client\n(LoginPage,\nAuthProvider)" as FE
participant "API\nGateway" as GW
participant "Auth\nController" as AC
participant "Auth\nService" as AS
participant "MatKhau\nService" as MK
participant "Token\nIssuer" as TI
database "Identity\nDbContext" as DB
U -> FE : nhập email, mật khẩu
FE -> GW : POST /auth/login
GW -> GW : gắn correlationId,\nkiểm hạn mức theo IP
GW -> AC : chuyển tiếp
AC -> AC : LaDangNhapHopLe(body)
AC -> AS : DangNhapAsync(body)
AS -> DB : tìm User
DB --> AS : user
AS -> MK : Kiem(user, password)
MK --> AS : kết quả
alt sai thông tin
  AS --> AC : SaiThongTin
  AC --> FE : 401 sai_thong_tin
else bật 2FA
  AS --> AC : CanHaiLop
  AC --> FE : 200 challengeToken
else hợp lệ
  AS -> TI : TaoRefreshToken()
  AS -> DB : thêm PhienDangNhap
  AS -> TI : TaoAccessToken()
  TI --> AS : JWT (RS256)
  AS -> DB : SaveChanges()
  AS --> AC : TokenResponse
  AC --> FE : 200 accessToken,\nrefreshToken
end
FE -> FE : writeTokens()\n(localStorage)
FE -> GW : GET /me (Bearer)
GW --> FE : hồ sơ người dùng
FE --> U : trang tổng quan
"""

# ====================================================================== 2. TAO VA DANG DU AN
HINH["h3_22_tk_du_an_client"] = LOP + r"""
top to bottom direction
package "Client (Next.js)" {
  class NewProjectPage <<page>> {
    -name, description, modality
    +onCreate()
  }
  class ProjectDetailPage <<page>> {
    -tab: string
    +renderTabs()
  }
  class ConfigTab <<component>> {
    +savePricing()
    +saveEligibility()
    +saveChannels()
  }
  class SchemaEditor <<component>> {
    -tools: ToolDefinition[]
    +addTool()
    +saveSchema()
  }
  class DataTab <<component>> {
    +uploadFiles()
    +uploadZip()
    +pollStatus()
  }
  class GoldTab <<component>> {
    +addGold()
  }
  class PublishChecklist <<component>> {
    -readiness: Readiness
    +publish()
  }
  class useProject <<hook>> {
    +project: Project
    +patch(group, body)
    +refresh()
  }
  class ApiClient <<lib/api.ts>> {
    +api(path, options)
  }
}
NewProjectPage --> ApiClient
ProjectDetailPage *-- ConfigTab
ProjectDetailPage *-- DataTab
ProjectDetailPage *-- GoldTab
ProjectDetailPage *-- PublishChecklist
ConfigTab *-- SchemaEditor
ConfigTab --> useProject
SchemaEditor --> useProject
DataTab --> ApiClient
GoldTab --> ApiClient
PublishChecklist --> ApiClient
useProject --> ApiClient
"""

HINH["h3_23_tk_du_an_server"] = LOP + r"""
top to bottom direction
package "project-svc" {
  class ProjectsController <<controller>> {
    +Tao(CreateProjectRequest)
    +CapNhat(id, PatchProjectRequest)
    +SanSang(id)
    +Publish(id)
  }
  class MauController <<controller>> {
    +XinLinkUpload(projectId, body)
    +ThemMau(projectId, body)
    +NapZip(projectId, body)
  }
  class AdminProjectsController <<controller>> {
    +DanhSachChoDuyet()
    +Duyet(id)
    +TuChoi(id, lyDo)
  }
  class ProjectService <<service>> {
    +TaoAsync(body, caller)
    +CapNhatAsync(id, body, caller)
    +KiemTraSanSangAsync(id, caller)
    +YeuCauPublishAsync(id, caller)
    +DuyetAsync(id, caller)
  }
  class ProjectAccessService <<service>> {
    +LayDeQuanLyAsync(id, caller)
  }
  class SampleIngestor <<service>> {
    +NapAsync(sample)
  }
  class LabelingProject <<aggregate>> {
    +Tao()
    +DatLabelSchema()
    +DatCauHinhGia()
    +YeuCauPublish()
    +XacNhanDaKyQuy()
    +Duyet()
  }
  class ProjectEventPublisher {
    +Phat(caller, payload)
  }
  class EscrowReservedProcessor <<consumer>> {
    +XuLyAsync(envelope)
  }
  class ProjectDbContext <<persistence>>
}
package "ledger-svc" {
  class ProjectPublishRequestedProcessor <<consumer>> {
    +XuLyAsync(envelope)
  }
  class MoneyFlowService <<service>> {
    +DatKyQuyAsync(payload, caller)
    +GhiDieuKhoanAsync(payload, caller)
  }
  class LedgerWriter {
    +KhoaTaiKhoanAsync(codes)
    +SoDuAsync(account): long
    +GhiAsync(posting): bool
  }
  class Postings <<static>> {
    +DatKyQuy(projectId, ownerId, amount, at)
  }
  class ProjectEscrow <<aggregate>> {
    +Tao(projectId, ownerId, amount, at)
  }
  class LedgerEventPublisher {
    +Phat(caller, payload)
  }
}
ProjectsController --> ProjectService
AdminProjectsController --> ProjectService
MauController --> SampleIngestor
ProjectService --> ProjectAccessService
ProjectService --> LabelingProject
ProjectService --> ProjectEventPublisher
ProjectService --> ProjectDbContext
EscrowReservedProcessor --> LabelingProject
ProjectPublishRequestedProcessor --> MoneyFlowService
MoneyFlowService --> LedgerWriter
MoneyFlowService --> Postings
MoneyFlowService --> ProjectEscrow
MoneyFlowService --> LedgerEventPublisher
ProjectEventPublisher ..> ProjectPublishRequestedProcessor : project.publish_requested\n(RabbitMQ)
LedgerEventPublisher ..> EscrowReservedProcessor : escrow.reserved\n(RabbitMQ)
"""

HINH["h3_24_tt_du_an"] = TT + r"""
actor "Doanh\nnghiệp" as DN
participant "Client\n(Publish\nChecklist)" as FE
participant "API\nGateway" as GW
participant "Projects\nController" as PC
participant "Project\nService" as PS
participant "Labeling\nProject" as LP
database "Project\nDbContext" as DB
DN -> FE : bấm Đăng dự án
FE -> GW : GET /projects/{id}/readiness
GW -> PC : SanSang(id)
PC -> PS : KiemTraSanSangAsync()
PS --> FE : ready = true
FE -> GW : POST /projects/{id}/publish
GW -> PC : Publish(id)
PC -> PS : YeuCauPublishAsync()
PS -> PS : LayDeQuanLyAsync()\nkiểm xác minh\ndanh tính, email
PS -> LP : YeuCauPublish()
LP -> LP : Nháp → Chờ ký quỹ
PS -> DB : outbox\nproject.publish_requested
PS -> DB : SaveChanges()
DB --> PS : OK
PS --> PC : ProjectResponse
PC --> FE : 200 (Chờ ký quỹ)
FE --> DN : hiển thị trạng thái
"""

# ====================================================================== 3. LAM BAI VA NOP BAI
HINH["h3_25_tk_lam_bai_client"] = LOP + r"""
top to bottom direction
package "Client (Next.js)" {
  class MarketplacePage <<page>> {
    +loadFeed(cursor)
    +onLike(projectId)
  }
  class LabelerProjectPage <<page>> {
    +join()
    +startAttempt()
  }
  class ExamPage <<page: lam-viec/[id]>> {
    -attempt: AttemptResponse
    -answers: Map<sampleId, LabelData>
    +saveDraft(sampleId, data)
    +submit()
  }
  class Workspace <<component>> {
    -activeTool: string
    +onChange(data)
  }
  class ImageCanvas <<component>> {
    +drawBox()
    +drawPolygon()
    +placeKeypoint()
  }
  class ClassificationPanel <<component>>
  class TextSpanView <<component>> {
    +selectSpan()
  }
  class MediaView <<component>> {
    +play(fileUrl)
  }
  class PairwisePanel <<component>>
  class AttemptDraft <<lib/attempt-draft.ts>> {
    +readDraft(attemptId)
    +writeDraftAnswer(attemptId, sampleId, data)
    +clearDraft(attemptId)
  }
  class ApiClient <<lib/api.ts>> {
    +api(path, options)
  }
}
MarketplacePage --> LabelerProjectPage
LabelerProjectPage --> ApiClient
LabelerProjectPage --> ExamPage
ExamPage *-- Workspace
Workspace *-- ImageCanvas
Workspace *-- ClassificationPanel
Workspace *-- TextSpanView
Workspace *-- MediaView
Workspace *-- PairwisePanel
ExamPage --> AttemptDraft
ExamPage --> ApiClient
MarketplacePage --> ApiClient
"""

HINH["h3_26_tk_lam_bai_server"] = LOP + r"""
left to right direction
package "project-svc" {
  class TasksController <<controller>> {
    +BatDau(projectId)
    +Lay(attemptId)
    +Nop(attemptId, SubmitAttemptRequest)
    +BoBai(attemptId)
  }
  class LamBaiService <<service>> {
    +BatDauAsync(projectId, caller): AttemptResponse
    +LayAsync(attemptId, caller)
    +NopAsync(attemptId, body, caller): SubmitAttemptResponse
    +BoBaiAsync(attemptId, caller)
  }
  class LamBaiQueries <<helper>> {
    +KhoaDotAsync(db, projectId)
    +KhoaBaiAsync(db, attemptId)
  }
  class IdentityDataClient <<gRPC client>> {
    +LookupUsers(ids): HoSoNguoiDung
  }
  class Attempt <<aggregate>> {
    +BatDau(projectId, labelerId, questions, at, expires)
    +Nop(goldTotal, goldCorrect, answered, ...)
    +HetHan()
  }
  class CollectionRound <<aggregate>> {
    +ConNhanBai(): bool
  }
  class LabelAnnotation <<entity>> {
    +TaoTuBaiNop(attemptId, projectId, sampleId, labelerId, payload)
  }
  class GoldItem <<entity>>
  class ProjectEventPublisher {
    +Phat(caller, AttemptSubmitted)
  }
  class ProjectDbContext <<persistence>>
}
package "Crowd.Labeling (thư viện dùng chung)" {
  class LabelSchema {
    +Doc(json)
    +Tools: ToolDefinition[]
  }
  class LabelPayload {
    +Tao(schema, json, metadata)
    +KhopDapAn(schema, expected, threshold, info): bool
  }
}
TasksController --> LamBaiService
LamBaiService --> LamBaiQueries
LamBaiService --> IdentityDataClient
LamBaiService --> Attempt
LamBaiService --> CollectionRound
LamBaiService --> LabelAnnotation
LamBaiService --> GoldItem
LamBaiService --> LabelPayload
LamBaiService --> ProjectEventPublisher
LamBaiService --> ProjectDbContext
LabelPayload --> LabelSchema
"""

HINH["h3_27_tt_lam_bai"] = TT + r"""
actor "Người\ngán nhãn" as LB
participant "Client\n(ExamPage)" as FE
participant "Attempt\nDraft" as DR
participant "Tasks\nController" as TC
participant "LamBai\nService" as LS
participant "Attempt" as AT
database "Project\nDbContext" as DB
LB -> FE : Bắt đầu làm bài
FE -> TC : POST /tasks/projects/{p}/attempt
TC -> LS : BatDauAsync()
LS -> LS : kiểm điều kiện\n(gRPC identity)
LS -> AT : BatDau(câu thật\n+ câu vàng)
LS -> DB : SaveChanges()
LS --> FE : danh sách câu, tập nhãn
loop mỗi câu hỏi
  LB -> FE : gán nhãn
  FE -> DR : writeDraftAnswer()
end
LB -> FE : Nộp bài
FE -> DR : readDraft()
FE -> TC : POST /tasks/attempts/{a}/submit
TC -> LS : NopAsync(answers)
LS -> DB : BEGIN, khoá đợt\nvà bài (FOR UPDATE)
LS -> LS : LabelPayload.Tao()\nkiểm từng câu
LS -> LS : KhopDapAn()\nchấm câu vàng
LS -> DB : thêm LabelAnnotation
LS -> AT : Nop()
LS -> DB : outbox attempt.submitted,\nCOMMIT
LS --> FE : 200 đã nộp
FE -> DR : clearDraft()
FE --> LB : thông báo đã nộp bài
"""

# ====================================================================== 4. CHAM DIEM VA TRA THUONG
HINH["h3_28_tk_cham_diem"] = LOP + r"""
left to right direction
package "project-svc" {
  class ProjectService <<service>> {
    +KetThucSomAsync(id, caller)
  }
  class BaiLamWorker <<background>> {
    -DongDuAnHetHanAsync()
    -ChotDuAnHetHanKhieuNaiAsync()
  }
  class ThuBaiService <<service>> {
    +DongThuBaiAsync(dot, lyDo, at, caller)
    +GhiKetQuaChamAsync(dot, graded, at, caller)
    +ThuChotAsync(dot, at, caller)
  }
  class ProjectGradedProcessor <<consumer>> {
    +XuLyAsync(envelope)
  }
  class QualityDataService <<gRPC server>> {
    +GetProject()
    +ListSubmittedAttempts()
    +StreamLabels()
  }
}
package "quality-svc (Python)" {
  class processors <<module>> {
    +collection_finished(session, env)
    +thu_cham(session, project_id, env)
  }
  class project_client <<gRPC client>> {
    +lay_du_an(project_id)
    +lay_bai_nop(project_id)
    +doc_nhan(project_id)
  }
  class cham <<module>> {
    +cham_du_an(schema, bai, nhan, ...)
    +chon_duoc_thuong(bai, so_suat)
    +ti_le(giong, so_duoc): int
  }
  class consensus <<module>> {
    +danh_gia(tool, nhan): KetQuaGop
  }
}
package "ledger-svc" {
  class "ProjectGradedProcessor " as LGP <<consumer>> {
    +XuLyAsync(envelope)
  }
  class MoneyFlowService <<service>> {
    +ChiThuongDuAnAsync(graded, caller)
  }
  class Earning <<entity>> {
    +ChoBaiDat()
  }
}
ProjectService --> ThuBaiService
BaiLamWorker --> ThuBaiService
ProjectGradedProcessor --> ThuBaiService
processors --> project_client
processors --> cham
cham --> consensus
project_client ..> QualityDataService : gRPC
LGP --> MoneyFlowService
MoneyFlowService --> Earning
ThuBaiService ..> processors : project.collection_finished
processors ..> LGP : project.graded
processors ..> ProjectGradedProcessor : project.graded
"""

HINH["h3_29_tt_cham_diem"] = TT + r"""
actor "Doanh\nnghiệp" as DN
participant "project-svc\nThuBaiService" as TB
queue "RabbitMQ" as MQ
participant "quality-svc\nprocessors" as QP
participant "cham_du_an" as CH
participant "ledger-svc\nMoneyFlow\nService" as MF
participant "notification\n-svc" as NO
DN -> TB : POST /finish\n(hoặc hết hạn chót)
TB -> TB : khoá đợt thu bài,\nDongThuBai()
TB -> TB : bài đang làm\n→ Hết hạn
TB -> MQ : project.collection_finished
MQ -> QP : collection_finished()
QP -> TB : gRPC: đề bài,\nbài nộp, nhãn
TB --> QP : dữ liệu chấm
QP -> CH : cham_du_an()
CH -> CH : gộp đa số\ntừng câu
CH -> CH : % giống, câu vàng\n→ đạt / trượt
CH -> CH : chọn bài\nđược thưởng
CH --> QP : kết quả từng bài
QP -> MQ : project.graded
MQ -> MF : ChiThuongDuAnAsync()
MF -> MF : escrow → ví labeler,\nphí → nền tảng
MQ -> TB : GhiKetQuaChamAsync()
TB -> TB : ghi kết quả bài,\ndự án → Hoàn thành
MQ -> NO : thông báo kết quả
"""

HINH["h3_24b_tt_ky_quy"] = TT + r"""
participant "project-svc\n(outbox)" as P
queue "RabbitMQ" as MQ
participant "ledger-svc\nMoneyFlow\nService" as MF
database "Ledger\nDbContext" as LDB
participant "Escrow\nReserved\nProcessor" as EP
participant "Labeling\nProject" as LP
actor "Quản trị\nviên" as AD
P -> MQ : project.publish_requested
MQ -> MF : DatKyQuyAsync()
MF -> LDB : khoá ví người thuê\n(SELECT … FOR UPDATE)
MF -> LDB : SoDuAsync(business:available)
alt đủ tiền
  MF -> LDB : GhiAsync(DatKyQuy)\navailable → escrow
  MF -> LDB : thêm ProjectEscrow,\noutbox escrow.reserved
  LDB -> MQ : escrow.reserved
  MQ -> EP : XuLyAsync()
  EP -> LP : XacNhanDaKyQuy()
  LP -> LP : → Chờ duyệt
  AD -> LP : POST /approve → Duyet()
  LP -> LP : → Đang chạy,\nmở đợt thu bài
  LP -> MQ : project.published
else thiếu tiền
  MF -> LDB : outbox escrow.rejected
  LDB -> MQ : escrow.rejected
  MQ -> LP : về Nháp + lý do
end
"""

HINH["h3_29c_tt_tro_ly"] = TT + r"""
actor "Người\ngán nhãn" as LB
participant "API\nGateway" as GW
participant "assistant-svc\nHoiThoaiService" as HT
database "assistant_db" as DB
participant "TroLyService" as TL
participant "Ollama\n(qwen3.5:4b)" as LLM
participant "ledger-svc" as LE
LB -> GW : POST /assistant/conversations/{id}/messages\n{clientMessageId, text, page: "/vi"}
GW -> HT : chuyển tiếp (Bearer)
HT -> DB : kiểm chủ cuộc,\nchống gửi trùng
HT -> DB : giữ lượt (busy_until)
HT -> DB : ghi câu hỏi\n(phân vùng ngày hôm nay)
HT -> TL : TraLoiAsync()
TL -> TL : khớp trang /vi với kiến thức\ncủa vai labeler, dựng lời dặn
TL -> LLM : chat/completions\n(lời dặn, 6 tin gần nhất, 9 công cụ)
LLM --> TL : gọi công cụ xem_so_du
TL -> LE : GET /ledger/me/balance\n(token của người dùng)
LE --> TL : số dư
TL -> TL : lọc trường được phép,\nthêm thẻ "/vi"
TL -> LLM : kết quả công cụ
LLM --> TL : câu trả lời
TL --> HT : chữ + thẻ + công cụ đã dùng
HT -> DB : ghi câu trả lời, nhả lượt
HT --> GW : {question, reply}
GW --> LB : hiện câu trả lời và thẻ
"""

for ten, noi_dung in HINH.items():
    with open(os.path.join(OUT, ten + ".puml"), "w", encoding="utf-8") as f:
        f.write("@startuml\n" + noi_dung + "@enduml\n")
print("C:", len(HINH))
