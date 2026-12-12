using System;
using System.Collections.Generic;
using System.Globalization;
using Confluent.Kafka;
using Crowd.Contracts.Gate;

namespace Crowd.BuildingBlocks.KafkaEvents
{
    /// <summary>Cac quyet dinh thuan cua consumer Kafka (kien truc 3.75) — tach rieng de test khong can broker.</summary>
    public static class QuyetDinhKafka
    {
        /// <summary>Duoi ten topic chua ban ghi khong xu ly duoc.</summary>
        public const string DuoiDlt = ".dlt";

        /// <summary>Topic loi cua mot topic: "gate.solved" → "gate.solved.dlt".</summary>
        public static string TenDlt(string topic)
        {
            if (string.IsNullOrWhiteSpace(topic))
            {
                throw new ArgumentException("topic khong duoc rong", nameof(topic));
            }

            return topic + DuoiDlt;
        }

        /// <summary>
        /// Offset can commit sau khi XU LY XONG ca lo: moi phan vung = offset cua ban ghi cuoi + 1 (offset TIEP THEO se doc).
        /// Chi goi voi cac ban ghi da xu ly xong (DB commit hoac da chep sang .dlt) — commit truoc la mat ban ghi neu chet
        /// giua chung.
        /// </summary>
        public static List<TopicPartitionOffset> OffsetCanCommit(IEnumerable<TopicPartitionOffset> daXong)
        {
            if (daXong == null)
            {
                throw new ArgumentNullException(nameof(daXong));
            }

            Dictionary<TopicPartition, long> cuoi = new Dictionary<TopicPartition, long>();
            List<TopicPartition> thuTu = new List<TopicPartition>();
            foreach (TopicPartitionOffset o in daXong)
            {
                long cu;
                if (!cuoi.TryGetValue(o.TopicPartition, out cu))
                {
                    thuTu.Add(o.TopicPartition);
                    cuoi[o.TopicPartition] = o.Offset.Value;
                }
                else if (o.Offset.Value > cu)
                {
                    cuoi[o.TopicPartition] = o.Offset.Value;
                }
            }

            List<TopicPartitionOffset> ds = new List<TopicPartitionOffset>();
            foreach (TopicPartition tp in thuTu)
            {
                ds.Add(new TopicPartitionOffset(tp, new Offset(cuoi[tp] + 1)));
            }

            return ds;
        }

        /// <summary>
        /// Id tat dinh cua mot ban ghi theo vi tri (topic, phan vung, offset): dung lam khoa chong trung cho canh bao ky
        /// thuat cua ban ghi hong — chep .dlt roi bao lai khong gui email thu hai.
        /// </summary>
        public static Guid IdBanGhi(string topic, int phanVung, long offset)
        {
            return UuidV5.Tao(
                NamespaceDlt,
                topic + "|" + phanVung.ToString(CultureInfo.InvariantCulture) + "|" + offset.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Header kem ban ghi chep sang .dlt: noi goc, ly do, thoi diem — du de tra soat va phat lai.</summary>
        public static Dictionary<string, string> HeaderDlt(
            string topicGoc, int phanVung, long offset, string tenHandler, string loai, string lyDo, DateTimeOffset luc)
        {
            Dictionary<string, string> h = new Dictionary<string, string>();
            h["dlt-topic-goc"] = topicGoc;
            h["dlt-phan-vung"] = phanVung.ToString(CultureInfo.InvariantCulture);
            h["dlt-offset"] = offset.ToString(CultureInfo.InvariantCulture);
            h["dlt-handler"] = tenHandler;
            h["dlt-loai"] = loai;
            h["dlt-ly-do"] = lyDo.Length > 1000 ? lyDo.Substring(0, 1000) : lyDo;
            h["dlt-luc"] = luc.ToString("O", CultureInfo.InvariantCulture);
            return h;
        }

        /// <summary>Loai ly do chep .dlt: ban ghi sai hop dong (thu lai vo ich).</summary>
        public const string LoaiSaiHopDong = "sai_hop_dong";

        /// <summary>Loai ly do chep .dlt: xu ly loi mai trong khi CSDL con song.</summary>
        public const string LoaiLoiMai = "loi_mai";

        private static readonly Guid NamespaceDlt = new Guid("c3a1d5e0-6b7f-4e29-8d14-52f9a0b7c6e1");
    }
}
