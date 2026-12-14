using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.BuildingBlocks.Observability;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Domain.Common;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// So lieu nghiep vu cua project-svc (docs/giam-sat-va-k8s.md muc 2.2):
    ///   crowd_attempts_submitted_total{result} — luot nop bai cua labeler: ok | rejected (bi tu choi theo luat: bai chua hop le,
    ///   du an tam dung / het nhan bai, khong co quyen...) | error (loi he thong).
    /// Nhan chi co ba gia tri co dinh — KHONG co id nguoi dung / du an.
    /// </summary>
    public static class ProjectMetrics
    {
        public const string KetQuaOk = "ok";
        public const string KetQuaRejected = "rejected";
        public const string KetQuaError = "error";

        private static readonly Counter<long> BaiNop = CrowdTelemetry.Meter.CreateCounter<long>(
            "crowd.attempts.submitted",
            unit: "{attempt}",
            description: "So luot nop bai cua labeler, theo ket qua (ok | rejected | error).");

        public static void GhiBaiNop(string ketQua)
        {
            BaiNop.Add(1, new KeyValuePair<string, object?>("result", ketQua));
        }

        /// <summary>Loi luat nghiep vu / dau vao (nguoi dung gay ra, 4xx) la "rejected"; con lai la "error".</summary>
        public static string PhanLoaiLoi(Exception ex)
        {
            if (ex == null)
            {
                throw new ArgumentNullException(nameof(ex));
            }

            if (ex is DomainException
                || ex is NotFoundException
                || ex is ForbiddenException
                || ex is BaiChuaHopLeException
                || ex is ChuaTheDongDuAnException
                || ex is VuotHanMucException)
            {
                return KetQuaRejected;
            }

            return KetQuaError;
        }
    }
}
