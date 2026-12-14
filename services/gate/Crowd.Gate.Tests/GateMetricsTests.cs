using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.Gate.Api.Services;

namespace Crowd.Gate.Tests
{
    /// <summary>crowd_gate_solves_total{result}: passed | failed | blocked (docs/giam-sat-va-k8s.md muc 2.2).</summary>
    public sealed class GateMetricsTests
    {
        [Theory]
        [InlineData(true, false, "passed")]
        [InlineData(false, false, "failed")]
        [InlineData(false, true, "blocked")]
        public void PhanLoai_theo_ket_qua_tra_cho_khach(bool passed, bool blocked, string mong)
        {
            Assert.Equal(mong, GateMetrics.PhanLoai(passed, blocked));
        }

        [Fact]
        public void GhiLuotVuot_phat_counter_crowd_gate_solves()
        {
            List<string> thu = new List<string>();
            using (MeterListener nghe = new MeterListener())
            {
                nghe.InstrumentPublished = (inst, l) =>
                {
                    if (inst.Name == "crowd.gate.solves")
                    {
                        l.EnableMeasurementEvents(inst);
                    }
                };
                nghe.SetMeasurementEventCallback<long>((inst, gia, tags, state) => thu.Add(tags[0].Key + "=" + tags[0].Value));
                nghe.Start();

                GateMetrics.GhiLuotVuot(GateMetrics.KetQuaBlocked);
            }

            Assert.Equal(new List<string> { "result=blocked" }, thu);
        }
    }
}
