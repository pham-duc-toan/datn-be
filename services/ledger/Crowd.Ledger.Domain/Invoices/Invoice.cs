using System;
using System.Collections.Generic;
using System.Globalization;
using Crowd.Ledger.Domain.Common;

namespace Crowd.Ledger.Domain.Invoices
{
    /// <summary>
    /// Hoa don thang (FB-05) cua MOT nguoi thue cho MOT thang. Nen tang thu nguoi thue hai khoan:
    ///   - thu lao labeler / sharer: tien CHI HO, khong phai doanh thu nen tang → chi liet ke o bang ke
    ///     (PassThrough) de nguoi thue doi chieu, khong nam trong tong hoa don;
    ///   - phi nen tang (fee.platform_percent): doanh thu dich vu → cac dong cua hoa don, tong khop dung so tien
    ///     da tru trong so cai.
    /// KHONG tinh thue (khong tach VAT, khong ma so thue): thue de o huong phat trien (kien truc 3.50).
    ///
    /// BAT BIEN sau khi xuat: thong tin nguoi mua / nguoi ban / dong hang duoc CHUP luc xuat; nguoi thue doi ten
    /// sau nay khong lam doi hoa don cu. Sai thi xuat hoa don dieu chinh (chua lam), khong sua.
    /// UNIQUE (business_id, period): moi thang mot hoa don.
    /// </summary>
    public sealed class Invoice
    {
        private List<InvoiceItem> _items;
        private List<PassThroughItem> _passThrough;

        private Invoice()
        {
            Period = string.Empty;
            Serial = string.Empty;
            BuyerName = string.Empty;
            BuyerEmail = string.Empty;
            SellerName = string.Empty;
            SellerAddress = string.Empty;
            AmountInWords = string.Empty;
            _items = new List<InvoiceItem>();
            _passThrough = new List<PassThroughItem>();
        }

        public Guid Id { get; private set; }

        public Guid BusinessId { get; private set; }

        /// <summary>Thang "yyyy-MM" (gio Viet Nam).</summary>
        public string Period { get; private set; }

        /// <summary>Ky hieu hoa don theo setting invoice.serial_template, vd HD26 (26 = nam) — moi nam danh so lai.</summary>
        public string Serial { get; private set; }

        /// <summary>So hoa don, tang dan trong nam, bat dau tu 1.</summary>
        public int Number { get; private set; }

        public DateTimeOffset IssuedAt { get; private set; }

        /// <summary>Ho ten tren CCCD da xac minh (chua xac minh thi ten hien thi) luc xuat.</summary>
        public string BuyerName { get; private set; }

        public string BuyerEmail { get; private set; }

        public string SellerName { get; private set; }

        public string SellerAddress { get; private set; }

        /// <summary>Tong phi nen tang trong thang.</summary>
        public long TotalVnd { get; private set; }

        /// <summary>Tong thanh toan bang chu (bat buoc tren hoa don).</summary>
        public string AmountInWords { get; private set; }

        /// <summary>Tong tien chi ho labeler / sharer trong thang (bang ke, ngoai tong hoa don).</summary>
        public long PassThroughVnd { get; private set; }

        public IReadOnlyList<InvoiceItem> Items
        {
            get { return _items; }
        }

        public IReadOnlyList<PassThroughItem> PassThrough
        {
            get { return _passThrough; }
        }

        /// <summary>So hien thi "0000123" (7 chu so nhu mau hoa don).</summary>
        public string SoHienThi
        {
            get { return Number.ToString("D7", CultureInfo.InvariantCulture); }
        }

        /// <param name="phiTheoDuAn">Phi nen tang theo tung du an trong thang; ProjectId null = dieu chinh khong gan du an.</param>
        public static Invoice Xuat(
            Guid businessId,
            string period,
            string serial,
            int number,
            NguoiMua nguoiMua,
            NguoiBan nguoiBan,
            IReadOnlyList<DongPhi> phiTheoDuAn,
            IReadOnlyList<PassThroughItem> chiHo,
            DateTimeOffset luc)
        {
            if (nguoiMua == null)
            {
                throw new ArgumentNullException(nameof(nguoiMua));
            }

            if (nguoiBan == null)
            {
                throw new ArgumentNullException(nameof(nguoiBan));
            }

            if (phiTheoDuAn == null)
            {
                throw new ArgumentNullException(nameof(phiTheoDuAn));
            }

            if (chiHo == null)
            {
                throw new ArgumentNullException(nameof(chiHo));
            }

            Invoice h = new Invoice();
            h.Id = Guid.CreateVersion7();
            h.BusinessId = businessId;
            h.Period = period;
            h.Serial = serial;
            h.Number = number;
            h.IssuedAt = luc;
            h.BuyerName = nguoiMua.Ten;
            h.BuyerEmail = nguoiMua.Email;
            h.SellerName = nguoiBan.Ten;
            h.SellerAddress = nguoiBan.DiaChi;

            foreach (DongPhi d in phiTheoDuAn)
            {
                if (d.PhiVnd == 0)
                {
                    continue;
                }

                h._items.Add(new InvoiceItem
                {
                    ProjectId = d.ProjectId,
                    Description = d.MoTa,
                    Quantity = d.SoLuong,
                    AmountVnd = d.PhiVnd,
                });
                h.TotalVnd += d.PhiVnd;
            }

            if (h.TotalVnd <= 0)
            {
                throw new RuleViolationException("khong_co_phi", "Tháng " + period + " không có phí nền tảng nào để xuất hoá đơn.");
            }

            foreach (PassThroughItem p in chiHo)
            {
                h._passThrough.Add(p);
                h.PassThroughVnd += p.AmountVnd;
            }

            h.AmountInWords = DocSoTien.BangChu(h.TotalVnd);
            return h;
        }

        /// <summary>Kiem va chuan hoa ky "yyyy-MM".</summary>
        public static string ChuanHoaKy(string? ky, DateOnly homNay)
        {
            return ChuanHoaKy(ky, homNay, false);
        }

        /// <param name="choPhepKyMo">Cho thang dang chay (xem tam tinh; setting kiem thu invoice.allow_open_period).</param>
        public static string ChuanHoaKy(string? ky, DateOnly homNay, bool choPhepKyMo)
        {
            DateOnly dau;
            if (string.IsNullOrWhiteSpace(ky)
                || !DateOnly.TryParseExact(ky.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dau))
            {
                throw new InvalidValueException("ky_khong_hop_le", "Kỳ hoá đơn dạng yyyy-MM, vd 2026-09.");
            }

            DateOnly dauThangNay = new DateOnly(homNay.Year, homNay.Month, 1);
            if (dau > dauThangNay || (dau == dauThangNay && !choPhepKyMo))
            {
                throw new RuleViolationException("ky_chua_ket_thuc", "Chỉ xuất hoá đơn cho tháng ĐÃ kết thúc.");
            }

            return dau.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Mot dong hang hoa / dich vu tren hoa don (luu jsonb).</summary>
    public sealed class InvoiceItem
    {
        public Guid? ProjectId { get; init; }

        public required string Description { get; init; }

        /// <summary>So luot tinh phi (nhan duoc duyet + luot vuot link) trong thang; 0 voi dong dieu chinh.</summary>
        public required long Quantity { get; init; }

        public required long AmountVnd { get; init; }
    }

    /// <summary>Mot dong bang ke tien chi ho (thu lao labeler / sharer) — ngoai tong hoa don.</summary>
    public sealed class PassThroughItem
    {
        public Guid? ProjectId { get; init; }

        public required string Description { get; init; }

        public required long AmountVnd { get; init; }
    }

    /// <summary>Phi nen tang cua mot du an trong thang — dau vao de xuat hoa don.</summary>
    public sealed class DongPhi
    {
        public Guid? ProjectId { get; init; }

        public required string MoTa { get; init; }

        public required long SoLuong { get; init; }

        public required long PhiVnd { get; init; }
    }

    public sealed class NguoiMua
    {
        public required string Ten { get; init; }

        public required string Email { get; init; }
    }

    public sealed class NguoiBan
    {
        public required string Ten { get; init; }

        public required string DiaChi { get; init; }
    }
}
