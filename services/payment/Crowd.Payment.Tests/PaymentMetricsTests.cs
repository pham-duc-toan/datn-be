using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.Payment.Api.Services;

namespace Crowd.Payment.Tests
{
    /// <summary>crowd_deposits_total{provider,result}: nhan la tap huu han, khong co id lenh / nguoi dung.</summary>
    public sealed class PaymentMetricsTests
    {
        [Fact]
        public void GhiNap_phat_counter_voi_dung_hai_nhan_provider_va_result()
        {
            List<string> thu = new List<string>();
            using (MeterListener nghe = new MeterListener())
            {
                nghe.InstrumentPublished = (inst, l) =>
                {
                    if (inst.Name == "crowd.deposits")
                    {
                        l.EnableMeasurementEvents(inst);
                    }
                };
                nghe.SetMeasurementEventCallback<long>((inst, gia, tags, state) =>
                {
                    Assert.Equal(2, tags.Length);
                    thu.Add(tags[0].Key + "=" + tags[0].Value + "," + tags[1].Key + "=" + tags[1].Value);
                });
                nghe.Start();

                PaymentMetrics.GhiNap("vnpay", PaymentMetrics.KetQuaSucceeded);
                PaymentMetrics.GhiNap("zalopay", PaymentMetrics.KetQuaExpired);
            }

            Assert.Equal(new List<string> { "provider=vnpay,result=succeeded", "provider=zalopay,result=expired" }, thu);
        }
    }
}
