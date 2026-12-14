using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.BuildingBlocks.Observability;

namespace Crowd.Gate.Api.Services
{
    /// <summary>
    /// So lieu nghiep vu cua gate-svc (docs/giam-sat-va-k8s.md muc 2.2):
    ///   crowd_gate_solves_total{result} — luot nop bo cau hoi o cong link: passed (dat, cap token vuot) | failed (truot
    ///   cau vang, chua bi chan) | blocked (IP dang bi chan hoac vua bi chan vi truot qua nhieu lan).
    /// Nhan co ba gia tri co dinh — KHONG co link / IP / phien.
    /// </summary>
    public static class GateMetrics
    {
        public const string KetQuaPassed = "passed";
        public const string KetQuaFailed = "failed";
        public const string KetQuaBlocked = "blocked";

        private static readonly Counter<long> LuotVuot = CrowdTelemetry.Meter.CreateCounter<long>(
            "crowd.gate.solves",
            unit: "{solve}",
            description: "So luot nop bo cau hoi o cong link, theo ket qua (passed | failed | blocked).");

        public static void GhiLuotVuot(string ketQua)
        {
            LuotVuot.Add(1, new KeyValuePair<string, object?>("result", ketQua));
        }

        /// <summary>Ket qua tra ve cho khach → nhan so lieu.</summary>
        public static string PhanLoai(bool passed, bool blocked)
        {
            if (passed)
            {
                return KetQuaPassed;
            }

            return blocked ? KetQuaBlocked : KetQuaFailed;
        }
    }
}
