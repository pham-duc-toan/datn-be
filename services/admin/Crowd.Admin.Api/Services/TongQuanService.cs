using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.BuildingBlocks.Auth.Internal;

namespace Crowd.Admin.Api.Services
{
    /// <summary>
    /// Trang tong quan admin (FM-09, kien truc 3.57): CHI doc bang ClickHouse admin.thong_ke_ngay — moi ngay da qua mot dong
    /// do job tong hop ghi san (TongHopThongKeService). Mo trang khong hoi service nao, khong tinh hom nay; doc theo khoa
    /// sap xep (ngay), toi da 366 dong.
    /// </summary>
    public sealed class TongQuanService
    {
        private readonly ThongKeNgayStore _kho;
        private readonly TimeProvider _clock;

        public TongQuanService(ThongKeNgayStore kho, TimeProvider clock)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _kho = kho;
            _clock = clock;
        }

        /// <summary>
        /// Thong ke [from, to] (ngay gio Viet Nam). Mac dinh: 30 ngay ket thuc o ngay da tong hop moi nhat (chua co → hom
        /// qua). Toi da 366 ngay.
        /// </summary>
        public async Task<StatsOverviewResponse> TongQuanAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
        {
            DateOnly homQua = ThongKeNoiBo.HomQua(_clock.GetUtcNow());
            DateOnly? daToi = await _kho.NgayCuoiAsync(ct);
            DateOnly den = to ?? (daToi ?? homQua);
            DateOnly tu = from ?? den.AddDays(-29);
            if (tu > den || den.DayNumber - tu.DayNumber + 1 > ThongKeNoiBo.SoNgayToiDa)
            {
                throw new AdminException(400, "khoang_ngay_khong_hop_le", "Từ ngày phải trước đến ngày, tối đa " + ThongKeNoiBo.SoNgayToiDa + " ngày.");
            }

            List<DongThongKeNgay> dong = daToi.HasValue && tu <= daToi.Value
                ? await _kho.DocAsync(tu, den < daToi.Value ? den : daToi.Value, ct)
                : new List<DongThongKeNgay>();
            return Gop(tu, den, daToi, homQua, dong);
        }

        /// <summary>Cong cac dong thanh tong + tung ngay. Ham thuan — test duoc.</summary>
        public static StatsOverviewResponse Gop(DateOnly tu, DateOnly den, DateOnly? daToi, DateOnly homQua, IReadOnlyList<DongThongKeNgay> dong)
        {
            if (dong == null)
            {
                throw new ArgumentNullException(nameof(dong));
            }

            Dictionary<string, long> tong = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (string c in ChiSo.TatCa)
            {
                tong[c] = 0;
            }

            List<StatsDay> ngay = new List<StatsDay>();
            foreach (DongThongKeNgay d in dong)
            {
                foreach (string c in ChiSo.TatCa)
                {
                    tong[c] = tong[c] + d.Lay(c);
                }

                ngay.Add(new StatsDay
                {
                    Date = d.Ngay,
                    NewUsers = d.Lay(ChiSo.NguoiDungMoi),
                    IdentitiesVerified = d.Lay(ChiSo.DaXacMinh),
                    AccountsBlocked = d.Lay(ChiSo.BiKhoa),
                    ProjectsPublished = d.Lay(ChiSo.DuAnPublish),
                    ProjectsGraded = d.Lay(ChiSo.DuAnDaCham),
                    ProjectsCompleted = d.Lay(ChiSo.DuAnHoanThanh),
                    AttemptsSubmitted = d.Lay(ChiSo.BaiNop),
                    AppealsOpened = d.Lay(ChiSo.KhieuNai),
                    DepositsVnd = d.Lay(ChiSo.TienNap),
                    WithdrawalsVnd = d.Lay(ChiSo.TienRut),
                    LabelerPayoutsVnd = d.Lay(ChiSo.TienTraNguoiLam),
                    FraudCasesConfirmed = d.Lay(ChiSo.GianLan),
                    AggregatedAt = d.TongHopLuc,
                    AggregatedBy = d.TongHopBoi,
                });
            }

            int? thieu = null;
            if (daToi.HasValue)
            {
                thieu = Math.Max(0, homQua.DayNumber - daToi.Value.DayNumber);
            }

            return new StatsOverviewResponse
            {
                From = tu,
                To = den,
                AggregatedThrough = daToi,
                LatestDay = homQua,
                MissingDays = thieu,
                DaysWithData = ngay.Count,
                NewUsers = tong[ChiSo.NguoiDungMoi],
                IdentitiesVerified = tong[ChiSo.DaXacMinh],
                AccountsBlocked = tong[ChiSo.BiKhoa],
                ProjectsPublished = tong[ChiSo.DuAnPublish],
                ProjectsGraded = tong[ChiSo.DuAnDaCham],
                ProjectsCompleted = tong[ChiSo.DuAnHoanThanh],
                AttemptsSubmitted = tong[ChiSo.BaiNop],
                AppealsOpened = tong[ChiSo.KhieuNai],
                DepositsVnd = tong[ChiSo.TienNap],
                WithdrawalsVnd = tong[ChiSo.TienRut],
                LabelerPayoutsVnd = tong[ChiSo.TienTraNguoiLam],
                FraudCasesConfirmed = tong[ChiSo.GianLan],
                Daily = ngay,
            };
        }

        /// <summary>Loi nhan sau khi bam "Tong hop ngay". Ham thuan — test duoc.</summary>
        public static string LoiNhan(KetQuaTongHop kq)
        {
            if (kq == null)
            {
                throw new ArgumentNullException(nameof(kq));
            }

            if (kq.DaDu)
            {
                if (!kq.TongHopToi.HasValue)
                {
                    return "Hệ thống chưa có dữ liệu của ngày nào đã qua để tổng hợp.";
                }

                return (kq.SoNgayMoi > 0 ? "Đã tổng hợp thêm " + kq.SoNgayMoi + " ngày. " : "Không còn ngày nào thiếu. ")
                    + "Dữ liệu đã đủ tới hết ngày " + kq.TongHopToi.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + ".";
            }

            string truoc = kq.SoNgayMoi > 0 ? "Đã tổng hợp thêm " + kq.SoNgayMoi + " ngày. " : string.Empty;
            return truoc + (kq.LyDo ?? "Chưa tổng hợp xong, hệ thống sẽ tự thử lại.");
        }
    }
}
