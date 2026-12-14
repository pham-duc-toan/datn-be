using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Entities;
using Crowd.Admin.Api.Persistence;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Crowd.Labeling;
using Crowd.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Admin.Api.Services
{
    /// <summary>Loi nghiep vu cua admin-svc → ProblemDetails co "code".</summary>
    public sealed class AdminException : Exception
    {
        public AdminException(int status, string code, string message)
            : base(message)
        {
            Status = status;
            Code = code;
        }

        public int Status { get; }

        public string Code { get; }
    }

    /// <summary>
    /// Quan ly setting he thong: doc, doi (kiem kieu + gioi han + rang buoc giua cac
    /// setting), ghi lich su, phat setting.changed / settings.snapshot qua outbox.
    /// </summary>
    public sealed class SettingService
    {
        public const string Producer = "admin-svc";

        /// <summary>So lan thu lai khi hai ban cung them khoa khoi tao (vi pham khoa chinh).</summary>
        public const int SoLanThuToiDa = 3;

        /// <summary>Cap (nho, lon) phai giu nho ≤ lon sau moi lan doi.</summary>
        private static readonly (string Nho, string Lon)[] RangBuocCap = new (string, string)[]
        {
            (SettingKeys.PaymentDepositMinVnd, SettingKeys.PaymentDepositMaxVnd),
            (SettingKeys.ProjectMinSlots, SettingKeys.ProjectMaxSlots),
            (SettingKeys.ProjectEntranceQuestionDefault, SettingKeys.ProjectEntranceQuestionMax),
            (SettingKeys.IdentityPasswordMinLength, SettingKeys.IdentityPasswordMaxLength),
            (SettingKeys.IdentityAccessTokenLifetime, SettingKeys.IdentityRefreshTokenLifetime),
            (SettingKeys.DatasetZipImageMaxBytes, SettingKeys.DatasetZipTotalMaxBytes),
        };

        private readonly AdminDbContext _db;
        private readonly IOutboxWriter _outbox;
        private readonly SettingsStore _store;
        private readonly TimeProvider _clock;
        private readonly ILogger<SettingService> _logger;

        public SettingService(
            AdminDbContext db, IOutboxWriter outbox, SettingsStore store, TimeProvider clock, ILogger<SettingService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (outbox == null)
            {
                throw new ArgumentNullException(nameof(outbox));
            }

            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _outbox = outbox;
            _store = store;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // DOC
        // =====================================================================

        public async Task<IReadOnlyList<SettingResponse>> DanhSachAsync(string? nhom, CancellationToken ct)
        {
            Dictionary<string, Setting> theoKhoa = await _db.Settings.AsNoTracking().ToDictionaryAsync(s => s.Key, ct);
            List<SettingResponse> ra = new List<SettingResponse>();

            foreach (SettingDefinition d in SettingCatalog.TatCa)
            {
                if (nhom != null && !string.Equals(d.Group, nhom, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Setting? s;
                theoKhoa.TryGetValue(d.Key, out s);
                ra.Add(TaoResponse(d, s));
            }

            return ra;
        }

        public async Task<SettingResponse> ChiTietAsync(string key, CancellationToken ct)
        {
            SettingDefinition d = DinhNghia(key);
            Setting? s = await _db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, ct);
            return TaoResponse(d, s);
        }

        public async Task<IReadOnlyList<SettingHistoryResponse>> LichSuAsync(string key, CancellationToken ct)
        {
            DinhNghia(key);
            List<SettingHistory> ds = await _db.SettingHistory.AsNoTracking()
                .Where(h => h.Key == key)
                .OrderByDescending(h => h.Version)
                .ToListAsync(ct);

            return ds.Select(h => new SettingHistoryResponse
            {
                Version = h.Version,
                OldValue = h.OldValueJson == null ? null : JsonNode.Parse(h.OldValueJson),
                NewValue = JsonNode.Parse(h.NewValueJson),
                ChangedBy = h.ChangedBy,
                ChangedAt = h.ChangedAt,
                Reason = h.Reason,
            }).ToList();
        }

        // =====================================================================
        // DOI
        // =====================================================================

        public async Task<SettingResponse> DoiAsync(string key, UpdateSettingRequest body, Guid admin, CancellationToken ct)
        {
            if (body == null || !body.Value.HasValue)
            {
                throw new AdminException(400, "thieu_gia_tri", "Cần trường \"value\".");
            }

            SettingDefinition d = DinhNghia(key);
            JsonNode? moi = JsonNode.Parse(body.Value.Value.GetRawText());
            string? loi = d.KiemGiaTri(moi);
            if (loi != null)
            {
                throw new AdminException(400, "gia_tri_khong_hop_le", "“" + d.Name + "”: " + loi);
            }

            string json = moi!.ToJsonString();

            Setting? s = await _db.Settings.FirstOrDefaultAsync(x => x.Key == key, ct);
            if (s == null)
            {
                // Chua khoi tao (khong the xay ra sau khi khoi dong) — tao luon.
                s = Setting.KhoiTao(key, d.DefaultValue.ToJsonString(), _clock.GetUtcNow());
                _db.Settings.Add(s);
            }

            if (JsonNode.DeepEquals(JsonNode.Parse(s.ValueJson), moi))
            {
                return TaoResponse(d, s);
            }

            await KiemRangBuocCapAsync(key, moi, ct);

            string cu = s.ValueJson;
            DateTimeOffset bayGio = _clock.GetUtcNow();
            s.Doi(json, admin, bayGio);
            _db.SettingHistory.Add(SettingHistory.Tao(key, cu, json, s.Version, admin, bayGio, body.Reason));

            _outbox.Enqueue(EventEnvelope.Create(
                Producer,
                Guid.CreateVersion7(),
                new SettingChanged
                {
                    Key = key,
                    Value = RawJson.Tu(json),
                    SettingVersion = s.Version,
                    ChangedBy = admin,
                    ChangedAt = bayGio,
                },
                null,
                new EventActor(admin, ActorRole.Admin)));

            await _db.SaveChangesAsync(ct);
            _store.ApDung(key, json, s.Version);

            _logger.LogInformation("Admin {Admin} doi setting {Key}: {Cu} → {Moi} (v{Version})", admin, key, cu, json, s.Version);
            return TaoResponse(d, s);
        }

        private async Task KiemRangBuocCapAsync(string key, JsonNode moi, CancellationToken ct)
        {
            foreach ((string nho, string lon) in RangBuocCap)
            {
                if (key != nho && key != lon)
                {
                    continue;
                }

                string khac = key == nho ? lon : nho;
                Setting? sKhac = await _db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == khac, ct);
                double giaTriKhac = SoCua(sKhac == null ? SettingCatalog.Lay(khac).DefaultValue : JsonNode.Parse(sKhac.ValueJson)!);
                double giaTriMoi = SoCua(moi);

                bool sai = key == nho ? giaTriMoi > giaTriKhac : giaTriMoi < giaTriKhac;
                if (sai)
                {
                    throw new AdminException(
                        409,
                        "xung_dot_setting",
                        "'" + nho + "' phải nhỏ hơn hoặc bằng '" + lon + "' (hiện " + khac + " = " + giaTriKhac + ").");
                }
            }
        }

        // =====================================================================
        // KHOI TAO + SNAPSHOT
        // =====================================================================

        /// <summary>
        /// Moi khoa trong danh muc chua co trong bang → them voi gia tri khoi tao (kem
        /// lich su "khoi tao"). Khong bao gio ghi de gia tri admin da dat. Development co
        /// the dung gia tri dev rieng (vd treo tien 2 phut de test nhanh).
        ///
        /// KHONG XOA khoa nao luc khoi dong (chay nhieu ban, cuon chieu — kiem-nhieu-ban 5.1): ban CU khoi dong lai
        /// (rollback, HPA nhan ban tu ReplicaSet cu) khong biet khoa moi cua ban moi, nen "khoa khong co trong danh
        /// muc cua toi" co the chinh la khoa moi + gia tri admin da dat (vd phi nen tang) — xoa la quay ve mac dinh.
        /// Khoa da bo khoi danh muc (vd quality.fraud_submission_retention, kien truc 3.22) nam yen trong bang: vo hai —
        /// DanhSachAsync di theo danh muc, cac service doc view v_settings bo qua khoa la (SettingsStore.ApDung).
        /// Dong khoa chet chi go bang migration cua admin-svc (co version, chay mot lan).
        ///
        /// Hai ban khoi dong cung luc: ban thua gap vi pham khoa chinh → tinh lai danh sach thieu roi them tiep (toi da
        /// <see cref="SoLanThuToiDa"/> lan), khong lam pod chet.
        /// </summary>
        public async Task<int> KhoiTaoAsync(IReadOnlyDictionary<string, JsonNode> giaTriDev, CancellationToken ct)
        {
            int so = 0;
            for (int lan = 1; lan <= SoLanThuToiDa; lan++)
            {
                try
                {
                    so = await ThemKhoaThieuAsync(giaTriDev, ct);
                    break;
                }
                catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex) && lan < SoLanThuToiDa)
                {
                    // Ban kia vua them cung khoa — bo thay doi dang do, doc lai bang roi them phan con thieu.
                    _db.ChangeTracker.Clear();
                    _logger.LogInformation("Setting: ban khac vua them khoa khoi tao — doc lai bang (lan {Lan})", lan);
                }
            }

            await NapVaoBoNhoAsync(ct);
            return so;
        }

        private async Task<int> ThemKhoaThieuAsync(IReadOnlyDictionary<string, JsonNode> giaTriDev, CancellationToken ct)
        {
            HashSet<string> co = new HashSet<string>(await _db.Settings.Select(s => s.Key).ToListAsync(ct), StringComparer.Ordinal);
            DateTimeOffset bayGio = _clock.GetUtcNow();
            int so = 0;

            HashSet<string> trongDanhMuc = new HashSet<string>(SettingCatalog.TatCa.Select(d => d.Key), StringComparer.Ordinal);
            int soKhoaLa = co.Count(k => !trongDanhMuc.Contains(k));
            if (soKhoaLa > 0)
            {
                _logger.LogInformation("Setting: {So} khoa trong bang khong co trong danh muc cua ban nay — giu nguyen (khong xoa)", soKhoaLa);
            }

            // Khoa tung bi go roi them lai van con lich su cu: danh so TIEP (khong trung (key, version), va ban sao
            // o cac service — chi nhan version moi hon — khong bo qua gia tri moi).
            List<string> moi = SettingCatalog.TatCa.Select(d => d.Key).Where(k => !co.Contains(k)).ToList();
            Dictionary<string, long> lichSuCu = await _db.SettingHistory
                .Where(h => moi.Contains(h.Key))
                .GroupBy(h => h.Key)
                .Select(g => new { Key = g.Key, Max = g.Max(h => h.Version) })
                .ToDictionaryAsync(x => x.Key, x => x.Max, ct);

            foreach (SettingDefinition d in SettingCatalog.TatCa)
            {
                if (co.Contains(d.Key))
                {
                    continue;
                }

                JsonNode? dev;
                JsonNode giaTri = giaTriDev.TryGetValue(d.Key, out dev) ? dev : d.DefaultValue;
                string json = giaTri.ToJsonString();
                long cu;
                long version = lichSuCu.TryGetValue(d.Key, out cu) ? cu + 1 : 1;

                _db.Settings.Add(Setting.KhoiTao(d.Key, json, version, bayGio));
                _db.SettingHistory.Add(SettingHistory.Tao(d.Key, null, json, version, null, bayGio,
                    version == 1 ? "Khoi tao tu danh muc" : "Them lai vao danh muc"));
                so++;
            }

            await _db.SaveChangesAsync(ct);
            return so;
        }

        public async Task NapVaoBoNhoAsync(CancellationToken ct)
        {
            foreach (Setting s in await _db.Settings.AsNoTracking().ToListAsync(ct))
            {
                _store.ApDung(s.Key, s.ValueJson, s.Version);
            }
        }

        // =====================================================================

        private static SettingDefinition DinhNghia(string key)
        {
            SettingDefinition? d = SettingCatalog.Tim(key);
            if (d == null)
            {
                throw new AdminException(404, "khong_tim_thay", "Không có setting '" + key + "'.");
            }

            return d;
        }

        private static double SoCua(JsonNode n)
        {
            return n.GetValue<double>();
        }

        private static SettingResponse TaoResponse(SettingDefinition d, Setting? s)
        {
            return new SettingResponse
            {
                Key = d.Key,
                Name = d.Name,
                Group = d.Group,
                Type = d.TypeName,
                Unit = d.Unit,
                Min = d.Min,
                Max = d.Max,
                Effect = d.EffectName,
                Description = d.Description,
                Choices = d.Choices,
                Multiple = d.ChonNhieu,
                DefaultValue = d.DefaultValue.DeepClone(),
                Value = s == null ? d.DefaultValue.DeepClone() : JsonNode.Parse(s.ValueJson),
                Version = s == null ? 0 : s.Version,
                UpdatedAt = s == null ? null : s.UpdatedAt,
                UpdatedBy = s == null ? null : s.UpdatedBy,
            };
        }
    }
}
