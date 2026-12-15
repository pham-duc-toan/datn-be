using System;
using System.Threading;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// Han TONG cho mot cau tra loi (Llm:TimeoutSeconds, ke hoach chatbot muc 3): mot dong ho chung cho moi lan goi model va moi
    /// lan goi dich vu chu, nen lan goi sau chi con phan thoi gian con lai. <see cref="Token"/> huy khi het han HOAC khi
    /// nguoi dung ngat ket noi; phan biet hai truong hop bang <see cref="DaHetGio"/>.
    /// </summary>
    public sealed class HanTong : IDisposable
    {
        private readonly CancellationTokenSource _hetGio;
        private readonly CancellationTokenSource _lienKet;

        private HanTong(CancellationTokenSource hetGio, CancellationTokenSource lienKet)
        {
            _hetGio = hetGio;
            _lienKet = lienKet;
        }

        public CancellationToken Token
        {
            get { return _lienKet.Token; }
        }

        /// <summary>true khi dong ho han tong da chay het (khac voi khach ngat ket noi).</summary>
        public bool DaHetGio
        {
            get { return _hetGio.IsCancellationRequested; }
        }

        public static HanTong Tao(TimeSpan tong, TimeProvider clock, CancellationToken ct)
        {
            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            CancellationTokenSource het = new CancellationTokenSource(tong, clock);
            CancellationTokenSource lienKet = CancellationTokenSource.CreateLinkedTokenSource(het.Token, ct);
            return new HanTong(het, lienKet);
        }

        public void Dispose()
        {
            _lienKet.Dispose();
            _hetGio.Dispose();
        }
    }
}
