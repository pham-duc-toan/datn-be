using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Persistence;
using Crowd.Notification.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.Notification.Api.Workers
{
    /// <summary>
    /// Gui email cho thong bao dang cho (email_state = Pending, toi han email_next_at). Moi lo mot
    /// transaction ngan nhan lo (FOR UPDATE SKIP LOCKED + han thue notification.email_lease) — chay nhieu instance khong gui trung.
    /// Loi SMTP → hen gui lai (backoff luy thua), qua notification.email_max_attempts thi bo.
    /// Tat notification.email_enabled → worker ngung gui (thu van cho, bat lai thi gui tiep).
    ///
    /// Gioi han: SMTP thanh cong nhung luu ket qua loi (hoac pod chet dung luc dang gui) → email do gui LAI (at-least-once). Chap nhan:
    /// trung mot email it hai hon mat email (rut tien, khoa tai khoan). Nhung CHI email dang gui: ket qua luu NGAY sau tung email
    /// (khong giu ca lo trong mot transaction), nen pod bi thay giua lo khong gui lai ca lo (kiem-nhieu-ban 5.8).
    ///
    /// Thong bao PHAT CHUNG (kien truc 3.55) la mot DOT gui, khong phai mot email: dong phat chung giu con tro
    /// (email_cursor); moi lo doc mot trang nguoi nhan tu v_contacts theo user_id tang dan, bo qua ai tat email loai
    /// nay, gui, ghi con tro, roi hen lo sau theo notification.broadcast_email_per_minute. Ai gui loi thi chuyen sang
    /// hang email giao dich (tu thu lai gian dan). Email ca nhan / giao dich luon duoc gui truoc, khong bi gioi han nay.
    /// </summary>
    public sealed class EmailWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ISettings _settings;
        private readonly IGuiEmail _email;
        private readonly TimeProvider _clock;
        private readonly ILogger<EmailWorker> _logger;
        private readonly NguonLienHe _lienHe;

        public EmailWorker(
            IServiceScopeFactory scopeFactory, ISettings settings, IGuiEmail email, TimeProvider clock, NguonLienHe lienHe, ILogger<EmailWorker> logger)
        {
            if (lienHe == null)
            {
                throw new ArgumentNullException(nameof(lienHe));
            }

            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (email == null)
            {
                throw new ArgumentNullException(nameof(email));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _scopeFactory = scopeFactory;
            _settings = settings;
            _email = email;
            _clock = clock;
            _logger = logger;
            _lienHe = lienHe;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (_settings.DungSai(SettingKeys.NotificationEmailEnabled))
                    {
                        // Email giao dich (link xac thuc / dat lai mat khau) truoc: nguoi dung dang doi.
                        int so;
                        do
                        {
                            so = await MotLoGiaoDichAsync(stoppingToken);
                        }
                        while (so >= _settings.SoNguyen(SettingKeys.NotificationEmailBatchSize));

                        do
                        {
                            so = await MotLoAsync(stoppingToken);
                        }
                        while (so >= _settings.SoNguyen(SettingKeys.NotificationEmailBatchSize));

                        // Dot email phat chung: lam tiep trong vong nay khi lo sau da toi han (toc do cao).
                        bool tiep;
                        int soLo = 0;
                        do
                        {
                            tiep = await MotLoPhatChungAsync(stoppingToken);
                            soLo++;
                        }
                        while (tiep && soLo < SoLoPhatChungToiDaMoiVong);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Gui email thong bao loi — thu lai vong sau");
                }

                try
                {
                    await ChoTheoSetting.ChoAsync(_settings, SettingKeys.NotificationEmailInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Chan tren so lo phat chung trong mot vong — de vong sau con kiem lai setting / email ca nhan moi.</summary>
        private const int SoLoPhatChungToiDaMoiVong = 200;

        /// <summary>
        /// Mot lo email thong bao ca nhan. Hai buoc (kiem-nhieu-ban 5.8):
        ///   1. NHAN lo: transaction ngan, FOR UPDATE SKIP LOCKED, day email_next_at ra tuong lai (HAN THUE notification.email_lease)
        ///      roi COMMIT — khong ban nao khac chon cac email nay;
        ///   2. GUI tung email, sau MOI email luu ket qua NGAY (khong giu ca lo trong mot transaction). Pod bi thay giua lo thi cac
        ///      email da gui da duoc danh dau — khong gui lai; SIGTERM → tra phan chua gui ve hang cho ngay; chet dot ngot → het han
        ///      thue ban khac gui tiep. Chi email DANG gui luc pod chet co the toi nguoi nhan hai lan (SMTP khong co khoa chong trung).
        /// </summary>
        public async Task<int> MotLoAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
                DateTimeOffset bayGio = _clock.GetUtcNow();
                List<ThongBao> lo;
                using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct))
                {
                    // Dong phat chung (user_id = ma danh rieng) di duong rieng: MotLoPhatChungAsync.
                    lo = await db.ThongBaos
                        .FromSqlRaw(
                            "SELECT * FROM notifications WHERE email_state = 'Pending' AND email_next_at <= {0} " +
                            "AND user_id <> ALL({2}) ORDER BY email_next_at LIMIT {1} FOR UPDATE SKIP LOCKED",
                            bayGio, _settings.SoNguyen(SettingKeys.NotificationEmailBatchSize), PhatChung.MoiMa)
                        .ToListAsync(ct);
                    DateTimeOffset giuDen = bayGio + _settings.ThoiGian(SettingKeys.NotificationEmailLease);
                    foreach (ThongBao t in lo)
                    {
                        t.GiuCho(giuDen);
                    }

                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }

                if (lo.Count == 0)
                {
                    return 0;
                }

                int daXong = 0;
                try
                {
                    List<Guid> ids = lo.Select(t => t.UserId).Distinct().ToList();
                    // Dia chi lien lac doc thang view v_contacts cua identity (3.32), khong ban sao.
                    Dictionary<Guid, LienHe> lienHe = await _lienHe.LayAsync(ids, ct);
                    string tu = _settings.Chuoi(SettingKeys.NotificationEmailFrom);
                    int toiDa = _settings.SoNguyen(SettingKeys.NotificationEmailMaxAttempts);

                    foreach (ThongBao t in lo)
                    {
                        await GuiMotAsync(t, lienHe, tu, toiDa, ct);
                        await db.SaveChangesAsync(ct);
                        daXong++;
                    }
                }
                catch (Exception)
                {
                    foreach (ThongBao t in lo.Skip(daXong))
                    {
                        t.TraLaiCho(_clock.GetUtcNow());
                    }

                    await db.SaveChangesAsync(CancellationToken.None);
                    throw;
                }

                return lo.Count;
            }
        }

        /// <summary>Mot lo email giao dich (xac thuc, dat lai mat khau...) — cung cach nhan co han thue + luu tung email nhu <see cref="MotLoAsync"/>.</summary>
        public async Task<int> MotLoGiaoDichAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
                DateTimeOffset bayGio = _clock.GetUtcNow();
                List<EmailGiaoDich> lo;
                using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct))
                {
                    lo = await db.EmailGiaoDichs
                        .FromSqlRaw(
                            "SELECT * FROM transactional_emails WHERE state = 'Pending' AND next_at <= {0} " +
                            "ORDER BY next_at LIMIT {1} FOR UPDATE SKIP LOCKED",
                            bayGio, _settings.SoNguyen(SettingKeys.NotificationEmailBatchSize))
                        .ToListAsync(ct);
                    DateTimeOffset giuDen = bayGio + _settings.ThoiGian(SettingKeys.NotificationEmailLease);
                    foreach (EmailGiaoDich e in lo)
                    {
                        e.GiuCho(giuDen);
                    }

                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }

                if (lo.Count == 0)
                {
                    return 0;
                }

                string tu = _settings.Chuoi(SettingKeys.NotificationEmailFrom);
                int toiDa = _settings.SoNguyen(SettingKeys.NotificationEmailMaxAttempts);
                int daXong = 0;
                try
                {
                    foreach (EmailGiaoDich e in lo)
                    {
                        try
                        {
                            await _email.GuiAsync(tu, e.ToEmail, e.DisplayName, e.Subject, e.Body, ct);
                            e.DaGui(_clock.GetUtcNow());
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            e.GuiLoi(ex.GetType().Name + ": " + ex.Message, toiDa, _clock.GetUtcNow());
                            _logger.LogWarning("Gui email giao dich {Id} loi lan {Lan}: {Loi}", e.Id, e.Attempts, ex.Message);
                        }

                        // Luu NGAY tung email: pod bi thay giua lo khong lam gui lai email da gui.
                        await db.SaveChangesAsync(ct);
                        daXong++;
                    }
                }
                catch (Exception)
                {
                    foreach (EmailGiaoDich e in lo.Skip(daXong))
                    {
                        e.TraLaiCho(_clock.GetUtcNow());
                    }

                    await db.SaveChangesAsync(CancellationToken.None);
                    throw;
                }

                return lo.Count;
            }
        }

        /// <summary>
        /// Mot lo cua MOT dot email phat chung. Tra true neu lo nay day trang va lo sau da toi han ngay (goi tiep).
        /// Nhan dong phat chung FOR UPDATE SKIP LOCKED + han thue (nhu <see cref="MotLoAsync"/>): hai instance khong gui trung mot
        /// trang. Con tro ghi sau MOI nguoi nhan da gui (khong doi het trang): pod bi thay giua trang thi ban khac tiep tuc tu nguoi
        /// ke tiep, khong gui lai ca trang (kiem-nhieu-ban 5.8).
        /// </summary>
        public async Task<bool> MotLoPhatChungAsync(CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
                DateTimeOffset bayGio = _clock.GetUtcNow();
                ThongBao t;
                using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct))
                {
                    List<ThongBao> ds = await db.ThongBaos
                        .FromSqlRaw(
                            "SELECT * FROM notifications WHERE email_state = 'Pending' AND user_id = ANY({0}) AND email_next_at <= {1} " +
                            "ORDER BY email_next_at LIMIT 1 FOR UPDATE SKIP LOCKED",
                            PhatChung.MoiMa, bayGio)
                        .ToListAsync(ct);
                    if (ds.Count == 0)
                    {
                        await tx.CommitAsync(ct);
                        return false;
                    }

                    t = ds[0];
                    t.GiuCho(bayGio + _settings.ThoiGian(SettingKeys.NotificationEmailLease));
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }

                try
                {
                    int moiPhut = _settings.SoNguyen(SettingKeys.NotificationBroadcastEmailPerMinute);
                    int coLo = Math.Min(_settings.SoNguyen(SettingKeys.NotificationEmailBatchSize), moiPhut);
                    List<LienHe> trang = await _lienHe.TrangNguoiNhanAsync(PhatChung.VaiTro(t.UserId), t.EmailCursor ?? Guid.Empty, coLo, ct);

                    int daGui = 0;
                    if (trang.Count > 0)
                    {
                        daGui = await GuiTrangPhatChungAsync(db, t, trang, ct);
                    }

                    bool het = trang.Count < coLo;
                    DateTimeOffset loSau = _clock.GetUtcNow() + PhatChung.ChoSauLo(daGui, moiPhut);
                    if (het)
                    {
                        t.XongPhatChung(_clock.GetUtcNow());
                        _logger.LogInformation("Email thong bao phat chung {Id}: da duyet het nguoi nhan", t.Id);
                    }
                    else
                    {
                        t.GuiPhatChungTiep(trang[trang.Count - 1].UserId, loSau);
                    }

                    await db.SaveChangesAsync(ct);
                    return !het && loSau <= _clock.GetUtcNow();
                }
                catch (Exception)
                {
                    // Tra dong ve hang cho ngay (con tro da luu theo tung nguoi) de ban nao do gui tiep, khong cho het han thue.
                    t.TraLaiCho(_clock.GetUtcNow());
                    await db.SaveChangesAsync(CancellationToken.None);
                    throw;
                }
            }
        }

        /// <summary>Gui mot trang nguoi nhan; bo qua ai tat email loai nay. Tra so email DA THU gui (tinh vao toc do).</summary>
        private async Task<int> GuiTrangPhatChungAsync(NotificationDbContext db, ThongBao t, List<LienHe> trang, CancellationToken ct)
        {
            List<Guid> ids = trang.Select(x => x.UserId).ToList();
            Dictionary<Guid, bool> tuyChon = await db.TuyChonEmails.AsNoTracking()
                .Where(x => x.Type == t.Type && ids.Contains(x.UserId))
                .ToDictionaryAsync(x => x.UserId, x => x.EmailEnabled, ct);
            LoaiThongBao loai = LoaiThongBao.Tim(t.Type) ?? LoaiThongBao.Tim(LoaiThongBao.HeThong)!;
            string tu = _settings.Chuoi(SettingKeys.NotificationEmailFrom);
            int toiDa = _settings.SoNguyen(SettingKeys.NotificationEmailMaxAttempts);

            int daGui = 0;
            foreach (LienHe lh in trang)
            {
                bool rieng;
                bool? chon = tuyChon.TryGetValue(lh.UserId, out rieng) ? rieng : null;
                if (!loai.GuiEmail(chon))
                {
                    continue;
                }

                daGui++;
                string noiDung = NoiDungEmail(lh.DisplayName, t.Body);
                bool daThu = false;
                try
                {
                    await _email.GuiAsync(tu, lh.Email, lh.DisplayName, t.Title, noiDung, ct);
                    daThu = true;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Khong giu ca dot vi mot nguoi: chuyen email cua nguoi nay sang hang email giao dich (tu thu lai
                    // gian dan, qua notification.email_max_attempts thi bo) — chi nguoi loi moi co dong rieng.
                    DateTimeOffset luc = _clock.GetUtcNow();
                    EmailGiaoDich e = EmailGiaoDich.Tao(lh.UserId, lh.Email, lh.DisplayName, t.Title, noiDung, luc);
                    e.GuiLoi(ex.GetType().Name + ": " + ex.Message, toiDa, luc);
                    db.EmailGiaoDichs.Add(e);
                    daThu = true;
                    _logger.LogWarning("Gui email phat chung {Id} toi {User} loi, chuyen sang hang thu lai: {Loi}", t.Id, lh.UserId, ex.Message);
                }

                if (daThu)
                {
                    // Luu con tro NGAY sau moi nguoi (cung transaction voi dong email thu lai neu gui loi): pod bi thay giua trang
                    // thi ban khac tiep tuc tu nguoi ke tiep.
                    t.GhiConTro(lh.UserId);
                    await db.SaveChangesAsync(ct);
                }
            }

            return daGui;
        }

        /// <summary>Than email cua thong bao (ca nhan va phat chung dung chung).</summary>
        public static string NoiDungEmail(string ten, string body)
        {
            return "Xin chào " + ten + ",\n\n" + body + "\n\n— Crowd Label\n"
                   + "(Bạn có thể tắt email cho loại thông báo này trong phần cài đặt.)";
        }

        private async Task GuiMotAsync(ThongBao t, Dictionary<Guid, LienHe> lienHe, string tu, int toiDa, CancellationToken ct)
        {
            LienHe? lh;
            if (!lienHe.TryGetValue(t.UserId, out lh))
            {
                t.BoEmail("Khong co dia chi email (chua nhan user.registered).");
                return;
            }

            try
            {
                string noiDung = NoiDungEmail(lh.DisplayName, t.Body);
                await _email.GuiAsync(tu, lh.Email, lh.DisplayName, t.Title, noiDung, ct);
                t.DaGuiEmail(_clock.GetUtcNow());
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                t.GuiEmailLoi(ex.GetType().Name + ": " + ex.Message, toiDa, _clock.GetUtcNow());
                _logger.LogWarning("Gui email thong bao {Id} loi lan {Lan}: {Loi}", t.Id, t.EmailAttempts, ex.Message);
            }
        }
    }
}
