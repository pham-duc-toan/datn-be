using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Project;
using Crowd.Labeling;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.Gold;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Cau hoi vang (FB-16). Khong phat event: gate-svc doc cau vang qua view v_gate_gold (kien truc 3.32) sau khi du an publish
    /// bat cong link, ma cau vang thi khoa tu luc roi Draft (KiemTraCoTheSuaCauHoiVang) — khong ai can theo doi
    /// tung lan sua.
    ///
    /// Dap an vang la BI MAT cua du an: chi chu du an xem duoc.
    /// </summary>
    public sealed class GoldSetService
    {
        private readonly ProjectDbContext _db;
        private readonly ProjectAccessService _access;
        private readonly TimeProvider _clock;
        private readonly ISettings _settings;

        public GoldSetService(
            ProjectDbContext db,
            ProjectAccessService access,
            TimeProvider clock,
            ISettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _access = access;
            _clock = clock;
        }

        public async Task<IReadOnlyList<GoldItemResponse>> DanhSachAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            await _access.LayDeQuanLyAsync(projectId, caller, ct);

            List<GoldItem> ds = await _db.GoldItems
                .AsNoTracking()
                .Where(g => g.ProjectId == projectId)
                .OrderByDescending(g => g.CreatedAt)
                .ToListAsync(ct);

            List<GoldItemResponse> ketQua = new List<GoldItemResponse>();
            foreach (GoldItem g in ds)
            {
                ketQua.Add(TaoResponse(g));
            }

            return ketQua;
        }

        public async Task<IReadOnlyList<GoldItemResponse>> ThemAsync(
            Guid projectId, AddGoldItemsRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null || body.Items == null || body.Items.Count == 0)
            {
                throw new InvalidValueException("khong_co_cau_hoi", "Cần ít nhất một câu hỏi vàng.");
            }

            LabelingProject duAn = await _access.LayDeQuanLyAsync(projectId, caller, ct);
            duAn.KiemTraCoTheSuaCauHoiVang();
            LabelSchema schema = duAn.LabelSchema!;

            List<GoldItem> hienCo = await _db.GoldItems.Where(g => g.ProjectId == projectId).ToListAsync(ct);
            if (hienCo.Count + body.Items.Count > _settings.SoNguyen(SettingKeys.ProjectGoldItemsMax))
            {
                throw new InvalidValueException("qua_nhieu_cau_vang", "Tối đa " + _settings.SoNguyen(SettingKeys.ProjectGoldItemsMax) + " câu hỏi vàng mỗi dự án.");
            }

            // Moi mau phai thuoc CHINH du an nay (chong BOLA) va chua lam cau vang.
            List<Guid> mauYeuCau = new List<Guid>();
            foreach (GoldItemInput i in body.Items)
            {
                if (i.SampleId == null || i.Purpose == null || i.ExpectedPayload == null)
                {
                    throw new InvalidValueException("thieu_thong_tin", "Mỗi câu hỏi vàng cần sampleId, expectedPayload và purpose.");
                }

                mauYeuCau.Add(i.SampleId.Value);
            }

            if (mauYeuCau.Distinct().Count() != mauYeuCau.Count)
            {
                throw new InvalidValueException("mau_trung", "Một mẫu xuất hiện hai lần trong yêu cầu.");
            }

            // Metadata mau (rong x cao, thoi luong...) de kiem dap an nam trong mau.
            Dictionary<Guid, RawJson> metadataMau = await _db.Samples
                .AsNoTracking()
                .Where(s => s.ProjectId == projectId && mauYeuCau.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Metadata, ct);
            if (metadataMau.Count != mauYeuCau.Count)
            {
                // Bo loc toan cuc chi cho thay cau da nap xong. Cau co nhung dang cho / bi loi nap → noi ro de nguoi thue
                // khong bi hieu nham la "cau khong thuoc du an".
                string? chuaXong = await _db.Samples.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.ProjectId == projectId && mauYeuCau.Contains(s.Id) && s.IngestState != TrangThaiNap.SanSang)
                    .Select(s => s.OriginalName)
                    .FirstOrDefaultAsync(ct);
                if (chuaXong != null)
                {
                    throw new InvalidValueException(
                        "mau_chua_san_sang",
                        "Mẫu “" + chuaXong + "” chưa nạp xong hoặc bị lỗi — chỉ chọn mẫu đã sẵn sàng làm câu hỏi vàng.");
                }

                throw new InvalidValueException("mau_khong_thuoc_du_an", "Có mẫu không thuộc dự án này.");
            }

            HashSet<Guid> daLaVang = new HashSet<Guid>(hienCo.Select(g => g.SampleId));
            DateTimeOffset bayGio = _clock.GetUtcNow();
            List<GoldItem> moi = new List<GoldItem>();

            foreach (GoldItemInput i in body.Items)
            {
                if (daLaVang.Contains(i.SampleId!.Value))
                {
                    // Ten file goc thay cho ma mau — nguoi thue nhan ra file, khong doc duoc ma.
                    string? tenFile = await _db.Samples.AsNoTracking()
                        .Where(s => s.Id == i.SampleId.Value)
                        .Select(s => s.OriginalName)
                        .FirstOrDefaultAsync(ct);
                    throw new RuleViolationException("da_la_cau_vang", "Mẫu “" + (tenFile ?? "đã chọn") + "” đã là câu hỏi vàng.");
                }

                // Loai du lieu va cong cu do TAP NHAN cua du an quyet dinh, client chi
                // gui phan du lieu. Sai dinh dang → LabelFormatException → 400.
                LabelPayload dapAn = LabelPayload.Tao(
                    schema,
                    i.ExpectedPayload!.Value,
                    SampleMetadata.Tu(metadataMau[i.SampleId.Value]));

                GoldItem g = GoldItem.Tao(
                    projectId,
                    i.SampleId.Value,
                    dapAn,
                    i.Purpose!.Value,
                    bayGio);

                moi.Add(g);
            }

            _db.GoldItems.AddRange(moi);

            await _db.SaveChangesAsync(ct);

            List<GoldItemResponse> ketQua = new List<GoldItemResponse>();
            foreach (GoldItem g in moi)
            {
                ketQua.Add(TaoResponse(g));
            }

            return ketQua;
        }

        public async Task XoaAsync(Guid projectId, Guid goldItemId, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(projectId, caller, ct);
            duAn.KiemTraCoTheSuaCauHoiVang();

            List<GoldItem> hienCo = await _db.GoldItems.Where(g => g.ProjectId == projectId).ToListAsync(ct);
            GoldItem? canXoa = hienCo.FirstOrDefault(g => g.Id == goldItemId);

            if (canXoa == null)
            {
                throw new NotFoundException("Không tìm thấy câu hỏi vàng.");
            }

            _db.GoldItems.Remove(canXoa);

            await _db.SaveChangesAsync(ct);
        }

        private static GoldItemResponse TaoResponse(GoldItem g)
        {
            return new GoldItemResponse
            {
                Id = g.Id,
                SampleId = g.SampleId,
                ExpectedPayload = g.ExpectedPayload,
                Purpose = g.Purpose,
            };
        }
    }
}
