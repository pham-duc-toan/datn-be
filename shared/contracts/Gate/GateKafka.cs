using System;

namespace Crowd.Contracts.Gate
{
    /// <summary>
    /// Kenh Kafka cua hai su kien cong link (kien truc 3.75). Payload + version cua <see cref="GateSolved"/> va
    /// <see cref="ClickValidated"/> khong doi — chi doi kenh: gate gui THANG Kafka (khong con outbox → RabbitMQ).
    ///
    ///   click.validated → topic gate.click-validated, khoa phan vung = SharerId (nguoi chia se): moi luot cua mot nguoi
    ///                     vao cung mot phan vung, ledger cong vi cua nguoi do theo dung thu tu.
    ///   gate.solved     → topic gate.solved,            khoa phan vung = ProjectId: nhan cua mot du an vao cung mot phan vung.
    ///
    /// Ban ghi khong xu ly duoc (hong hop dong / loi mai khi CSDL con song) duoc chep sang topic loi "&lt;topic&gt;.dlt" (QuyetDinhKafka.TenDlt).
    /// </summary>
    public static class GateKafka
    {
        /// <summary>Topic cua <see cref="ClickValidated"/>.</summary>
        public const string TopicClickValidated = "gate.click-validated";

        /// <summary>Topic cua <see cref="GateSolved"/>.</summary>
        public const string TopicGateSolved = "gate.solved";

        /// <summary>Ten consumer group / ten handler (dau vet processed_events) cua ledger — giu ten queue RabbitMQ cu.</summary>
        public const string NhomLedgerClick = "ledger-svc.click-validated";

        /// <summary>Ten consumer group / ten handler cua project-svc.</summary>
        public const string NhomProjectNhan = "project-svc.gate-solved";

        /// <summary>Khoa phan vung cua click.validated: nguoi chia se.</summary>
        public static string KhoaPhanVung(ClickValidated click)
        {
            if (click == null)
            {
                throw new ArgumentNullException(nameof(click));
            }

            return click.SharerId.ToString("D");
        }

        /// <summary>Khoa phan vung cua gate.solved: du an.</summary>
        public static string KhoaPhanVung(GateSolved solved)
        {
            if (solved == null)
            {
                throw new ArgumentNullException(nameof(solved));
            }

            return solved.ProjectId.ToString("D");
        }

        /// <summary>
        /// EventId TAT DINH cua mot su kien cong: cung muc stream (click_id cua dong thong ke) + cung loai → cung id.
        /// Relay gui lai (Kafka khong tra loi kip, Redis giao lai muc) khong tao event "moi" ma ben nhan khong nhan ra:
        /// dau vet processed_events chan lan thu hai ngay tu tang event. (Ledger con chan them theo ClickId, project theo
        /// id nhan tat dinh.) UUID tat dinh theo namespace co dinh (xem UuidV5).
        /// </summary>
        public static Guid EventIdTatDinh(Guid clickId, string eventType)
        {
            if (string.IsNullOrWhiteSpace(eventType))
            {
                throw new ArgumentException("eventType khong duoc rong", nameof(eventType));
            }

            return UuidV5.Tao(NamespaceEvent, clickId.ToString("D") + "|" + eventType);
        }

        /// <summary>Namespace co dinh cho EventId tat dinh cua cong link (khong doi: doi la mat tinh tat dinh).</summary>
        private static readonly Guid NamespaceEvent = new Guid("7f0a6c1e-3b52-4d8f-9a47-1c5e2d9b8a30");
    }

    /// <summary>
    /// UUID tat dinh tu (namespace, ten): SHA-256 cat 16 byte, danh dau phien ban 5 / bien the RFC 4122 (cung cach
    /// project-svc dung cho id nhan tu cong link). Ham thuan.
    /// </summary>
    public static class UuidV5
    {
        public static Guid Tao(Guid ns, string ten)
        {
            if (ten == null)
            {
                throw new ArgumentNullException(nameof(ten));
            }

            byte[] nsBytes = ns.ToByteArray();
            byte[] tenBytes = System.Text.Encoding.UTF8.GetBytes(ten);
            byte[] dauVao = new byte[nsBytes.Length + tenBytes.Length];
            Buffer.BlockCopy(nsBytes, 0, dauVao, 0, nsBytes.Length);
            Buffer.BlockCopy(tenBytes, 0, dauVao, nsBytes.Length, tenBytes.Length);

            byte[] bam = System.Security.Cryptography.SHA256.HashData(dauVao);
            byte[] g = new byte[16];
            Array.Copy(bam, g, 16);
            g[7] = (byte)((g[7] & 0x0F) | 0x50);
            g[8] = (byte)((g[8] & 0x3F) | 0x80);
            return new Guid(g);
        }
    }
}
