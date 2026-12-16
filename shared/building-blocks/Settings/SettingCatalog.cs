using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Crowd.BuildingBlocks.Settings
{
    /// <summary>Khoa cua moi setting. Dung hang so de code khong go sai chuoi.</summary>
    public static class SettingKeys
    {
        // ---- Phi va tien ----
        public const string FeePlatformPercent = "fee.platform_percent";
        public const string PaymentDepositMinVnd = "payment.deposit_min_vnd";
        public const string PaymentDepositMaxVnd = "payment.deposit_max_vnd";
        public const string PaymentManualTransferEnabled = "payment.manual_transfer_enabled";
        public const string PaymentManualTransferAutoApproveMaxVnd = "payment.manual_transfer_auto_approve_max_vnd";
        public const string PaymentManualTransferBankInfo = "payment.manual_transfer_bank_info";
        public const string PaymentEnabledProviders = "payment.enabled_providers";
        public const string PaymentDepositLookupAfter = "payment.deposit_lookup_after";
        public const string PaymentDepositExpireAfter = "payment.deposit_expire_after";
        public const string PaymentDepositReconcileInterval = "payment.deposit_reconcile_interval";
        public const string PaymentDepositReconcileBatch = "payment.deposit_reconcile_batch";

        // ---- Doi soat voi cong thanh toan (kien truc 3.48) ----
        public const string PaymentGatewayReconcileInterval = "payment.gateway_reconcile_interval";
        public const string PaymentGatewayReconcileAfter = "payment.gateway_reconcile_after";
        public const string LedgerGatePayoutMode = "ledger.gate_payout_mode";
        public const string LedgerGateBatchInterval = "ledger.gate_batch_interval";
        public const string LedgerGateBatchSize = "ledger.gate_batch_size";
        public const string LedgerWithdrawMinVnd = "ledger.withdraw_min_vnd";
        public const string LedgerWithdrawAutoApprove = "ledger.withdraw_auto_approve";
        public const string LedgerWithdrawAutoApproveMaxVnd = "ledger.withdraw_auto_approve_max_vnd";

        // ---- Doi soat so cai bang job (kien truc 3.48) ----
        public const string LedgerChCopyInterval = "ledger.ch_copy_interval";
        public const string LedgerChCopyBatch = "ledger.ch_copy_batch";
        public const string LedgerReconcileInterval = "ledger.reconcile_interval";
        public const string LedgerReconcileCloseAfter = "ledger.reconcile_close_after";
        public const string LedgerReconcileFullEvery = "ledger.reconcile_full_every";
        public const string LedgerReconcileSampleDays = "ledger.reconcile_sample_days";
        public const string LedgerStuckPayoutAfter = "ledger.stuck_payout_after";
        public const string LedgerStuckEscrowAfter = "ledger.stuck_escrow_after";
        public const string InvoiceSellerName = "invoice.seller_name";
        public const string InvoiceSellerAddress = "invoice.seller_address";

        // ---- Du an ----
        public const string ProjectAutoApprove = "project.auto_approve";
        public const string ProjectApprovalTimeout = "project.approval_timeout";
        public const string ProjectApprovalScanInterval = "project.approval_scan_interval";
        public const string ProjectClosedDataRetention = "project.closed_data_retention";
        public const string ProjectEntranceQuestionDefault = "project.entrance_question_default";
        public const string ProjectEntrancePassPercentDefault = "project.entrance_pass_percent_default";
        public const string ProjectEntranceQuestionMax = "project.entrance_question_max";
        public const string ProjectGoldItemsMax = "project.gold_items_max";
        public const string ProjectNameMaxLength = "project.name_max_length";
        public const string ProjectDescriptionMaxLength = "project.description_max_length";
        public const string EntranceMaxAttempts = "entrance.max_attempts";
        public const string EntranceDuration = "entrance.duration";
        public const string ProjectMemberBatchMax = "project.member_batch_max";
        public const string ProjectInviteCodeMaxTtl = "project.invite_code_max_ttl";
        public const string ProjectJoinRequestCooldown = "project.join_request_cooldown";
        public const string ProjectJoinRequestTtl = "project.join_request_ttl";
        public const string ProjectInvitationTtl = "project.invitation_ttl";
        public const string ProjectEmailInviteDailyMax = "project.email_invite_daily_max";
        public const string ProjectHousekeepingInterval = "project.housekeeping_interval";

        // ---- Du an lam trung tam: cham ca bai khi du an ket thuc ----
        public const string ProjectPassThresholdPercent = "project.pass_threshold_percent";
        public const string ProjectFillSlotsEnabled = "project.fill_slots_enabled";
        public const string ProjectFillSlotsMinPercent = "project.fill_slots_min_percent";
        public const string ProjectMaxQuestions = "project.max_questions";
        public const string ProjectMinSlots = "project.min_slots";
        public const string ProjectMaxSlots = "project.max_slots";
        public const string ProjectMaxDurationDays = "project.max_duration_days";
        public const string ProjectMinRewardVnd = "project.min_reward_vnd";
        public const string TaskAttemptDuration = "task.attempt_duration";
        public const string TaskAttemptMaxBytes = "task.attempt_max_bytes";

        // ---- Du lieu va file ----
        public const string DatasetZipMaxBytes = "dataset.zip_max_bytes";
        public const string DatasetZipMaxEntries = "dataset.zip_max_entries";
        public const string DatasetZipImageMaxBytes = "dataset.zip_image_max_bytes";
        public const string DatasetZipTotalMaxBytes = "dataset.zip_total_max_bytes";
        public const string DatasetManifestInlineMaxRows = "dataset.manifest_inline_max_rows";
        public const string DatasetTextMaxChars = "dataset.text_max_chars";
        public const string DatasetImageMaxBytes = "dataset.image_max_bytes";
        public const string DatasetWorkerIdle = "dataset.worker_idle";
        public const string DatasetImportMaxFiles = "dataset.import_max_files";
        public const string DatasetImportFileMaxBytes = "dataset.import_file_max_bytes";
        public const string DatasetImportTimeout = "dataset.import_timeout";
        public const string DatasetErrorSummaryMaxLength = "dataset.error_summary_max_length";
        public const string DatasetErrorSampleCount = "dataset.error_sample_count";
        public const string SampleNameMaxLength = "sample.name_max_length";
        public const string UploadMaxFiles = "upload.max_files";
        public const string UploadMaxFileBytes = "upload.max_file_bytes";
        public const string DatasetIngestRetryMax = "dataset.ingest_retry_max";
        public const string DatasetIngestRetryDelay = "dataset.ingest_retry_delay";
        public const string UploadLinkTtl = "upload.link_ttl";
        public const string StorageViewLinkTtl = "storage.view_link_ttl";
        public const string MediaFfprobeTimeout = "media.ffprobe_timeout";

        // ---- Viec nen dung chung (kien truc 3.46) ----
        public const string JobsLease = "jobs.lease";
        public const string JobsMaxAttempts = "jobs.max_attempts";
        public const string JobsWorkerIdle = "jobs.worker_idle";
        public const string SearchSyncIdle = "search.sync_idle";

        // ---- Gan nhan, duyet ----
        public const string TaskReaperInterval = "task.reaper_interval";
        public const string TaskReaperBatchSize = "task.reaper_batch_size";
        public const string AnnotationImbalanceThresholdPercent = "annotation.imbalance_threshold_percent";
        public const string AnnotationImbalanceMinLabels = "annotation.imbalance_min_labels";
        // annotation.history_retention / annotation.history_cleanup_interval: da bo (11/2026, kien truc 3.31) — lich su bai
        // dung lai tu attempts, khong con bang attempt_history de don.

        // ---- Chat luong ----
        public const string QualityFraudEnabled = "quality.fraud_enabled";
        public const string QualityFraudMinSeconds = "quality.fraud_min_seconds";
        public const string QualityFraudFastRatio = "quality.fraud_fast_ratio";
        public const string QualityFraudFastWindow = "quality.fraud_fast_window";
        public const string QualityFraudSharedAccounts = "quality.fraud_shared_accounts";
        public const string QualityFraudSharedWindow = "quality.fraud_shared_window";
        public const string QualityFraudIgnorePrivateIps = "quality.fraud_ignore_private_ips";
        public const string QualityFraudReopenCooldown = "quality.fraud_reopen_cooldown";
        public const string QualityReputationGoldWeight = "quality.reputation_gold_weight";
        public const string QualityReputationPrior = "quality.reputation_prior";
        public const string QualityReputationAlphaSmall = "quality.reputation_alpha_small";
        public const string QualityReputationAlphaMedium = "quality.reputation_alpha_medium";
        public const string QualityReputationAlphaLarge = "quality.reputation_alpha_large";
        public const string QualityReputationMediumFrom = "quality.reputation_medium_from";
        public const string QualityReputationLargeFrom = "quality.reputation_large_from";
        public const string LabelingThresholdBbox = "labeling.threshold.bbox";
        public const string LabelingThresholdPolygon = "labeling.threshold.polygon";
        public const string LabelingThresholdSpan = "labeling.threshold.span";
        public const string LabelingThresholdTranscription = "labeling.threshold.transcription";
        public const string LabelingThresholdTemporalSegment = "labeling.threshold.temporal_segment";
        public const string LabelingThresholdKeypoint = "labeling.threshold.keypoint";
        public const string LabelingThresholdPolyline = "labeling.threshold.polyline";
        public const string LabelingThresholdMask = "labeling.threshold.mask";
        public const string LabelingThresholdTrack = "labeling.threshold.track";
        public const string LabelingThresholdRanking = "labeling.threshold.ranking";
        public const string LabelingNumberTolerancePercent = "labeling.number_tolerance_percent";
        public const string QualityConsensusMinF1 = "quality.consensus_min_f1";
        public const string QualityFreeTextSimilarity = "quality.freetext_similarity";
        public const string QualityFreeTextLexicalSimilarity = "quality.freetext_lexical_similarity";
        public const string QualityFreeTextAnalysisTimeout = "quality.freetext_analysis_timeout";
        public const string QualityFreeTextAnalysisInterval = "quality.freetext_analysis_interval";
        public const string QualityPendingWorkInterval = "quality.pending_work_interval";
        public const string QualityReviewCacheTtl = "quality.review_cache_ttl";

        // ---- Tai khoan ----
        public const string IdentityAccessTokenLifetime = "identity.access_token_lifetime";
        public const string IdentityRefreshTokenLifetime = "identity.refresh_token_lifetime";
        public const string IdentityPasswordMinLength = "identity.password_min_length";
        public const string IdentityPasswordMaxLength = "identity.password_max_length";
        public const string IdentityDocumentFileMaxBytes = "identity.document_file_max_bytes";
        public const string IdentityRefreshTokenCleanupInterval = "identity.refresh_token_cleanup_interval";
        public const string IdentityFrontendUrl = "identity.frontend_url";
        public const string IdentityEmailVerifyTtl = "identity.email_verify_ttl";
        public const string IdentityPasswordResetTtl = "identity.password_reset_ttl";
        public const string IdentityAvatarMaxBytes = "identity.avatar_max_bytes";
        public const string IdentityLevelRules = "identity.level_rules";
        public const string IdentityTwoFactorIssuer = "identity.two_factor_issuer";
        public const string IdentityTwoFactorChallengeTtl = "identity.two_factor_challenge_ttl";
        public const string IdentityTwoFactorMaxAttempts = "identity.two_factor_max_attempts";
        public const string IdentityAdultAge = "identity.adult_age";
        public const string IdentityLevelRecalcInterval = "identity.level_recalc_interval";
        public const string IdentityStatsCacheTtl = "identity.stats_cache_ttl";

        // ---- Admin: tong hop thong ke ngay (FM-09, kien truc 3.57) ----
        public const string AdminStatsRetryInterval = "admin.stats_retry_interval";
        public const string AdminStatsBatchDays = "admin.stats_batch_days";

        // ---- Gateway: gioi han tan suat (VD-S-12) ----
        public const string GatewayRateLimitPerMinute = "gateway.rate_limit_per_minute";
        public const string GatewayRateLimitAuthPerMinute = "gateway.rate_limit_auth_per_minute";
        public const string GatewayRateLimitMoneyPerMinute = "gateway.rate_limit_money_per_minute";
        public const string GatewayRateLimitExportPerMinute = "gateway.rate_limit_export_per_minute";

        // ---- Thong bao (notification-svc, FC-06) ----
        public const string NotificationEmailEnabled = "notification.email_enabled";
        public const string NotificationEmailFrom = "notification.email_from";
        public const string NotificationEmailInterval = "notification.email_interval";
        public const string NotificationEmailBatchSize = "notification.email_batch_size";
        public const string NotificationEmailMaxAttempts = "notification.email_max_attempts";
        public const string NotificationEmailLease = "notification.email_lease";
        public const string NotificationRetentionDays = "notification.retention_days";
        public const string NotificationCleanupInterval = "notification.cleanup_interval";
        public const string NotificationRealtimeTicketTtl = "notification.realtime_ticket_ttl";
        public const string NotificationBroadcastEmailPerMinute = "notification.broadcast_email_per_minute";

        // ---- Tro ly tro chuyen (assistant-svc) ----
        public const string AssistantRetentionDays = "assistant.retention_days";
        public const string AssistantCleanupInterval = "assistant.cleanup_interval";

        // ---- Cong link (P2) ----
        public const string GateEnabled = "gate.enabled";
        public const string GateAllowedTools = "gate.allowed_tools";
        public const string GateCountdown = "gate.countdown";
        public const string GateGoldPerSession = "gate.gold_per_session";
        public const string GateRealPerSession = "gate.real_per_session";
        public const string GateSessionTtl = "gate.session_ttl";
        public const string GateTokenTtl = "gate.token_ttl";
        public const string GateIpDedupeWindow = "gate.ip_dedupe_window";
        public const string GateMaxLabelsPerSample = "gate.max_labels_per_sample";
        public const string GateUnitPriceVnd = "gate.unit_price_vnd";
        public const string GateMaxFailsBeforeBlock = "gate.max_fails_before_block";
        public const string GateBlockDuration = "gate.block_duration";
        public const string GateCacheRefreshInterval = "gate.cache_refresh_interval";
        public const string GateEventFlushInterval = "gate.event_flush_interval";
        public const string GateEventBatchSize = "gate.event_batch_size";
        public const string GateEventClaimIdle = "gate.event_claim_idle";
        public const string GateEventMaxDeliveries = "gate.event_max_deliveries";
        public const string GateEventStreamMax = "gate.event_stream_max";
        public const string GateCatalogMaxAge = "gate.catalog_max_age";
        public const string GateBudgetReseedWait = "gate.budget_reseed_wait";
        public const string LinkCodeLength = "link.code_length";
        public const string LinkBulkMax = "link.bulk_max";
        public const string LinkScanInterval = "link.scan_interval";
        public const string LinkReferralPercent = "link.referral_percent";
        public const string LinkReferralMinEarningsVnd = "link.referral_min_earnings_vnd";
        public const string LinkReferralClaimWindow = "link.referral_claim_window";
        public const string LinkReferralMaxPerIp = "link.referral_max_per_ip";
        public const string LinkReferralBurstPerHour = "link.referral_burst_per_hour";

        // ---- Goi y du an (reco-svc, kien truc 3.39) ----
        public const string RecoCacheRefreshInterval = "reco.cache_refresh_interval";
        public const string RecoFeedSnapshotTtl = "reco.feed_snapshot_ttl";
        public const string RecoAffinityCacheTtl = "reco.affinity_cache_ttl";
        public const string RecoAffinityHalfLifeDays = "reco.affinity_half_life_days";
        public const string RecoNewProjectExposure = "reco.new_project_exposure";
        public const string RecoExploreEvery = "reco.explore_every";
        public const string RecoMaxPerBusinessTop = "reco.max_per_business_top";
        public const string RecoNewInsertsPerPage = "reco.new_inserts_per_page";
        public const string RecoAbTreatmentPercent = "reco.ab_treatment_percent";
        public const string RecoEventFlushInterval = "reco.event_flush_interval";
        public const string RecoEventBatchSize = "reco.event_batch_size";
        public const string RecoEventClaimIdle = "reco.event_claim_idle";
        public const string RecoModelCheckInterval = "reco.model_check_interval";
        public const string RecoLikedReminderHours = "reco.liked_reminder_hours";

        // ---- Ky thuat ----
        public const string OutboxPollInterval = "outbox.poll_interval";
        public const string OutboxBatchSize = "outbox.batch_size";
        public const string OutboxPublishTimeout = "outbox.publish_timeout";
        public const string OutboxRetryMaxDelay = "outbox.retry_max_delay";
        public const string OutboxRetention = "outbox.retention";
        public const string OutboxCleanupInterval = "outbox.cleanup_interval";
        public const string ConsumersProcessedRetention = "consumers.processed_retention";
        public const string ConsumersReconnectDelay = "consumers.reconnect_delay";
        public const string ConsumersPrefetchCount = "consumers.prefetch_count";
        public const string ConsumersRetryMaxDelay = "consumers.retry_max_delay";

        // ---- Loi he thong (loai 3, kien truc 3.29): theo doi DLQ, bao doi ky thuat ----
        public const string OpsDlqAlertThreshold = "ops.dlq_alert_threshold";
        public const string OpsDlqCheckInterval = "ops.dlq_check_interval";
        public const string OpsAlertRepeat = "ops.alert_repeat";
        public const string OpsAlertEmail = "ops.alert_email";
        public const string SettingsReloadInterval = "settings.reload_interval";
    }

    /// <summary>
    /// Danh muc MOI setting cua he thong. admin-svc nap gia tri khoi tao tu day lan
    /// dau; sau do gia tri that do admin sua trong bang settings.
    ///
    /// Them setting moi = them mot dong o day + mot hang so trong SettingKeys, roi
    /// cap nhat anh chup shared/settings/catalog.json (test SettingCatalogSnapshotTests).
    /// </summary>
    public static class SettingCatalog
    {
        private const string NhomTien = "Phí và tiền";
        private const string NhomDuyet = "Tự động duyệt";
        private const string NhomDuAn = "Dự án";
        private const string NhomDuLieu = "Dữ liệu và file";
        private const string NhomGanNhan = "Gán nhãn và duyệt nhãn";
        private const string NhomChatLuong = "Chất lượng";
        private const string NhomTaiKhoan = "Tài khoản";
        private const string NhomThongBao = "Thông báo";
        private const string NhomCongLink = "Cổng link";
        private const string NhomGoiY = "Gợi ý dự án";
        private const string NhomTroLy = "Trợ lý";


        private static readonly string[] CheDoChiCongLink = new string[] { "perClick", "batched" };

        /// <summary>Cong nap tien co adapter (payment-svc PaymentProviders).</summary>
        private static readonly string[] CongNap = new string[] { "vnpay", "momo", "zalopay" };

        /// <summary>Moi loai cong cu gan nhan — giu khop Crowd.Labeling.ToolKinds.</summary>
        private static readonly string[] CongCuGanNhan = new string[]
        {
            "classification", "freeText", "number", "bbox", "polygon", "keypoint", "polyline", "mask",
            "span", "transcription", "temporalSegment", "track", "pairwise", "ranking",
        };
        private const string NhomKyThuat = "Kỹ thuật";

        // Ba hang so AuditLoaiTru* duoi day CHI con cho migration cu cua admin (ThongKeNgayAudit, AuditLoaiTruBaiLam) bien
        // dich duoc — nhat ky audit da bo o kien truc 3.56 (thay bang lich su request tren ClickHouse).

        /// <summary>
        /// Event tan suat cao (moi nhan / moi luot vuot link / moi lan dong bo mot event): khong luu chi tiet
        /// vao nhat ky audit. Nhat ky giu THAO TAC CUA NGUOI VA QUAN TRI (dang ky, xac minh danh tinh, khoa, du an, tien nap /
        /// rut, tranh chap, setting...). Lich su tung nhan da co o annotation_history, tien o so cai.
        /// </summary>
        public const string AuditLoaiTruMacDinh =
            "gate.solved,click.validated,settings.snapshot,settings.snapshot_requested,samples.ingested,"
            + "attempt.submitted,reputation.changed,funds.earned,gate.budget_changed";

        /// <summary>Mac dinh tu 2026-10-13 toi truoc du an lam trung tam (3.18) — migration admin nang len mac dinh moi neu admin chua sua.</summary>
        public const string AuditLoaiTruMacDinh1013 =
            "gate.solved,click.validated,settings.snapshot,settings.snapshot_requested,dataset.ingested,"
            + "assignment.submitted,annotation.submitted,annotation.approved,annotation.rejected,"
            + "task.redundancy_reached,task.redundancy_changed,gold.answered,consensus.reached,"
            + "redundancy.increase_requested,reputation.changed,funds.held,hold.expired,gate.budget_changed";

        /// <summary>Mac dinh truoc 2026-10-13 — migration admin nang gia tri nay len mac dinh moi neu admin chua sua.</summary>
        public const string AuditLoaiTruMacDinhCu = "gate.solved,click.validated,settings.snapshot";

        private const double Ngay = 86400;
        private const double MB = 1024 * 1024;

        public static readonly IReadOnlyList<SettingDefinition> TatCa = Tao();

        private static readonly Dictionary<string, SettingDefinition> TheoKhoa = TaoTra();

        public static SettingDefinition? Tim(string key)
        {
            SettingDefinition? d;
            return key != null && TheoKhoa.TryGetValue(key, out d) ? d : null;
        }

        public static SettingDefinition Lay(string key)
        {
            SettingDefinition? d = Tim(key);
            if (d == null)
            {
                throw new KeyNotFoundException("Khong co setting '" + key + "' trong danh muc.");
            }

            return d;
        }

        private static Dictionary<string, SettingDefinition> TaoTra()
        {
            Dictionary<string, SettingDefinition> d = new Dictionary<string, SettingDefinition>(StringComparer.Ordinal);
            foreach (SettingDefinition s in TatCa)
            {
                if (d.ContainsKey(s.Key))
                {
                    throw new InvalidOperationException("Trung khoa setting '" + s.Key + "'.");
                }

                d[s.Key] = s;
            }

            return d;
        }

        private static List<SettingDefinition> Tao()
        {
            List<SettingDefinition> ds = new List<SettingDefinition>();

            // ================= PHI VA TIEN =================
            ds.Add(Int(SettingKeys.FeePlatformPercent, NhomTien, 30, 0, 90, "%",
                "Phí nền tảng cộng thêm trên tiền thưởng mỗi bài đạt. Chốt vào dự án lúc đăng — dự án đang chạy giữ mức cũ."));
            ds.Add(Long(SettingKeys.PaymentDepositMinVnd, NhomTien, 10000, 1000, 1e12, "đồng",
                "Số tiền nạp tối thiểu một lần."));
            ds.Add(Long(SettingKeys.PaymentDepositMaxVnd, NhomTien, 500000000, 1000, 1e13, "đồng",
                "Số tiền nạp tối đa một lần."));
            ds.Add(Bool(SettingKeys.PaymentManualTransferEnabled, NhomTien, true,
                "Cho phép nạp bằng chuyển khoản thủ công (người thuê báo đã chuyển, admin xác nhận)."));
            ds.Add(Text(SettingKeys.PaymentManualTransferBankInfo, NhomTien,
                "Ngan hang DATN Bank - STK 0123456789 - CONG TY DATN", 500,
                "Thông tin tài khoản nhận tiền hiện cho người thuê khi nạp chuyển khoản."));
            ds.Add(Many(SettingKeys.PaymentEnabledProviders, NhomTien, "vnpay,momo,zalopay", 100, CongNap,
                "Cổng nạp tiền đang mở. Cổng phải được đội kỹ thuật kết nối trước mới dùng được; tắt một cổng khi cổng đó gặp sự cố."));
            ds.Add(Seconds(SettingKeys.PaymentDepositLookupAfter, NhomKyThuat, 15 * 60, 60, Ngay,
                "Lệnh nạp qua cổng chưa có kết quả sau bấy nhiêu thì hỏi ngược cổng (đối soát, VD-M-09) — phòng khi IPN bị lạc."));
            ds.Add(Seconds(SettingKeys.PaymentDepositExpireAfter, NhomTien, Ngay, 15 * 60, 30 * Ngay,
                "Lệnh nạp qua cổng quá thời gian này mà cổng vẫn chưa báo đã thu tiền thì đánh dấu hết hạn (thất bại)."));
            ds.Add(Seconds(SettingKeys.PaymentDepositReconcileInterval, NhomKyThuat, 60, 5, 3600,
                "Chu kỳ worker đối soát lệnh nạp treo."));
            ds.Add(Seconds(SettingKeys.PaymentGatewayReconcileInterval, NhomKyThuat, 600, 30, Ngay,
                "Chu kỳ job đối soát lệnh nạp / rút với sổ sách kiểm xem có ngày nào đã khép mà chưa đối soát."));
            ds.Add(Seconds(SettingKeys.PaymentGatewayReconcileAfter, NhomKyThuat, 60 * 60, 15 * 60, 2 * Ngay,
                "Sau nửa đêm bao lâu mới đối soát lệnh nạp / rút của ngày hôm trước với sổ sách (chờ sổ cái ghi xong)."));
            ds.Add(Int(SettingKeys.PaymentDepositReconcileBatch, NhomKyThuat, 50, 1, 1000, "lệnh",
                "Số lệnh nạp treo hỏi ngược cổng mỗi lần đối soát."));
            ds.Add(Choice(SettingKeys.LedgerGatePayoutMode, NhomKyThuat, "perClick", CheDoChiCongLink,
                "Chi tiền lượt vượt link: perClick = mỗi lượt một bút toán ngay (tiền vào ví sau vài giây, nghẽn khi tải cao); batched = gom theo dự án mỗi ledger.gate_batch_interval rồi viết một bút toán (VD-M-08)."));
            ds.Add(Seconds(SettingKeys.LedgerGateBatchInterval, NhomKyThuat, 60, 1, 3600,
                "Chế độ batched: gom lượt vượt link bao lâu một lần."));
            ds.Add(Int(SettingKeys.LedgerGateBatchSize, NhomKyThuat, 5000, 1, 100000, "lượt",
                "Chế độ batched: tối đa bấy nhiêu lượt mỗi lô."));
            ds.Add(Long(SettingKeys.LedgerWithdrawMinVnd, NhomTien, 50000, 0, 1e12, "đồng",
                "Số tiền rút tối thiểu một lần."));
            ds.Add(Text(SettingKeys.InvoiceSellerName, NhomTien, "NEN TANG GAN NHAN DATN", 200,
                "Tên đơn vị cung cấp dịch vụ in trên bảng kê phí dịch vụ."));
            ds.Add(Text(SettingKeys.InvoiceSellerAddress, NhomTien, "So 1 Dai Co Viet, Hai Ba Trung, Ha Noi", 300,
                "Địa chỉ đơn vị cung cấp dịch vụ in trên bảng kê phí dịch vụ."));

            // ================= TU DONG DUYET =================
            ds.Add(Bool(SettingKeys.ProjectAutoApprove, NhomDuyet, false,
                "Bật: dự án ký quỹ xong chạy ngay, không chờ admin duyệt."));
            ds.Add(Bool(SettingKeys.LedgerWithdrawAutoApprove, NhomDuyet, true,
                "Bật: lệnh rút không vượt ngưỡng bên dưới được chuyển tiền ngay. Tắt: mọi lệnh rút chờ admin duyệt."));
            ds.Add(Seconds(SettingKeys.LedgerChCopyInterval, NhomKyThuat, 10, 1, 3600,
                "Chu kỳ chép lịch sử chuyển tiền mới sang kho đối soát."));
            ds.Add(Int(SettingKeys.LedgerChCopyBatch, NhomKyThuat, 5000, 100, 100000, "lần chuyển",
                "Số lần chuyển tiền chép sang kho đối soát mỗi lô."));
            ds.Add(Seconds(SettingKeys.LedgerReconcileInterval, NhomKyThuat, 300, 30, Ngay,
                "Chu kỳ job đối soát sổ cái kiểm xem có ngày nào đã khép mà chưa đối soát, và quét tiền treo."));
            ds.Add(Seconds(SettingKeys.LedgerReconcileCloseAfter, NhomKyThuat, 15 * 60, 60, Ngay,
                "Sau nửa đêm bao lâu mới khép sổ ngày hôm trước (chờ các giao dịch đang dở ghi xong)."));
            ds.Add(Seconds(SettingKeys.LedgerReconcileFullEvery, NhomKyThuat, 7 * Ngay, Ngay, 90 * Ngay,
                "Bao lâu đối chiếu toàn bộ một lần: mọi tài khoản (kể cả tài khoản lâu không giao dịch) và kiểm lại vài ngày cũ chọn ngẫu nhiên."));
            ds.Add(Int(SettingKeys.LedgerReconcileSampleDays, NhomKyThuat, 3, 0, 60, "ngày",
                "Mỗi lần đối chiếu toàn bộ, kiểm lại bấy nhiêu ngày cũ chọn ngẫu nhiên xem lịch sử có bị sửa không."));
            ds.Add(Seconds(SettingKeys.LedgerStuckPayoutAfter, NhomTien, Ngay, 15 * 60, 30 * Ngay,
                "Lệnh rút đã duyệt mà quá thời gian này chưa có kết quả chuyển khoản thì báo admin kiểm tra."));
            ds.Add(Seconds(SettingKeys.LedgerStuckEscrowAfter, NhomTien, 3 * Ngay, 60 * 60, 90 * Ngay,
                "Dự án đã đóng quá thời gian này mà ký quỹ vẫn còn tiền thì báo admin kiểm tra."));
            ds.Add(Long(SettingKeys.LedgerWithdrawAutoApproveMaxVnd, NhomDuyet, 2000000, 0, 1e13, "đồng",
                "Ngưỡng tự duyệt rút tiền: lệnh lớn hơn số này luôn chờ admin duyệt."));
            ds.Add(Long(SettingKeys.PaymentManualTransferAutoApproveMaxVnd, NhomDuyet, 0, 0, 1e12, "đồng",
                "Lệnh nạp chuyển khoản thủ công KHÔNG vượt số này được tự xác nhận khi người thuê báo đã chuyển. 0 = luôn chờ admin. CẢNH BÁO: tự xác nhận là cộng tiền mà chưa ai đối chiếu sao kê."));

            // ================= DU AN =================
            ds.Add(Seconds(SettingKeys.ProjectApprovalTimeout, NhomDuAn, 72 * 3600, 3600, 30 * Ngay,
                "Dự án chờ admin duyệt quá lâu thì tự huỷ và hoàn ký quỹ."));
            ds.Add(Seconds(SettingKeys.ProjectApprovalScanInterval, NhomKyThuat, 10 * 60, 10, Ngay,
                "Chu kỳ quét dự án chờ duyệt quá hạn."));
            ds.Add(Seconds(SettingKeys.ProjectJoinRequestTtl, NhomDuAn, 14 * Ngay, Ngay, 180 * Ngay,
                "Đơn xin tham gia chủ dự án không duyệt quá thời gian này thì tự hết hạn (labeler gửi lại được ngay)."));
            ds.Add(Seconds(SettingKeys.ProjectInvitationTtl, NhomDuAn, 14 * Ngay, Ngay, 180 * Ngay,
                "Lời mời chờ (email chưa có tài khoản, hoặc dự án cần labeler tự đồng ý điều khoản) sống bao lâu."));
            ds.Add(Int(SettingKeys.ProjectEmailInviteDailyMax, NhomDuAn, 200, 1, 100000, "lời mời",
                "Số email tối đa một người được mời vào dự án trong 24 giờ — chặn dùng ô mời để dò danh sách email. Vượt thì phải chờ hôm sau."));
            ds.Add(Seconds(SettingKeys.ProjectHousekeepingInterval, NhomKyThuat, 10 * 60, 10, Ngay,
                "Chu kỳ worker dọn đơn xin tham gia / lời mời quá hạn."));
            // Kien truc 3.70: cach cham la setting CHUNG cua admin, nguoi thue khong chon; chot vao du an luc nguoi thue dang du an.
            ds.Add(Int(SettingKeys.ProjectPassThresholdPercent, NhomDuAn, 80, 1, 100, "%",
                "Labeler chỉ được thưởng khi tỉ lệ giống đa số đạt mức này và không sai câu kiểm tra. Chốt vào dự án lúc đăng."));
            ds.Add(Bool(SettingKeys.ProjectFillSlotsEnabled, NhomDuAn, false,
                "Bật = suất thưởng còn trống được trao cho bài chưa đạt nhưng không sai câu kiểm tra và giống đa số từ mức tối thiểu bên dưới. Tắt = để trống. Chốt vào dự án lúc đăng."));
            ds.Add(Int(SettingKeys.ProjectFillSlotsMinPercent, NhomDuAn, 50, 0, 100, "%",
                "Mức giống đa số tối thiểu để bài chưa đạt được nhận suất trống (chỉ khi bật lấp suất; cao hơn ngưỡng đạt thì lấy ngưỡng đạt)."));
            ds.Add(Int(SettingKeys.ProjectMaxQuestions, NhomDuAn, 500, 1, 10000, "câu",
                "Số câu (mẫu dữ liệu, không tính câu vàng) tối đa của một dự án — mỗi labeler làm HẾT các câu trong một bài. Dữ liệu lớn hơn thì tách thành nhiều dự án."));
            ds.Add(Int(SettingKeys.ProjectMinSlots, NhomDuAn, 3, 1, 100, "người",
                "Số suất thưởng (số người được thưởng) tối thiểu người thuê được đặt cho một dự án. Cần ≥ 3 để “đa số” có nghĩa."));
            ds.Add(Int(SettingKeys.ProjectMaxSlots, NhomDuAn, 50, 1, 1000000, "người",
                "Số suất thưởng tối đa người thuê được đặt cho một dự án."));
            ds.Add(Int(SettingKeys.ProjectMaxDurationDays, NhomDuAn, 30, 0, 365, "ngày",
                "Hạn chót xa nhất người thuê được đặt cho dự án, để dự án không treo mãi. 0 = không giới hạn."));
            ds.Add(Long(SettingKeys.ProjectMinRewardVnd, NhomDuAn, 10000, 0, 1e10, "đồng",
                "Tiền thưởng tối thiểu cho MỘT người làm đạt cả dự án. 0 = không giới hạn."));
            ds.Add(Seconds(SettingKeys.ProjectClosedDataRetention, NhomDuAn, 90 * Ngay, 0, 3650 * Ngay,
                "Dự án đã đóng sau bấy lâu thì xoá dữ liệu tạm (bài làm dở, báo lỗi). Kết quả, nhãn đã nộp, sổ cái, uy tín labeler vẫn giữ. 0 = không xoá."));
            ds.Add(Int(SettingKeys.ProjectEntranceQuestionDefault, NhomDuAn, 10, 1, 500, "câu",
                "Số câu bài test đầu vào mặc định của dự án mới tạo."));
            ds.Add(Int(SettingKeys.ProjectEntrancePassPercentDefault, NhomDuAn, 80, 1, 100, "%",
                "Ngưỡng đậu bài test đầu vào mặc định của dự án mới tạo."));
            ds.Add(Int(SettingKeys.ProjectEntranceQuestionMax, NhomDuAn, 50, 1, 500, "câu",
                "Số câu bài test đầu vào tối đa."));
            ds.Add(Int(SettingKeys.ProjectGoldItemsMax, NhomDuAn, 2000, 1, 100000, "câu",
                "Số câu hỏi vàng tối đa mỗi dự án."));
            // Toi da 150: tieu de thu / thong bao = phan co dinh (toi da 42 ky tu) + ten du an phai vua cot 200 (Q10).
            ds.Add(Int(SettingKeys.ProjectNameMaxLength, NhomDuAn, 150, 10, 150, "ký tự",
                "Độ dài tên dự án (tối đa 150, để tiêu đề thư và thông báo có tên dự án luôn vừa)."));
            ds.Add(Int(SettingKeys.ProjectDescriptionMaxLength, NhomDuAn, 5000, 100, 5000, "ký tự",
                "Độ dài mô tả dự án (tối đa 5000)."));
            ds.Add(Int(SettingKeys.EntranceMaxAttempts, NhomDuAn, 3, 1, 100, "lần",
                "Số lần làm bài test đầu vào tối đa mỗi dự án."));
            ds.Add(Seconds(SettingKeys.EntranceDuration, NhomDuAn, 30 * 60, 60, Ngay,
                "Thời gian làm một bài test đầu vào."));
            ds.Add(Int(SettingKeys.ProjectMemberBatchMax, NhomDuAn, 100, 1, 1000, "người",
                "Số người tối đa trong một lần chủ dự án mời nhiều người (theo email / username)."));
            ds.Add(Seconds(SettingKeys.ProjectInviteCodeMaxTtl, NhomDuAn, 30 * Ngay, 3600, 365 * Ngay,
                "Hạn dùng tối đa của một mã mời tham gia dự án (chủ dự án không đặt hạn thì lấy 7 ngày, không vượt mức này)."));
            ds.Add(Seconds(SettingKeys.ProjectJoinRequestCooldown, NhomDuAn, Ngay, 0, 30 * Ngay,
                "Đơn xin tham gia bị từ chối: labeler phải chờ bao lâu mới được gửi đơn mới vào cùng dự án. 0 = gửi lại ngay."));

            // ================= DU LIEU VA FILE =================
            ds.Add(Long(SettingKeys.DatasetZipMaxBytes, NhomDuLieu, 200 * MB, MB, 2048 * MB, "byte",
                "Dung lượng tối đa một file ZIP ảnh người thuê tải lên."));
            ds.Add(Int(SettingKeys.DatasetZipMaxEntries, NhomDuLieu, 10000, 1, 1000000, "file",
                "Số file tối đa trong một ZIP."));
            ds.Add(Long(SettingKeys.DatasetZipImageMaxBytes, NhomDuLieu, 20 * MB, 1024, 1024 * MB, "byte",
                "Kích thước tối đa mỗi ảnh trong ZIP (sau giải nén)."));
            ds.Add(Long(SettingKeys.DatasetZipTotalMaxBytes, NhomDuLieu, 2048 * MB, MB, 100L * 1024 * MB, "byte",
                "Tổng dung lượng tối đa của một ZIP sau khi giải nén (chặn file nén độc hại)."));
            ds.Add(Int(SettingKeys.DatasetManifestInlineMaxRows, NhomDuLieu, 1000, 1, 100000, "dòng",
                "Số mẫu (văn bản, cặp, danh sách...) tối đa mỗi lần thêm. Nhiều hơn thì chia thành nhiều lần."));
            ds.Add(Int(SettingKeys.DatasetTextMaxChars, NhomDuLieu, 100000, 100, 10000000, "ký tự",
                "Độ dài tối đa một mẫu văn bản."));
            ds.Add(Long(SettingKeys.DatasetImageMaxBytes, NhomDuLieu, 50 * MB, 1024, 2048 * MB, "byte",
                "Kích thước tối đa một ảnh upload thẳng hoặc nhập từ nguồn ngoài."));
            ds.Add(Int(SettingKeys.DatasetImportMaxFiles, NhomDuLieu, 500, 1, 100000, "file",
                "Nhập từ nguồn ngoài (S3 / Google Drive / danh sách đường link): số file tối đa mỗi lần nhập."));
            ds.Add(Long(SettingKeys.DatasetImportFileMaxBytes, NhomDuLieu, 500 * MB, MB, 10240 * MB, "byte",
                "Nhập từ nguồn ngoài: dung lượng tối đa mỗi file âm thanh / video (ảnh theo mục “Dung lượng mỗi ảnh”)."));
            ds.Add(Seconds(SettingKeys.DatasetImportTimeout, NhomKyThuat, 120, 5, 3600,
                "Nhập từ nguồn ngoài: thời gian tối đa tải MỘT file."));
            ds.Add(Seconds(SettingKeys.DatasetWorkerIdle, NhomKyThuat, 2, 0.1, 600,
                "Worker xử lý mẫu (tải / đọc file) nghỉ bao lâu khi hết việc."));
            ds.Add(Int(SettingKeys.DatasetErrorSummaryMaxLength, NhomKyThuat, 4000, 100, 4000, "ký tự",
                "Độ dài lý do lỗi của một mẫu nạp không được (cột DB tối đa 4000)."));
            ds.Add(Int(SettingKeys.DatasetErrorSampleCount, NhomKyThuat, 20, 1, 1000, "dòng",
                "Số dòng lỗi đầu tiên trả về khi gửi một lần dữ liệu."));
            ds.Add(Int(SettingKeys.SampleNameMaxLength, NhomKyThuat, 500, 10, 500, "ký tự",
                "Độ dài tên mẫu (cột DB tối đa 500)."));
            ds.Add(Int(SettingKeys.UploadMaxFiles, NhomDuLieu, 100, 1, 10000, "file",
                "Số file tối đa mỗi lần tải lên."));
            ds.Add(Long(SettingKeys.UploadMaxFileBytes, NhomDuLieu, 5L * 1024 * MB, MB, 5L * 1024 * MB, "byte",
                "Dung lượng tối đa mỗi file tải lên (không quá 5 GB)."));
            ds.Add(Int(SettingKeys.DatasetIngestRetryMax, NhomKyThuat, 5, 1, 20, "lần",
                "Nạp mẫu gặp sự cố kho file / CSDL: số lần thử tối đa (giãn dần) trước khi báo lỗi cho người thuê."));
            ds.Add(Seconds(SettingKeys.DatasetIngestRetryDelay, NhomKyThuat, 30, 1, 3600,
                "Nạp mẫu gặp sự cố: chờ trước lần thử lại đầu tiên; mỗi lần sau gấp đôi (tối đa gấp 8)."));
            ds.Add(Seconds(SettingKeys.UploadLinkTtl, NhomKyThuat, 3600, 60, 7 * Ngay,
                "Link upload ký sẵn sống bao lâu."));
            ds.Add(Seconds(SettingKeys.StorageViewLinkTtl, NhomKyThuat, 300, 10, 7 * Ngay,
                "Link xem file ký sẵn (ảnh, âm thanh, video) sống bao lâu."));
            ds.Add(Seconds(SettingKeys.MediaFfprobeTimeout, NhomKyThuat, 60, 1, 3600,
                "Thời gian tối đa cho một lần ffprobe đo file."));

            // Viec nen dung chung (kien truc 3.46): tao file ket qua, giai nen ZIP anh, tinh ket qua xem lai bai.
            ds.Add(Seconds(SettingKeys.JobsLease, NhomKyThuat, 30 * 60, 60, Ngay,
                "Việc chạy nền (tạo file kết quả, giải nén ZIP ảnh, tính kết quả xem lại bài) đang làm quá thời gian này thì coi như bị kẹt và cho làm lại từ đầu."));
            ds.Add(Int(SettingKeys.JobsMaxAttempts, NhomKyThuat, 3, 1, 20, "lần",
                "Việc chạy nền gặp lỗi hệ thống được thử lại tối đa bao nhiêu lần; hết lượt thì báo không làm được, người dùng bấm làm lại."));
            ds.Add(Seconds(SettingKeys.JobsWorkerIdle, NhomKyThuat, 2, 0.1, 600,
                "Bộ chạy việc nền nghỉ bao lâu khi hết việc."));
            ds.Add(Seconds(SettingKeys.SearchSyncIdle, NhomKyThuat, 1, 0.1, 600,
                "Khi chưa có dự án nào cần cập nhật lên ô tìm kiếm của Chợ dự án, hệ thống chờ bao lâu rồi kiểm tra lại. Càng ngắn thì dự án vừa mở / vừa đóng càng nhanh hiện / biến khỏi kết quả tìm kiếm."));

            // ================= GAN NHAN VA DUYET =================
            ds.Add(Seconds(SettingKeys.TaskAttemptDuration, NhomGanNhan, 48 * 3600, 600, 30 * Ngay,
                "Tính từ lúc labeler bấm Bắt đầu, không quá hạn chót của dự án. Hết giờ mà chưa nộp thì bài bị huỷ, labeler phải bắt đầu lại từ đầu với bộ câu mới."));
            ds.Add(Long(SettingKeys.TaskAttemptMaxBytes, NhomKyThuat, 8 * 1024 * 1024, 64 * 1024, 64 * 1024 * 1024, "byte",
                "Kích thước tối đa toàn bộ câu trả lời của một bài làm (mỗi câu vẫn giới hạn 256 KB)."));
            ds.Add(Seconds(SettingKeys.TaskReaperInterval, NhomKyThuat, 30, 1, 3600,
                "Chu kỳ quét lượt giữ quá hạn."));
            ds.Add(Int(SettingKeys.TaskReaperBatchSize, NhomKyThuat, 200, 1, 10000, "lượt giữ",
                "Số lượt giữ quá hạn reaper khoá và trả về pool mỗi lô."));
            ds.Add(Int(SettingKeys.AnnotationImbalanceThresholdPercent, NhomGanNhan, 80, 50, 99, "%",
                "Cảnh báo lệch phân bố khi một lớp chiếm trên bấy nhiêu phần trăm số nhãn của công cụ."));
            ds.Add(Int(SettingKeys.AnnotationImbalanceMinLabels, NhomGanNhan, 20, 1, 100000, "nhãn",
                "Công cụ cần ít nhất bấy nhiêu nhãn mới bắt đầu cảnh báo lệch phân bố."));

            // ================= CHAT LUONG =================

            // Chong gian lan (FM-07) — quality-svc mo ho so nghi van, admin quyet dinh.
            ds.Add(Bool(SettingKeys.QualityFraudEnabled, NhomChatLuong, true,
                "Bật phát hiện gian lận (tắt thì không mở hồ sơ mới)."));
            ds.Add(Double(SettingKeys.QualityFraudMinSeconds, NhomChatLuong, 2, 0, 600, "giây",
                "Trung bình mỗi câu dưới bấy nhiêu giây luôn bị coi là làm quá nhanh."));
            ds.Add(Double(SettingKeys.QualityFraudFastRatio, NhomChatLuong, 0.25, 0, 1, "lần",
                "Hoặc nhanh hơn tỉ lệ này nhân với số giây mỗi câu trung vị của các bài khác trong dự án."));
            ds.Add(Int(SettingKeys.QualityFraudFastWindow, NhomChatLuong, 20, 3, 1000, "câu",
                "Bài nộp có ít nhất bấy nhiêu câu đã trả lời mới xét làm quá nhanh (ít câu quá thì số giây không đáng tin)."));
            ds.Add(Int(SettingKeys.QualityFraudSharedAccounts, NhomChatLuong, 3, 2, 1000, "tài khoản",
                "Khi có từ bấy nhiêu tài khoản khác nhau trở lên cùng nộp bài từ một địa chỉ IP hoặc một thiết bị, hệ thống mở hồ sơ nghi gian lận cho các tài khoản đó."));
            ds.Add(Seconds(SettingKeys.QualityFraudSharedWindow, NhomChatLuong, Ngay, 60, 30 * Ngay,
                "Chỉ đếm các tài khoản nộp bài trong bấy nhiêu thời gian gần nhất (dùng cho mục Số tài khoản chung IP / thiết bị)."));
            ds.Add(Bool(SettingKeys.QualityFraudIgnorePrivateIps, NhomKyThuat, true,
                "Bỏ qua IP nội bộ / loopback khi xét chung IP (môi trường dev, mạng công ty dùng chung NAT)."));
            ds.Add(Seconds(SettingKeys.QualityFraudReopenCooldown, NhomChatLuong, 7 * Ngay, 0, 365 * Ngay,
                "Hồ sơ đã xử lý (bỏ qua / xác nhận) thì không mở lại cùng khoá trong khoảng này."));
            ds.Add(Double(SettingKeys.QualityReputationGoldWeight, NhomChatLuong, 0.6, 0, 1, "",
                "Câu vàng chiếm bao nhiêu phần trong điểm uy tín (0–1); phần còn lại tính theo mức trả lời giống đa số."));
            ds.Add(Double(SettingKeys.QualityReputationPrior, NhomChatLuong, 0.7, 0, 1, "",
                "Điểm uy tín (0–1) của người mới; điểm dần thay đổi theo kết quả làm bài."));
            // Kien truc 3.43: moi bai da cham keo diem uy tin ve phia diem cua chinh bai do theo he so alpha;
            // alpha chon theo so cau duoc tinh trong bai (cau vang + cau so duoc voi da so).
            ds.Add(Double(SettingKeys.QualityReputationAlphaSmall, NhomChatLuong, 0.1, 0, 1, "",
                "Bài có ít câu được tính: điểm mới = (1 − hệ số) × điểm cũ + hệ số × điểm của bài. Lớn = một bài ảnh hưởng nhiều hơn."));
            ds.Add(Double(SettingKeys.QualityReputationAlphaMedium, NhomChatLuong, 0.2, 0, 1, "",
                "Hệ số như trên, cho bài có số câu được tính từ mốc \"bài vừa\" trở lên."));
            ds.Add(Double(SettingKeys.QualityReputationAlphaLarge, NhomChatLuong, 0.3, 0, 1, "",
                "Hệ số như trên, cho bài có số câu được tính từ mốc \"bài lớn\" trở lên."));
            ds.Add(Int(SettingKeys.QualityReputationMediumFrom, NhomChatLuong, 10, 1, 100000, "câu",
                "Bài có từ bấy nhiêu câu được tính (câu kiểm tra + câu so được với đa số) thì coi là bài vừa."));
            ds.Add(Int(SettingKeys.QualityReputationLargeFrom, NhomChatLuong, 50, 1, 100000, "câu",
                "Bài có từ bấy nhiêu câu được tính thì coi là bài lớn."));
            ds.Add(Double(SettingKeys.LabelingThresholdBbox, NhomChatLuong, 0.5, 0, 1, "độ chồng (0–1)",
                "Hai khung chữ nhật được coi là khớp khi phần chồng lên nhau đạt mức này (1 = trùng hoàn toàn). Chốt vào dự án lúc đăng."));
            ds.Add(Double(SettingKeys.LabelingThresholdPolygon, NhomChatLuong, 0.5, 0, 1, "độ chồng (0–1)",
                "Hai đa giác coi là khớp khi phần chồng lên nhau đạt mức này."));
            ds.Add(Double(SettingKeys.LabelingThresholdSpan, NhomChatLuong, 1.0, 0, 1, "độ khớp (0–1)",
                "Các đoạn văn bản được đánh dấu coi là khớp khi trùng nhau đạt mức này (1 = phải trùng hoàn toàn)."));
            ds.Add(Double(SettingKeys.LabelingThresholdTranscription, NhomChatLuong, 0.1, 0, 1, "tỉ lệ lỗi (0–1)",
                "Bản chép lời coi là khớp khi số ký tự sai không quá tỉ lệ này (0,1 = sai tối đa 10%; nhỏ hơn = khắt khe hơn)."));
            ds.Add(Double(SettingKeys.LabelingThresholdTemporalSegment, NhomChatLuong, 0.5, 0, 1, "độ chồng (0–1)",
                "Hai đoạn thời gian (âm thanh / video) coi là khớp khi phần trùng nhau đạt mức này."));
            ds.Add(Double(SettingKeys.LabelingThresholdKeypoint, NhomChatLuong, 0.98, 0, 1, "độ giống",
                "Hai điểm mốc coi là khớp khi lệch nhau không quá (1 − mức này) đường chéo ảnh. 0,98 = lệch tối đa 2% đường chéo."));
            ds.Add(Double(SettingKeys.LabelingThresholdPolyline, NhomChatLuong, 0.97, 0, 1, "độ giống",
                "Hai đường gấp khúc coi là khớp khi lệch trung bình không quá (1 − mức này) đường chéo ảnh."));
            ds.Add(Double(SettingKeys.LabelingThresholdMask, NhomChatLuong, 0.5, 0, 1, "độ chồng (0–1)",
                "Hai vùng tô (mặt nạ) coi là khớp khi phần chồng lên nhau đạt mức này."));
            ds.Add(Double(SettingKeys.LabelingThresholdTrack, NhomChatLuong, 0.5, 0, 1, "độ chồng (0–1)",
                "Hai chuỗi khung theo dõi vật thể trong video coi là khớp khi chồng lên nhau (theo cả vị trí và thời gian) đạt mức này."));
            ds.Add(Double(SettingKeys.LabelingThresholdRanking, NhomChatLuong, 0.8, 0, 1, "tỉ lệ (0–1)",
                "Hai bảng xếp hạng coi là khớp khi tỉ lệ cặp mục được xếp cùng thứ tự đạt mức này."));
            ds.Add(Double(SettingKeys.LabelingNumberTolerancePercent, NhomChatLuong, 0, 0, 50, "% khoảng nhỏ nhất–lớn nhất",
                "Câu hỏi nhập số: hai câu trả lời khớp khi lệch không quá tỉ lệ này của khoảng nhỏ nhất–lớn nhất (thang 1–5, 25% = lệch 1 điểm). 0 = phải bằng nhau. Chốt vào dự án lúc đăng."));
            ds.Add(Double(SettingKeys.QualityConsensusMinF1, NhomChatLuong, 0.8, 0, 1, "độ khớp (0–1)",
                "Với công cụ nhiều đối tượng mỗi mẫu (khung, đa giác...): độ trùng tối thiểu để bài của một người được tính là khớp kết quả chung. Chốt vào dự án lúc đăng."));
            ds.Add(Double(SettingKeys.QualityFreeTextSimilarity, NhomChatLuong, 0.6, 0.3, 0.99, "độ giống (0–1)",
                "Câu trả lời mở: độ giống nghĩa tối thiểu với câu tiêu biểu của nhóm để được tính giống đa số. Câu cùng nghĩa khác chữ thường đạt 0,63–0,9."));
            ds.Add(Double(SettingKeys.QualityFreeTextLexicalSimilarity, NhomChatLuong, 0.38, 0.1, 0.99, "độ giống (0–1)",
                "Ngưỡng khi PHẢI chấm câu trả lời mở bằng so CHỮ vì hệ thống phân tích nghĩa không kịp. So chữ yếu hơn so nghĩa: câu cùng nghĩa khác chữ chỉ 0,4 – 0,5."));
            ds.Add(Seconds(SettingKeys.QualityFreeTextAnalysisTimeout, NhomChatLuong, 3600, 10, 7 * Ngay,
                "Sau khi dự án đóng thu bài, chờ phân tích nghĩa các câu trả lời mở tối đa bao lâu; quá hạn thì chấm bằng so chữ để người làm không phải chờ tiền."));
            ds.Add(Seconds(SettingKeys.QualityFreeTextAnalysisInterval, NhomKyThuat, 5, 1, 3600,
                "Chu kỳ quality-svc gửi câu trả lời mở mới sang ml-svc để nhúng."));
            ds.Add(Seconds(SettingKeys.QualityPendingWorkInterval, NhomKyThuat, 5, 1, 3600,
                "Chu kỳ quality-svc xét gian lận bài vừa nộp, chấm lại dự án chưa chấm xong (project-svc tạm không trả lời qua gRPC, hoặc đang chờ phân tích câu trả lời mở) và tính lại uy tín labeler sau khi project-svc ghi xong kết quả chấm, tính kết quả xem lại bài theo từng câu."));
            // Kien truc 3.45: ket qua tung cau (giong / khac da so) tinh theo yeu cau, giu tam roi xoa.
            ds.Add(Seconds(SettingKeys.QualityReviewCacheTtl, NhomKyThuat, 6 * 3600, 5 * 60, 7 * Ngay,
                "Kết quả xem lại bài theo từng câu (giống / khác đa số) được giữ bao lâu sau khi tính; hết hạn thì lần mở sau tính lại."));

            // ================= TAI KHOAN =================
            ds.Add(Seconds(SettingKeys.IdentityAccessTokenLifetime, NhomKyThuat, 15 * 60, 60, Ngay,
                "Access token sống bao lâu."));
            ds.Add(Seconds(SettingKeys.IdentityRefreshTokenLifetime, NhomTaiKhoan, 14 * Ngay, 3600, 365 * Ngay,
                "Người dùng giữ đăng nhập bao lâu thì phải đăng nhập lại."));
            ds.Add(Int(SettingKeys.IdentityPasswordMinLength, NhomTaiKhoan, 8, 6, 128, "ký tự",
                "Độ dài mật khẩu tối thiểu."));
            ds.Add(Int(SettingKeys.IdentityPasswordMaxLength, NhomTaiKhoan, 128, 16, 1024, "ký tự",
                "Độ dài mật khẩu tối đa."));
            ds.Add(Long(SettingKeys.IdentityDocumentFileMaxBytes, NhomTaiKhoan, 10 * MB, 100 * 1024, 50 * MB, "byte",
                "Dung lượng tối đa mỗi ảnh giấy tờ tuỳ thân (CCCD) gửi lên để xác minh danh tính."));
            ds.Add(Seconds(SettingKeys.IdentityRefreshTokenCleanupInterval, NhomKyThuat, 120, 60, 7 * Ngay,
                "Chu kỳ xoá refresh token đã hết hạn."));
            ds.Add(Text(SettingKeys.IdentityFrontendUrl, NhomKyThuat, "http://localhost:5173", 300,
                "Địa chỉ frontend — dùng để dựng link trong email xác thực / đặt lại mật khẩu."));
            ds.Add(Seconds(SettingKeys.IdentityEmailVerifyTtl, NhomTaiKhoan, Ngay, 600, 30 * Ngay,
                "Link xác thực email sống bao lâu."));
            ds.Add(Seconds(SettingKeys.IdentityPasswordResetTtl, NhomTaiKhoan, 30 * 60, 300, Ngay,
                "Link đặt lại mật khẩu sống bao lâu."));
            ds.Add(Long(SettingKeys.IdentityAvatarMaxBytes, NhomTaiKhoan, 2 * MB, 50 * 1024, 20 * MB, "byte",
                "Kích thước tối đa ảnh đại diện."));
            ds.Add(Text(SettingKeys.IdentityLevelRules, NhomTaiKhoan, "2=50/50;3=200/65;4=1000/75;5=5000/85", 200,
                "Điều kiện lên cấp, dạng cấp=số nhãn được duyệt/uy tín tối thiểu, ngăn cách bằng dấu ';' (vd 2=50/50: lên cấp 2 cần 50 nhãn và uy tín 50). Sai định dạng thì dùng mặc định."));
            ds.Add(Text(SettingKeys.IdentityTwoFactorIssuer, NhomTaiKhoan, "DATN Crowd", 50,
                "Tên hiện trong ứng dụng xác thực (Google Authenticator...) khi người dùng bật xác thực 2 lớp."));
            ds.Add(Seconds(SettingKeys.IdentityTwoFactorChallengeTtl, NhomTaiKhoan, 5 * 60, 60, 30 * 60,
                "Tài khoản bật xác thực 2 lớp: sau khi nhập đúng mật khẩu có bao lâu để nhập mã 6 số."));
            ds.Add(Int(SettingKeys.IdentityTwoFactorMaxAttempts, NhomTaiKhoan, 5, 1, 20, "lần",
                "Số lần nhập sai mã xác thực 2 lớp tối đa cho MỘT lần đăng nhập; hết lượt phải đăng nhập lại bằng mật khẩu (chống dò mã)."));
            ds.Add(Int(SettingKeys.IdentityAdultAge, NhomTaiKhoan, 18, 16, 21, "tuổi",
                "Tuổi tối thiểu để xem dự án nội dung nhạy cảm. Tính từ ngày sinh trên giấy tờ đã được admin xác minh."));
            ds.Add(Seconds(SettingKeys.IdentityLevelRecalcInterval, NhomKyThuat, 5, 1, 3600,
                "Identity tính lại cấp / huy hiệu cho labeler vừa có bài được chấp nhận hoặc vừa đổi uy tín sau mỗi khoảng này (số câu được chấp nhận đọc qua gRPC từ project-svc; project-svc không trả lời thì vòng sau thử lại)."));
            ds.Add(Seconds(SettingKeys.IdentityStatsCacheTtl, NhomKyThuat, 60, 0, 3600,
                "Bảng xếp hạng và số câu được chấp nhận (đọc qua gRPC từ project-svc) được giữ trong bộ nhớ của identity bấy lâu. 0 = luôn hỏi lại."));

            // ================= ADMIN =================
            ds.Add(Seconds(SettingKeys.AdminStatsRetryInterval, NhomKyThuat, 10 * 60, 60, 24 * 3600,
                "Thống kê được tổng hợp lúc 00:00 mỗi ngày cho các ngày đã qua. Nếu lúc đó còn ngày chưa có đủ số liệu (ví dụ phần tiền chưa chốt sổ xong) thì thử lại sau khoảng này, tới khi đủ."));
            ds.Add(Int(SettingKeys.AdminStatsBatchDays, NhomKyThuat, 31, 1, 366, "ngày",
                "Mỗi lượt tổng hợp hỏi số liệu của tối đa bấy nhiêu ngày một lần (lần đầu tổng hợp từ ngày sớm nhất có dữ liệu sẽ chia thành nhiều lượt)."));
            // ================= GATEWAY =================
            ds.Add(Int(SettingKeys.GatewayRateLimitPerMinute, NhomKyThuat, 600, 10, 1000000, "request/phút",
                "Mỗi người dùng (hoặc mỗi IP nếu chưa đăng nhập) được gọi tối đa bấy nhiêu request mỗi phút."));
            ds.Add(Int(SettingKeys.GatewayRateLimitAuthPerMinute, NhomKyThuat, 20, 1, 1000000, "request/phút",
                "Mỗi IP: đăng nhập / đăng ký / quên mật khẩu / đặt lại mật khẩu / xác thực email tối đa bấy nhiêu lần mỗi phút."));
            ds.Add(Int(SettingKeys.GatewayRateLimitMoneyPerMinute, NhomKyThuat, 30, 1, 1000000, "request/phút",
                "Mỗi người dùng: tạo lệnh nạp tiền / rút tiền tối đa bấy nhiêu lần mỗi phút."));
            ds.Add(Int(SettingKeys.GatewayRateLimitExportPerMinute, NhomKyThuat, 5, 1, 1000000, "request/phút",
                "Mỗi người thuê: xuất bảng kê chi tiêu (nút \"Xuất hoá đơn\") tối đa bấy nhiêu lần mỗi phút."));

            // ================= THONG BAO =================
            ds.Add(Bool(SettingKeys.NotificationEmailEnabled, NhomThongBao, true,
                "Gửi email thông báo (tắt thì chỉ còn thông báo trong ứng dụng)."));
            ds.Add(Text(SettingKeys.NotificationEmailFrom, NhomThongBao, "Crowd Label <no-reply@crowd.local>", 200,
                "Địa chỉ người gửi email thông báo."));
            ds.Add(Seconds(SettingKeys.NotificationEmailInterval, NhomKyThuat, 5, 1, 3600,
                "Chu kỳ worker gửi email thông báo."));
            ds.Add(Int(SettingKeys.NotificationEmailBatchSize, NhomKyThuat, 50, 1, 1000, "email",
                "Số email mỗi lô gửi."));
            ds.Add(Int(SettingKeys.NotificationRetentionDays, NhomThongBao, 180, 7, 3650, "ngày",
                "Giữ thông báo / email giao dịch bao nhiêu ngày (dòng còn email chờ gửi không bị xoá)."));
            ds.Add(Seconds(SettingKeys.NotificationCleanupInterval, NhomKyThuat, 3600, 60, 86400,
                "Chu kỳ job xoá thông báo quá hạn giữ."));
            ds.Add(Seconds(SettingKeys.NotificationRealtimeTicketTtl, NhomKyThuat, 30, 5, 300,
                "Vé mở kết nối nhận thông báo tức thời sống bao lâu. Trong thời hạn này vé dùng lại được, nên để ngắn."));
            ds.Add(Int(SettingKeys.NotificationEmailMaxAttempts, NhomKyThuat, 5, 1, 50, "lần",
                "Gửi email lỗi bao nhiêu lần thì bỏ (thông báo trong ứng dụng vẫn còn)."));
            ds.Add(Seconds(SettingKeys.NotificationEmailLease, NhomKyThuat, 120, 10, 3600,
                "Một lô email đang gửi dở mà bị bỏ lại (máy chủ thông báo bị thay hoặc khởi động lại giữa chừng) quá khoảng này thì máy chủ khác gửi tiếp phần chưa gửi — email đã gửi không bị gửi lại."));
            ds.Add(Int(SettingKeys.NotificationBroadcastEmailPerMinute, NhomThongBao, 600, 1, 1000000, "email/phút",
                "Số email tối đa mỗi phút khi gửi thông báo hệ thống tới nhiều người (tránh bị nhà cung cấp email chặn). Không áp cho email riêng như rút tiền, bảo mật."));

            // ================= KY THUAT =================
            ds.Add(Seconds(SettingKeys.OutboxPollInterval, NhomKyThuat, 0.5, 0.05, 60,
                "Outbox nghỉ bao lâu khi không có event chờ gửi."));
            ds.Add(Int(SettingKeys.OutboxBatchSize, NhomKyThuat, 50, 1, 5000, "event",
                "Số event mỗi lô outbox."));
            ds.Add(Seconds(SettingKeys.OutboxPublishTimeout, NhomKyThuat, 10, 1, 300,
                "Chờ broker xác nhận một event tối đa bao lâu."));
            ds.Add(Seconds(SettingKeys.OutboxRetryMaxDelay, NhomKyThuat, 300, 1, Ngay,
                "Gửi event thất bại thì thử lại sau 2, 4, 8... giây — không lùi quá mức này."));
            ds.Add(Seconds(SettingKeys.ConsumersReconnectDelay, NhomKyThuat, 5, 1, 300,
                "Consumer chưa nối được RabbitMQ thì thử lại sau bao lâu."));
            ds.Add(Seconds(SettingKeys.OutboxRetention, NhomKyThuat, 7 * Ngay, 3600, 365 * Ngay,
                "Event ĐÃ GỬI giữ trong bảng outbox bao lâu rồi xoá (để tra soát sự cố). Event chưa gửi không bao giờ bị xoá."));
            ds.Add(Seconds(SettingKeys.OutboxCleanupInterval, NhomKyThuat, 300, 10, Ngay,
                "Chu kỳ dọn bảng outbox (event đã gửi) và processed_events (dấu vết chống xử lý trùng) quá hạn."));
            ds.Add(Seconds(SettingKeys.ConsumersProcessedRetention, NhomKyThuat, 14 * Ngay, Ngay, 365 * Ngay,
                "Dấu vết “đã xử lý event này” giữ bao lâu. Phải DÀI hơn thời gian một message có thể bị giao lại (kể cả đưa lại từ DLQ) — quá hạn mà message cũ quay lại thì bị xử lý lần hai."));
            ds.Add(new SettingDefinition(SettingKeys.ConsumersPrefetchCount, NhomKyThuat, SettingType.SoNguyen, JsonValue.Create(10), 1, 1000,
                "message", SettingEffect.Restart,
                "Số message broker đẩy tới mỗi consumer trước khi ack. Có tác dụng khi service khởi động lại."));
            ds.Add(Seconds(SettingKeys.ConsumersRetryMaxDelay, NhomKyThuat, 30, 0, 600,
                "Event xử lý lỗi (lỗi kỹ thuật) được thử lại sau 1, 3, 9, 27... giây — không chờ quá mức này. Trong lúc chờ, hàng đợi đó tạm dừng nhận event khác. 0 = thử lại ngay."));
            ds.Add(Int(SettingKeys.OpsDlqAlertThreshold, NhomKyThuat, 1, 1, 1000000, "message",
                "Một hàng lỗi (DLQ) có từ bấy nhiêu message trở lên thì gửi email báo đội kỹ thuật. Chỉ lỗi kỹ thuật (đã thử lại nhiều lần không được) mới vào DLQ. Việc xem hàng lỗi do đội kỹ thuật làm ở RabbitMQ."));
            ds.Add(Seconds(SettingKeys.OpsDlqCheckInterval, NhomKyThuat, 60, 10, 3600,
                "Chu kỳ admin-svc đọc số message trong các DLQ (RabbitMQ management API) để báo đội kỹ thuật."));
            ds.Add(Seconds(SettingKeys.OpsAlertRepeat, NhomKyThuat, 3600, 60, 86400,
                "DLQ vẫn còn message sau khoảng này thì gửi lại email cảnh báo (tránh gửi mỗi chu kỳ)."));
            ds.Add(Text(SettingKeys.OpsAlertEmail, NhomKyThuat, "", 200,
                "Email đội kỹ thuật nhận cảnh báo lỗi hệ thống (hàng lỗi có message, đối soát lệch, ca dữ liệu hỏng). Trống = chỉ ghi log; đội kỹ thuật xem hàng lỗi ở RabbitMQ và log ở Kibana."));
            ds.Add(Seconds(SettingKeys.SettingsReloadInterval, NhomKyThuat, 5, 1, 3600,
                "Mỗi phần của hệ thống đọc lại setting sau mỗi khoảng này — đổi setting có hiệu lực ở mọi nơi chậm nhất sau khoảng này."));

            // ================= CONG LINK (P2) =================
            ds.Add(Bool(SettingKeys.GateEnabled, NhomCongLink, true,
                "Tắt = trang vượt link chỉ chuyển thẳng tới đích, không phát câu hỏi, không trả tiền người chia sẻ link."));
            ds.Add(Many(SettingKeys.GateAllowedTools, NhomCongLink, "classification,pairwise,number,bbox,keypoint,span", 200, CongCuGanNhan,
                "Công cụ gán nhãn khách làm được ở trang vượt link. Dự án bật cổng link chỉ được dùng các công cụ này; bỏ bớt thì dự án đang chạy ngừng phát qua link."));
            ds.Add(Seconds(SettingKeys.GateCountdown, NhomCongLink, 8, 0, 120,
                "Đếm ngược tối thiểu trước khi khách nộp bài (hệ thống kiểm tra thật, không bỏ qua được)."));
            ds.Add(Int(SettingKeys.GateGoldPerSession, NhomCongLink, 1, 1, 5, "câu",
                "Số câu vàng (đã biết đáp án) mỗi lượt vượt link."));
            ds.Add(Int(SettingKeys.GateRealPerSession, NhomCongLink, 2, 1, 10, "câu",
                "Số câu thật (cần thu thập nhãn) mỗi lượt vượt link."));
            ds.Add(Seconds(SettingKeys.GateSessionTtl, NhomCongLink, 600, 60, 3600,
                "Bộ câu hỏi đã phát sống bao lâu."));
            ds.Add(Seconds(SettingKeys.GateTokenTtl, NhomKyThuat, 180, 30, 900,
                "Token mở link đích dùng một lần, sống bao lâu (VD-L-02)."));
            ds.Add(Seconds(SettingKeys.GateIpDedupeWindow, NhomCongLink, Ngay, 0, 30 * Ngay,
                "Mỗi địa chỉ IP chỉ tính một lượt có tiền cho mỗi link trong khoảng này."));
            ds.Add(Int(SettingKeys.GateMaxLabelsPerSample, NhomCongLink, 5, 1, 1000, "nhãn",
                "Mỗi mẫu nhận tối đa bấy nhiêu nhãn từ cổng link."));
            ds.Add(Long(SettingKeys.GateUnitPriceVnd, NhomCongLink, 1000, 1, 10000000, "đ/nhãn",
                "Đơn giá MỖI nhãn khách vãng lai gán ở cổng link (chốt vào dự án lúc đăng). Chỉ admin đặt; người thuê chỉ được thông báo mức này và tự đặt ngân sách cổng."));
            ds.Add(Int(SettingKeys.GateMaxFailsBeforeBlock, NhomCongLink, 3, 1, 100, "lần",
                "Khách vãng lai trượt câu kiểm tra liên tiếp đủ bấy nhiêu lần (tính theo địa chỉ IP, trong khoảng “Thời gian chặn IP trượt cổng”) thì bị chặn IP. Trả lời đúng một lần thì đếm lại từ đầu."));
            ds.Add(Seconds(SettingKeys.GateBlockDuration, NhomCongLink, Ngay, 60, 30 * Ngay,
                "Chặn IP bao lâu khi trượt quá số lần cho phép. Cũng là khoảng đếm số lần trượt và khoảng nhớ các câu vừa trượt (để lần làm bài khác không gặp lại đúng các câu đó)."));
            ds.Add(Seconds(SettingKeys.GateCacheRefreshInterval, NhomKyThuat, 5, 1, 3600,
                "Cổng link đọc lại danh sách dự án, ngân sách và link đang chạy sau mỗi khoảng này. Tạm dừng dự án, loại câu hỏi hay khoá link có hiệu lực trên cổng chậm nhất sau khoảng này (hết ngân sách thì có hiệu lực ngay)."));
            ds.Add(Seconds(SettingKeys.GateEventFlushInterval, NhomKyThuat, 1, 0.2, 60,
                "Gate chuyển lượt vượt từ Redis Stream sang Kafka (nhãn và tiền) và ClickHouse (thống kê) sau mỗi khoảng này."));
            ds.Add(Int(SettingKeys.GateEventBatchSize, NhomKyThuat, 200, 1, 5000, "lượt",
                "Số lượt vượt gate chuyển mỗi lô."));
            ds.Add(Seconds(SettingKeys.GateEventClaimIdle, NhomKyThuat, 60, 5, 3600,
                "Một lô lượt vượt link đang ghi dở mà bị bỏ lại (máy chủ cổng link khởi động lại giữa chừng) quá khoảng này thì máy chủ khác nhận lại và ghi tiếp — không lượt nào bị bỏ sót."));
            ds.Add(Int(SettingKeys.GateEventMaxDeliveries, NhomKyThuat, 10, 2, 1000, "lần",
                "Một lượt vượt link ghi lỗi bấy nhiêu lần trong khi các lượt khác vẫn ghi được thì để riêng và gửi email báo đội kỹ thuật (một lần cho mỗi lượt), không chặn các lượt sau."));
            ds.Add(Int(SettingKeys.GateEventStreamMax, NhomKyThuat, 1000000, 10000, 100000000, "lượt",
                "Số lượt vượt link tối đa được giữ chờ ghi vào kho thống kê khi kho thống kê gặp sự cố. Vượt mức này thì bỏ phần thống kê cũ nhất (tiền và nhãn không bị ảnh hưởng) để cổng link không phải ngừng."));
            ds.Add(Seconds(SettingKeys.GateCatalogMaxAge, NhomKyThuat, 15, 3, 3600,
                "Cổng link không đọc lại được dữ liệu dự án, ngân sách, link quá khoảng này (cơ sở dữ liệu nguồn gặp sự cố) thì tạm ngừng phục vụ, không dùng dữ liệu cũ (có thể phát câu đã bị loại hoặc mở link đã bị khoá)."));
            ds.Add(Seconds(SettingKeys.GateBudgetReseedWait, NhomKyThuat, 60, 0, 3600,
                "Chỉ dùng khi bộ đếm tiền đã phát của cổng link bị mất (sự cố máy chủ bộ nhớ đệm): cổng chờ khoảng này cho các lượt đang trên đường được trả xong rồi mới khôi phục bộ đếm từ sổ sách và phục vụ lại dự án."));
            ds.Add(Seconds(SettingKeys.RecoCacheRefreshInterval, NhomKyThuat, 30, 5, 3600,
                "Bộ gợi ý đọc lại danh sách dự án đang nhận bài (thưởng, số suất, số bài đã nộp) sau mỗi khoảng này. Dự án mở hay đóng thì có hiệu lực ngay, không phải đợi."));
            ds.Add(Seconds(SettingKeys.RecoFeedSnapshotTtl, NhomKyThuat, 900, 60, 7200,
                "Danh sách dự án đã xếp cho một lượt lướt chợ được giữ bao lâu. Hết hạn hoặc labeler làm mới thì xếp lại."));
            ds.Add(Seconds(SettingKeys.RecoAffinityCacheTtl, NhomKyThuat, 1800, 60, 7 * Ngay,
                "Sở thích của labeler được giữ trong bộ nhớ nhanh bao lâu trước khi đọc lại từ kho chính."));
            ds.Add(Int(SettingKeys.RecoAffinityHalfLifeDays, NhomGoiY, 90, 7, 365, "ngày",
                "Sở thích cũ của labeler giảm còn một nửa sau bấy nhiêu ngày, để gợi ý theo kịp thói quen mới."));
            ds.Add(Int(SettingKeys.RecoNewProjectExposure, NhomGoiY, 200, 0, 100000, "người",
                "Dự án mới được ưu tiên hiện ở chợ cho tới khi bấy nhiêu labeler phù hợp đã thật sự thấy thẻ. Sau đó dự án xếp theo mức được bấm vào thật."));
            ds.Add(Int(SettingKeys.RecoExploreEvery, NhomGoiY, 10, 0, 100, "thẻ",
                "Cứ bấy nhiêu thẻ thì có một thẻ “khám phá”: dự án mới hoặc loại việc labeler chưa từng làm, để thử sở thích. 0 = tắt."));
            ds.Add(Int(SettingKeys.RecoMaxPerBusinessTop, NhomGoiY, 2, 1, 10, "dự án",
                "Trong mỗi 10 thẻ, tối đa bấy nhiêu dự án của cùng một người thuê."));
            ds.Add(Int(SettingKeys.RecoNewInsertsPerPage, NhomGoiY, 2, 0, 10, "dự án",
                "Dự án vừa mở trong lúc labeler đang lướt: chen tối đa bấy nhiêu dự án vào mỗi trang kế tiếp. 0 = chỉ thấy khi làm mới chợ."));
            ds.Add(Int(SettingKeys.RecoLikedReminderHours, NhomGoiY, 24, 1, 168, "giờ",
                "Nhắc labeler dự án đã thích sắp hết hạn chót khi còn bấy nhiêu giờ (mỗi dự án nhắc một lần, chỉ khi chưa nộp bài)."));
            ds.Add(Int(SettingKeys.RecoAbTreatmentPercent, NhomGoiY, 50, 0, 100, "%",
                "Khi có cách gợi ý mới đang chạy thử, bấy nhiêu phần trăm labeler dùng cách mới (mỗi người luôn ở cùng một nhóm), số còn lại dùng cách đang chạy."));
            ds.Add(Seconds(SettingKeys.RecoEventFlushInterval, NhomKyThuat, 2, 0.2, 60,
                "Bộ gợi ý ghi lượt xem / bấm thẻ chợ vào kho thống kê sau mỗi khoảng này."));
            ds.Add(Int(SettingKeys.RecoEventBatchSize, NhomKyThuat, 500, 1, 10000, "lượt",
                "Số lượt xem / bấm thẻ chợ ghi mỗi lô."));
            ds.Add(Seconds(SettingKeys.RecoEventClaimIdle, NhomKyThuat, 60, 5, 3600,
                "Một lô lượt xem / bấm thẻ chợ đang ghi dở mà bị bỏ lại (máy chủ gợi ý bị thay hoặc khởi động lại giữa chừng) quá khoảng này thì máy chủ khác nhận lại và ghi tiếp — không lượt nào bị bỏ sót."));
            ds.Add(Seconds(SettingKeys.RecoModelCheckInterval, NhomKyThuat, 3600, 60, Ngay,
                "Bộ gợi ý kiểm tra có cách gợi ý mới (học từ hành vi mỗi đêm) sau mỗi khoảng này."));
            ds.Add(Int(SettingKeys.LinkCodeLength, NhomCongLink, 7, 5, 12, "ký tự",
                "Độ dài mã link ngẫu nhiên."));
            ds.Add(Int(SettingKeys.LinkBulkMax, NhomCongLink, 100, 1, 1000, "link",
                "Rút gọn hàng loạt tối đa bấy nhiêu link mỗi lần."));
            ds.Add(Seconds(SettingKeys.LinkScanInterval, NhomKyThuat, 2, 1, 3600,
                "Worker quét link chờ kiểm duyệt (Safe Browsing) sau mỗi khoảng này."));
            ds.Add(Int(SettingKeys.LinkReferralPercent, NhomCongLink, 10, 0, 50, "%",
                "Người giới thiệu hưởng phần trăm này trên doanh thu cổng link của người được mời. Lấy từ phần của nền tảng."));
            ds.Add(Int(SettingKeys.LinkReferralMaxPerIp, NhomCongLink, 2, 1, 1000, "tài khoản",
                "Một người giới thiệu đã có bấy nhiêu người nhập mã từ CÙNG một IP trong 24 giờ thì người tiếp theo bị đánh dấu nghi lạm dụng (chưa tính hoa hồng, chờ admin xét)."));
            ds.Add(Int(SettingKeys.LinkReferralBurstPerHour, NhomCongLink, 10, 1, 100000, "tài khoản",
                "Một người giới thiệu đã có bấy nhiêu người nhập mã trong 1 giờ thì người tiếp theo bị đánh dấu nghi lạm dụng (đột biến)."));
            ds.Add(Long(SettingKeys.LinkReferralMinEarningsVnd, NhomCongLink, 50000, 0, 1e12, "đồng",
                "Chỉ trả hoa hồng sau khi người được mời đã tự kiếm được tổng bấy nhiêu (chống tạo tài khoản ảo để tự mời nhau)."));
            ds.Add(Seconds(SettingKeys.LinkReferralClaimWindow, NhomCongLink, 7 * Ngay, 0, 365 * Ngay,
                "Tài khoản mới tạo trong khoảng này mới nhập được mã giới thiệu."));

            // ================= TRO LY TRO CHUYEN (assistant-svc) =================
            ds.Add(Int(SettingKeys.AssistantRetentionDays, NhomTroLy, 30, 1, 365, "ngày",
                "Tin nhắn trò chuyện với trợ lý được giữ bấy nhiêu ngày, quá hạn thì xoá. Cuộc trò chuyện kéo dài hơn mức này sẽ mất các tin đầu."));
            ds.Add(Seconds(SettingKeys.AssistantCleanupInterval, NhomKyThuat, 3600, 60, 86400,
                "Cứ sau khoảng này hệ thống dọn một lần lịch sử trò chuyện với trợ lý đã quá hạn giữ."));

            return ds;
        }

        private static SettingDefinition Bool(string key, string group, bool def, string description)
        {
            return new SettingDefinition(key, group, SettingType.DungSai, JsonValue.Create(def), null, null, "", SettingEffect.NewOperations, description);
        }

        private static SettingDefinition Int(string key, string group, int def, double min, double max, string unit, string description)
        {
            return new SettingDefinition(key, group, SettingType.SoNguyen, JsonValue.Create(def), min, max, unit, SettingEffect.NewOperations, description);
        }

        private static SettingDefinition Long(string key, string group, double def, double min, double max, string unit, string description)
        {
            return new SettingDefinition(key, group, SettingType.SoLon, JsonValue.Create((long)def), min, max, unit, SettingEffect.NewOperations, description);
        }

        private static SettingDefinition Double(string key, string group, double def, double min, double max, string unit, string description)
        {
            return new SettingDefinition(key, group, SettingType.SoThuc, JsonValue.Create(def), min, max, unit, SettingEffect.NewOperations, description);
        }

        private static SettingDefinition Seconds(string key, string group, double def, double min, double max, string description)
        {
            return new SettingDefinition(key, group, SettingType.ThoiGian, JsonValue.Create(def), min, max, "giây", SettingEffect.NewOperations, description);
        }

        private static SettingDefinition Choice(string key, string group, string def, string[] choices, string description)
        {
            return new SettingDefinition(key, group, SettingType.Chuoi, JsonValue.Create(def), null, 50, "", SettingEffect.NewOperations, description, choices);
        }

        /// <summary>Setting "chon nhieu": chuoi "a,b,c", moi phan tu thuoc choices (null = khong kiem tung phan tu).</summary>
        private static SettingDefinition Many(string key, string group, string def, int maxLength, string[]? choices, string description)
        {
            return new SettingDefinition(key, group, SettingType.Chuoi, JsonValue.Create(def), null, maxLength, "ký tự", SettingEffect.NewOperations, description, choices, true);
        }

        private static SettingDefinition Text(string key, string group, string def, int maxLength, string description)
        {
            return new SettingDefinition(key, group, SettingType.Chuoi, JsonValue.Create(def), null, maxLength, "ký tự", SettingEffect.NewOperations, description);
        }
    }
}
