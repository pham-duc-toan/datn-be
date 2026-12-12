using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence;
using Crowd.Contracts.Link;
using Crowd.Link.Api.Dtos;
using Crowd.Link.Api.Entities;
using Crowd.Link.Api.Exceptions;
using Crowd.Link.Api.Helpers;
using Crowd.Link.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Link.Api.Services
{
    /// <summary>
    /// Kiem duyet link dich (VD-L-01): quet luc tao, ten mien bi chan, admin tra link theo ma roi vo
    /// hieu hoa. Vi pham thi vo hieu hoa ngay (tien da tra khong thu hoi — kien truc 3.52).
    /// </summary>
    public sealed class ModerationService
    {
        private readonly LinkDbContext _db;
        private readonly LinkEventPublisher _events;
        private readonly LinkService _links;
        private readonly IUrlSafetyChecker _quet;
        private readonly TimeProvider _clock;
        private readonly ILogger<ModerationService> _logger;

        public ModerationService(
            LinkDbContext db,
            LinkEventPublisher events,
            LinkService links,
            IUrlSafetyChecker quet,
            TimeProvider clock,
            ILogger<ModerationService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            if (links == null)
            {
                throw new ArgumentNullException(nameof(links));
            }

            if (quet == null)
            {
                throw new ArgumentNullException(nameof(quet));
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
            _events = events;
            _links = links;
            _quet = quet;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // QUET LINK MOI (worker)
        // =====================================================================

        /// <summary>
        /// Quet mot lo link PendingScan. Moi link mot transaction, khoa dong bang
        /// FOR UPDATE SKIP LOCKED — nhieu ban sao worker khong quet trung.
        /// </summary>
        public async Task<int> QuetMotLoAsync(int coLo, CancellationToken ct)
        {
            List<Guid> ids = await _db.Links.AsNoTracking()
                .Where(l => l.Status == LinkStatus.PendingScan)
                .OrderBy(l => l.CreatedAt)
                .Select(l => l.Id)
                .Take(coLo)
                .ToListAsync(ct);

            int dem = 0;
            foreach (Guid id in ids)
            {
                _db.ChangeTracker.Clear();
                var tx = await _db.Database.BeginTransactionAsync(ct);
                try
                {
                    ShortLink? l = await _db.Links
                        .FromSqlInterpolated($"SELECT *, xmin FROM links WHERE id = {id} AND status = 'PendingScan' FOR UPDATE SKIP LOCKED")
                        .FirstOrDefaultAsync(ct);
                    if (l == null)
                    {
                        await tx.RollbackAsync(ct);
                        continue;
                    }

                    DateTimeOffset bayGio = _clock.GetUtcNow();
                    Caller heThong = Caller.HeThong(Guid.CreateVersion7(), null);

                    List<string> cha = UrlRules.CacTenMienCha(l.Domain);
                    BlockedDomain? chan = await _db.BlockedDomains.AsNoTracking().FirstOrDefaultAsync(d => cha.Contains(d.Domain), ct);
                    string? lyDo = chan != null
                        ? "Ten mien " + chan.Domain + " bi chan: " + chan.Reason
                        : await _quet.KiemAsync(l.DestinationUrl, l.Domain, ct);

                    if (lyDo != null)
                    {
                        l.Chan(lyDo, bayGio);
                        _logger.LogWarning("Chan link {Code} → {Url}: {LyDo}", l.Code, l.DestinationUrl, lyDo);
                    }
                    else
                    {
                        l.KichHoat(bayGio);
                        _events.PhatKichHoat(l, heThong);
                    }

                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    dem++;
                }
                finally
                {
                    await tx.DisposeAsync();
                }
            }

            return dem;
        }

        // =====================================================================
        // ADMIN
        // =====================================================================

        /// <summary>
        /// Chuan hoa ma admin go vao o tim: cat khoang trang hai dau, GIU NGUYEN hoa thuong (ma phan biet hoa thuong).
        /// Rong hoac dai qua cot ma → null (khong co link nao khop, khong can hoi CSDL).
        /// </summary>
        public static string? ChuanHoaMaTraCuu(string? code)
        {
            string ma = code == null ? string.Empty : code.Trim();
            if (ma.Length == 0 || ma.Length > ShortLink.CotMa)
            {
                return null;
            }

            return ma;
        }

        /// <summary>
        /// Tra link theo ma (admin tim link xau de vo hieu hoa — khong con hang doi bao cao). Ma phan biet hoa thuong,
        /// khop dung unique index ux_links_code.
        /// </summary>
        public async Task<LinkResponse> TraTheoMaAsync(string code, CancellationToken ct)
        {
            string? ma = ChuanHoaMaTraCuu(code);
            if (ma == null)
            {
                throw new LinkException(404, "khong_tim_thay", "Không tìm thấy link.");
            }

            ShortLink? l = await _db.Links.AsNoTracking().FirstOrDefaultAsync(x => x.Code == ma, ct);
            if (l == null)
            {
                throw new LinkException(404, "khong_tim_thay", "Không tìm thấy link.");
            }

            return _links.TaoResponse(l);
        }

        /// <summary>
        /// Vo hieu hoa vi vi pham: link ngung phuc vu ngay. Tien da tra cho nguoi chia se KHONG thu hoi — tien vao vi kha dung
        /// ngay tu luc chi (kien truc 3.52, khong con treo); chot chan con lai la duyet lenh rut lon.
        /// </summary>
        public Task<LinkResponse> VoHieuHoaAsync(Guid id, DisableLinkRequest? body, Caller caller, CancellationToken ct)
        {
            return VoHieuHoaAsync(id, body, caller, 1, ct);
        }

        private async Task<LinkResponse> VoHieuHoaAsync(Guid id, DisableLinkRequest? body, Caller caller, int lan, CancellationToken ct)
        {
            string ly = body == null || body.Reason == null ? string.Empty : body.Reason.Trim();
            if (ly.Length == 0)
            {
                throw new LinkException(400, "thieu_ly_do", "Vô hiệu hoá link phải ghi lý do.");
            }

            ShortLink? l = await _db.Links.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (l == null)
            {
                throw new LinkException(404, "khong_tim_thay", "Không tìm thấy link.");
            }

            if (!l.VoHieuHoa("Admin: " + ly, _clock.GetUtcNow()))
            {
                throw new LinkException(409, "link_da_ngung", "Link đã ngừng phục vụ từ trước.");
            }

            _events.PhatVoHieu(l, caller);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException) when (lan < SoLanThuVoHieu)
            {
                // Link vua tao con dang quet (LinkScanWorker cap nhat cung dong) → lan luu cua admin vap khoa lac quan.
                // Admin khong lam gi sai: doc lai link roi thu lai thay vi tra 409 xung_dot_dong_thoi.
                _db.ChangeTracker.Clear();
                return await VoHieuHoaAsync(id, body, caller, lan + 1, ct);
            }

            return _links.TaoResponse(l);
        }

        /// <summary>So lan thu vo hieu hoa khi dong link vua bi viec quet cap nhat cung luc.</summary>
        private const int SoLanThuVoHieu = 3;

        public async Task<IReadOnlyList<BlockedDomainResponse>> DanhSachTenMienChanAsync(CancellationToken ct)
        {
            List<BlockedDomain> ds = await _db.BlockedDomains.AsNoTracking().OrderBy(d => d.Domain).ToListAsync(ct);
            return ds.Select(d => new BlockedDomainResponse { Domain = d.Domain, Reason = d.Reason, CreatedAt = d.CreatedAt }).ToList();
        }

        /// <summary>
        /// Chan ten mien: link dang chay / cho quet tro toi ten mien do (va ten mien con)
        /// bi vo hieu hoa NGAY — tro toi ten mien bi chan la vi pham.
        /// </summary>
        public async Task<BlockedDomainResponse> ChanTenMienAsync(BlockDomainRequest body, Caller caller, CancellationToken ct)
        {
            string tenMien = UrlRules.ChuanHoaTenMienChan(body == null ? null : body.Domain);
            string ly = body == null || body.Reason == null ? string.Empty : body.Reason.Trim();
            if (ly.Length == 0 || ly.Length > 500)
            {
                throw new LinkException(400, "thieu_ly_do", "Lý do chặn 1–500 ký tự.");
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            BlockedDomain d = BlockedDomain.Tao(tenMien, ly, caller.UserId, bayGio);
            _db.BlockedDomains.Add(d);

            string duoi = "." + tenMien;
            List<ShortLink> anhHuong = await _db.Links
                .Where(l => (l.Domain == tenMien || l.Domain.EndsWith(duoi))
                            && (l.Status == LinkStatus.Active || l.Status == LinkStatus.PendingScan))
                .ToListAsync(ct);

            foreach (ShortLink l in anhHuong)
            {
                bool dangPhucVu = l.Status == LinkStatus.Active;
                l.VoHieuHoa("Ten mien " + tenMien + " bi chan: " + ly, bayGio);
                if (dangPhucVu)
                {
                    _events.PhatVoHieu(l, caller);
                }
            }

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "PK_blocked_domains"))
            {
                throw new LinkException(409, "ten_mien_da_chan", "Tên miền đã nằm trong danh sách chặn.");
            }

            return new BlockedDomainResponse { Domain = d.Domain, Reason = d.Reason, CreatedAt = d.CreatedAt, DisabledLinkCount = anhHuong.Count };
        }

        /// <summary>Bo chan: KHONG tu bat lai link da vo hieu hoa (sharer tao link moi).</summary>
        public async Task BoChanTenMienAsync(string domain, CancellationToken ct)
        {
            string tenMien = UrlRules.ChuanHoaTenMienChan(domain);
            BlockedDomain? d = await _db.BlockedDomains.FirstOrDefaultAsync(x => x.Domain == tenMien, ct);
            if (d == null)
            {
                throw new LinkException(404, "khong_tim_thay", "Tên miền không nằm trong danh sách chặn.");
            }

            _db.BlockedDomains.Remove(d);
            await _db.SaveChangesAsync(ct);
        }
    }
}
