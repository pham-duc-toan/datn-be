# Sinh file PlantUML phan B: bieu do lop thuc the va bieu do CSDL tung dich vu.
import os

GOC = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(GOC, "..", "..", "hinh", "puml")
KIEU = open(os.path.join(OUT, "_kieu.txt"), encoding="utf-8").read()
LOP = KIEU + "\nset separator none\nhide empty methods\nhide circle\nskinparam classFontStyle bold\nskinparam classAttributeIconSize 0\n"
CSDL = KIEU + "\nset separator none\nhide circle\nhide empty methods\nskinparam classAttributeIconSize 0\n"

HINH = {}

# ============================================================== IDENTITY
HINH["h3_8_lop_identity"] = LOP + r"""
class User {
  -Id: Guid
  -Email: string
  -Username: string
  -DisplayName: string
  -PasswordHash: string
  -Roles: List<string>
  -Status: UserStatus
  -EmailVerifiedAt: DateTimeOffset?
  -BlockedAt: DateTimeOffset?
  -AvatarKey: string?
  -Domains, Languages, Modalities: List<string>
  --
  +Tao()
  +DatPasswordHash()
  +XacThucEmail()
  +CapNhatHoSo()
  +Khoa() / MoKhoa()
}
class PhienDangNhap {
  -Id: Guid
  -UserId: Guid
  -TokenHash: string
  -Generation: int
  -ExpiresAt: DateTimeOffset
  -RevokedAt: DateTimeOffset?
  --
  +Mo()
  +Xoay()
  +ThuHoi()
  +LaTokenHienTai()
}
class MaTaiKhoan {
  -Id: Guid
  -UserId: Guid
  -Purpose: MucDichMa
  -TokenHash: string
  -FailedAttempts: int
  -ExpiresAt: DateTimeOffset
  -UsedAt: DateTimeOffset?
  --
  +DungDuoc()
  +GhiSai()
  +Dung()
}
class HaiLop {
  -UserId: Guid
  -SecretCipher: byte[]
  -EnabledAt: DateTimeOffset?
  -LastUsedStep: long
  -RecoveryHashes: List<string>
  --
  +GhiBuocDaDung()
  +DungMaDuPhong()
}
class BusinessProfile {
  -UserId: Guid
  -CompanyName: string
  -TaxCode: string
  -Address: string
  -LicenseKey: string?
  -Status: KybStatus
  -ReviewedBy: Guid?
  --
  +Nop() / Duyet() / TuChoi()
}
class XacMinhDanhTinh {
  -UserId: Guid
  -FullName: string
  -DateOfBirth: DateOnly
  -IdNumberHash: string
  -IdNumberLast4: string
  -Status: KybStatus
  --
  +DuTuoi()
}
class ThongKeLabeler {
  -UserId: Guid
  -Level: int
}
class UserBadge {
  -UserId: Guid
  -Badge: string
  -AwardedAt: DateTimeOffset
}
class MocThuHoiPhien {
  -UserId: Guid
  -RevokedAt: DateTimeOffset
}
User "1" -up- "0..*" PhienDangNhap
User "1" -up- "0..*" MaTaiKhoan
User "1" -up- "0..1" HaiLop
User "1" -up- "0..1" MocThuHoiPhien
User "1" -down- "0..1" BusinessProfile
User "1" -down- "0..1" XacMinhDanhTinh
User "1" -down- "0..1" ThongKeLabeler
User "1" -down- "0..*" UserBadge
"""

HINH["h3_9_csdl_identity"] = CSDL + r"""
entity users {
  * id : uuid <<PK>>
  --
  email : varchar <<UQ>>
  username : varchar <<UQ>>
  display_name : varchar
  password_hash : varchar
  roles : text[]
  status : varchar
  email_verified_at : timestamptz
  blocked_at : timestamptz
  avatar_key : varchar
  created_at : timestamptz
}
entity login_sessions {
  * id : uuid <<PK>>
  --
  user_id : uuid <<FK>>
  token_hash : varchar
  generation : int
  created_at, expires_at : timestamptz
  revoked_at : timestamptz
}
entity account_tokens {
  * id : uuid <<PK>>
  --
  user_id : uuid <<FK>>
  purpose : varchar
  token_hash : varchar
  failed_attempts : int
  expires_at, used_at : timestamptz
}
entity two_factor {
  * user_id : uuid <<PK, FK>>
  --
  secret_cipher : bytea
  enabled_at : timestamptz
  last_used_step : bigint
}
entity business_profiles {
  * user_id : uuid <<PK, FK>>
  --
  company_name, tax_code, address : varchar
  license_key : varchar
  status : varchar
  reviewed_at : timestamptz
  reject_reason : varchar
}
entity identity_verifications {
  * user_id : uuid <<PK, FK>>
  --
  full_name : varchar
  date_of_birth : date
  id_number_hash, id_number_last4 : varchar
  status : varchar
}
entity labeler_stats {
  * user_id : uuid <<PK, FK>>
  --
  level : int
  updated_at : timestamptz
}
entity user_badges {
  * user_id : uuid <<PK, FK>>
  * badge : varchar <<PK>>
  --
  awarded_at : timestamptz
}
entity session_revocations {
  * user_id : uuid <<PK, FK>>
  --
  revoked_at : timestamptz
}
users ||-up-o{ login_sessions
users ||-up-o{ account_tokens
users ||-up-o| two_factor
users ||-up-o| session_revocations
users ||-down-o| business_profiles
users ||-down-o| identity_verifications
users ||-down-o| labeler_stats
users ||-down-o{ user_badges
"""

# ============================================================== PROJECT (du an, du lieu, thanh vien)
HINH["h3_10_lop_project_du_an"] = LOP + r"""
class LabelingProject {
  -Id: Guid
  -OwnerId: Guid
  -Name, Description: string
  -Modality: string
  -Status: ProjectStatus
  -Visibility: ProjectVisibility
  -LabelSchema: LabelSchema
  -Slots: int
  -RewardVnd: long
  -PlatformFeePercent: int
  -PassThresholdPercent: int
  -Deadline: DateTimeOffset?
  -RequireEntranceTest: bool
  -AllowLinkGateway: bool
  --
  +Tao()
  +DatLabelSchema()
  +DatCauHinhGia()
  +YeuCauPublish()
  +XacNhanDaKyQuy()
  +Duyet() / TuChoiDuyet()
  +TamDung() / TiepTuc()
  +YeuCauKetThucSom()
  +BatDauCham() / HoanThanh() / Huy()
  +ChiPhiUocTinhVnd()
}
class LabelSchema <<value object>> {
  -Modality: string
  -SegmentSeconds: int?
  -Tools: List<ToolDefinition>
}
class Sample {
  -ProjectId: Guid
  -Id: Guid
  -Modality: string
  -StorageKey: string?
  -Content: json?
  -Sha256: string?
  -Metadata: SampleMetadata
  -IngestState: string
  -Question: string?
  -ExcludedAt: DateTimeOffset?
  --
  +TaoTuFile() / TaoTuNoiDung()
  +HoanTatNap() / NapLoi()
  +LoaiBo()
}
class GoldItem {
  -Id: Guid
  -SampleId: Guid
  -Purpose: GoldPurpose
  -ExpectedPayload: LabelPayload
  --
  +Tao()
}
class ProjectMember {
  -ProjectId: Guid
  -UserId: Guid
  -Role: MemberRole
  -State: MemberState
  -JoinedAt: DateTimeOffset
}
class ProjectInvitation {
  -Id: Guid
  -Email: string
  -Status: string
  -ExpiresAt: DateTimeOffset
}
class InviteCode {
  -Id: Guid
  -Code: string
  -MaxUses: int?
  -UsedCount: int
}
class JoinRequest {
  -Id: Guid
  -UserId: Guid
  -Status: string
  -ScorePercent: int?
}
class EntranceAttempt {
  -Id: Guid
  -UserId: Guid
  -ScorePercent: int?
  -Passed: bool?
}
class ZipImport {
  -Id: Guid
  -StorageKey: string
  -State: string
  -ImageCount: int
}
class ExportJob {
  -Id: Guid
  -Format: string
  -State: string
  -StorageKey: string?
}
LabelingProject *-left- LabelSchema
LabelingProject "1" -down- "0..*" Sample
LabelingProject "1" -down- "0..*" GoldItem
Sample "1" -right- "0..1" GoldItem
LabelingProject "1" -down- "0..*" ZipImport
LabelingProject "1" -down- "0..*" ExportJob
LabelingProject "1" -up- "1..*" ProjectMember
LabelingProject "1" -up- "0..*" ProjectInvitation
LabelingProject "1" -up- "0..*" InviteCode
LabelingProject "1" -up- "0..*" JoinRequest
LabelingProject "1" -right- "0..*" EntranceAttempt
"""

HINH["h3_11_lop_project_lam_bai"] = LOP + r"""
class LabelingProject {
  -Id: Guid
  -Status: ProjectStatus
  -Slots: int
  -PassThresholdPercent: int
}
class Sample {
  -ProjectId: Guid
  -Id: Guid
}
class CollectionRound {
  -ProjectId: Guid
  -PausedAt: DateTimeOffset?
  -FinishReason: string?
  -GradedAt: DateTimeOffset?
  -AppealDeadline: DateTimeOffset?
  -SettledAt: DateTimeOffset?
  -PassedCount: int?
  --
  +Mo()
  +ConNhanBai()
  +DongThuBai()
  +GhiDaCham()
  +Chot()
}
class Attempt {
  -Id: Guid
  -ProjectId: Guid
  -LabelerId: Guid
  -State: AttemptState
  -StartedAt, ExpiresAt: DateTimeOffset
  -SubmittedAt: DateTimeOffset?
  -QuestionOrder: Guid[]
  -GoldTotal, GoldCorrect: int
  -ComparableCount, MatchedCount: int?
  -AgreementPercent: int?
  -Passed, Rewarded: bool?
  -AppealState: AppealState
  --
  +BatDau()
  +Nop()
  +HetHan() / Huy()
  +GhiKetQua()
  +KhieuNai() / PhanXu()
}
class LabelAnnotation {
  -ProjectId: Guid
  -AttemptId: Guid
  -SampleId: Guid
  -LabelerId: Guid?
  -Source: AnnotationSource
  -Payload: LabelPayload
  --
  +TaoTuBaiNop()
  +TaoTuCongLink()
  +TrangThai()
}
class SampleResult {
  -ProjectId: Guid
  -SampleId: Guid
  -Tools: json
  -Fingerprint: string
}
class SampleOverride {
  -ProjectId: Guid
  -SampleId: Guid
  -Tools: json
  -ConsensusHash: string
  -EditedBy: Guid
}
class SampleReport {
  -Id: Guid
  -AttemptId: Guid
  -SampleId: Guid
  -Reason: string
  -State: string
}
LabelingProject "1" -- "0..1" CollectionRound
LabelingProject "1" -- "0..*" Attempt
Attempt "1" -- "0..*" LabelAnnotation
Sample "1" -- "0..*" LabelAnnotation
Sample "1" -- "0..1" SampleResult
Sample "1" -- "0..1" SampleOverride
Attempt "1" -- "0..*" SampleReport
"""

HINH["h3_12_csdl_project"] = CSDL + r"""
left to right direction
entity projects {
  * id : uuid <<PK>>
  --
  owner_id : uuid
  name, description : varchar
  modality, status, visibility : varchar
  label_schema : jsonb
  slots, reward_vnd, platform_fee_percent : int
  pass_threshold_percent, question_count : int
  allow_link_gateway : bool
  gate_unit_price_vnd, gate_budget_vnd : bigint
  require_entrance_test : bool
  deadline, published_at, closed_at : timestamptz
}
entity samples {
  * project_id : uuid <<PK, FK>>
  * id : uuid <<PK>>
  --
  modality : varchar
  storage_key : varchar
  content : jsonb
  sha256 : varchar
  metadata : jsonb
  ingest_state : varchar
  question : varchar
  excluded_at : timestamptz
}
entity gold_items {
  * id : uuid <<PK>>
  --
  project_id, sample_id : uuid <<FK>>
  purpose : varchar
  expected_payload : jsonb
}
entity project_members {
  * project_id : uuid <<PK, FK>>
  * user_id : uuid <<PK>>
  --
  role, state : varchar
  joined_at : timestamptz
}
entity project_collections {
  * project_id : uuid <<PK, FK>>
  --
  paused_at, graded_at : timestamptz
  finish_reason : varchar
  appeal_deadline, settled_at : timestamptz
  passed_count : int
}
entity attempts {
  * id : uuid <<PK>>
  --
  project_id, labeler_id : uuid
  state : varchar
  started_at, expires_at, submitted_at : timestamptz
  question_order : uuid[]
  gold_total, gold_correct : int
  gold_correct_samples : uuid[]
  comparable_count, matched_count : int
  agreement_percent : int
  passed, rewarded : bool
  appeal_state : varchar
}
entity annotations {
  * project_id : uuid <<PK>>
  * attempt_id : uuid <<PK, FK>>
  * sample_id : uuid <<PK, FK>>
  --
  labeler_id : uuid
  source : varchar
  payload : jsonb (lz4)
}
entity sample_results {
  * project_id : uuid <<PK>>
  * sample_id : uuid <<PK, FK>>
  --
  tools : jsonb
  fingerprint : varchar
}
entity entrance_attempts {
  * id : uuid <<PK>>
  --
  project_id, user_id : uuid
  score_percent : int
  passed : bool
}
entity export_jobs {
  * id : uuid <<PK>>
  --
  project_id : uuid <<FK>>
  format, state : varchar
  storage_key : varchar
}
projects ||--o{ samples
projects ||--o{ gold_items
samples ||--o| gold_items
projects ||--|{ project_members
projects ||--o| project_collections
projects ||--o{ attempts
attempts ||--o{ annotations
samples ||--o{ annotations
samples ||--o| sample_results
projects ||--o{ entrance_attempts
projects ||--o{ export_jobs
"""

# ============================================================== LEDGER
HINH["h3_13_lop_ledger"] = LOP + r"""
class Account {
  -Code: string
  -Balance: long
}
class JournalEntry {
  -Id: Guid
  -Seq: long
  -Type: string
  -Reference: string
  -Description: string
  -PrevHash: string
  -Hash: string
  --
  +Tao()
  +NoiChuoi()
  +HashKhop()
}
class JournalLine {
  -AccountCode: string
  -AmountVnd: long
}
class ProjectEscrow {
  -ProjectId: Guid
  -OwnerId: Guid
  -State: EscrowState
  -Slots: int
  -RewardVnd: long
  -PlatformFeeVnd: long
  -ReservedVnd: long
  -GateBudgetVnd, GateSpentVnd: long
  -ExpectedPaidAttempts: int?
  --
  +Tao()
  +GhiDieuKhoan()
  +VuotSoSuat()
  +BatDauDong() / Dong()
}
class FundsHold {
  -Id: Guid
  -Kind: HoldKind
  -State: HoldState
  -SourceId: Guid
  -ProjectId: Guid
  -LabelerId: Guid
  -AmountVnd: long
  -ReleaseAt: DateTimeOffset?
  --
  +TaoChoBaiDat()
  +TaoChoCongLink()
  +GiaiPhong() / GiuLai()
}
class Withdrawal {
  -Id: Guid
  -LabelerId: Guid
  -AmountVnd, TaxVnd, NetVnd: long
  -BankAccount: string
  -State: WithdrawalState
  --
  +Tao()
  +TinhThue()
  +Duyet() / TuChoi()
  +HoanTat() / ThatBai()
}
class Invoice {
  -Id: Guid
  -BusinessId: Guid
  -Number, Serial: string
  -TotalNetVnd, TotalVatVnd, TotalVnd: long
  -Items: json
}
JournalEntry "1" *-down- "2..*" JournalLine
Account "1" -right- "0..*" JournalLine
ProjectEscrow "1" -down- "0..*" FundsHold
Account -[hidden]down- ProjectEscrow
JournalEntry -[hidden]down- Withdrawal
Withdrawal -[hidden]right- Invoice
"""

HINH["h3_14_csdl_ledger"] = CSDL + r"""
entity accounts {
  * code : varchar <<PK>>
  --
  balance : bigint
  created_at : timestamptz
}
entity journal_entries {
  * id : uuid <<PK>>
  --
  seq : bigint
  type : varchar
  reference : varchar
  description : varchar
  prev_hash, hash : varchar
  created_at : timestamptz
}
entity journal_lines {
  * entry_id : uuid <<PK, FK>>
  * account_code : varchar <<PK, FK>>
  --
  amount_vnd : bigint
}
entity project_escrows {
  * project_id : uuid <<PK>>
  --
  owner_id : uuid
  state : varchar
  slots : int
  reward_vnd, platform_fee_vnd : bigint
  reserved_vnd : bigint
  gate_budget_vnd, gate_spent_vnd : bigint
  expected_paid_attempts : int
  closed_at : timestamptz
}
entity holds {
  * id : uuid <<PK>>
  --
  kind, state : varchar
  source_id : uuid
  project_id, labeler_id : uuid
  amount_vnd : bigint
  held_at, release_at : timestamptz
}
entity withdrawals {
  * id : uuid <<PK>>
  --
  labeler_id : uuid
  amount_vnd, tax_vnd, net_vnd : bigint
  bank_account : varchar
  state : varchar
  idempotency_key : varchar
}
entity gate_clicks {
  * click_id : uuid <<PK>>
  --
  link_id, project_id, sharer_id : uuid
  sharer_amount_vnd : bigint
  state : varchar
}
entity invoices {
  * id : uuid <<PK>>
  --
  business_id : uuid
  number, serial, period : varchar
  total_vnd : bigint
  items : jsonb
}
journal_entries ||-right-|{ journal_lines
accounts ||-left-o{ journal_lines
project_escrows ||-down-o{ holds
accounts -[hidden]down- project_escrows
journal_entries -[hidden]down- withdrawals
withdrawals -[hidden]down- gate_clicks
project_escrows -[hidden]right- invoices
"""

# ============================================================== PAYMENT + QUALITY
HINH["h3_15_csdl_payment"] = CSDL + r"""
entity payment_intents {
  * id : uuid <<PK>>
  --
  business_id : uuid
  amount_vnd : bigint
  provider, status : varchar
  idempotency_key : varchar
  provider_txn_id : varchar
  checkout_url : varchar
  transfer_code : varchar
  created_at, completed_at : timestamptz
}
entity payouts {
  * id : uuid <<PK>>
  --
  labeler_id : uuid
  net_vnd : bigint
  bank_account : varchar
  status : varchar
  attempts : int
  last_error : varchar
  provider_txn_id : varchar
  sent_at, completed_at : timestamptz
}
payment_intents -[hidden]right- payouts
"""

HINH["h3_16_csdl_quality"] = CSDL + r"""
entity project_gradings {
  * project_id : uuid <<PK>>
  --
  requested_at, graded_at : timestamptz
  majority_used : bool
  freetext_state : varchar
  reputation_at : timestamptz
  params : jsonb
}
entity pending_attempts {
  * attempt_id : uuid <<PK>>
  --
  project_id : uuid
  queued_at, fraud_checked_at : timestamptz
}
entity sample_majorities {
  * project_id : uuid <<PK>>
  * sample_id : uuid <<PK>>
  --
  status : varchar
  final : jsonb
  label_count : int
}
entity reputations {
  * labeler_id : uuid <<PK>>
  --
  reputation : int
  score : double
  gold_total, gold_correct : int
  agree_total, agree_count : int
}
entity fraud_cases {
  * id : uuid <<PK>>
  --
  type, status : varchar
  user_ids : uuid[]
  evidence : jsonb
  blocked : bool
  penalties : jsonb
}
entity review_jobs {
  * project_id : uuid <<PK>>
  --
  state : varchar
  requested_at, computed_at : timestamptz
  expires_at : timestamptz
}
entity review_results {
  * project_id : uuid <<PK>>
  * attempt_id : uuid <<PK>>
  --
  labeler_id : uuid
  questions : jsonb
}
project_gradings ||-down-o{ sample_majorities
project_gradings ||-down-o| review_jobs
review_jobs ||-down-o{ review_results
project_gradings -[hidden]right- pending_attempts
pending_attempts -[hidden]right- reputations
reputations -[hidden]right- fraud_cases
"""

# ============================================================== LINK + GATE
HINH["h3_17_csdl_link_gate"] = CSDL + r"""
package "link_db (PostgreSQL)" {
  entity links {
    * id : uuid <<PK>>
    --
    owner_id : uuid
    code : varchar <<UQ>>
    destination_url, domain : varchar
    campaign_id : uuid <<FK>>
    password_hash : varchar
    expires_at : timestamptz
    status : varchar
    report_count : int
  }
  entity campaigns {
    * id : uuid <<PK>>
    --
    owner_id : uuid
    name : varchar
  }
  entity link_reports {
    * id : uuid <<PK>>
    --
    link_id : uuid <<FK>>
    reason, ip_hash : varchar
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
    status : varchar
  }
  entity api_keys {
    * user_id : uuid <<PK>>
    --
    prefix, key_hash : varchar
  }
}
package "gate (ClickHouse + Redis)" {
  entity click_events {
    click_id : UUID
    event_time : DateTime
    kind, outcome : String
    link_id, owner_id, project_id : UUID
    label_count : UInt16
    revenue_vnd : Int64
    ip_hash_day, referrer_host : String
  }
  entity "Redis: phiên vượt link, jti,\nchống trùng IP" as redis_gate {
  }
}
campaigns ||-right-o{ links
links ||-down-o{ link_reports
links -[hidden]down- click_events
"""

# ============================================================== NOTIFICATION + ADMIN
HINH["h3_18_csdl_notification_admin"] = CSDL + r"""
package "notification_db" {
  entity notifications {
    * id : uuid <<PK>>
    --
    user_id : uuid
    type, title, body, link : varchar
    amount_vnd : bigint
    merged_count : int
    read_at : timestamptz
    email_state : varchar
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
    state : varchar
    attempts : int
  }
  entity realtime_tickets {
    * token_hash : varchar <<PK>>
    --
    user_id : uuid
    expires_at : timestamptz
  }
}
package "admin_db" {
  entity settings {
    * key : varchar <<PK>>
    --
    value : jsonb
    version : int
    updated_by : uuid
  }
  entity setting_history {
    * id : uuid <<PK>>
    --
    key : varchar <<FK>>
    old_value, new_value : jsonb
    changed_by : uuid
    reason : varchar
  }
  entity audit_events {
    * event_id : uuid <<PK>>
    --
    event_type, producer : varchar
    actor_id : uuid
    payload : jsonb
    occurred_at : timestamptz
  }
  entity manual_actions {
    * action_id : uuid <<PK>>
    --
    kind, title, detail : varchar
    status : varchar
  }
  entity workspace_templates {
    * id : uuid <<PK>>
    --
    code, name, modality : varchar
    label_schema : jsonb
    active : bool
  }
}
settings ||-down-o{ setting_history
notifications -[hidden]down- settings
"""

for ten, noi_dung in HINH.items():
    with open(os.path.join(OUT, ten + ".puml"), "w", encoding="utf-8") as f:
        f.write("@startuml\n" + noi_dung + "@enduml\n")
print("B:", len(HINH))
