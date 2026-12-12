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
class XacMinhDanhTinh {
  -UserId: Guid
  -FullName: string
  -DateOfBirth: DateOnly
  -IdNumberHash: string
  -IdNumberLast4: string
  -Status: VerificationStatus
  --
  +Nop() / Duyet() / TuChoi()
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
  blocked_reason : varchar
  avatar_key, bio : varchar
  viewer_code : varchar
  skill_domains, skill_languages : text[]
  skill_modalities : text[]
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
  secret_cipher : varchar
  recovery_hashes : text[]
  enabled_at : timestamptz
  last_used_step : bigint
}
entity identity_verifications {
  * user_id : uuid <<PK, FK>>
  --
  full_name : varchar
  date_of_birth : date
  id_number_hash, id_number_last4 : varchar
  front_key, back_key : varchar
  status : varchar
  reviewed_at : timestamptz
  reject_reason : varchar
}
entity labeler_stats {
  * user_id : uuid <<PK, FK>>
  --
  level : int
  updated_at : timestamptz
}
entity level_dirty {
  * user_id : uuid <<PK, FK>>
  --
  correlation_id : uuid
  dirty_at : timestamptz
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
users ||-down-o| identity_verifications
users ||-down-o| labeler_stats
users ||-down-o| level_dirty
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
class BackgroundJob {
  -Id: Guid
  -Kind: string
  -DedupeKey: string
  -State: string
  -Payload: json
  -Result: json?
  -Attempts: int
}
LabelingProject *-left- LabelSchema
LabelingProject "1" -down- "0..*" Sample
LabelingProject "1" -down- "0..*" GoldItem
Sample "1" -right- "0..1" GoldItem
LabelingProject "1" -down- "0..*" BackgroundJob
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
  -SettledAt: DateTimeOffset?
  -PassedCount: int?
  --
  +Mo()
  +ConNhanBai()
  +DongThuBai()
  +GhiDaCham()
  +ChotSauCham()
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
  --
  +BatDau()
  +Nop()
  +HetHan() / Huy()
  +GhiKetQua()
  +HuyDoChuChan()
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
  min_level, min_reputation, submission_round : int
  nda_required, require_verified_identity : bool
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
  settled_at : timestamptz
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
entity jobs {
  * id : uuid <<PK>>
  --
  project_id : uuid <<FK>>
  kind, dedupe_key, state : varchar
  payload, result : jsonb
  attempts : int
}
entity ingest_duplicate_counters {
  * project_id : uuid <<PK, FK>>
  --
  skipped_count : int
}
projects ||--o{ samples
projects ||--o{ gold_items
projects ||--o| ingest_duplicate_counters
samples ||--o| gold_items
projects ||--|{ project_members
projects ||--o| project_collections
projects ||--o{ attempts
attempts ||--o{ annotations
samples ||--o{ annotations
samples ||--o| sample_results
projects ||--o{ entrance_attempts
projects ||--o{ jobs
"""

HINH["h3_12b_csdl_project_thanh_vien"] = CSDL + r"""
entity invite_codes {
  * id : uuid <<PK>>
  --
  project_id : uuid <<FK>>
  code : varchar
  max_uses, used_count : int
  expires_at, revoked_at : timestamptz
}
entity join_requests {
  * id : uuid <<PK>>
  --
  project_id, user_id : uuid
  status : varchar
  score_percent : int
  decided_at : timestamptz
}
entity project_invitations {
  * id : uuid <<PK>>
  --
  project_id, user_id : uuid
  email, role, status : varchar
  expires_at : timestamptz
}
entity project_consents {
  * project_id : uuid <<PK, FK>>
  * user_id : uuid <<PK>>
  --
  nda_signed_at : timestamptz
  nda_version : int
  content_warning_accepted_at : timestamptz
}
entity labeler_ratings {
  * project_id : uuid <<PK, FK>>
  * labeler_id : uuid <<PK>>
  --
  owner_id : uuid
  stars : int
  comment : varchar
}
entity owner_labeler_lists {
  * owner_id : uuid <<PK>>
  * labeler_id : uuid <<PK>>
  --
  kind : varchar
  note : varchar
}
entity sample_overrides {
  * project_id : uuid <<PK, FK>>
  * sample_id : uuid <<PK>>
  --
  tools : jsonb
  consensus_hash : varchar
  edited_by : uuid
}
entity sample_reports {
  * id : uuid <<PK>>
  --
  project_id, sample_id, attempt_id : uuid
  labeler_id : uuid
  reason, state : varchar
  resolved_at : timestamptz
}
invite_codes -[hidden]right- join_requests
join_requests -[hidden]right- project_invitations
project_consents -[hidden]right- labeler_ratings
labeler_ratings -[hidden]right- owner_labeler_lists
sample_overrides -[hidden]right- sample_reports
invite_codes -[hidden]down- project_consents
project_consents -[hidden]down- sample_overrides
"""

# ============================================================== LEDGER
HINH["h3_13_lop_ledger"] = LOP + r"""
class Account {
  -Code: string
  -Balance: long
}
class Transfer {
  -Id: long
  -Type: TransferType
  -Reference: string
  -FromAccount: string
  -ToAccount: string
  -Amount: long
  --
  +MoTa(type)
}
class Posting {
  -Type: TransferType
  -Reference: string
  --
  +Chuyen(from, to, amount)
  +ThayDoiSoDu()
}
class ProjectEscrow {
  -ProjectId: Guid
  -SubmissionRound: int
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
  +TranNganSachCong() / NganSachCongConLai()
  +BatDauDong() / Dong()
}
class Earning {
  -Id: Guid
  -Kind: EarningKind
  -SourceId: Guid
  -ProjectId: Guid
  -LabelerId: Guid
  -AmountVnd: long
  -EarnedAt: DateTimeOffset
  --
  +ChoBaiDat()
  +ChoCongLink()
}
class Withdrawal {
  -Id: Guid
  -LabelerId: Guid
  -AmountVnd: long
  -BankAccount: string
  -State: WithdrawalState
  -PayoutOverdueNotifiedAt: DateTimeOffset?
  --
  +Tao()
  +Duyet() / TuChoi()
  +DanhDauDaBaoQuaHanChi()
  +HoanTat() / ThatBai()
}
class CanhBaoDoiSoat {
  -Key: string
  -LastAlertAt: DateTimeOffset
  -AlertCount: int
}
class BusinessSpendingDaily {
  -BusinessId: Guid
  -Day: DateOnly
  -ProjectId: Guid
  -DepositedVnd, ReservedVnd: long
  -RewardPaidVnd, GatePaidVnd: long
  -PlatformFeeVnd, RefundedVnd: long
}
Posting "1" *-down- "1..*" Transfer
Account "1" -right- "0..*" Transfer : from / to
ProjectEscrow "1" -down- "0..*" Earning
Account -[hidden]down- ProjectEscrow
Transfer -[hidden]down- Withdrawal
Withdrawal -[hidden]right- BusinessSpendingDaily
BusinessSpendingDaily -[hidden]down- CanhBaoDoiSoat
"""

HINH["h3_14_csdl_ledger"] = CSDL + r"""
entity accounts {
  * code : varchar <<PK>>
  --
  balance : bigint
  created_at : timestamptz
}
entity transfers {
  * id : bigint <<PK>>
  --
  type, reference : varchar
  from_account : varchar
  to_account : varchar
  amount : bigint (> 0)
  created_at : timestamptz
}
entity project_escrows {
  * project_id : uuid <<PK>>
  * submission_round : int <<PK>>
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
entity earnings {
  * id : uuid <<PK>>
  --
  kind : varchar
  source_id : uuid
  project_id, labeler_id, link_id : uuid
  amount_vnd : bigint
  earned_at : timestamptz
}
entity withdrawals {
  * id : uuid <<PK>>
  --
  labeler_id : uuid
  amount_vnd : bigint
  bank_account : varchar
  state : varchar
  idempotency_key : varchar
  reviewed_at : timestamptz
  payout_overdue_notified_at : timestamptz
}
entity gate_clicks {
  * click_id : uuid <<PK>>
  --
  batch_id, link_id, project_id, sharer_id : uuid
  sharer_amount_vnd, platform_amount_vnd : bigint
  state : varchar
  received_at, validated_at, settled_at : timestamptz
}
entity business_spending_daily {
  * business_id : uuid <<PK>>
  * day : date <<PK>>
  * project_id : uuid <<PK>>
  --
  deposited_vnd, reserved_vnd : bigint
  reward_paid_vnd, gate_paid_vnd : bigint
  platform_fee_vnd, refunded_vnd : bigint
}
accounts ||-right-o{ transfers
project_escrows ||-down-o{ earnings
accounts -[hidden]down- project_escrows
transfers -[hidden]down- withdrawals
withdrawals -[hidden]down- gate_clicks
entity reconciliation_alerts {
  * key : varchar <<PK>>
  --
  last_alert_at : timestamptz
  alert_count : int
}
package "ClickHouse ledger (bản sao để đối soát)" as CHL {
  entity "transfers" as ch_transfers {
    * id : Int64
    --
    type, reference : String
    from_account, to_account : String
    amount : Int64
    created_at : DateTime64
  }
  entity so_du_ngay {
    * ngay : Date
    * account : String
    --
    vao, ra, cuoi_ngay : Int64
    lan_tinh : DateTime64
  }
  entity doi_soat {
    * ngay : Date
    * loai : String
    --
    trang_thai : String
    so_lan_chuyen, so_tai_khoan, so_lech : Int64
    tom_tat, chi_tiet : String
    lan_chay : DateTime64
  }
  entity pg_bien_dong {
    lan : UUID
    account : String
    vao, ra : Int64
  }
  entity pg_so_du {
    lan : UUID
    account : String
    so_du : Int64
  }
}
project_escrows -[hidden]right- business_spending_daily
business_spending_daily -[hidden]down- reconciliation_alerts
gate_clicks -[hidden]down- CHL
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
  failure_code : varchar
  reviewed_by : uuid
  created_at, completed_at, transferred_at : timestamptz
}
entity payouts {
  * id : uuid <<PK>>
  --
  labeler_id : uuid
  amount_vnd : bigint
  bank_account : varchar
  status : varchar
  failure_reason : varchar
  provider_txn_id : varchar
  reviewed_by : uuid
  created_at, completed_at : timestamptz
}
entity gateway_reconciliations {
  * day : date <<PK>>
  * provider : varchar <<PK>>
  --
  system_count, ledger_count, mismatch_count : int
  system_total_vnd, ledger_total_vnd : bigint
  ledger_status : varchar
  summary : varchar
  detail : jsonb
  checked_at : timestamptz
}
payment_intents -[hidden]right- payouts
payouts -[hidden]right- gateway_reconciliations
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
  freetext_done_at : timestamptz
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
entity jobs {
  * id : uuid <<PK>>
  --
  kind, dedupe_key, state : varchar
  project_id : uuid
  attempts : int
  expires_at : timestamptz
}
entity review_results {
  * project_id : uuid <<PK>>
  * attempt_id : uuid <<PK>>
  --
  labeler_id : uuid
  questions : jsonb
}
entity freetext_vectors {
  * attempt_id : uuid <<PK>>
  * sample_id : uuid <<PK>>
  * tool : varchar <<PK>>
  --
  project_id : uuid
  model : varchar
  vector : real[]
}
entity project_archives {
  * project_id : uuid <<PK>>
  --
  closed_at : timestamptz
  archived_at, purged_at : timestamptz
}
entity project_reports {
  * project_id : uuid <<PK>>
  --
  summary, labelers : jsonb
  created_at : timestamptz
}
project_gradings ||-down-o{ sample_majorities
project_gradings ||-down-o| project_archives
project_archives ||-right-o| project_reports
project_gradings ||-down-o{ jobs
jobs ||-down-o{ review_results
project_gradings -[hidden]right- pending_attempts
pending_attempts -[hidden]right- reputations
reputations -[hidden]right- fraud_cases
sample_majorities -[hidden]right- freetext_vectors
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
links -[hidden]down- click_events
"""

# ============================================================== RECO + ML
HINH["h3_18b_csdl_reco_ml"] = CSDL + r"""
package "reco_db (PostgreSQL)" {
  entity labeler_profile {
    * user_id : uuid <<PK>>
    --
    counters : bytea
    version : int
    updated_at : timestamptz
  }
  entity tag_dictionary {
    * idx : int <<PK>>
    --
    code : varchar
    kind : varchar
    merged_into : int
  }
  entity hidden_projects {
    * user_id : uuid <<PK>>
    * project_id : uuid <<PK>>
    --
    created_at : timestamptz
  }
  entity liked_projects {
    * user_id : uuid <<PK>>
    * project_id : uuid <<PK>>
    --
    created_at, reminded_at : timestamptz
  }
  entity model_versions {
    * version : varchar <<PK>>
    * slot : varchar <<PK>>
    --
    kind, file_key : varchar
    loaded_at : timestamptz
  }
}
package "ClickHouse reco" {
  entity reco_events {
    * event_id : UUID
    --
    event_time : DateTime64
    user_id, project_id : UUID
    kind, session_id, request_id : String
    position : Int32
    model_version, ab_group : String
  }
  entity feed_served {
    * event_id : UUID
    --
    event_time : DateTime64
    request_id : String
    user_id, project_id : UUID
    position : Int32
    score, p_start, p_pass : Float64
    features : Float64[]
    explore : UInt8
    model_version, ab_group : String
  }
  entity reco_daily {
    * event_date : Date
    * kind, ab_group, model_version : String
    --
    n : UInt64
  }
}
package "ml_db (PostgreSQL + pgvector)" {
  entity embedding_cache {
    * model : varchar
    * content : text
    --
    dim : int
    embedding : vector
    created_at, last_used_at : timestamptz
  }
}
reco_events -[hidden]right- reco_daily
labeler_profile -[hidden]down- reco_events
reco_events -[hidden]down- embedding_cache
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
    attempts : int
  }
  entity broadcast_cursors {
    * user_id : uuid <<PK>>
    --
    read_upto : timestamptz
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
  entity workspace_templates {
    * id : uuid <<PK>>
    --
    code, name, modality : varchar
    label_schema : jsonb
    active : bool
  }
}
package "ClickHouse admin" {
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
settings ||-down-o{ setting_history
notifications -[hidden]down- settings
"""

for ten, noi_dung in HINH.items():
    with open(os.path.join(OUT, ten + ".puml"), "w", encoding="utf-8") as f:
        f.write("@startuml\n" + noi_dung + "@enduml\n")
print("B:", len(HINH))
