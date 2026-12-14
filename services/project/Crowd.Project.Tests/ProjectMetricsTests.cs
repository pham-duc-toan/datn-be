using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Common;

namespace Crowd.Project.Tests
{
    /// <summary>crowd_attempts_submitted_total{result}: ok | rejected | error (docs/giam-sat-va-k8s.md muc 2.2).</summary>
    public sealed class ProjectMetricsTests
    {
        [Fact]
        public void Loi_luat_nghiep_vu_va_dau_vao_la_rejected()
        {
            Assert.Equal(ProjectMetrics.KetQuaRejected, ProjectMetrics.PhanLoaiLoi(new RuleViolationException("du_an_tam_dung", "tam dung")));
            Assert.Equal(ProjectMetrics.KetQuaRejected, ProjectMetrics.PhanLoaiLoi(new NotFoundException("khong thay")));
            Assert.Equal(ProjectMetrics.KetQuaRejected, ProjectMetrics.PhanLoaiLoi(new BaiChuaHopLeException(new List<InvalidAnswer>())));
        }

        [Fact]
        public void Loi_he_thong_la_error()
        {
            Assert.Equal(ProjectMetrics.KetQuaError, ProjectMetrics.PhanLoaiLoi(new InvalidOperationException("db sap")));
            Assert.Equal(ProjectMetrics.KetQuaError, ProjectMetrics.PhanLoaiLoi(new TimeoutException()));
        }

        [Fact]
        public void GhiBaiNop_phat_counter_crowd_attempts_submitted_voi_nhan_result_la_nhan_duy_nhat()
        {
            List<(string Ten, long Gia, string Nhan)> thu = new List<(string, long, string)>();
            using (MeterListener nghe = new MeterListener())
            {
                nghe.InstrumentPublished = (inst, l) =>
                {
                    if (inst.Name == "crowd.attempts.submitted")
                    {
                        l.EnableMeasurementEvents(inst);
                    }
                };
                nghe.SetMeasurementEventCallback<long>((inst, gia, tags, state) =>
                {
                    Assert.Equal(1, tags.Length);
                    thu.Add((inst.Name, gia, tags[0].Key + "=" + tags[0].Value));
                });
                nghe.Start();

                ProjectMetrics.GhiBaiNop(ProjectMetrics.KetQuaOk);
                ProjectMetrics.GhiBaiNop(ProjectMetrics.KetQuaRejected);
            }

            Assert.Contains(("crowd.attempts.submitted", 1L, "result=ok"), thu);
            Assert.Contains(("crowd.attempts.submitted", 1L, "result=rejected"), thu);
        }
    }
}
