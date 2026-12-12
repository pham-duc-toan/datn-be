using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence.Consumers;

namespace Crowd.BuildingBlocks.KafkaEvents
{
    /// <summary>Ket cuc xu ly MOT ban ghi (ba loai cua kien truc 3.29 + 3.74, them "day .dlt").</summary>
    public enum KetCucBanGhi
    {
        /// <summary>Xu ly xong (hoac da xu ly tu truoc) — commit offset duoc.</summary>
        Xong = 0,

        /// <summary>Loai 1: ca binh thuong, bo qua (log Information) — commit offset duoc.</summary>
        BoQua = 1,

        /// <summary>Loai 2: du lieu hong / code loi tat dinh — da bao doi ky thuat — commit offset duoc.</summary>
        CaKyThuat = 2,

        /// <summary>Loai 3 het lan thu trong khi CSDL con song: phai chep sang .dlt roi moi commit offset.</summary>
        DayDlt = 3,
    }

    public sealed class KetQuaBanGhi
    {
        public KetCucBanGhi KetCuc { get; init; }

        /// <summary>Ly do (BoQua: loi cua handler; DayDlt: loi cuoi cung).</summary>
        public string LyDo { get; init; } = string.Empty;

        /// <summary>Loi cuoi cung (chi co khi DayDlt).</summary>
        public Exception? Loi { get; init; }

        /// <summary>So lan da xu ly that bai (khong tinh luc CSDL sap).</summary>
        public int SoLanThat { get; init; }
    }

    /// <summary>
    /// Vong xu ly MOT ban ghi, giu nguyen ngu nghia ba loai ket qua cua EventConsumer RabbitMQ (kien truc 3.29 + 3.74):
    ///   - handler xong / da xu ly roi            → Xong;
    ///   - BoQuaEventException (loai 1)           → BoQua;
    ///   - CaKyThuatException (loai 2)            → bao doi ky thuat roi CaKyThuat (bao loi thi coi nhu loi ky thuat);
    ///   - loi khac (loai 3)                      → hoi CSDL: SAP thi dung lai cho (KHONG tinh lan, KHONG bo ban ghi), roi
    ///                                              thu lai; CON SONG thi thu lai gian cach (1s, 3s, 9s...) toi
    ///                                              <c>soLanThuToiDa</c> lan roi DayDlt.
    /// Ham dieu phoi thuan (cac viec that — DB, Kafka, cho — truyen vao bang delegate) nen test duoc khong can ha tang.
    /// </summary>
    public sealed class BoXuLyBanGhi
    {
        private readonly Func<CancellationToken, Task> _xuLy;
        private readonly Func<CaKyThuat, CancellationToken, Task> _baoCa;
        private readonly Func<CancellationToken, Task<bool>> _dbSong;
        private readonly Func<CancellationToken, Task> _choDbSong;
        private readonly Func<int, CancellationToken, Task> _choThuLai;
        private readonly int _soLanThuToiDa;

        public BoXuLyBanGhi(
            Func<CancellationToken, Task> xuLy,
            Func<CaKyThuat, CancellationToken, Task> baoCa,
            Func<CancellationToken, Task<bool>> dbSong,
            Func<CancellationToken, Task> choDbSong,
            Func<int, CancellationToken, Task> choThuLai,
            int soLanThuToiDa)
        {
            if (xuLy == null)
            {
                throw new ArgumentNullException(nameof(xuLy));
            }

            if (baoCa == null)
            {
                throw new ArgumentNullException(nameof(baoCa));
            }

            if (dbSong == null)
            {
                throw new ArgumentNullException(nameof(dbSong));
            }

            if (choDbSong == null)
            {
                throw new ArgumentNullException(nameof(choDbSong));
            }

            if (choThuLai == null)
            {
                throw new ArgumentNullException(nameof(choThuLai));
            }

            if (soLanThuToiDa < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(soLanThuToiDa));
            }

            _xuLy = xuLy;
            _baoCa = baoCa;
            _dbSong = dbSong;
            _choDbSong = choDbSong;
            _choThuLai = choThuLai;
            _soLanThuToiDa = soLanThuToiDa;
        }

        public async Task<KetQuaBanGhi> ChayAsync(CancellationToken ct)
        {
            int lan = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                Exception? loi = null;
                try
                {
                    await _xuLy(ct);
                    return new KetQuaBanGhi { KetCuc = KetCucBanGhi.Xong };
                }
                catch (BoQuaEventException ex)
                {
                    return new KetQuaBanGhi { KetCuc = KetCucBanGhi.BoQua, LyDo = ex.Message };
                }
                catch (CaKyThuatException ex)
                {
                    try
                    {
                        await _baoCa(ex.Ca, ct);
                        return new KetQuaBanGhi { KetCuc = KetCucBanGhi.CaKyThuat, LyDo = ex.Ca.TieuDe };
                    }
                    catch (Exception loiBao) when (!(loiBao is OperationCanceledException && ct.IsCancellationRequested))
                    {
                        // Bao khong duoc (vd CSDL sap): xu ly nhu loi ky thuat — thu lai ca ban ghi, khong bo.
                        loi = loiBao;
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
                {
                    loi = ex;
                }

                bool song;
                try
                {
                    song = await _dbSong(ct);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
                {
                    song = false;
                }

                if (!song)
                {
                    // CSDL sap: khong phai loi cua ban ghi. Dung doc, cho song lai, thu lai CHINH ban ghi nay.
                    await _choDbSong(ct);
                    continue;
                }

                lan++;
                if (lan >= _soLanThuToiDa)
                {
                    return new KetQuaBanGhi
                    {
                        KetCuc = KetCucBanGhi.DayDlt,
                        LyDo = loi == null ? string.Empty : loi.GetType().Name + ": " + loi.Message,
                        Loi = loi,
                        SoLanThat = lan,
                    };
                }

                await _choThuLai(lan, ct);
            }
        }
    }
}
