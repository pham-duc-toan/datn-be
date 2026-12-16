using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace Crowd.Gate.Infrastructure.Redis
{
    /// <summary>Bo cau hoi da phat cho mot khach. Dap an cau vang KHONG nam o day — chi danh sach id.</summary>
    public sealed class PhienVuot
    {
        public Guid SessionId { get; set; }

        public Guid LinkId { get; set; }

        public string Code { get; set; } = string.Empty;

        public Guid OwnerId { get; set; }

        public Guid? CampaignId { get; set; }

        /// <summary>null = khong co du an nao phuc vu duoc: chi dem nguoc.</summary>
        public Guid? ProjectId { get; set; }

        public List<Guid> GoldIds { get; set; } = new List<Guid>();

        public List<Guid> RealIds { get; set; } = new List<Guid>();

        public DateTimeOffset CreatedAt { get; set; }

        /// <summary>Server kiem: nop truoc luc nay (het dem nguoc) bi tu choi.</summary>
        public DateTimeOffset AnswerableAt { get; set; }

        public string IpHash { get; set; } = string.Empty;

        public string IpHashDay { get; set; } = string.Empty;

        public string ReferrerHost { get; set; } = string.Empty;
    }

    /// <summary>Che do tinh tien cua mot lan nop (tham so cho script nop bai).</summary>
    public enum CheDoNop
    {
        /// <summary>Khach binh thuong: chong trung IP + tru ngan sach.</summary>
        TinhTienDuoc = 0,

        /// <summary>Chu link tu vuot (cung tai khoan / cung IP luc tao link): khong giu luot IP, khong tien.</summary>
        TuVuot = 1,

        /// <summary>Phien khong co du an (cong link bi admin tat): chi dem nguoc.</summary>
        KhongCoDuAn = 2,
    }

    /// <summary>
    /// Dau vao cua script nop bai — moi thu C# da tinh xong tu bo nho (cham cau vang nam o C#).
    /// "required" + "init": tao doi tuong ma thieu truong nao la loi bien dich, va gan xong thi khong doi duoc nua.
    /// </summary>
    public sealed class LenhNopBai
    {
        public required Guid SessionId { get; init; }

        public required CheDoNop CheDo { get; init; }

        public required Guid LinkId { get; init; }

        public required string IpHashNgay { get; init; }

        /// <summary>null khi phien khong co du an.</summary>
        public Guid? ProjectId { get; init; }

        /// <summary>Cau that con hieu luc (con trong bo nho) — script giu cau nao chua du tran nhan.</summary>
        public required IReadOnlyList<Guid> CauThat { get; init; }

        public required int TranNhanMoiMau { get; init; }

        public required TimeSpan CuaSoIp { get; init; }

        public required long TranNganSachVnd { get; init; }

        /// <summary>Don gia + phi cua MOT nhan (ky quy tru moi nhan).</summary>
        public required long ChiPhiMoiNhanVnd { get; init; }

        public required string Jti { get; init; }

        public required TimeSpan HanToken { get; init; }

        /// <summary>Muc su kien NHAP (chua co ket cuc) — relay hoan tat theo "kq" + "nhan" ghi cung muc.</summary>
        public required string SuKienJson { get; init; }
    }

    /// <summary>Ket qua script nop bai.</summary>
    public sealed class KetQuaNopRedis
    {
        public KetQuaNopRedis(string trangThai, string ketCuc, List<Guid> nhanDuocGhi)
        {
            TrangThai = trangThai;
            KetCuc = ketCuc;
            NhanDuocGhi = nhanDuocGhi;
        }

        /// <summary>"ok" | "da_nop" (request khac vua nop phien nay) | "chua_khoi_tao" (bo dem tien du an chua san sang).</summary>
        public string TrangThai { get; }

        /// <summary>Ten KetQuaLuot (camelCase): tinhTien, trungIp, tuVuot, hetNganSach, khongCoCauHoi.</summary>
        public string KetCuc { get; }

        /// <summary>Cau that duoc ghi nhan (chua vuot tran nhan moi mau).</summary>
        public List<Guid> NhanDuocGhi { get; }
    }

    /// <summary>Bo dem ngan sach + bo dem nhan cua mot du an, doc MOT lan (MGET) luc phat cau.</summary>
    public sealed class DemPhatCau
    {
        public DemPhatCau(long? daPhatVnd, long[] demNhan)
        {
            DaPhatVnd = daPhatVnd;
            DemNhan = demNhan;
        }

        /// <summary>null = bo dem tien cua du an chua khoi tao (Redis vua mat du lieu) — khong phat cau du an nay.</summary>
        public long? DaPhatVnd { get; }

        public long[] DemNhan { get; }
    }

    /// <summary>Mot muc cua stream gate:events (da tach truong).</summary>
    public sealed class MucDocDuoc
    {
        public MucDocDuoc(RedisValue id, string? suKien, string? ketCuc, string? nhan, bool daBiXoa)
        {
            Id = id;
            SuKien = suKien;
            KetCuc = ketCuc;
            Nhan = nhan;
            DaBiXoa = daBiXoa;
        }

        public RedisValue Id { get; }

        /// <summary>Truong "e": JSON MucSuKien.</summary>
        public string? SuKien { get; }

        /// <summary>Truong "kq": ket cuc do script nop bai quyet dinh (null voi luot xem / luot truot).</summary>
        public string? KetCuc { get; }

        /// <summary>Truong "nhan": id cau that duoc ghi nhan, cach nhau dau phay.</summary>
        public string? Nhan { get; }

        /// <summary>Muc da bi xoa khoi stream (don stream khi qua gioi han) nhung con trong danh sach cho ACK.</summary>
        public bool DaBiXoa { get; }

        public static MucDocDuoc Tu(StreamEntry e)
        {
            if (e.IsNull || e.Values == null || e.Values.Length == 0)
            {
                return new MucDocDuoc(e.Id, null, null, null, true);
            }

            RedisValue suKien = e["e"];
            RedisValue ketCuc = e["kq"];
            RedisValue nhan = e["nhan"];
            return new MucDocDuoc(
                e.Id,
                suKien.IsNull ? null : suKien.ToString(),
                ketCuc.IsNull ? null : ketCuc.ToString(),
                nhan.IsNull ? null : nhan.ToString(),
                false);
        }
    }

    /// <summary>Mot muc giao roi ma chua ACK, cho lau (de nhan lai / de rieng).</summary>
    public sealed class MucChoLau
    {
        public MucChoLau(RedisValue id, string consumer, long soLanGiao)
        {
            Id = id;
            Consumer = consumer;
            SoLanGiao = soLanGiao;
        }

        public RedisValue Id { get; }

        public string Consumer { get; }

        public long SoLanGiao { get; }
    }

    /// <summary>Ket qua mot lan don stream.</summary>
    public sealed class KetQuaDonDep
    {
        public KetQuaDonDep(long soMucTruoc, long soMucBo, bool boThongKe)
        {
            SoMucTruoc = soMucTruoc;
            SoMucBo = soMucBo;
            BoThongKe = boThongKe;
        }

        public long SoMucTruoc { get; }

        public long SoMucBo { get; }

        /// <summary>true = stream vuot gioi han nen da bo phan thong ke chua ghi (chi thong ke, khong tien / nhan).</summary>
        public bool BoThongKe { get; }
    }

    /// <summary>So sanh / tang id cua Redis Stream ("ms-seq").</summary>
    public static class MaMuc
    {
        public static int SoSanh(string a, string b)
        {
            long[] x = Tach(a);
            long[] y = Tach(b);
            int c = x[0].CompareTo(y[0]);
            return c != 0 ? c : x[1].CompareTo(y[1]);
        }

        /// <summary>Id ngay sau id da cho — XTRIM MINID bo moi muc NHO HON nguong, nen nguong = KeTiep(muc cuoi da xong).</summary>
        public static string KeTiep(string id)
        {
            long[] x = Tach(id);
            return x[0].ToString(CultureInfo.InvariantCulture) + "-" + (x[1] + 1).ToString(CultureInfo.InvariantCulture);
        }

        private static long[] Tach(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return new long[] { 0, 0 };
            }

            int i = id.IndexOf('-');
            if (i < 0)
            {
                return new long[] { long.Parse(id, CultureInfo.InvariantCulture), 0 };
            }

            return new long[]
            {
                long.Parse(id.AsSpan(0, i), CultureInfo.InvariantCulture),
                long.Parse(id.AsSpan(i + 1), CultureInfo.InvariantCulture),
            };
        }
    }

    /// <summary>
    /// Moi thu cua DUONG NONG cong link nam o Redis rieng (redis-gate, AOF bat) — DUNG CHUNG giua moi pod gate:
    ///   gate:session:{id}           bo cau hoi da phat (TTL gate.session_ttl)
    ///   gate:jti:{jti}              token mo link chua dung (TTL gate.token_ttl) — VD-L-02
    ///   gate:ip:{link}:{ipNgay}     IP da tinh tien cho link trong cua so — dac ta "1 luot/IP/24h"
    ///   gate:sample:{id}:n          so nhan cong link da ghi nhan cho mau (tran gate.max_labels_per_sample — tran CUNG)
    ///   gate:issued:{du an}         TONG tien cong link gate da phat cho du an (chi tang) — so voi tran ngan sach (3.54)
    ///   gate:fail:{ip}              so lan IP truot cau vang (TTL = cua so gate.block_duration, tinh tu lan truot dau)
    ///   gate:block:{ip}             IP bi chan (TTL gate.block_duration)
    ///   gate:failq:{ip}             id cac cau cua phien truot GAN NHAT cua IP (TTL gate.block_duration) — phien sau tranh phat lai
    ///   gate:events                 Redis Stream: luot xem / nop — HAI nhom doc doc lap: "outbox" (nhan + tien) va
    ///                               "clickhouse" (thong ke)
    ///   gate:events:dead            muc loi mai khong xu ly duoc — de rieng, doi ky thuat nhan email (ops.technical_alert)
    ///
    /// Bo cau hoi, ngan sach, tran nhan, chong trung IP, su kien va token cua MOT lan nop deu ghi trong MOT script Lua
    /// (NopBaiAsync): Redis chay script nguyen tu va ghi hieu ung vao AOF thanh mot khoi — sap o dau thi hoac co du,
    /// hoac khong co gi (kien truc 3.54).
    /// </summary>
    public sealed class RedisGateStore : IKhoGate
    {
        public const string Stream = "gate:events";
        public const string StreamHong = "gate:events:dead";

        /// <summary>Nhom doc chuyen nhan + tien sang outbox (Postgres) — KHONG bao gio bo muc chua xong.</summary>
        public const string NhomOutbox = "outbox";

        /// <summary>Nhom doc ghi thong ke ClickHouse — qua gioi han thi duoc bo (mat thong ke, khong mat tien).</summary>
        public const string NhomThongKe = "clickhouse";

        /// <summary>Nhom doc cu (mot nhom lam ca hai viec, truoc 3.54) — xoa luc khoi dong.</summary>
        public const string NhomCu = "relay";

        /// <summary>So muc giu toi da trong stream de rieng.</summary>
        public const int StreamHongToiDa = 100000;

        // Script nop bai (kien truc 3.54). KEYS / ARGV xem LenhNopBai.
        //   KEYS[1] phien  KEYS[2] luot IP  KEYS[3] tong da phat  KEYS[4] stream  KEYS[5] jti  KEYS[6..] dem nhan moi mau
        //   ARGV[1] tran nhan moi mau  ARGV[2] che do (0/1/2)  ARGV[3] cua so IP ms (0 = khong chong trung)
        //   ARGV[4] tran ngan sach  ARGV[5] chi phi moi nhan  ARGV[6] han token ms  ARGV[7] su kien nhap  ARGV[8..] id mau
        private const string ScriptNop = @"
local cheDo = ARGV[2]
if cheDo == '0' and redis.call('EXISTS', KEYS[3]) == 0 then
  return {'chua_khoi_tao', '', ''}
end
if redis.call('DEL', KEYS[1]) == 0 then
  return {'da_nop', '', ''}
end
local tran = tonumber(ARGV[1])
local nhan = {}
for i = 6, #KEYS do
  local n = redis.call('INCR', KEYS[i])
  if n > tran then
    redis.call('DECR', KEYS[i])
  else
    nhan[#nhan + 1] = ARGV[i + 2]
  end
end
local kq
if #nhan == 0 then
  kq = 'khongCoCauHoi'
elseif cheDo ~= '0' then
  kq = 'tuVuot'
else
  local ipMoi = true
  if tonumber(ARGV[3]) > 0 then
    ipMoi = redis.call('SET', KEYS[2], '1', 'PX', ARGV[3], 'NX')
  end
  if not ipMoi then
    kq = 'trungIp'
  else
    local chiPhi = #nhan * tonumber(ARGV[5])
    local daPhat = tonumber(redis.call('GET', KEYS[3]))
    if tonumber(ARGV[4]) - daPhat >= chiPhi then
      redis.call('INCRBY', KEYS[3], chiPhi)
      kq = 'tinhTien'
    else
      kq = 'hetNganSach'
    end
  end
end
local dsNhan = table.concat(nhan, ',')
redis.call('XADD', KEYS[4], '*', 'e', ARGV[7], 'kq', kq, 'nhan', dsNhan)
redis.call('SET', KEYS[5], '1', 'PX', ARGV[6])
return {'ok', kq, dsNhan}";

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly IConnectionMultiplexer _redis;

        public RedisGateStore(IConnectionMultiplexer redis)
        {
            if (redis == null)
            {
                throw new ArgumentNullException(nameof(redis));
            }

            _redis = redis;
        }

        private IDatabase Db
        {
            get { return _redis.GetDatabase(); }
        }

        // ---------------- Phien ----------------

        public async Task LuuPhienAsync(PhienVuot p, TimeSpan ttl)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            await Db.StringSetAsync(KhoaPhien(p.SessionId), JsonSerializer.Serialize(p, Json), ttl);
        }

        public async Task<PhienVuot?> DocPhienAsync(Guid id)
        {
            RedisValue v = await Db.StringGetAsync(KhoaPhien(id));
            if (v.IsNullOrEmpty)
            {
                return null;
            }

            return JsonSerializer.Deserialize<PhienVuot>(v.ToString(), Json);
        }

        /// <summary>Xoa phien — CHI MOT request thang (true). Hai request nop cung luc: request sau nhan false.</summary>
        public async Task<bool> XoaPhienAsync(Guid id)
        {
            return await Db.KeyDeleteAsync(KhoaPhien(id));
        }

        // ---------------- Token dung mot lan ----------------

        /// <summary>GETDEL nguyen tu: token chi doi duoc link MOT lan, ke ca hai request cung luc.</summary>
        public async Task<bool> DungJtiAsync(string jti)
        {
            RedisValue v = await Db.StringGetDeleteAsync("gate:jti:" + jti);
            return !v.IsNullOrEmpty;
        }

        // ---------------- Truot cau vang: dem lan truot, chan IP, nho cau da truot ----------------

        /// <summary>Tang so lan IP truot; lan dau dat TTL = cua so. Tra so lan truot hien tai.</summary>
        public async Task<long> TangLanTruotAsync(string ipHash, TimeSpan cuaSo)
        {
            string khoa = "gate:fail:" + ipHash;
            long n = await Db.StringIncrementAsync(khoa);
            if (n == 1)
            {
                await Db.KeyExpireAsync(khoa, cuaSo);
            }

            return n;
        }

        public async Task XoaLanTruotAsync(string ipHash)
        {
            await Db.KeyDeleteAsync("gate:fail:" + ipHash);
        }

        public async Task<long> DocLanTruotAsync(string ipHash)
        {
            RedisValue v = await Db.StringGetAsync("gate:fail:" + ipHash);
            return v.IsNullOrEmpty ? 0 : (long)v;
        }

        public async Task ChanIpAsync(string ipHash, TimeSpan thoiGian)
        {
            await Db.StringSetAsync("gate:block:" + ipHash, "1", thoiGian);
        }

        /// <summary>Con bi chan bao lau (null = khong bi chan).</summary>
        public async Task<TimeSpan?> IpBiChanConAsync(string ipHash)
        {
            return await Db.KeyTimeToLiveAsync("gate:block:" + ipHash);
        }

        /// <summary>
        /// Nho cau (vang + that) cua phien truot gan nhat cua IP — ghi de moi lan truot, TTL = gate.block_duration. Phien
        /// ke tiep cua IP tranh phat lai cac cau nay (kien truc 3.69). Chi mot khoa nho moi IP, khong co chi muc nao can them.
        /// </summary>
        public async Task GhiCauTruotAsync(string ipHash, IReadOnlyCollection<Guid> cau, TimeSpan ttl)
        {
            if (cau == null)
            {
                throw new ArgumentNullException(nameof(cau));
            }

            string[] ds = cau.Select(x => x.ToString("N")).ToArray();
            await Db.StringSetAsync("gate:failq:" + ipHash, string.Join(",", ds), ttl);
        }

        public async Task<HashSet<Guid>> DocCauTruotAsync(string ipHash)
        {
            HashSet<Guid> kq = new HashSet<Guid>();
            RedisValue v = await Db.StringGetAsync("gate:failq:" + ipHash);
            if (v.IsNullOrEmpty)
            {
                return kq;
            }

            foreach (string s in v.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                Guid id;
                if (Guid.TryParseExact(s, "N", out id))
                {
                    kq.Add(id);
                }
            }

            return kq;
        }

        // ---------------- Ngan sach: tong da phat (kien truc 3.54) ----------------

        public static string KhoaDaPhat(Guid projectId)
        {
            return "gate:issued:" + projectId.ToString("N");
        }

        /// <summary>Tong da phat cua nhieu du an (MGET). Gia tri null = chua khoi tao.</summary>
        public async Task<Dictionary<Guid, long?>> DocDaPhatAsync(IReadOnlyList<Guid> projectIds)
        {
            if (projectIds == null)
            {
                throw new ArgumentNullException(nameof(projectIds));
            }

            Dictionary<Guid, long?> kq = new Dictionary<Guid, long?>();
            if (projectIds.Count == 0)
            {
                return kq;
            }

            RedisKey[] khoa = new RedisKey[projectIds.Count];
            for (int i = 0; i < projectIds.Count; i++)
            {
                khoa[i] = KhoaDaPhat(projectIds[i]);
            }

            RedisValue[] v = await Db.StringGetAsync(khoa);
            for (int i = 0; i < projectIds.Count; i++)
            {
                kq[projectIds[i]] = DocSo(v[i]);
            }

            return kq;
        }

        /// <summary>Khoi tao tong da phat NEU CHUA CO (SET NX) — nhieu pod cung khoi tao thi chi mot pod thang.</summary>
        public async Task<bool> KhoiTaoDaPhatAsync(Guid projectId, long soTien)
        {
            return await Db.StringSetAsync(KhoaDaPhat(projectId), soTien, null, When.NotExists);
        }

        /// <summary>Luc phat cau: tong da phat cua du an + so nhan da ghi cua cac mau ung vien, MOT lan MGET.</summary>
        public async Task<DemPhatCau> DocDaPhatVaDemMauAsync(Guid projectId, IReadOnlyList<Guid> mau)
        {
            if (mau == null)
            {
                throw new ArgumentNullException(nameof(mau));
            }

            RedisKey[] khoa = new RedisKey[mau.Count + 1];
            khoa[0] = KhoaDaPhat(projectId);
            for (int i = 0; i < mau.Count; i++)
            {
                khoa[i + 1] = KhoaDemMau(mau[i]);
            }

            RedisValue[] v = await Db.StringGetAsync(khoa);
            long[] dem = new long[mau.Count];
            for (int i = 0; i < mau.Count; i++)
            {
                long? n = DocSo(v[i + 1]);
                dem[i] = n.HasValue ? n.Value : 0;
            }

            return new DemPhatCau(DocSo(v[0]), dem);
        }

        // ---------------- Nop bai: MOT script nguyen tu ----------------

        /// <summary>
        /// Xoa phien + chot tran nhan moi mau + chong trung IP + tru ngan sach + ghi su kien + ghi token trong MOT script.
        /// Hai request nop cung phien: request sau nhan "da_nop". Bo dem tien du an chua khoi tao: "chua_khoi_tao" va
        /// KHONG doi gi (phien con nguyen, khach nop lai sau duoc).
        /// </summary>
        public async Task<KetQuaNopRedis> NopBaiAsync(LenhNopBai l)
        {
            if (l == null)
            {
                throw new ArgumentNullException(nameof(l));
            }

            bool coDuAn = l.ProjectId.HasValue;
            RedisKey[] khoa = new RedisKey[5 + l.CauThat.Count];
            khoa[0] = KhoaPhien(l.SessionId);
            khoa[1] = "gate:ip:" + l.LinkId.ToString("N") + ":" + l.IpHashNgay;
            khoa[2] = coDuAn ? KhoaDaPhat(l.ProjectId!.Value) : "gate:issued:-";
            khoa[3] = Stream;
            khoa[4] = "gate:jti:" + l.Jti;
            for (int i = 0; i < l.CauThat.Count; i++)
            {
                khoa[5 + i] = KhoaDemMau(l.CauThat[i]);
            }

            RedisValue[] thamSo = new RedisValue[7 + l.CauThat.Count];
            thamSo[0] = l.TranNhanMoiMau;
            thamSo[1] = ((int)l.CheDo).ToString(CultureInfo.InvariantCulture);
            thamSo[2] = (long)Math.Max(0, l.CuaSoIp.TotalMilliseconds);
            thamSo[3] = l.TranNganSachVnd;
            thamSo[4] = l.ChiPhiMoiNhanVnd;
            thamSo[5] = (long)Math.Max(1, l.HanToken.TotalMilliseconds);
            thamSo[6] = l.SuKienJson;
            for (int i = 0; i < l.CauThat.Count; i++)
            {
                thamSo[7 + i] = l.CauThat[i].ToString("D");
            }

            RedisResult r = await Db.ScriptEvaluateAsync(ScriptNop, khoa, thamSo);
            RedisResult[] mang = (RedisResult[])r!;
            string trangThai = mang[0].ToString();
            string ketCuc = mang[1].ToString();
            string ds = mang[2].ToString();
            List<Guid> nhan = new List<Guid>();
            if (!string.IsNullOrEmpty(ds))
            {
                foreach (string s in ds.Split(','))
                {
                    nhan.Add(Guid.Parse(s));
                }
            }

            return new KetQuaNopRedis(trangThai, ketCuc, nhan);
        }

        // ---------------- Stream su kien ----------------

        /// <summary>Luot xem / luot truot: muc da hoan chinh (khong can "kq").</summary>
        public async Task GhiSuKienAsync(string json)
        {
            await Db.StreamAddAsync(Stream, "e", json);
        }

        /// <summary>Tao HAI nhom doc (doc tu dau stream) va bo nhom cu "relay" — goi moi lan khoi dong, lap lai khong sao.</summary>
        public async Task KhoiTaoStreamAsync()
        {
            await TaoNhomAsync(NhomOutbox);
            await TaoNhomAsync(NhomThongKe);

            // Nhom cu "relay" (truoc 3.54): muc no da xong deu da bi XDEL, muc no chua xong van con trong stream nen hai
            // nhom moi (doc tu "0-0") se xu ly lai — ben nhan chan trung. Giu no lai chi lam cham viec don stream.
            try
            {
                await Db.StreamDeleteConsumerGroupAsync(Stream, NhomCu);
            }
            catch (RedisServerException)
            {
                // Khong co nhom cu — binh thuong.
            }
        }

        private async Task TaoNhomAsync(string nhom)
        {
            try
            {
                await Db.StreamCreateConsumerGroupAsync(Stream, nhom, "0-0", true);
            }
            catch (RedisServerException ex) when (ex.Message.Contains("BUSYGROUP", StringComparison.Ordinal))
            {
                // Nhom da co tu lan chay truoc — binh thuong.
            }
        }

        /// <summary>Muc MOI chua giao cho ai trong nhom.</summary>
        public async Task<List<MucDocDuoc>> DocMoiAsync(string nhom, string consumer, int soLuong)
        {
            StreamEntry[] lo = await Db.StreamReadGroupAsync(Stream, nhom, consumer, ">", soLuong);
            return lo.Select(MucDocDuoc.Tu).ToList();
        }

        /// <summary>Muc DA giao cho CHINH consumer nay ma chua ACK (vd lo vua loi).</summary>
        public async Task<List<MucDocDuoc>> DocCuaMinhAsync(string nhom, string consumer, int soLuong)
        {
            StreamEntry[] lo = await Db.StreamReadGroupAsync(Stream, nhom, consumer, "0-0", soLuong);
            return lo.Select(MucDocDuoc.Tu).ToList();
        }

        /// <summary>
        /// XAUTOCLAIM: nhan ve consumer nay cac muc chua ACK qua lau cua BAT KY consumer nao (pod / tien trinh da chet
        /// doi ten → truoc 3.54 muc cua no bi bo roi vinh vien). Tra (con tro ke tiep, cac muc nhan duoc).
        /// </summary>
        public async Task<KeyValuePair<RedisValue, List<MucDocDuoc>>> NhanLaiAsync(
            string nhom, string consumer, TimeSpan choToiThieu, RedisValue batDauTu, int soLuong)
        {
            StreamAutoClaimResult r = await Db.StreamAutoClaimAsync(
                Stream, nhom, consumer, (long)choToiThieu.TotalMilliseconds, batDauTu, soLuong);
            List<MucDocDuoc> ds = new List<MucDocDuoc>();
            if (r.ClaimedEntries != null)
            {
                ds.AddRange(r.ClaimedEntries.Select(MucDocDuoc.Tu));
            }

            return new KeyValuePair<RedisValue, List<MucDocDuoc>>(r.NextStartId, ds);
        }

        /// <summary>Muc cho ACK qua lau kem so lan da giao (XPENDING ... IDLE).</summary>
        public async Task<List<MucChoLau>> DocChoLauAsync(string nhom, TimeSpan choToiThieu, int soLuong)
        {
            StreamPendingMessageInfo[] ds = await Db.StreamPendingMessagesAsync(
                Stream, nhom, soLuong, RedisValue.Null, null, null, (long)choToiThieu.TotalMilliseconds);
            return ds.Select(x => new MucChoLau(x.MessageId, x.ConsumerName.ToString(), x.DeliveryCount)).ToList();
        }

        public async Task<MucDocDuoc?> DocMotMucAsync(RedisValue id)
        {
            StreamEntry[] ds = await Db.StreamRangeAsync(Stream, id, id, 1);
            return ds.Length == 0 ? null : MucDocDuoc.Tu(ds[0]);
        }

        /// <summary>ACK trong MOT nhom (khong xoa — nhom kia co the chua xu ly; viec xoa do DonStreamAsync).</summary>
        public async Task XacNhanAsync(string nhom, IReadOnlyList<RedisValue> ids)
        {
            if (ids == null || ids.Count == 0)
            {
                return;
            }

            await Db.StreamAcknowledgeAsync(Stream, nhom, ids.ToArray());
        }

        /// <summary>
        /// Nhom "outbox" (nhan + tien → Kafka) con muc chua xong? Co muc da giao ma chua ACK, hoac con muc chua giao
        /// (id muc cuoi da giao &lt; id muc cuoi cung cua stream). Dung de khoi tao lai bo dem tien sau khi Redis mat du lieu
        /// (kien truc 3.75): chua gui het sang Kafka thi chua biet ledger se chi bao nhieu.
        /// </summary>
        public async Task<bool> NhomOutboxConChoAsync()
        {
            if (!await Db.KeyExistsAsync(Stream))
            {
                return false;
            }

            StreamGroupInfo[] nhom = await Db.StreamGroupInfoAsync(Stream);
            foreach (StreamGroupInfo g in nhom)
            {
                if (g.Name != NhomOutbox)
                {
                    continue;
                }

                if (g.PendingMessageCount > 0)
                {
                    return true;
                }

                StreamInfo info = await Db.StreamInfoAsync(Stream);
                string cuoiStream = info.LastGeneratedId.ToString();
                string daGiao = string.IsNullOrEmpty(g.LastDeliveredId) ? "0-0" : g.LastDeliveredId.ToString();
                return MaMuc.SoSanh(daGiao, cuoiStream) < 0;
            }

            // Chua co nhom (stream moi): chua co gi de cho.
            return false;
        }

        /// <summary>Muc loi mai: chep sang gate:events:dead (giu nguyen noi dung de tra soat) roi ACK trong nhom.</summary>
        public async Task DeRiengAsync(string nhom, MucDocDuoc m, string lyDo)
        {
            if (m == null)
            {
                throw new ArgumentNullException(nameof(m));
            }

            NameValueEntry[] truong = new NameValueEntry[]
            {
                new NameValueEntry("nhom", nhom),
                new NameValueEntry("id", m.Id),
                new NameValueEntry("e", m.SuKien ?? string.Empty),
                new NameValueEntry("kq", m.KetCuc ?? string.Empty),
                new NameValueEntry("nhan", m.Nhan ?? string.Empty),
                new NameValueEntry("lyDo", lyDo.Length > 500 ? lyDo.Substring(0, 500) : lyDo),
            };
            await Db.StreamAddAsync(StreamHong, truong, null, StreamHongToiDa, true);
            await Db.StreamAcknowledgeAsync(Stream, nhom, m.Id);
        }

        /// <summary>
        /// Xoa cac muc CA HAI nhom da xong (XTRIM MINID). Stream dai qua gioiHan (ClickHouse sap lau) thi bo phan thong ke
        /// chua ghi, nhung KHONG BAO GIO bo muc nhom outbox chua xong (nhan + tien).
        /// </summary>
        public async Task<KetQuaDonDep> DonStreamAsync(long gioiHan)
        {
            if (!await Db.KeyExistsAsync(Stream))
            {
                return new KetQuaDonDep(0, 0, false);
            }

            // StreamGroupInfo la struct: tim bang vong lap + co danh dau, khong so sanh voi null.
            StreamGroupInfo[] nhom = await Db.StreamGroupInfoAsync(Stream);
            StreamGroupInfo outbox = default(StreamGroupInfo);
            StreamGroupInfo thongKe = default(StreamGroupInfo);
            bool coOutbox = false;
            bool coThongKe = false;
            foreach (StreamGroupInfo g in nhom)
            {
                if (g.Name == NhomOutbox)
                {
                    outbox = g;
                    coOutbox = true;
                }
                else if (g.Name == NhomThongKe)
                {
                    thongKe = g;
                    coThongKe = true;
                }
            }

            if (!coOutbox || !coThongKe)
            {
                return new KetQuaDonDep(0, 0, false);
            }

            long dai = await Db.StreamLengthAsync(Stream);
            string nguong = await NguongAsync(outbox);
            bool boThongKe = dai > gioiHan;
            if (!boThongKe)
            {
                string nguongThongKe = await NguongAsync(thongKe);
                if (MaMuc.SoSanh(nguongThongKe, nguong) < 0)
                {
                    nguong = nguongThongKe;
                }
            }

            long bo = await Db.StreamTrimByMinIdAsync(Stream, nguong);
            return new KetQuaDonDep(dai, bo, boThongKe && bo > 0);
        }

        /// <summary>Nguong cua mot nhom: muc nho nhat con cho ACK, hoac (khong con cho) muc ngay sau muc cuoi da giao.</summary>
        private async Task<string> NguongAsync(StreamGroupInfo g)
        {
            if (g.PendingMessageCount > 0)
            {
                StreamPendingInfo p = await Db.StreamPendingAsync(Stream, g.Name);
                return p.LowestPendingMessageId.ToString();
            }

            return MaMuc.KeTiep(string.IsNullOrEmpty(g.LastDeliveredId) ? "0-0" : g.LastDeliveredId);
        }

        /// <summary>Xoa consumer da chet (khong con muc cho, im lang qua lau) — moi lan pod khoi dong lai sinh mot ten moi.</summary>
        public async Task<int> XoaConsumerChetAsync(string nhom, TimeSpan imLang)
        {
            if (!await Db.KeyExistsAsync(Stream))
            {
                return 0;
            }

            int xoa = 0;
            StreamConsumerInfo[] ds = await Db.StreamConsumerInfoAsync(Stream, nhom);
            foreach (StreamConsumerInfo c in ds)
            {
                if (c.PendingMessageCount == 0 && c.IdleTimeInMilliseconds > (long)imLang.TotalMilliseconds)
                {
                    await Db.StreamDeleteConsumerAsync(Stream, nhom, c.Name);
                    xoa++;
                }
            }

            return xoa;
        }

        // ---------------- Tien ich ----------------

        private static string KhoaPhien(Guid id)
        {
            return "gate:session:" + id.ToString("N");
        }

        private static string KhoaDemMau(Guid id)
        {
            return "gate:sample:" + id.ToString("N") + ":n";
        }

        private static long? DocSo(RedisValue v)
        {
            long n;
            if (v.IsNullOrEmpty || !long.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
            {
                return null;
            }

            return n;
        }
    }
}
