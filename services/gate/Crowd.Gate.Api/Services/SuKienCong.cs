using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Contracts.Gate;
using Crowd.Gate.Domain;
using Crowd.Gate.Infrastructure.ClickHouse;

namespace Crowd.Gate.Api.Services
{
    /// <summary>
    /// Mot muc trong Redis Stream gate:events (truong "e") — relay chuyen sang outbox + ClickHouse.
    ///
    /// Luot NOP DAT cau vang (kien truc 3.54) ghi muc NHAP: dong thong ke chua co ket cuc, Solved chua tat ca cau that
    /// con hieu luc, chua co Click. Script nop bai quyet dinh ket cuc ("kq") va cau nao duoc ghi nhan ("nhan") roi ghi
    /// CUNG muc; relay goi HoanTat de dung su kien cuoi — nho vay ket cuc + tien + su kien cung nam trong MOT script.
    /// </summary>
    public sealed class MucSuKien
    {
        public DongClick Row { get; set; } = new DongClick();

        public GateSolved? Solved { get; set; }

        public ClickValidated? Click { get; set; }

        /// <summary>Don gia moi nhan (sharer nhan) — muc nhap dung de tinh tien khi ket cuc la tinhTien.</summary>
        public long DonGiaVnd { get; set; }

        /// <summary>Phi nen tang moi nhan.</summary>
        public long PhiMoiNhanVnd { get; set; }

        /// <summary>
        /// traceparent W3C cua request nop bai (giam sat 1a). Relay doc stream o tien trinh nen — khong con request goc —
        /// nen ngu canh di cung muc stream roi vao header Kafka, de ben nhan (ledger / project) noi tiep trace cua khach.
        /// null voi muc ghi truoc khi co truong nay.
        /// </summary>
        public string? TraceParent { get; set; }
    }

    /// <summary>Doc + hoan tat muc stream thanh su kien cuoi (ham thuan, test duoc).</summary>
    public static class SuKienCong
    {
        /// <summary>
        /// json: truong "e"; ketCuc / nhan: truong "kq" / "nhan" (null voi luot xem, luot truot, muc truoc 3.54 — muc
        /// do da hoan chinh). Tra null neu JSON hong.
        /// </summary>
        public static MucSuKien? Doc(string? json, string? ketCuc, string? nhan)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            MucSuKien? m;
            try
            {
                m = JsonSerializer.Deserialize<MucSuKien>(json, CrowdJson.Options);
            }
            catch (JsonException)
            {
                return null;
            }

            if (m == null || ketCuc == null)
            {
                return m;
            }

            return HoanTat(m, ketCuc, nhan);
        }

        /// <summary>
        /// Muc nhap + ket cuc cua script → su kien cuoi:
        ///   - nhan chi gom cau that script ghi nhan (chua vuot tran nhan moi mau); khong con cau nao → khong co gate.solved;
        ///   - ket cuc tinhTien → click.validated, ClickId = click_id cua dong thong ke (tat dinh theo muc: relay giao lai
        ///     thi ledger chan trung theo ClickId), tien = so nhan duoc ghi nhan x don gia / phi.
        /// </summary>
        public static MucSuKien HoanTat(MucSuKien m, string ketCuc, string? nhan)
        {
            if (m == null)
            {
                throw new ArgumentNullException(nameof(m));
            }

            if (ketCuc == null)
            {
                throw new ArgumentNullException(nameof(ketCuc));
            }

            HashSet<Guid> duocGhi = new HashSet<Guid>();
            if (!string.IsNullOrEmpty(nhan))
            {
                foreach (string s in nhan.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    duocGhi.Add(Guid.Parse(s));
                }
            }

            GateSolved? solved = null;
            if (m.Solved != null)
            {
                List<GateLabel> giu = m.Solved.Labels.Where(l => duocGhi.Contains(l.SampleId)).ToList();
                if (giu.Count > 0)
                {
                    solved = new GateSolved
                    {
                        SessionId = m.Solved.SessionId,
                        LinkId = m.Solved.LinkId,
                        ProjectId = m.Solved.ProjectId,
                        Labels = giu,
                        SolvedAt = m.Solved.SolvedAt,
                    };
                }
            }

            int soNhan = duocGhi.Count;
            m.Solved = solved;
            m.Row.Outcome = ketCuc;
            m.Row.LabelCount = soNhan;
            m.Click = null;
            m.Row.RevenueVnd = 0;

            if (ketCuc == TenKetCuc(KetQuaLuot.TinhTien) && soNhan > 0 && m.Row.ProjectId.HasValue)
            {
                TienLuot tien = LuatCongLink.TinhTien(soNhan, m.DonGiaVnd, m.PhiMoiNhanVnd);
                m.Click = new ClickValidated
                {
                    ClickId = m.Row.ClickId,
                    LinkId = m.Row.LinkId,
                    SharerId = m.Row.OwnerId,
                    ProjectId = m.Row.ProjectId.Value,
                    LabelCount = soNhan,
                    SharerAmountVnd = tien.SharerVnd,
                    PlatformAmountVnd = tien.NenTangVnd,
                    ValidatedAt = m.Row.At,
                };
                m.Row.RevenueVnd = tien.SharerVnd;
            }

            return m;
        }

        /// <summary>Ten ket cuc tren dong thong ke / trong script: camelCase cua KetQuaLuot (vd "tinhTien").</summary>
        public static string TenKetCuc(KetQuaLuot kq)
        {
            return JsonNamingPolicy.CamelCase.ConvertName(kq.ToString());
        }
    }
}
