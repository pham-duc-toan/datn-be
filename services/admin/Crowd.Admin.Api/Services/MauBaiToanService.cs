using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Entities;
using Crowd.Admin.Api.Persistence;
using Crowd.BuildingBlocks.Persistence;
using Crowd.Labeling;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Admin.Api.Services
{
    /// <summary>Danh muc loai bai toan / template workspace (FM-03) — xem MauBaiToan.</summary>
    public sealed class MauBaiToanService
    {
        private readonly AdminDbContext _db;
        private readonly TimeProvider _clock;

        public MauBaiToanService(AdminDbContext db, TimeProvider clock)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _clock = clock;
        }

        /// <summary>Moi lo hoi CSDL: 20 ma ung vien (goc, goc-2 … goc-20).</summary>
        private const int KichThuocLo = 20;

        /// <summary>Toi da 50 lo (1000 ma cung ten) truoc khi bao loi.</summary>
        private const int SoLoToiDa = 50;

        /// <summary>So lan thu lai khi hai admin tao cung luc va dung cung mot ma.</summary>
        private const int SoLanThuToiDa = 5;

        /// <summary>Danh sach cho moi nguoi dang nhap: chi mau dang bat. Admin (tatCa) thay ca mau da tat.</summary>
        public async Task<IReadOnlyList<TemplateResponse>> DanhSachAsync(string? modality, bool tatCa, CancellationToken ct)
        {
            IQueryable<MauBaiToan> q = _db.MauBaiToans.AsNoTracking();
            if (!tatCa)
            {
                q = q.Where(m => m.Active);
            }

            if (!string.IsNullOrWhiteSpace(modality))
            {
                string mo = modality.Trim().ToLowerInvariant();
                q = q.Where(m => m.Modality == mo);
            }

            List<MauBaiToan> ds = await q.OrderBy(m => m.Modality).ThenBy(m => m.Name).ToListAsync(ct);
            return ds.Select(TaoResponse).ToList();
        }

        public async Task<TemplateResponse> LayAsync(Guid id, bool tatCa, CancellationToken ct)
        {
            MauBaiToan? m = await _db.MauBaiToans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (m == null || (!m.Active && !tatCa))
            {
                throw new AdminException(404, "khong_tim_thay", "Không tìm thấy mẫu bài toán.");
            }

            return TaoResponse(m);
        }

        public async Task<TemplateResponse> TaoAsync(TemplateRequest body, Guid adminId, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            DuLieuMau d = KiemTra(body);

            // Ma do he thong sinh tu ten (body.Code cu neu con gui thi bo qua). Ten khong con chu / so → ma du phong ngau nhien.
            string goc = MaMauBaiToan.GocTuTen(d.Ten);
            if (goc.Length == 0)
            {
                goc = MaMauBaiToan.DuPhong();
            }

            // Tim ma trong: hoi CSDL theo lo ma ung vien (goc, goc-2, goc-3...) bang IN khop chinh xac — dung chi muc duy nhat,
            // khong quet bang. Hai admin tao cung luc co the cung chon mot ma: ben thua bi unique violation → thu ma ke tiep.
            int thuTu = 1;
            for (int lanThu = 0; lanThu < SoLanThuToiDa; lanThu++)
            {
                thuTu = await TimThuTuConTrongAsync(goc, thuTu, ct);
                string ma = MaMauBaiToan.UngVien(goc, thuTu);
                MauBaiToan m = MauBaiToan.Tao(ma, d.Ten, d.MoTa, d.Modality, d.TapNhan, body.SuggestedUnitPriceVnd,
                    body.SuggestedRedundancy, adminId, _clock.GetUtcNow());
                _db.MauBaiToans.Add(m);
                try
                {
                    await _db.SaveChangesAsync(ct);
                    return TaoResponse(m);
                }
                catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_workspace_templates_code"))
                {
                    _db.Entry(m).State = EntityState.Detached;
                    thuTu = thuTu + 1;
                }
            }

            throw new AdminException(409, "ma_da_ton_tai", "Không tạo được mã cho mẫu này, vui lòng thử lại hoặc đổi tên mẫu.");
        }

        /// <summary>Thu tu nho nhat (tu <paramref name="tu"/>) ma ma ung vien chua ai dung.</summary>
        private async Task<int> TimThuTuConTrongAsync(string goc, int tu, CancellationToken ct)
        {
            int batDau = tu;
            for (int lo = 0; lo < SoLoToiDa; lo++)
            {
                List<string> ungVien = MaMauBaiToan.DanhSachUngVien(goc, batDau, KichThuocLo);
                List<string> daCo = await _db.MauBaiToans.AsNoTracking()
                    .Where(x => ungVien.Contains(x.Code))
                    .Select(x => x.Code)
                    .ToListAsync(ct);
                int trong = MaMauBaiToan.ThuTuConTrong(goc, batDau, KichThuocLo, new HashSet<string>(daCo));
                if (trong > 0)
                {
                    return trong;
                }

                batDau = batDau + KichThuocLo;
            }

            throw new AdminException(409, "ma_da_ton_tai", "Đã có quá nhiều mẫu cùng tên, hãy đặt tên khác cho mẫu này.");
        }

        public async Task<TemplateResponse> SuaAsync(Guid id, TemplateRequest body, Guid adminId, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            MauBaiToan m = await LayDeSuaAsync(id, ct);
            DuLieuMau d = KiemTra(body);
            m.Sua(d.Ten, d.MoTa, d.Modality, d.TapNhan, body.SuggestedUnitPriceVnd, body.SuggestedRedundancy, adminId, _clock.GetUtcNow());
            await _db.SaveChangesAsync(ct);
            return TaoResponse(m);
        }

        public async Task<TemplateResponse> DatHoatDongAsync(Guid id, bool bat, Guid adminId, CancellationToken ct)
        {
            MauBaiToan m = await LayDeSuaAsync(id, ct);
            m.DatHoatDong(bat, adminId, _clock.GetUtcNow());
            await _db.SaveChangesAsync(ct);
            return TaoResponse(m);
        }

        /// <summary>
        /// Mau co san cho moi truong dev (seed): them mau con thieu theo code, khong ghi de mau admin da sua.
        /// Mau seed ban cu (ten khong dau, chua ai sua: Version 1, nguoi sua la admin seed) duoc nang len ban co dau.
        /// </summary>
        public async Task<int> SeedAsync(Guid adminId, CancellationToken ct)
        {
            // { ma, ten cu (ban khong dau), ten, mo ta, tap nhan (moi cong cu kem cau hoi) }
            string[][] ds = new string[][]
            {
                new string[] { "phan-loai-anh", "Phan loai anh", "Phân loại ảnh", "Mỗi ảnh chọn một lớp.",
                    "{\"modality\":\"image\",\"tools\":[{\"name\":\"lop\",\"kind\":\"classification\",\"classes\":[\"Lớp A\",\"Lớp B\"],\"question\":\"Ảnh này thuộc lớp nào?\"}]}" },
                new string[] { "ner-tieng-viet", "Gan the thuc the tieng Viet", "Gán thẻ thực thể tiếng Việt", "Đánh dấu tên người, địa điểm, tổ chức trong văn bản.",
                    "{\"modality\":\"text\",\"tools\":[{\"name\":\"thuc_the\",\"kind\":\"span\",\"classes\":[\"Tên người\",\"Địa điểm\",\"Tổ chức\"],\"question\":\"Bôi đen tên người, địa điểm, tổ chức (trọn cụm từ, không lấy dấu câu).\"}]}" },
                new string[] { "chep-loi-am-thanh", "Chep loi am thanh", "Chép lời âm thanh", "Nghe và chép lại lời nói, đánh dấu đoạn có tiếng nói.",
                    "{\"modality\":\"audio\",\"tools\":[{\"name\":\"loi_noi\",\"kind\":\"transcription\",\"question\":\"Đoạn âm thanh này nói gì? Chép đúng từng từ, không sửa ngữ pháp.\"},{\"name\":\"doan\",\"kind\":\"temporalSegment\",\"classes\":[\"Giọng nói\",\"Im lặng\"],\"question\":\"Đánh dấu đoạn có giọng nói và đoạn im lặng.\"}]}" },
                new string[] { "phat-hien-vat-the-xoay", "Phat hien vat the (khung xoay)", "Phát hiện vật thể (khung xoay)", "Vẽ khung xoay theo hướng vật thể — xuất YOLO-OBB.",
                    "{\"modality\":\"image\",\"tools\":[{\"name\":\"khung\",\"kind\":\"bbox\",\"classes\":[\"Vật thể\"],\"rotatable\":true,\"question\":\"Khoanh tất cả vật thể trong ảnh — khung ôm sát, xoay theo cạnh dài.\"}]}" },
            };

            int moi = 0;
            foreach (string[] m in ds)
            {
                string ma = m[0];
                LabelSchema tapNhan = LabelSchema.Doc(m[4]);
                MauBaiToan? co = await _db.MauBaiToans.FirstOrDefaultAsync(x => x.Code == ma, ct);
                if (co == null)
                {
                    _db.MauBaiToans.Add(MauBaiToan.Tao(ma, m[2], m[3], tapNhan.Modality, tapNhan.ToRawJson().Json, null, null, adminId, _clock.GetUtcNow()));
                    moi++;
                }
                else if (co.Version == 1 && co.UpdatedBy == adminId && co.Name == m[1])
                {
                    co.Sua(m[2], m[3], tapNhan.Modality, tapNhan.ToRawJson().Json, co.SuggestedUnitPriceVnd, co.SuggestedRedundancy, adminId, _clock.GetUtcNow());
                }
            }

            await _db.SaveChangesAsync(ct);
            return moi;
        }

        private async Task<MauBaiToan> LayDeSuaAsync(Guid id, CancellationToken ct)
        {
            MauBaiToan? m = await _db.MauBaiToans.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (m == null)
            {
                throw new AdminException(404, "khong_tim_thay", "Không tìm thấy mẫu bài toán.");
            }

            return m;
        }

        private sealed class DuLieuMau
        {
            public required string Ten { get; init; }

            public required string MoTa { get; init; }

            public required string Modality { get; init; }

            public required string TapNhan { get; init; }
        }

        private static DuLieuMau KiemTra(TemplateRequest body)
        {
            string ten = (body.Name ?? string.Empty).Trim();
            if (ten.Length == 0 || ten.Length > MauBaiToan.DoDaiTenToiDa)
            {
                throw new AdminException(400, "ten_khong_hop_le", "name: 1-" + MauBaiToan.DoDaiTenToiDa + " ký tự.");
            }

            string moTa = (body.Description ?? string.Empty).Trim();
            if (moTa.Length > MauBaiToan.DoDaiMoTaToiDa)
            {
                throw new AdminException(400, "mo_ta_qua_dai", "description tối đa " + MauBaiToan.DoDaiMoTaToiDa + " ký tự.");
            }

            if (body.SuggestedUnitPriceVnd.HasValue && body.SuggestedUnitPriceVnd.Value < 0)
            {
                throw new AdminException(400, "gia_khong_hop_le", "suggestedUnitPriceVnd >= 0.");
            }

            if (body.SuggestedRedundancy.HasValue && (body.SuggestedRedundancy.Value < 1 || body.SuggestedRedundancy.Value > 20))
            {
                throw new AdminException(400, "redundancy_khong_hop_le", "suggestedRedundancy 1-20.");
            }

            if (body.LabelSchema.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                throw new AdminException(400, "thieu_tap_nhan", "labelSchema phải là object (có modality, tools).");
            }

            // Cung bo doc voi project-svc: mau qua duoc day thi ap vao du an cung qua.
            LabelSchema tapNhan;
            try
            {
                tapNhan = LabelSchema.Doc(body.LabelSchema.GetRawText());
            }
            catch (LabelFormatException ex)
            {
                throw new AdminException(400, "tap_nhan_khong_hop_le", ex.Message);
            }

            return new DuLieuMau
            {
                Ten = ten,
                MoTa = moTa,
                Modality = tapNhan.Modality,
                TapNhan = tapNhan.ToRawJson().Json,
            };
        }

        private static TemplateResponse TaoResponse(MauBaiToan m)
        {
            return new TemplateResponse
            {
                Id = m.Id,
                Code = m.Code,
                Name = m.Name,
                Description = m.Description,
                Modality = m.Modality,
                LabelSchema = JsonNode.Parse(m.LabelSchemaJson),
                SuggestedUnitPriceVnd = m.SuggestedUnitPriceVnd,
                SuggestedRedundancy = m.SuggestedRedundancy,
                Active = m.Active,
                Version = m.Version,
                UpdatedAt = m.UpdatedAt,
            };
        }
    }
}
