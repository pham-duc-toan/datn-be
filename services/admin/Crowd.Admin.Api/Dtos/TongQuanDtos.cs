using System;
using System.Collections.Generic;

namespace Crowd.Admin.Api.Dtos
{
    /// <summary>
    /// Thong ke tong quan trong khoang ngay (FM-09, kien truc 3.57) — doc tu bang ClickHouse admin.thong_ke_ngay (moi ngay
    /// da qua mot dong, tong hop luc 00:00 hoac khi admin bam "Tong hop ngay"). Khong tinh hom nay.
    /// </summary>
    public sealed class StatsOverviewResponse
    {
        public required DateOnly From { get; init; }

        public required DateOnly To { get; init; }

        /// <summary>Du lieu da tong hop toi HET ngay nay; null = chua tong hop ngay nao.</summary>
        public DateOnly? AggregatedThrough { get; init; }

        /// <summary>Hom qua (gio Viet Nam) — ngay moi nhat co the tong hop.</summary>
        public required DateOnly LatestDay { get; init; }

        /// <summary>So ngay da qua chua tong hop (0 = day du; null = chua co du lieu nao).</summary>
        public int? MissingDays { get; init; }

        /// <summary>So ngay trong [From, To] da co so lieu (cac ngay sau AggregatedThrough chua co).</summary>
        public required int DaysWithData { get; init; }

        public required long NewUsers { get; init; }

        /// <summary>So nguoi duoc duyet xac minh danh tinh (CCCD) trong khoang.</summary>
        public required long IdentitiesVerified { get; init; }

        /// <summary>Tai khoan bi khoa trong khoang, dang bi khoa LUC TONG HOP ngay do (khong doi ve sau).</summary>
        public required long AccountsBlocked { get; init; }

        public required long ProjectsPublished { get; init; }

        public required long ProjectsGraded { get; init; }

        public required long ProjectsCompleted { get; init; }

        /// <summary>Bai lam da nop (moi bai = ca du an).</summary>
        public required long AttemptsSubmitted { get; init; }

        /// <summary>Khieu nai ca bai da mo.</summary>
        public required long AppealsOpened { get; init; }

        public required long DepositsVnd { get; init; }

        public required long WithdrawalsVnd { get; init; }

        /// <summary>Tien da tra cho nguoi lam: thuong bai dat + doanh thu chia se link + hoa hong (khong tinh phi nen tang).</summary>
        public required long LabelerPayoutsVnd { get; init; }

        public required long FraudCasesConfirmed { get; init; }

        /// <summary>Tung ngay DA tong hop trong khoang, tang dan.</summary>
        public required IReadOnlyList<StatsDay> Daily { get; init; }
    }

    /// <summary>Mot dong admin.thong_ke_ngay — du 12 chi so.</summary>
    public sealed class StatsDay
    {
        public required DateOnly Date { get; init; }

        public required long NewUsers { get; init; }

        public required long IdentitiesVerified { get; init; }

        public required long AccountsBlocked { get; init; }

        public required long ProjectsPublished { get; init; }

        public required long ProjectsGraded { get; init; }

        public required long ProjectsCompleted { get; init; }

        public required long AttemptsSubmitted { get; init; }

        public required long AppealsOpened { get; init; }

        public required long DepositsVnd { get; init; }

        public required long WithdrawalsVnd { get; init; }

        public required long LabelerPayoutsVnd { get; init; }

        public required long FraudCasesConfirmed { get; init; }

        /// <summary>Luc ghi dong nay.</summary>
        public required DateTimeOffset AggregatedAt { get; init; }

        /// <summary>"job" (tu dong 00:00) | id admin da bam "Tong hop ngay".</summary>
        public required string AggregatedBy { get; init; }
    }

    /// <summary>Ket qua POST /admin/stats/aggregate.</summary>
    public sealed class StatsAggregateResponse
    {
        public DateOnly? AggregatedThrough { get; init; }

        public required DateOnly LatestDay { get; init; }

        public required int DaysAdded { get; init; }

        /// <summary>true = da tong hop toi hom qua.</summary>
        public required bool Complete { get; init; }

        /// <summary>Loi nhan cho admin (vi sao chua du / da du).</summary>
        public required string Message { get; init; }
    }
}
