using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Crowd.Ledger.Api.Dtos;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Crowd.Ledger.Api.Helpers
{
    /// <summary>Văn bản của bản kê chi tiêu, tách khỏi việc vẽ PDF để kiểm thử được nội dung mà không cần đọc lại file PDF.</summary>
    public sealed class VanBanBanKe
    {
        public required string TieuDe { get; init; }

        /// <summary>Dòng "từ ngày … đến ngày … · Ngày xuất …".</summary>
        public required string DongKhoang { get; init; }

        public required string CauMienTru { get; init; }

        /// <summary>Cặp (nhãn, giá trị): đơn vị cung cấp, địa chỉ, người thuê, email, phạm vi.</summary>
        public required IReadOnlyList<KeyValuePair<string, string>> ThongTin { get; init; }

        /// <summary>Cặp (khoản, số tiền đã định dạng).</summary>
        public required IReadOnlyList<KeyValuePair<string, string>> Tong { get; init; }

        public required IReadOnlyList<string> CotDuAn { get; init; }

        /// <summary>Mỗi dòng một dự án, cùng số ô với <see cref="CotDuAn"/>; dòng cuối là "Cộng".</summary>
        public required IReadOnlyList<IReadOnlyList<string>> DongDuAn { get; init; }

        public required IReadOnlyList<string> CotThang { get; init; }

        public required IReadOnlyList<IReadOnlyList<string>> DongThang { get; init; }

        public required string GhiChu { get; init; }
    }

    /// <summary>
    /// Bản kê chi tiêu dạng file PDF của nút "Xuất hoá đơn" (C30). Tạo KHI BẤM, không lưu. Phông Be Vietnam Pro (SIL OFL) NHÚNG trong
    /// assembly (Fonts/*.ttf, EmbeddedResource) và đăng ký với QuestPDF — không dựa vào phông của image. Giấy phép QuestPDF: Community.
    ///
    /// ĐÂY KHÔNG PHẢI HOÁ ĐƠN GIÁ TRỊ GIA TĂNG: không tách VAT, không mã số thuế (thuế là hướng phát triển, kiến trúc 3.50). Câu
    /// <see cref="CauMienTru"/> in ở đầu và cuối văn bản.
    /// </summary>
    public static class HoaDonRenderer
    {
        /// <summary>Câu bắt buộc trên bản kê.</summary>
        public const string CauMienTru = "Bảng kê phí dịch vụ — không phải hoá đơn giá trị gia tăng";

        private const string TenPhong = "Be Vietnam Pro";
        private static readonly CultureInfo Vn = CultureInfo.GetCultureInfo("vi-VN");
        private static readonly object KhoaKhoiTao = new object();
        private static bool _daKhoiTao;

        public static string Tien(long so)
        {
            return so.ToString("N0", Vn);
        }

        public static string Ngay(DateOnly d)
        {
            return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>"01/10/2026 – nay" khi dự án còn chạy, "01/10/2026 – 20/10/2026" khi đã kết thúc, "—" khi không còn ký quỹ nào.</summary>
        public static string ThoiGianChay(ChiTieuDuAnDto d)
        {
            if (d == null)
            {
                throw new ArgumentNullException(nameof(d));
            }

            if (!d.RunFrom.HasValue)
            {
                return "—";
            }

            string tu = d.RunFrom.Value.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            if (d.Running || !d.RunTo.HasValue)
            {
                return tu + " – nay";
            }

            return tu + " – " + d.RunTo.Value.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        /// <summary>Tên file tải về: bang-ke-chi-tieu-{from}-{to}.pdf.</summary>
        public static string TenFile(DateOnly from, DateOnly to)
        {
            return "bang-ke-chi-tieu-" + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + "-" + to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".pdf";
        }

        public static VanBanBanKe DungVanBan(BangKeChiTieu b)
        {
            if (b == null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            List<KeyValuePair<string, string>> thongTin = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("Đơn vị cung cấp dịch vụ", b.TenDonViCungCap),
                new KeyValuePair<string, string>("Địa chỉ", b.DiaChiDonViCungCap),
                new KeyValuePair<string, string>("Người thuê", b.TenNguoiThue),
                new KeyValuePair<string, string>("Email", b.EmailNguoiThue),
                new KeyValuePair<string, string>("Phạm vi", b.TenDuAnLoc == null ? "Tất cả dự án" : "Dự án: " + b.TenDuAnLoc),
            };

            List<KeyValuePair<string, string>> tong = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("Phí nền tảng", Tien(b.Tong.PlatformFeeVnd)),
                new KeyValuePair<string, string>("Thưởng đã trả cho người làm", Tien(b.Tong.RewardPaidVnd)),
                new KeyValuePair<string, string>("Đã trả cổng link", Tien(b.Tong.GatePaidVnd)),
                new KeyValuePair<string, string>("Đã ký quỹ", Tien(b.Tong.ReservedVnd)),
                new KeyValuePair<string, string>("Đã hoàn về ví", Tien(b.Tong.RefundedVnd)),
            };
            if (b.TenDuAnLoc == null)
            {
                tong.Add(new KeyValuePair<string, string>("Đã nạp", Tien(b.Tong.DepositedVnd)));
            }

            List<IReadOnlyList<string>> duAn = new List<IReadOnlyList<string>>();
            long thuong = 0;
            long cong = 0;
            long phi = 0;
            long hoan = 0;
            int stt = 1;
            foreach (ChiTieuDuAnDto d in b.DuAn)
            {
                duAn.Add(new List<string>
                {
                    stt.ToString(CultureInfo.InvariantCulture), d.Name, ThoiGianChay(d),
                    Tien(d.RewardPaidVnd), Tien(d.GatePaidVnd), Tien(d.PlatformFeeVnd), Tien(d.RefundedVnd),
                });
                stt++;
                thuong += d.RewardPaidVnd;
                cong += d.GatePaidVnd;
                phi += d.PlatformFeeVnd;
                hoan += d.RefundedVnd;
            }

            if (b.DuAn.Count > 0)
            {
                duAn.Add(new List<string> { string.Empty, "Cộng", string.Empty, Tien(thuong), Tien(cong), Tien(phi), Tien(hoan) });
            }

            List<IReadOnlyList<string>> thang = new List<IReadOnlyList<string>>();
            foreach (ChiTieuThangDto t in b.Thang)
            {
                thang.Add(new List<string> { t.Month, Tien(t.RewardPaidVnd), Tien(t.GatePaidVnd), Tien(t.PlatformFeeVnd) });
            }

            return new VanBanBanKe
            {
                TieuDe = "BẢNG KÊ CHI TIÊU VÀ PHÍ DỊCH VỤ",
                DongKhoang = "Từ ngày " + Ngay(b.From) + " đến ngày " + Ngay(b.To) + " (giờ Việt Nam) · Ngày xuất: " + Ngay(b.NgayXuat),
                CauMienTru = CauMienTru,
                ThongTin = thongTin,
                Tong = tong,
                CotDuAn = new List<string> { "STT", "Dự án", "Thời gian chạy", "Thưởng đã trả", "Cổng link", "Phí nền tảng", "Hoàn lại" },
                DongDuAn = duAn,
                CotThang = new List<string> { "Tháng", "Thưởng đã trả", "Cổng link", "Phí nền tảng" },
                DongThang = thang,
                GhiChu = "Số tiền tính bằng đồng. Thưởng và tiền cổng link là tiền nền tảng trả hộ người làm / người chia sẻ từ ký quỹ của bạn; "
                    + "phí nền tảng là phần nền tảng giữ lại cho dịch vụ. Chưa tính thuế.",
            };
        }

        /// <summary>Dựng file PDF (A4) từ dữ liệu bản kê.</summary>
        public static byte[] Pdf(BangKeChiTieu b)
        {
            VanBanBanKe v = DungVanBan(b);
            KhoiTao();

            Document doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(32);
                    page.DefaultTextStyle(x => x.FontFamily(TenPhong).FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);
                        col.Item().AlignCenter().Text(v.TieuDe).FontSize(15).Bold();
                        col.Item().AlignCenter().Text(v.DongKhoang).FontSize(8).FontColor(Colors.Grey.Darken2);
                        col.Item().Border(1.5f).Padding(6).AlignCenter().Text(v.CauMienTru).Bold();

                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(130);
                                c.RelativeColumn();
                            });
                            foreach (KeyValuePair<string, string> kv in v.ThongTin)
                            {
                                t.Cell().PaddingVertical(1).Text(kv.Key + ":");
                                t.Cell().PaddingVertical(1).Text(kv.Value).Bold();
                            }
                        });

                        col.Item().PaddingTop(6).Text("Tổng hợp").FontSize(11).Bold();
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(3);
                                c.RelativeColumn(1.4f);
                            });
                            t.Cell().Element(OTieuDe).Text("Khoản").Bold();
                            t.Cell().Element(OTieuDe).AlignRight().Text("Số tiền (đồng)").Bold();
                            foreach (KeyValuePair<string, string> kv in v.Tong)
                            {
                                t.Cell().Element(ODuLieu).Text(kv.Key);
                                t.Cell().Element(ODuLieu).AlignRight().Text(kv.Value);
                            }
                        });

                        col.Item().PaddingTop(6).Text("Theo dự án").FontSize(11).Bold();
                        if (v.DongDuAn.Count == 0)
                        {
                            col.Item().Text("Không có dự án nào phát sinh trong khoảng này.").FontColor(Colors.Grey.Darken2);
                        }
                        else
                        {
                            col.Item().Table(t =>
                            {
                                t.ColumnsDefinition(c =>
                                {
                                    c.ConstantColumn(32);
                                    c.RelativeColumn(3);
                                    c.RelativeColumn(2.2f);
                                    c.RelativeColumn(1.4f);
                                    c.RelativeColumn(1.2f);
                                    c.RelativeColumn(1.4f);
                                    c.RelativeColumn(1.4f);
                                });
                                for (int i = 0; i < v.CotDuAn.Count; i++)
                                {
                                    t.Cell().Element(OTieuDe).Text(v.CotDuAn[i]).Bold().FontSize(8);
                                }

                                for (int r = 0; r < v.DongDuAn.Count; r++)
                                {
                                    bool dongCong = r == v.DongDuAn.Count - 1;
                                    IReadOnlyList<string> dong = v.DongDuAn[r];
                                    for (int i = 0; i < dong.Count; i++)
                                    {
                                        IContainer o = t.Cell().Element(ODuLieu);
                                        if (i >= 3)
                                        {
                                            o = o.AlignRight();
                                        }

                                        TextSpanDescriptor chu = o.Text(dong[i]).FontSize(8);
                                        if (dongCong)
                                        {
                                            chu.Bold();
                                        }
                                    }
                                }
                            });
                        }

                        col.Item().PaddingTop(6).Text("Theo tháng").FontSize(11).Bold();
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1);
                                c.RelativeColumn(1.4f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.4f);
                            });
                            for (int i = 0; i < v.CotThang.Count; i++)
                            {
                                t.Cell().Element(OTieuDe).Text(v.CotThang[i]).Bold();
                            }

                            foreach (IReadOnlyList<string> dong in v.DongThang)
                            {
                                for (int i = 0; i < dong.Count; i++)
                                {
                                    IContainer o = t.Cell().Element(ODuLieu);
                                    if (i >= 1)
                                    {
                                        o = o.AlignRight();
                                    }

                                    o.Text(dong[i]);
                                }
                            }
                        });

                        col.Item().PaddingTop(8).Text(v.GhiChu).FontSize(8).FontColor(Colors.Grey.Darken2);
                        col.Item().Text(v.CauMienTru + ".").FontSize(8).Bold();
                    });

                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.Span(CauMienTru + " · trang ").FontSize(7).FontColor(Colors.Grey.Darken1);
                        t.CurrentPageNumber().FontSize(7).FontColor(Colors.Grey.Darken1);
                        t.Span("/").FontSize(7).FontColor(Colors.Grey.Darken1);
                        t.TotalPages().FontSize(7).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            return doc.GeneratePdf();
        }

        private static IContainer OTieuDe(IContainer c)
        {
            return c.Background(Colors.Grey.Lighten3).Border(0.5f).BorderColor(Colors.Grey.Medium).Padding(4);
        }

        private static IContainer ODuLieu(IContainer c)
        {
            return c.Border(0.5f).BorderColor(Colors.Grey.Medium).Padding(4);
        }

        /// <summary>Một lần: đặt giấy phép Community và đăng ký phông nhúng (không dùng phông hệ thống của image).</summary>
        private static void KhoiTao()
        {
            lock (KhoaKhoiTao)
            {
                if (_daKhoiTao)
                {
                    return;
                }

                QuestPDF.Settings.License = LicenseType.Community;
                Assembly asm = typeof(HoaDonRenderer).Assembly;
                foreach (string ten in new[] { "Fonts.BeVietnamPro-Regular.ttf", "Fonts.BeVietnamPro-Bold.ttf" })
                {
                    using (Stream? s = asm.GetManifestResourceStream(ten))
                    {
                        if (s == null)
                        {
                            throw new InvalidOperationException("Thiếu phông nhúng " + ten + " trong assembly ledger.");
                        }

                        FontManager.RegisterFontFromStream(s);
                    }
                }

                _daKhoiTao = true;
            }
        }
    }
}
