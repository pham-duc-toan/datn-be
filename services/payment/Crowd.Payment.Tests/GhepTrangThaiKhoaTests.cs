using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Payment.Api.Services;
using Crowd.Payment.Domain.Payouts;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Crowd.Payment.Tests
{
    /// <summary>Man chi tien cua admin (C13): ghep trang thai khoa tai khoan nguoi rut theo TRANG, khong N+1, loi doc thi de trong.</summary>
    public sealed class GhepTrangThaiKhoaTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

        private sealed class NguonGia : INguonTrangThaiNguoiDung
        {
            private readonly Dictionary<Guid, TrangThaiKhoaTaiKhoan>? _bang;

            public NguonGia(Dictionary<Guid, TrangThaiKhoaTaiKhoan>? bang)
            {
                _bang = bang;
            }

            public int SoLanGoi { get; private set; }

            public List<Guid> LanGoiCuoi { get; private set; } = new List<Guid>();

            public Task<IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>?> LayAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
            {
                SoLanGoi++;
                LanGoiCuoi = userIds.ToList();
                if (_bang == null)
                {
                    return Task.FromResult<IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>?>(null);
                }

                Dictionary<Guid, TrangThaiKhoaTaiKhoan> kq = new Dictionary<Guid, TrangThaiKhoaTaiKhoan>();
                foreach (Guid id in userIds)
                {
                    TrangThaiKhoaTaiKhoan? t;
                    if (_bang.TryGetValue(id, out t))
                    {
                        kq[id] = t;
                    }
                }

                return Task.FromResult<IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>?>(kq);
            }

            public Task<IReadOnlyList<Guid>?> DanhSachBiKhoaAsync(int toiDa, CancellationToken ct)
            {
                if (_bang == null)
                {
                    return Task.FromResult<IReadOnlyList<Guid>?>(null);
                }

                IReadOnlyList<Guid> ds = _bang.Where(kv => kv.Value.BiKhoa).Select(kv => kv.Key).Take(toiDa).ToList();
                return Task.FromResult<IReadOnlyList<Guid>?>(ds);
            }
        }

        private static Payout Lenh(Guid nguoiRut)
        {
            return Payout.Tao(Guid.NewGuid(), nguoiRut, 100000, "VCB 0123", Luc);
        }

        [Fact]
        public async Task Mot_truy_van_cho_ca_trang_va_moi_dong_nhan_dung_trang_thai()
        {
            Guid binhThuong = Guid.NewGuid();
            Guid biKhoa = Guid.NewGuid();
            NguonGia nguon = new NguonGia(new Dictionary<Guid, TrangThaiKhoaTaiKhoan>
            {
                { binhThuong, new TrangThaiKhoaTaiKhoan(false, null, null) },
                { biKhoa, new TrangThaiKhoaTaiKhoan(true, "Gian lận nhiều tài khoản", Luc) },
            });

            // Ba lenh, hai nguoi rut (mot nguoi rut hai lan) → mot truy van voi hai ma khac nhau.
            List<Payout> trang = new List<Payout> { Lenh(binhThuong), Lenh(biKhoa), Lenh(biKhoa) };
            IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? bang = await GhepTrangThaiKhoa.LayChoTrangAsync(trang, nguon, CancellationToken.None);

            Assert.Equal(1, nguon.SoLanGoi);
            Assert.Equal(2, nguon.LanGoiCuoi.Count);
            Assert.NotNull(bang);

            TrangThaiKhoaTaiKhoan? a = GhepTrangThaiKhoa.Tra(binhThuong, bang);
            Assert.NotNull(a);
            Assert.False(a!.BiKhoa);

            TrangThaiKhoaTaiKhoan? b = GhepTrangThaiKhoa.Tra(biKhoa, bang);
            Assert.NotNull(b);
            Assert.True(b!.BiKhoa);
            Assert.Equal("Gian lận nhiều tài khoản", b.LyDo);
        }

        [Fact]
        public async Task Mot_lenh_mo_tu_thong_bao_van_ghep_trang_thai_khoa()
        {
            // Truong hop ?id={maLenhRut}: trang chi co mot lenh, van ghep dung mot truy van.
            Guid nguoiRut = Guid.NewGuid();
            NguonGia nguon = new NguonGia(new Dictionary<Guid, TrangThaiKhoaTaiKhoan>
            {
                { nguoiRut, new TrangThaiKhoaTaiKhoan(true, "Nghi ngờ gian lận", Luc) },
            });

            Payout lenh = Lenh(nguoiRut);
            IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? bang =
                await GhepTrangThaiKhoa.LayChoTrangAsync(new List<Payout> { lenh }, nguon, CancellationToken.None);

            Assert.Equal(1, nguon.SoLanGoi);
            TrangThaiKhoaTaiKhoan? t = GhepTrangThaiKhoa.Tra(lenh.LabelerId, bang);
            Assert.NotNull(t);
            Assert.True(t!.BiKhoa);
            Assert.Equal("Nghi ngờ gian lận", t.LyDo);
        }

        [Fact]
        public async Task Khong_doc_duoc_nguon_thi_trang_thai_null_va_khong_nem_loi()
        {
            NguonGia nguon = new NguonGia(null);
            IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? bang =
                await GhepTrangThaiKhoa.LayChoTrangAsync(new List<Payout> { Lenh(Guid.NewGuid()) }, nguon, CancellationToken.None);

            Assert.Null(bang);
            Assert.Null(GhepTrangThaiKhoa.Tra(Guid.NewGuid(), bang));
        }

        [Fact]
        public async Task Trang_rong_khong_goi_nguon()
        {
            NguonGia nguon = new NguonGia(new Dictionary<Guid, TrangThaiKhoaTaiKhoan>());
            IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? bang =
                await GhepTrangThaiKhoa.LayChoTrangAsync(new List<Payout>(), nguon, CancellationToken.None);

            Assert.Equal(0, nguon.SoLanGoi);
            Assert.NotNull(bang);
            Assert.Empty(bang!);
        }

        [Fact]
        public void Nguoi_khong_co_trong_view_thi_khong_ro()
        {
            Dictionary<Guid, TrangThaiKhoaTaiKhoan> bang = new Dictionary<Guid, TrangThaiKhoaTaiKhoan>();
            Assert.Null(GhepTrangThaiKhoa.Tra(Guid.NewGuid(), bang));
        }

        [Fact]
        public async Task Chua_cau_hinh_ket_noi_identity_thi_tra_null_ca_hai_ham()
        {
            using (NguonTrangThaiNguoiDung nguon = new NguonTrangThaiNguoiDung(null, NullLogger<NguonTrangThaiNguoiDung>.Instance))
            {
                Assert.Null(await nguon.LayAsync(new List<Guid> { Guid.NewGuid() }, CancellationToken.None));
                Assert.Null(await nguon.DanhSachBiKhoaAsync(10, CancellationToken.None));

                // Danh sach rong khong can DB nen luon tra bang rong.
                IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? rong = await nguon.LayAsync(new List<Guid>(), CancellationToken.None);
                Assert.NotNull(rong);
                Assert.Empty(rong!);
            }
        }

        [Fact]
        public async Task Identity_tat_ket_noi_that_bai_thi_tra_null_khong_nem_loi()
        {
            // Cong 1 khong co ai nghe → ket noi bi tu choi ngay.
            string chuoi = "Host=127.0.0.1;Port=1;Database=identity_db;Username=payment_reader;Password=x;Timeout=2;Pooling=false";
            using (NguonTrangThaiNguoiDung nguon = new NguonTrangThaiNguoiDung(chuoi, NullLogger<NguonTrangThaiNguoiDung>.Instance))
            {
                Assert.Null(await nguon.LayAsync(new List<Guid> { Guid.NewGuid() }, CancellationToken.None));
                Assert.Null(await nguon.DanhSachBiKhoaAsync(10, CancellationToken.None));
            }
        }
    }
}
