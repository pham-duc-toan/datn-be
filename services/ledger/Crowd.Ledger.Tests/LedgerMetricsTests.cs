using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.Ledger.Api.Services;

namespace Crowd.Ledger.Tests
{
    /// <summary>crowd_payouts_total{result}: cong dung so bai duoc tra, khong dem khi khong co bai nao.</summary>
    public sealed class LedgerMetricsTests
    {
        [Fact]
        public void GhiTraThuong_cong_dung_so_bai_va_bo_qua_khi_bang_khong()
        {
            List<string> thu = new List<string>();
            using (MeterListener nghe = new MeterListener())
            {
                nghe.InstrumentPublished = (inst, l) =>
                {
                    if (inst.Name == "crowd.payouts")
                    {
                        l.EnableMeasurementEvents(inst);
                    }
                };
                nghe.SetMeasurementEventCallback<long>((inst, gia, tags, state) => thu.Add(gia + ":" + tags[0].Key + "=" + tags[0].Value));
                nghe.Start();

                LedgerMetrics.GhiTraThuong(LedgerMetrics.KetQuaOk, 7);
                LedgerMetrics.GhiTraThuong(LedgerMetrics.KetQuaOk, 0);
                LedgerMetrics.GhiTraThuong(LedgerMetrics.KetQuaError, 1);
            }

            Assert.Equal(new List<string> { "7:result=ok", "1:result=error" }, thu);
        }
    }
}
