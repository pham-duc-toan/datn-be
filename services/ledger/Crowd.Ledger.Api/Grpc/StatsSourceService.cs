using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.Contracts.Grpc.Stats;
using Crowd.Ledger.Infrastructure.ClickHouse;
using Crowd.Ledger.Infrastructure.Persistence;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Api.Grpc
{
    /// <summary>
    /// So lieu tien cho thong ke ngay cua admin (kien truc 3.57, contracts/grpc/stats/v1/stats_source.proto): tong theo ngay
    /// tu BAN SAO so cai tren ClickHouse (SoCaiClickStore.TienTheoNgayAsync) — cau tong hop khong cham Postgres cua so cai.
    ///
    /// CHI tra ngay DA KHEP doi soat (kien truc 3.48): ban sao tre mot chu ky chep, ngay chua khep co the con thieu lan
    /// chuyen. Ngay chua khep → FailedPrecondition, job admin thu lai sau (admin ghi mot dong moi ngay va khong sua nua,
    /// nen khong duoc ghi so chua chot). Ngay truoc lan chuyen tien dau tien thi chac chan bang 0 — chot san.
    /// ClickHouse khong toi duoc → Unavailable.
    /// </summary>
    public sealed class StatsSourceService : StatsSource.StatsSourceBase
    {
        private readonly SoCaiClickStore _kho;
        private readonly LedgerDbContext _db;
        private readonly TimeProvider _clock;

        public StatsSourceService(SoCaiClickStore kho, LedgerDbContext db, TimeProvider clock)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _kho = kho;
            _db = db;
            _clock = clock;
        }

        public override async Task<CoverageResponse> GetCoverage(CoverageRequest request, ServerCallContext context)
        {
            PhamViTien p = await PhamViAsync(context);
            return new CoverageResponse
            {
                FirstDate = ThongKeNoiBo.NgayHoacRong(p.NgayDau),
                ReadyThrough = ThongKeNoiBo.Ngay(p.ChotToi),
            };
        }

        public override async Task<DailyStatsResponse> GetDailyStats(DailyStatsRequest request, ServerCallContext context)
        {
            KhoangThongKe k = ThongKeNoiBo.DocKhoang(request.FromDate, request.ToDate);
            PhamViTien p = await PhamViAsync(context);
            ThongKeNoiBo.KiemDaChot(k, p.ChotToi);
            List<TienTheoNgay> ds;
            try
            {
                ds = await _kho.TienTheoNgayAsync(k.Tu, k.Den, context.CancellationToken);
            }
            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException || ex is ClickHouse.Client.ClickHouseServerException)
            {
                throw new RpcException(new Status(StatusCode.Unavailable, "Kho ban sao so cai chua san sang: " + ex.Message));
            }

            DailyStatsResponse kq = new DailyStatsResponse();
            foreach (TienTheoNgay d in ds)
            {
                if (d.Tien != 0)
                {
                    kq.Metrics.Add(new DailyMetric { Metric = d.ChiSo, Date = ThongKeNoiBo.Ngay(d.Ngay), Value = d.Tien });
                }
            }

            return kq;
        }

        private async Task<PhamViTien> PhamViAsync(ServerCallContext context)
        {
            // Lan chuyen dau tien: min tren ix_transfers_created_at (doc mot dong chi muc).
            DateTime? dau = await _db.Database.SqlQuery<DateTime?>($@"SELECT min(created_at) AS ""Value"" FROM transfers")
                .SingleAsync(context.CancellationToken);
            DateOnly? daKhep;
            try
            {
                daKhep = await _kho.NgayKhepCuoiAsync(context.CancellationToken);
            }
            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException || ex is ClickHouse.Client.ClickHouseServerException)
            {
                throw new RpcException(new Status(StatusCode.Unavailable, "Kho doi soat so cai chua san sang: " + ex.Message));
            }

            DateOnly? ngayDau = ThongKeNoiBo.NgayCuaThoiDiem(dau);
            return new PhamViTien(ngayDau, ChotToi(ngayDau, daKhep, ThongKeNoiBo.HomQua(_clock.GetUtcNow())));
        }

        /// <summary>
        /// Ngay cuoi cung tra duoc so tien chot: ngay da khep doi soat; ngay truoc lan chuyen dau tien (chac chan 0); khong
        /// qua hom qua. Ham thuan — test duoc.
        /// </summary>
        public static DateOnly ChotToi(DateOnly? ngayDau, DateOnly? daKhep, DateOnly homQua)
        {
            if (!ngayDau.HasValue)
            {
                return homQua;
            }

            DateOnly chot = ngayDau.Value.AddDays(-1);
            if (daKhep.HasValue && daKhep.Value > chot)
            {
                chot = daKhep.Value;
            }

            return chot > homQua ? homQua : chot;
        }

        private sealed class PhamViTien
        {
            public PhamViTien(DateOnly? ngayDau, DateOnly chotToi)
            {
                NgayDau = ngayDau;
                ChotToi = chotToi;
            }

            public DateOnly? NgayDau { get; }

            public DateOnly ChotToi { get; }
        }
    }
}
