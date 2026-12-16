using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Crowd.Gate.Infrastructure.Redis
{
    /// <summary>
    /// Phan Redis cua DUONG NONG ma GateService dung (phien, token, dem truot, chan IP, nop bai, su kien). Co interface de
    /// test luat vuot / truot / tra tien bang kho gia trong bo nho, khong can Redis that; ban that la RedisGateStore.
    /// </summary>
    public interface IKhoGate
    {
        Task LuuPhienAsync(PhienVuot p, TimeSpan ttl);

        Task<PhienVuot?> DocPhienAsync(Guid id);

        /// <summary>Xoa phien — CHI MOT request thang (true).</summary>
        Task<bool> XoaPhienAsync(Guid id);

        /// <summary>GETDEL nguyen tu: token chi doi duoc link MOT lan.</summary>
        Task<bool> DungJtiAsync(string jti);

        /// <summary>Tang so lan IP truot; lan dau dat TTL = cua so. Tra so lan truot hien tai.</summary>
        Task<long> TangLanTruotAsync(string ipHash, TimeSpan cuaSo);

        /// <summary>Vuot cong thanh cong: dem lan truot cua IP ve 0 (gate.max_fails_before_block tinh lan truot LIEN TIEP).</summary>
        Task XoaLanTruotAsync(string ipHash);

        Task ChanIpAsync(string ipHash, TimeSpan thoiGian);

        /// <summary>Con bi chan bao lau (null = khong bi chan).</summary>
        Task<TimeSpan?> IpBiChanConAsync(string ipHash);

        /// <summary>Nho cau (vang + that) cua phien truot GAN NHAT cua IP — ghi de, TTL = ttl.</summary>
        Task GhiCauTruotAsync(string ipHash, IReadOnlyCollection<Guid> cau, TimeSpan ttl);

        /// <summary>Cau cua phien truot gan nhat cua IP (rong neu chua truot hoac da het han).</summary>
        Task<HashSet<Guid>> DocCauTruotAsync(string ipHash);

        /// <summary>Luc phat cau: tong da phat cua du an + so nhan da ghi cua cac mau ung vien, MOT lan doc.</summary>
        Task<DemPhatCau> DocDaPhatVaDemMauAsync(Guid projectId, IReadOnlyList<Guid> mau);

        /// <summary>Nop bai: xoa phien + chot tran nhan + chong trung IP + tru ngan sach + ghi su kien + token — MOT buoc nguyen tu.</summary>
        Task<KetQuaNopRedis> NopBaiAsync(LenhNopBai l);

        /// <summary>Luot xem / luot truot: muc da hoan chinh (khong can "kq").</summary>
        Task GhiSuKienAsync(string json);
    }
}
