using System;
using System.Threading;
using System.Threading.Tasks;

namespace Crowd.Reco.Api.Services
{
    /// <summary>
    /// Co "can nap lai bo nho" cua MOT ban reco: Dat() nhieu lan lien tiep chi tinh MOT yeu cau (gop), ChoAsync tra ve
    /// ngay khi co co (va ha co) hoac het thoi gian. Tach ra de test duoc ma khong can DB / Redis.
    /// </summary>
    public sealed class TinHieuNapLai : IDisposable
    {
        private readonly SemaphoreSlim _co = new SemaphoreSlim(0, 1);

        /// <summary>Danh dau can nap lai (da co co thi giu nguyen — mot lan nap la du).</summary>
        public void Dat()
        {
            if (_co.CurrentCount == 0)
            {
                try
                {
                    _co.Release();
                }
                catch (SemaphoreFullException)
                {
                    // Da co yeu cau dang cho — mot lan nap la du.
                }
                catch (ObjectDisposedException)
                {
                    // Dang tat service.
                }
            }
        }

        /// <summary>Cho toi khi co co (tra true, co duoc ha) hoac het <paramref name="toiDa"/> (tra false).</summary>
        public Task<bool> ChoAsync(TimeSpan toiDa, CancellationToken ct)
        {
            return _co.WaitAsync(toiDa, ct);
        }

        public void Dispose()
        {
            _co.Dispose();
        }
    }
}
