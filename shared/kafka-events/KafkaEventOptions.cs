using System;

namespace Crowd.BuildingBlocks.KafkaEvents
{
    /// <summary>Cau hinh muc "KafkaEvents" (kien truc 3.75): event cong link di bang Kafka.</summary>
    public sealed class KafkaEventOptions
    {
        public const string SectionName = "KafkaEvents";

        /// <summary>Dia chi Kafka (vd "kafka:9092"). Bat buoc o gate / ledger / project.</summary>
        public string Bootstrap { get; set; } = string.Empty;

        /// <summary>Toi da bay nhieu ban ghi mot lo (commit offset mot lan cho ca lo).</summary>
        public int LoToiDa { get; set; } = 100;

        /// <summary>Gom lo toi da bay lau (ms) roi xu ly du chua du LoToiDa.</summary>
        public int GomToiDaMs { get; set; } = 300;

        /// <summary>
        /// So lan xu ly toi da cho mot ban ghi loi trong khi CSDL con song truoc khi chep sang .dlt. Khong tinh cac lan
        /// loi luc CSDL sap (do dung doc, cho, khong bo ban ghi nao).
        /// </summary>
        public int SoLanThuToiDa { get; set; } = 5;

        /// <summary>Cho toi da giua hai lan thu lai (service khong co setting consumers.retry_max_delay).</summary>
        public TimeSpan ChoThuLaiToiDa { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Khoang cach giua hai lan kiem tra CSDL song lai khi dang dung doc.</summary>
        public TimeSpan ChoKhiDbSap { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>
        /// max.poll.interval.ms: tong thoi gian xu ly mot lo ma khong goi Consume. Lo toi da LoToiDa ban ghi, moi ban ghi
        /// thu lai toi da ~40 giay → de du rong; cho CSDL song lai thi van goi Consume (khong tinh vao).
        /// </summary>
        public int MaxPollIntervalMs { get; set; } = 600000;

        public int SessionTimeoutMs { get; set; } = 30000;

        /// <summary>message.timeout.ms cua producer: qua han ma Kafka chua xac nhan thi bao loi (relay giu muc trong stream).</summary>
        public int GuiToiDaMs { get; set; } = 20000;
    }
}
