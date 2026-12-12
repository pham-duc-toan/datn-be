using System;
using System.Collections.Generic;

namespace Crowd.Notification.Api.Entities
{
    /// <summary>
    /// Thong bao PHAT CHUNG (kien truc 3.55): thong bao toan he thong cua admin chi ghi MOT dong trong bang notifications,
    /// cot user_id mang mot ma DANH RIENG thay cho nguoi nhan:
    ///   00000000-0000-0000-0000-000000000001 = moi nguoi
    ///   00000000-0000-0000-0000-000000000002 = moi labeler
    ///   00000000-0000-0000-0000-000000000003 = moi nguoi thue (business)
    ///   00000000-0000-0000-0000-000000000004 = moi admin (viec van hanh cho ca nhom admin, vd lenh rut qua han chua chuyen — C17)
    /// Khong bao gio trung user that: id user la UUID v7, bat dau bang moc thoi gian nen khong the toan so 0.
    /// Doc danh sach / dem chua doc thi ghep dong ca nhan (user_id = minh) voi dong phat chung khop vai tro trong JWT;
    /// da doc hay chua cua dong phat chung tinh tu con tro broadcast_cursors (ConTroDaDoc).
    /// </summary>
    public static class PhatChung
    {
        public static readonly Guid TatCa = new Guid("00000000-0000-0000-0000-000000000001");

        public static readonly Guid Labeler = new Guid("00000000-0000-0000-0000-000000000002");

        public static readonly Guid Business = new Guid("00000000-0000-0000-0000-000000000003");

        public static readonly Guid Admin = new Guid("00000000-0000-0000-0000-000000000004");

        /// <summary>Cac ma danh rieng — dung trong cau truy van (user_id = ANY(...)).</summary>
        public static readonly Guid[] MoiMa = new Guid[] { TatCa, Labeler, Business, Admin };

        public static bool La(Guid userId)
        {
            return userId == TatCa || userId == Labeler || userId == Business || userId == Admin;
        }

        /// <summary>audience cua event system.announcement (all | labeler | business) va vai tro admin → ma danh rieng; la → null.</summary>
        public static Guid? TheoDoiTuong(string? doiTuong)
        {
            if (string.Equals(doiTuong, "all", StringComparison.Ordinal))
            {
                return TatCa;
            }

            if (string.Equals(doiTuong, "labeler", StringComparison.Ordinal))
            {
                return Labeler;
            }

            if (string.Equals(doiTuong, "business", StringComparison.Ordinal))
            {
                return Business;
            }

            if (string.Equals(doiTuong, "admin", StringComparison.Ordinal))
            {
                return Admin;
            }

            return null;
        }

        /// <summary>Vai tro nguoi nhan cua ma danh rieng; null = moi nguoi (khong loc vai tro).</summary>
        public static string? VaiTro(Guid ma)
        {
            if (ma == Labeler)
            {
                return "labeler";
            }

            if (ma == Business)
            {
                return "business";
            }

            if (ma == Admin)
            {
                return "admin";
            }

            return null;
        }

        /// <summary>Cac ma phat chung mot nguoi co vai tro <paramref name="vaiTro"/> nhan duoc (luon co TatCa).</summary>
        public static List<Guid> CuaNguoiDung(IEnumerable<string> vaiTro)
        {
            List<Guid> ds = new List<Guid> { TatCa };
            if (vaiTro == null)
            {
                return ds;
            }

            foreach (string v in vaiTro)
            {
                Guid? ma = TheoDoiTuong(v);
                if (ma.HasValue && ma.Value != TatCa && !ds.Contains(ma.Value))
                {
                    ds.Add(ma.Value);
                }
            }

            return ds;
        }

        /// <summary>Nguoi co cac vai tro nay co thuoc doi tuong cua ma phat chung khong.</summary>
        public static bool Khop(Guid ma, IReadOnlyCollection<string> vaiTro)
        {
            string? can = VaiTro(ma);
            if (can == null)
            {
                return ma == TatCa;
            }

            if (vaiTro == null)
            {
                return false;
            }

            foreach (string v in vaiTro)
            {
                if (string.Equals(v, can, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gioi han toc do gui email phat chung: da gui <paramref name="soDaGui"/> email thi phai cho bao lau truoc lo sau
        /// de khong vuot <paramref name="moiPhut"/> email / phut. Ham thuan — test duoc.
        /// </summary>
        public static TimeSpan ChoSauLo(int soDaGui, int moiPhut)
        {
            if (soDaGui <= 0 || moiPhut <= 0)
            {
                return TimeSpan.Zero;
            }

            return TimeSpan.FromMilliseconds(60000.0 * soDaGui / moiPhut);
        }
    }

    /// <summary>
    /// Con tro "da doc thong bao phat chung toi luc nao" cua MOT nguoi (bang broadcast_cursors, toi da mot dong moi
    /// nguoi, chi co khi nguoi do da doc). Dong phat chung co created_at &lt;= read_upto tinh la da doc.
    /// Danh doi: doc mot thong bao phat chung moi hon thi cac thong bao phat chung cu hon cung tinh la da doc.
    /// </summary>
    public sealed class ConTroDaDoc
    {
        private ConTroDaDoc()
        {
        }

        public Guid UserId { get; private set; }

        public DateTimeOffset ReadUpto { get; private set; }

        public static ConTroDaDoc Tao(Guid userId, DateTimeOffset docToi)
        {
            ConTroDaDoc c = new ConTroDaDoc();
            c.UserId = userId;
            c.ReadUpto = docToi;
            return c;
        }

        /// <summary>Chi day len, khong lui (doc lai thong bao cu khong lam thong bao moi hon thanh chua doc).</summary>
        public bool DayLen(DateTimeOffset docToi)
        {
            if (docToi <= ReadUpto)
            {
                return false;
            }

            ReadUpto = docToi;
            return true;
        }

        /// <summary>Thong bao phat chung tao luc <paramref name="taoLuc"/> da doc chua (theo con tro, co the chua co).</summary>
        public static bool DaDoc(DateTimeOffset taoLuc, DateTimeOffset? docToi)
        {
            return docToi.HasValue && taoLuc <= docToi.Value;
        }
    }
}
