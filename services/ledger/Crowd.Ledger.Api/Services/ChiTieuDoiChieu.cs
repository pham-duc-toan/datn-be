using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Ledger.Domain.DoiSoat;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// Phép kiểm "bảng tổng hợp chi tiêu = tổng sổ cái" (C30): tính lại từ bảng transfers theo (người thuê, ngày VN, dự án) rồi so
    /// với business_spending_daily. Chạy ở việc nền (job đối soát 3.48, theo ngày vừa khép sổ) và lúc seed (toàn bộ), không bao giờ trên đường request. Luật phân loại
    /// ở đây viết lại bằng SQL từ tên tài khoản — độc lập với PhanTichChiTieu (C#) nên lệch một trong hai là bị bắt.
    /// </summary>
    public static class ChiTieuDoiChieu
    {
        /// <summary>Kết quả: số hàng lệch (kể cả hàng chỉ có một bên) và vài hàng đầu để đọc.</summary>
        public sealed class KetQua
        {
            public int SoHangLech { get; init; }

            public IReadOnlyList<string> MauLech { get; init; } = new List<string>();

            public bool Khop
            {
                get { return SoHangLech == 0; }
            }
        }

        /// <summary>Kiểm toàn bộ sổ cái (quét hết — chỉ lúc seed).</summary>
        public static Task<KetQua> KiemAsync(LedgerDbContext db, CancellationToken ct)
        {
            return KiemAsync(db, null, null, ct);
        }

        /// <summary>
        /// Kiểm các ngày VN từ tu đến den (cả hai đầu): chỉ đọc các lần chuyển có created_at trong khoảng (chỉ mục
        /// ix_transfers_created_at) và các hàng bảng tổng hợp có day trong khoảng — job đối soát gọi cho đúng các ngày vừa khép sổ, không
        /// quét cả bảng. tu / den null = toàn bộ.
        /// </summary>
        public static async Task<KetQua> KiemAsync(LedgerDbContext db, DateOnly? tu, DateOnly? den, CancellationToken ct)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            DateOnly ngayTu = tu ?? new DateOnly(2000, 1, 1);
            DateOnly ngayDen = den ?? new DateOnly(2200, 1, 1);
            DateTimeOffset a = NgayDoiSoat.BatDau(ngayTu);
            DateTimeOffset b2 = NgayDoiSoat.KetThuc(ngayDen);

            List<DongLech> dong = await db.Database.SqlQuery<DongLech>($@"
                WITH tu_so_cai AS (
                    SELECT substring(t.to_account from 10 for 36)::uuid AS business_id,
                           (t.created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS day,
                           '00000000-0000-0000-0000-000000000000'::uuid AS project_id,
                           t.amount AS nap, 0::bigint AS ky_quy, 0::bigint AS thuong, 0::bigint AS cong, 0::bigint AS phi, 0::bigint AS hoan
                    FROM transfers t
                    WHERE t.type = 'Deposit' AND t.to_account LIKE 'business:%:available' AND t.created_at >= {a} AND t.created_at < {b2}
                    UNION ALL
                    SELECT substring(t.from_account from 10 for 36)::uuid,
                           (t.created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date,
                           substring(t.to_account from 16)::uuid,
                           0, t.amount, 0, 0, 0, 0
                    FROM transfers t
                    WHERE t.type = 'EscrowReserve' AND t.from_account LIKE 'business:%:available' AND t.to_account LIKE 'escrow:project:%'
                      AND t.created_at >= {a} AND t.created_at < {b2}
                    UNION ALL
                    SELECT substring(t.to_account from 10 for 36)::uuid,
                           (t.created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date,
                           substring(t.from_account from 16)::uuid,
                           0, 0, 0, 0, 0, t.amount
                    FROM transfers t
                    WHERE t.type IN ('Refund', 'EscrowRelease') AND t.from_account LIKE 'escrow:project:%' AND t.to_account LIKE 'business:%:available'
                      AND t.created_at >= {a} AND t.created_at < {b2}
                    UNION ALL
                    SELECT c.owner_id,
                           (t.created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date,
                           substring(t.from_account from 16)::uuid,
                           0, 0,
                           CASE WHEN t.type = 'RewardPayout' AND t.to_account <> 'platform:fee' THEN t.amount ELSE 0 END,
                           CASE WHEN t.type = 'GateClickPayout' AND t.to_account <> 'platform:fee' THEN t.amount ELSE 0 END,
                           CASE WHEN t.to_account = 'platform:fee' THEN t.amount ELSE 0 END,
                           0
                    FROM transfers t
                    JOIN LATERAL (
                        SELECT pe.owner_id FROM project_escrows pe
                        WHERE pe.project_id = substring(t.from_account from 16)::uuid
                        ORDER BY pe.submission_round DESC LIMIT 1) c ON true
                    WHERE t.type IN ('RewardPayout', 'GateClickPayout') AND t.created_at >= {a} AND t.created_at < {b2}
                ),
                gop AS (
                    SELECT business_id, day, project_id,
                           SUM(nap)::bigint AS nap, SUM(ky_quy)::bigint AS ky_quy, SUM(thuong)::bigint AS thuong,
                           SUM(cong)::bigint AS cong, SUM(phi)::bigint AS phi, SUM(hoan)::bigint AS hoan
                    FROM tu_so_cai GROUP BY business_id, day, project_id
                )
                SELECT COALESCE(g.business_id, b.business_id)::text || ' ' || COALESCE(g.day, b.day)::text || ' ' || COALESCE(g.project_id, b.project_id)::text AS ""Khoa""
                FROM gop g
                FULL OUTER JOIN (SELECT * FROM business_spending_daily WHERE day >= {ngayTu} AND day <= {ngayDen}) b
                  ON b.business_id = g.business_id AND b.day = g.day AND b.project_id = g.project_id
                WHERE COALESCE(g.nap, 0) <> COALESCE(b.deposited_vnd, 0)
                   OR COALESCE(g.ky_quy, 0) <> COALESCE(b.reserved_vnd, 0)
                   OR COALESCE(g.thuong, 0) <> COALESCE(b.reward_paid_vnd, 0)
                   OR COALESCE(g.cong, 0) <> COALESCE(b.gate_paid_vnd, 0)
                   OR COALESCE(g.phi, 0) <> COALESCE(b.platform_fee_vnd, 0)
                   OR COALESCE(g.hoan, 0) <> COALESCE(b.refunded_vnd, 0)").ToListAsync(ct);

            List<string> mau = new List<string>();
            foreach (DongLech d in dong)
            {
                if (mau.Count >= 5)
                {
                    break;
                }

                mau.Add(d.Khoa);
            }

            return new KetQua { SoHangLech = dong.Count, MauLech = mau };
        }

        /// <summary>Thông điệp lỗi ngắn gọn khi lệch.</summary>
        public static string MoTa(KetQua kq)
        {
            if (kq == null)
            {
                throw new ArgumentNullException(nameof(kq));
            }

            return kq.Khop
                ? "Bảng tổng hợp chi tiêu khớp sổ cái."
                : "Bảng tổng hợp chi tiêu LỆCH sổ cái ở " + kq.SoHangLech.ToString(CultureInfo.InvariantCulture)
                    + " hàng (người thuê ngày dự án), ví dụ: " + string.Join("; ", kq.MauLech);
        }

        private sealed class DongLech
        {
            public string Khoa { get; set; } = string.Empty;
        }
    }
}
