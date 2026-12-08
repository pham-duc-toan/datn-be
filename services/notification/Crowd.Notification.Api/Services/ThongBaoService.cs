using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Notification.Api.Dtos;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Exceptions;
using Crowd.Notification.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Notification.Api.Services
{
    /// <summary>
    /// API cua nguoi dung voi thong bao CUA CHINH MINH (moi truy van loc theo userId tu token). Danh sach = dong ca nhan
    /// (user_id = minh) GHEP dong phat chung khop vai tro trong JWT (kien truc 3.55); da doc cua dong phat chung tinh
    /// tu con tro broadcast_cursors. Nguoi dang ky sau van thay thong bao phat chung con trong han giu.
    /// </summary>
    public sealed class ThongBaoService
    {
        private readonly NotificationDbContext _db;
        private readonly TimeProvider _clock;

        public ThongBaoService(NotificationDbContext db, TimeProvider clock)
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

        public async Task<NotificationPageResponse> DanhSachAsync(
            Guid userId, IEnumerable<string> vaiTro, bool chiChuaDoc, int page, int pageSize, CancellationToken ct)
        {
            int trang = page < 1 ? 1 : page;
            int co = pageSize < 1 || pageSize > 100 ? 20 : pageSize;
            List<Guid> nhom = PhatChung.CuaNguoiDung(vaiTro);
            DateTimeOffset? docToi = await DocToiAsync(userId, ct);

            IQueryable<ThongBao> q = LocCuaToi(userId, nhom, chiChuaDoc, docToi);
            int tong = await q.CountAsync(ct);
            List<ThongBao> ds = await q.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
                .Skip((trang - 1) * co).Take(co).ToListAsync(ct);

            List<NotificationResponse> items = new List<NotificationResponse>();
            foreach (ThongBao t in ds)
            {
                items.Add(TaoResponse(t, docToi));
            }

            return new NotificationPageResponse
            {
                Items = items,
                Page = trang,
                PageSize = co,
                Total = tong,
                UnreadCount = chiChuaDoc ? tong : await DemChuaDocAsync(userId, vaiTro, ct),
            };
        }

        /// <summary>Dong ca nhan chua doc (chi muc rieng phan read_at IS NULL) + dong phat chung moi hon con tro.</summary>
        public async Task<int> DemChuaDocAsync(Guid userId, IEnumerable<string> vaiTro, CancellationToken ct)
        {
            List<Guid> nhom = PhatChung.CuaNguoiDung(vaiTro);
            int caNhan = await _db.ThongBaos.CountAsync(t => t.UserId == userId && t.ReadAt == null, ct);
            return caNhan + await DemPhatChungChuaDocAsync(nhom, await DocToiAsync(userId, ct), ct);
        }

        /// <summary>Dong ca nhan: dat read_at. Dong phat chung: day con tro cua nguoi nay toi created_at cua dong do.</summary>
        public async Task DaDocAsync(Guid userId, IEnumerable<string> vaiTro, Guid id, CancellationToken ct)
        {
            List<Guid> nhom = PhatChung.CuaNguoiDung(vaiTro);
            ThongBao? t = await _db.ThongBaos.FirstOrDefaultAsync(x => x.Id == id && (x.UserId == userId || nhom.Contains(x.UserId)), ct);
            if (t == null)
            {
                throw new NotFoundException("Không tìm thấy thông báo.");
            }

            if (t.LaPhatChung)
            {
                await DayConTroAsync(userId, t.CreatedAt, ct);
                return;
            }

            if (t.DanhDauDaDoc(_clock.GetUtcNow()))
            {
                await _db.SaveChangesAsync(ct);
            }
        }

        /// <summary>Doc het: dat read_at cho dong ca nhan + day con tro phat chung toi bay gio. Tra so thong bao vua doc.</summary>
        public async Task<int> DocHetAsync(Guid userId, IEnumerable<string> vaiTro, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            List<Guid> nhom = PhatChung.CuaNguoiDung(vaiTro);
            int phatChung = await DemPhatChungChuaDocAsync(nhom, await DocToiAsync(userId, ct), ct);
            int caNhan = await _db.ThongBaos
                .Where(t => t.UserId == userId && t.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReadAt, bayGio), ct);
            await DayConTroAsync(userId, bayGio, ct);
            return caNhan + phatChung;
        }

        /// <summary>
        /// Loc thong bao cua toi: ca nhan + phat chung khop vai tro. Chua doc: ca nhan read_at null; phat chung moi hon
        /// con tro (chua co con tro = chua doc cai nao).
        /// </summary>
        private IQueryable<ThongBao> LocCuaToi(Guid userId, List<Guid> nhom, bool chiChuaDoc, DateTimeOffset? docToi)
        {
            IQueryable<ThongBao> q = _db.ThongBaos.AsNoTracking();
            if (!chiChuaDoc)
            {
                return q.Where(t => t.UserId == userId || nhom.Contains(t.UserId));
            }

            if (!docToi.HasValue)
            {
                return q.Where(t => (t.UserId == userId && t.ReadAt == null) || nhom.Contains(t.UserId));
            }

            DateTimeOffset moc = docToi.Value;
            return q.Where(t => (t.UserId == userId && t.ReadAt == null) || (nhom.Contains(t.UserId) && t.CreatedAt > moc));
        }

        private Task<int> DemPhatChungChuaDocAsync(List<Guid> nhom, DateTimeOffset? docToi, CancellationToken ct)
        {
            if (!docToi.HasValue)
            {
                return _db.ThongBaos.CountAsync(t => nhom.Contains(t.UserId), ct);
            }

            DateTimeOffset moc = docToi.Value;
            return _db.ThongBaos.CountAsync(t => nhom.Contains(t.UserId) && t.CreatedAt > moc, ct);
        }

        private async Task<DateTimeOffset?> DocToiAsync(Guid userId, CancellationToken ct)
        {
            ConTroDaDoc? c = await _db.ConTroDaDocs.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
            return c == null ? null : c.ReadUpto;
        }

        /// <summary>Upsert nguyen tu, chi day len (GREATEST): hai tab doc cung luc khong lam con tro lui.</summary>
        private Task<int> DayConTroAsync(Guid userId, DateTimeOffset docToi, CancellationToken ct)
        {
            return _db.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO broadcast_cursors (user_id, read_upto) VALUES ({userId}, {docToi})
                ON CONFLICT (user_id) DO UPDATE SET read_upto = GREATEST(broadcast_cursors.read_upto, EXCLUDED.read_upto)", ct);
        }

        private static NotificationResponse TaoResponse(ThongBao t, DateTimeOffset? docToi)
        {
            DateTimeOffset? daDoc = t.ReadAt;
            if (t.LaPhatChung)
            {
                daDoc = ConTroDaDoc.DaDoc(t.CreatedAt, docToi) ? docToi : null;
            }

            return new NotificationResponse
            {
                Id = t.Id,
                Type = t.Type,
                Title = t.Title,
                Body = t.Body,
                Link = t.Link,
                CreatedAt = t.CreatedAt,
                ReadAt = daDoc,
            };
        }

        public async Task<IReadOnlyList<PreferenceResponse>> TuyChonAsync(Guid userId, CancellationToken ct)
        {
            Dictionary<string, bool> rieng = await _db.TuyChonEmails.AsNoTracking()
                .Where(x => x.UserId == userId).ToDictionaryAsync(x => x.Type, x => x.EmailEnabled, ct);

            List<PreferenceResponse> ds = new List<PreferenceResponse>();
            foreach (LoaiThongBao l in LoaiThongBao.TatCa)
            {
                bool bat;
                bool? r = null;
                if (rieng.TryGetValue(l.Ma, out bat))
                {
                    r = bat;
                }

                ds.Add(new PreferenceResponse { Type = l.Ma, Label = l.Ten, Mandatory = l.BatBuoc, EmailEnabled = l.GuiEmail(r) });
            }

            return ds;
        }

        public async Task<IReadOnlyList<PreferenceResponse>> DatTuyChonAsync(Guid userId, UpdatePreferencesRequest body, CancellationToken ct)
        {
            if (body == null || body.Items == null || body.Items.Count == 0)
            {
                throw new InvalidValueException("thieu_tuy_chon", "Cần danh sách items [{ type, emailEnabled }].");
            }

            foreach (PreferenceItem i in body.Items)
            {
                LoaiThongBao? l = LoaiThongBao.Tim(i.Type ?? string.Empty);
                if (l == null)
                {
                    throw new InvalidValueException("loai_khong_hop_le", "Loại thông báo không tồn tại: " + i.Type + ".");
                }

                if (l.BatBuoc && !i.EmailEnabled)
                {
                    throw new InvalidValueException("loai_bat_buoc", "Email loại " + l.Ma + " là bắt buộc, không tắt được.");
                }

                TuyChonEmail? tc = await _db.TuyChonEmails.FirstOrDefaultAsync(x => x.UserId == userId && x.Type == l.Ma, ct);
                if (tc == null)
                {
                    _db.TuyChonEmails.Add(TuyChonEmail.Tao(userId, l.Ma, i.EmailEnabled));
                }
                else
                {
                    tc.Dat(i.EmailEnabled);
                }
            }

            await _db.SaveChangesAsync(ct);
            return await TuyChonAsync(userId, ct);
        }
    }
}
