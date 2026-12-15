using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Entities;
using Crowd.Assistant.Api.Exceptions;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// Cuoc tro chuyen + tin nhan (ke hoach chatbot muc 2 va 3.1). Chu so huu = user_id trong token; cuoc cua nguoi khac
    /// tra 404 nhu khong ton tai (BOLA). Moi cuoc chi xu ly MOT cau mot luc: giu luot bang UPDATE ... busy_until, khong giu
    /// transaction luc cho model, dung ca khi chay nhieu ban.
    /// </summary>
    public sealed class HoiThoaiService
    {
        public const int ToiDaCauHoi = 1000;
        public const int ToiDaTrang = 300;
        public const int SoCuocMacDinh = 20;
        public const int SoCuocToiDa = 50;
        public const int SoTinMacDinh = 30;
        public const int SoTinToiDa = 100;

        /// <summary>Giu luot toi da bay nhieu (lon hon Llm:TimeoutSeconds); ban chet giua chung thi het han tu nhan lai.</summary>
        public static readonly TimeSpan ThoiHanGiuLuot = TimeSpan.FromSeconds(90);

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        private readonly AssistantDbContext _db;
        private readonly ITraLoi _traLoi;
        private readonly TimeProvider _clock;
        private readonly ILogger<HoiThoaiService> _logger;

        public HoiThoaiService(AssistantDbContext db, ITraLoi traLoi, TimeProvider clock, ILogger<HoiThoaiService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (traLoi == null)
            {
                throw new ArgumentNullException(nameof(traLoi));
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
            _traLoi = traLoi;
            _clock = clock;
            _logger = logger;
        }

        // ---------------------------------------------------------------- cuoc tro chuyen

        public async Task<CuocTroChuyenDto> TaoCuocAsync(Guid userId, string role, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(role))
            {
                throw new ArgumentException("Thieu vai tro.", nameof(role));
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            CuocTroChuyen cuoc = new CuocTroChuyen
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Role = role,
                CreatedAt = bayGio,
                LastMessageAt = bayGio,
            };
            _db.CuocTroChuyens.Add(cuoc);
            await _db.SaveChangesAsync(ct);
            return new CuocTroChuyenDto { Id = cuoc.Id, Title = null, CreatedAt = cuoc.CreatedAt };
        }

        public async Task<DanhSachCuocDto> LietKeCuocAsync(Guid userId, string? conTro, int? gioiHan, CancellationToken ct)
        {
            int n = ChanSo(gioiHan, SoCuocMacDinh, SoCuocToiDa);
            IQueryable<CuocTroChuyen> nguon;
            if (string.IsNullOrEmpty(conTro))
            {
                nguon = _db.CuocTroChuyens.Where(x => x.UserId == userId);
            }
            else
            {
                DateTimeOffset t;
                Guid id;
                if (!ConTroPhanTrang.TryGiai(conTro, out t, out id))
                {
                    throw AssistantException.ConTroKhongHopLe();
                }

                // So sanh cap (row value) dung chi muc (user_id, last_message_at DESC, id DESC): khong quet lai cac trang truoc.
                nguon = _db.CuocTroChuyens.FromSqlInterpolated(
                    $"SELECT * FROM conversations WHERE user_id = {userId} AND (last_message_at, id) < ({t}, {id})");
            }

            List<CuocTroChuyen> ds = await nguon
                .AsNoTracking()
                .OrderByDescending(x => x.LastMessageAt)
                .ThenByDescending(x => x.Id)
                .Take(n + 1)
                .ToListAsync(ct);

            string? tiep = null;
            if (ds.Count > n)
            {
                ds.RemoveAt(n);
                CuocTroChuyen cuoi = ds[n - 1];
                tiep = ConTroPhanTrang.Ma(cuoi.LastMessageAt, cuoi.Id);
            }

            List<CuocTroChuyenMucDto> items = new List<CuocTroChuyenMucDto>();
            foreach (CuocTroChuyen c in ds)
            {
                items.Add(new CuocTroChuyenMucDto { Id = c.Id, Title = c.Title, LastMessageAt = c.LastMessageAt });
            }

            return new DanhSachCuocDto { Items = items, NextCursor = tiep };
        }

        public async Task<DanhSachTinDto> LietKeTinAsync(Guid userId, Guid conversationId, int? beforeSeq, int? gioiHan, CancellationToken ct)
        {
            await DamBaoLaChuAsync(userId, conversationId, ct);
            int n = ChanSo(gioiHan, SoTinMacDinh, SoTinToiDa);

            IQueryable<TinNhan> q = _db.TinNhans.AsNoTracking().Where(m => m.ConversationId == conversationId);
            if (beforeSeq.HasValue)
            {
                int truoc = beforeSeq.Value;
                q = q.Where(m => m.Seq < truoc);
            }

            List<TinNhan> ds = await q.OrderByDescending(m => m.Seq).Take(n + 1).ToListAsync(ct);
            bool conNua = ds.Count > n;
            if (conNua)
            {
                ds.RemoveAt(n);
            }

            ds.Reverse();
            return new DanhSachTinDto { Items = ds.Select(Dto).ToList(), HasMore = conNua };
        }

        /// <summary>Xoa tin theo conversation_id roi dong cuoc tro chuyen, cung mot transaction.</summary>
        public async Task XoaCuocAsync(Guid userId, Guid conversationId, CancellationToken ct)
        {
            await using (IDbContextTransaction tx = await _db.Database.BeginTransactionAsync(ct))
            {
                int xoaCuoc = await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM conversations WHERE id = {conversationId} AND user_id = {userId}", ct);
                if (xoaCuoc == 0)
                {
                    throw AssistantException.KhongTimThay();
                }

                await _db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM messages WHERE conversation_id = {conversationId}", ct);
                await tx.CommitAsync(ct);
            }
        }

        // ---------------------------------------------------------------- gui mot cau

        /// <summary>
        /// Buoc 3-9 cua luong (ke hoach chatbot muc 2): kiem chu → chong gui trung → giu luot → ghi cau hoi → tra loi → ghi tra loi.
        /// Tra loi that bai (ITraLoi nem LoiTroLyException): cau hoi van luu, tra 503 tro_ly_ban; gui lai CUNG clientMessageId
        /// thi chi sinh lai cau tra loi, khong ghi them cau hoi.
        /// </summary>
        public async Task<CapHoiDapDto> GuiTinAsync(
            Guid userId, string role, string? authorization, Guid conversationId, GuiTinRequest body, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            string text = KiemCauHoi(body.Text);
            string page = KiemTrang(body.Page);
            if (body.ClientMessageId == Guid.Empty)
            {
                throw AssistantException.MaTinKhongHopLe();
            }

            CuocTroChuyen? cuoc = await _db.CuocTroChuyens.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == conversationId && x.UserId == userId, ct);
            if (cuoc == null)
            {
                throw AssistantException.KhongTimThay();
            }

            // Gui trung: cau nay da co tra loi → tra lai cap tin da luu, khong goi model.
            if (cuoc.LastClientMessageId == body.ClientMessageId && cuoc.LastQuestionSeq.HasValue && cuoc.LastReplySeq.HasValue)
            {
                return await LayCapAsync(conversationId, cuoc.LastQuestionSeq.Value, cuoc.LastReplySeq.Value, ct);
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            DateTimeOffset han = bayGio + ThoiHanGiuLuot;
            int giu = await _db.Database.ExecuteSqlInterpolatedAsync(
                $@"UPDATE conversations SET busy_until = {han}
                   WHERE id = {conversationId} AND user_id = {userId} AND (busy_until IS NULL OR busy_until < {bayGio})", ct);
            if (giu == 0)
            {
                // 0 dong: dang giu luot, hoac cuoc vua bi xoa giua hai cau lenh.
                bool conTon = await _db.CuocTroChuyens.AsNoTracking().AnyAsync(x => x.Id == conversationId && x.UserId == userId, ct);
                if (!conTon)
                {
                    throw AssistantException.KhongTimThay();
                }

                AssistantMetrics.GhiCauTraLoi(role, AssistantMetrics.KetCucDangTraLoi);
                throw AssistantException.DangTraLoi();
            }

            try
            {
                // Doc lai khi da giu luot: trang thai on dinh den het luot (ban khac co the vua tra loi xong cung cau nay).
                cuoc = await _db.CuocTroChuyens.AsNoTracking().FirstOrDefaultAsync(x => x.Id == conversationId && x.UserId == userId, ct);
                if (cuoc == null)
                {
                    throw AssistantException.KhongTimThay();
                }

                int hoiSeq;
                if (cuoc.LastClientMessageId == body.ClientMessageId && cuoc.LastQuestionSeq.HasValue)
                {
                    if (cuoc.LastReplySeq.HasValue)
                    {
                        return await LayCapAsync(conversationId, cuoc.LastQuestionSeq.Value, cuoc.LastReplySeq.Value, ct);
                    }

                    // Lan truoc tro ly ban: cau hoi da luu, chi sinh lai cau tra loi.
                    hoiSeq = cuoc.LastQuestionSeq.Value;
                }
                else
                {
                    hoiSeq = await GhiCauHoiAsync(userId, conversationId, body.ClientMessageId, text, page, ct);
                }

                KetQuaTraLoi kq;
                try
                {
                    kq = await _traLoi.TraLoiAsync(
                        new YeuCauTraLoi
                        {
                            UserId = userId,
                            Role = role,
                            ConversationId = conversationId,
                            Text = text,
                            Page = page,
                            Authorization = authorization,
                        },
                        ct);
                }
                catch (LoiTroLyException ex)
                {
                    _logger.LogWarning(ex, "Tro ly khong tra loi duoc ({KetCuc}) o cuoc {Cuoc}", ex.KetCuc, conversationId);
                    AssistantMetrics.GhiCauTraLoi(role, ex.KetCuc);
                    throw AssistantException.TroLyBan();
                }

                int traLoiSeq = await GhiTraLoiAsync(conversationId, kq, ct);
                AssistantMetrics.GhiCauTraLoi(role, AssistantMetrics.KetCucOk);
                return await LayCapAsync(conversationId, hoiSeq, traLoiSeq, ct);
            }
            finally
            {
                // Tha luot du thanh cong hay loi, ke ca khach da ngat ket noi (CancellationToken.None). Chi tha dung luot cua minh:
                // neu luot nay het han va ban khac da giu thi busy_until khac gia tri nay, khong dong toi.
                await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE conversations SET busy_until = NULL WHERE id = {conversationId} AND busy_until = {han}",
                    CancellationToken.None);
            }
        }

        public static string KiemCauHoi(string? text)
        {
            string gon = text == null ? string.Empty : text.Trim();
            if (gon.Length == 0)
            {
                throw AssistantException.CauHoiRong();
            }

            if (gon.Length > ToiDaCauHoi)
            {
                throw AssistantException.CauHoiQuaDai(ToiDaCauHoi);
            }

            return gon;
        }

        public static string KiemTrang(string? page)
        {
            if (page == null || page.Length == 0 || page.Length > ToiDaTrang || page[0] != '/')
            {
                throw AssistantException.TrangKhongHopLe();
            }

            return page;
        }

        // ---------------------------------------------------------------- ghi

        /// <summary>Cap seq + ghi cau hoi + dat last_client_message_id / last_question_seq trong cung mot transaction.</summary>
        private async Task<int> GhiCauHoiAsync(Guid userId, Guid conversationId, Guid clientMessageId, string text, string page, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            await using (IDbContextTransaction tx = await _db.Database.BeginTransactionAsync(ct))
            {
                int seq;
                await using (NpgsqlCommand cmd = Lenh(tx, @"
                    UPDATE conversations SET
                        last_seq = last_seq + 1,
                        last_message_at = @now,
                        last_client_message_id = @cid,
                        last_question_seq = last_seq + 1,
                        last_reply_seq = NULL,
                        title = COALESCE(title, @title)
                    WHERE id = @id AND user_id = @uid
                    RETURNING last_seq"))
                {
                    cmd.Parameters.AddWithValue("now", bayGio);
                    cmd.Parameters.AddWithValue("cid", clientMessageId);
                    cmd.Parameters.AddWithValue("title", TieuDeCuoc.Tao(text));
                    cmd.Parameters.AddWithValue("id", conversationId);
                    cmd.Parameters.AddWithValue("uid", userId);
                    object? kq = await cmd.ExecuteScalarAsync(ct);
                    if (kq == null)
                    {
                        throw AssistantException.KhongTimThay();
                    }

                    seq = Convert.ToInt32(kq, System.Globalization.CultureInfo.InvariantCulture);
                }

                _db.TinNhans.Add(new TinNhan
                {
                    Id = Guid.NewGuid(),
                    ConversationId = conversationId,
                    Seq = seq,
                    Sender = TinNhan.NguoiDung,
                    Text = text,
                    Page = page,
                    CreatedAt = bayGio,
                });
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return seq;
            }
        }

        /// <summary>Cap seq + ghi cau tra loi + dat last_reply_seq. Cuoc da bi xoa luc cho model → 404, khong ghi tin mo coi.</summary>
        private async Task<int> GhiTraLoiAsync(Guid conversationId, KetQuaTraLoi kq, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            await using (IDbContextTransaction tx = await _db.Database.BeginTransactionAsync(ct))
            {
                int seq;
                await using (NpgsqlCommand cmd = Lenh(tx, @"
                    UPDATE conversations SET
                        last_seq = last_seq + 1,
                        last_message_at = @now,
                        last_reply_seq = last_seq + 1
                    WHERE id = @id
                    RETURNING last_seq"))
                {
                    cmd.Parameters.AddWithValue("now", bayGio);
                    cmd.Parameters.AddWithValue("id", conversationId);
                    object? ketQua = await cmd.ExecuteScalarAsync(ct);
                    if (ketQua == null)
                    {
                        throw AssistantException.KhongTimThay();
                    }

                    seq = Convert.ToInt32(ketQua, System.Globalization.CultureInfo.InvariantCulture);
                }

                string? hanhDong = kq.Actions.Count == 0 ? null : JsonSerializer.Serialize(kq.Actions, JsonOptions);
                string[]? congCu = kq.ToolsUsed.Count == 0 ? null : kq.ToolsUsed.ToArray();
                _db.TinNhans.Add(new TinNhan
                {
                    Id = Guid.NewGuid(),
                    ConversationId = conversationId,
                    Seq = seq,
                    Sender = TinNhan.TroLy,
                    Text = kq.Text,
                    ActionsJson = hanhDong,
                    ToolsUsed = congCu,
                    CreatedAt = bayGio,
                });
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return seq;
            }
        }

        // ---------------------------------------------------------------- doc

        private async Task DamBaoLaChuAsync(Guid userId, Guid conversationId, CancellationToken ct)
        {
            bool la = await _db.CuocTroChuyens.AsNoTracking().AnyAsync(x => x.Id == conversationId && x.UserId == userId, ct);
            if (!la)
            {
                throw AssistantException.KhongTimThay();
            }
        }

        private async Task<CapHoiDapDto> LayCapAsync(Guid conversationId, int hoiSeq, int traLoiSeq, CancellationToken ct)
        {
            List<TinNhan> ds = await _db.TinNhans.AsNoTracking()
                .Where(m => m.ConversationId == conversationId && (m.Seq == hoiSeq || m.Seq == traLoiSeq))
                .ToListAsync(ct);
            TinNhan? hoi = ds.FirstOrDefault(m => m.Seq == hoiSeq);
            TinNhan? tra = ds.FirstOrDefault(m => m.Seq == traLoiSeq);
            if (hoi == null || tra == null)
            {
                // Tin da het han giu (bo phan vung) — chi xay ra khi cuoc de qua lau.
                throw AssistantException.KhongTimThay();
            }

            return new CapHoiDapDto { Question = Dto(hoi), Reply = Dto(tra) };
        }

        private static TinNhanDto Dto(TinNhan m)
        {
            List<HanhDongDto> hanhDong = new List<HanhDongDto>();
            if (!string.IsNullOrEmpty(m.ActionsJson))
            {
                List<HanhDongDto>? doc = JsonSerializer.Deserialize<List<HanhDongDto>>(m.ActionsJson, JsonOptions);
                if (doc != null)
                {
                    hanhDong = doc;
                }
            }

            return new TinNhanDto
            {
                Id = m.Id,
                Seq = m.Seq,
                Sender = m.Sender,
                Text = m.Text,
                Actions = hanhDong,
                CreatedAt = m.CreatedAt,
            };
        }

        private static int ChanSo(int? giaTri, int macDinh, int toiDa)
        {
            if (!giaTri.HasValue)
            {
                return macDinh;
            }

            return Math.Min(Math.Max(giaTri.Value, 1), toiDa);
        }

        private NpgsqlCommand Lenh(IDbContextTransaction tx, string sql)
        {
            NpgsqlConnection ketNoi = (NpgsqlConnection)_db.Database.GetDbConnection();
            NpgsqlTransaction giaoDich = (NpgsqlTransaction)tx.GetDbTransaction();
            return new NpgsqlCommand(sql, ketNoi, giaoDich);
        }
    }
}
