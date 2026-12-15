using System;
using System.Text.RegularExpressions;

namespace Crowd.Assistant.Api.Helpers
{
    /// <summary>
    /// Dua cau tra loi cua model ve van ban thuan ma FE hien duoc: FE chi dung dong bat dau bang "- " lam gach dau dong va khong ve markdown,
    /// nen server go ky hieu in dam / tieu de va doi cac kieu gach dau dong khac ve "- " (xac dinh, khong nho vao model tuan theo loi dan).
    /// </summary>
    public static class VanBanThuan
    {
        private static readonly Regex InDam = new Regex("\\*\\*|__", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // Tieu de markdown: "# ", "## "... o dau dong (toi da 3 dau cach thut vao).
        private static readonly Regex TieuDe = new Regex("^[ \\t]{0,3}#{1,6}[ \\t]*", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Multiline);

        // Gach dau dong kieu "* ", "+ ", "• ", "- " (co the thut vao, co the nhieu dau cach) → "- ". Danh sach danh so "1. " giu nguyen.
        private static readonly Regex GachDauDong = new Regex("^[ \\t]*[*+•\\-][ \\t]+", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Multiline);

        public static string ChuanHoa(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            string s = InDam.Replace(text, string.Empty);
            s = TieuDe.Replace(s, string.Empty);
            s = GachDauDong.Replace(s, "- ");
            return s;
        }
    }
}
