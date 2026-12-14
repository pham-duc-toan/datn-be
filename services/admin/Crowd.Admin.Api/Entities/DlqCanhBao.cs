using System;

namespace Crowd.Admin.Api.Entities
{
    /// <summary>
    /// Trang thai "da bao" cua mot hang cho loi (DLQ) — luu BEN trong admin_db (bang dlq_alert_state), moi hang cho mot
    /// dong. Thay cho tu dien trong RAM cua DlqMonitorWorker: nhieu ban admin va pod bi thay (cuon chieu) khong lam email
    /// canh bao nhan len hay gui lai ngay. Hang cho ve duoi nguong → xoa dong (de loi tai dien duoc bao lai).
    /// </summary>
    public sealed class DlqCanhBao
    {
        private DlqCanhBao()
        {
            Queue = string.Empty;
        }

        /// <summary>Ten hang cho (ket thuc ".dlq").</summary>
        public string Queue { get; private set; }

        /// <summary>Lan canh bao gan nhat (nhac lai sau ops.alert_repeat).</summary>
        public DateTimeOffset AlertedAt { get; private set; }

        /// <summary>So message luc bao (de tham khao / chan doan).</summary>
        public long Depth { get; private set; }

        public static DlqCanhBao Tao(string queue, long depth, DateTimeOffset luc)
        {
            DlqCanhBao d = new DlqCanhBao();
            d.Queue = queue;
            d.Depth = depth;
            d.AlertedAt = luc;
            return d;
        }

        public void BaoLai(long depth, DateTimeOffset luc)
        {
            Depth = depth;
            AlertedAt = luc;
        }
    }
}
