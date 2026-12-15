using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Crowd.BuildingBlocks.Observability;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// So lieu cua assistant-svc (ke hoach chatbot 3.6):
    ///   assistant_replies_total{role,outcome} — moi cau hoi xu ly xong: ok | loi_model | het_gio | dang_tra_loi (bi tu choi vi cuoc dang giu luot);
    ///   assistant_partitions_created_total / assistant_partitions_dropped_total — phan vung messages tao / bo;
    ///   assistant_llm_seconds — histogram thoi gian MOI lan goi model;
    ///   assistant_tool_calls_total{tool,outcome} — moi lan model goi cong cu: ok | tham_so_sai | loi_dich_vu
    ///     (cong cu khong co trong bo cua vai: tool="khong_co", outcome="tham_so_sai" — khong dua ten do model bia vao nhan);
    ///   assistant_page_context_total{role,matched} — trang nguoi dung dang dung co khop file kien thuc khong (co | khong), de biet trang con thieu.
    /// Nhan chi co tap huu han co dinh (vai, ket cuc), khong co ma nguoi dung / cuoc tro chuyen.
    /// </summary>
    public static class AssistantMetrics
    {
        public const string KetCucOk = "ok";
        public const string KetCucLoiModel = "loi_model";
        public const string KetCucHetGio = "het_gio";
        public const string KetCucDangTraLoi = "dang_tra_loi";

        private static readonly Counter<long> CauTraLoi = CrowdTelemetry.Meter.CreateCounter<long>(
            "assistant.replies",
            unit: "{reply}",
            description: "So cau hoi tro ly da xu ly, theo vai va ket cuc (ok | loi_model | het_gio | dang_tra_loi).");

        private static readonly Counter<long> PhanVungTao = CrowdTelemetry.Meter.CreateCounter<long>(
            "assistant.partitions.created",
            unit: "{partition}",
            description: "So phan vung messages theo ngay da tao.");

        private static readonly Counter<long> PhanVungBo = CrowdTelemetry.Meter.CreateCounter<long>(
            "assistant.partitions.dropped",
            unit: "{partition}",
            description: "So phan vung messages qua han giu da bo.");

        public const string KetCucCongCuOk = "ok";
        public const string KetCucThamSoSai = "tham_so_sai";
        public const string KetCucLoiDichVu = "loi_dich_vu";

        private static readonly Histogram<double> LuotModel = CrowdTelemetry.Meter.CreateHistogram<double>(
            "assistant.llm",
            unit: "s",
            description: "Thoi gian moi lan goi model (giay).",
            tags: null,
            advice: new InstrumentAdvice<double>
            {
                HistogramBucketBoundaries = new double[] { 0.5, 1, 2, 3, 5, 8, 12, 20, 30, 45, 60, 75 },
            });

        private static readonly Counter<long> CongCuGoi = CrowdTelemetry.Meter.CreateCounter<long>(
            "assistant.tool.calls",
            unit: "{call}",
            description: "So lan model goi cong cu, theo ten cong cu va ket cuc (ok | tham_so_sai | loi_dich_vu).");

        private static readonly Counter<long> NguCanhTrang = CrowdTelemetry.Meter.CreateCounter<long>(
            "assistant.page.context",
            unit: "{question}",
            description: "So cau hoi theo vai va viec trang dang dung co khop file kien thuc khong (matched = co | khong).");

        public static void GhiLuotModel(double giay)
        {
            LuotModel.Record(giay);
        }

        public static void GhiCongCu(string congCu, string ketCuc)
        {
            CongCuGoi.Add(
                1,
                new KeyValuePair<string, object?>("tool", congCu),
                new KeyValuePair<string, object?>("outcome", ketCuc));
        }

        public static void GhiNguCanhTrang(string role, bool khop)
        {
            NguCanhTrang.Add(
                1,
                new KeyValuePair<string, object?>("role", role),
                new KeyValuePair<string, object?>("matched", khop ? "co" : "khong"));
        }

        public static void GhiCauTraLoi(string role, string ketCuc)
        {
            CauTraLoi.Add(
                1,
                new KeyValuePair<string, object?>("role", role),
                new KeyValuePair<string, object?>("outcome", ketCuc));
        }

        public static void GhiPhanVungTao(int so)
        {
            if (so > 0)
            {
                PhanVungTao.Add(so);
            }
        }

        public static void GhiPhanVungBo(int so)
        {
            if (so > 0)
            {
                PhanVungBo.Add(so);
            }
        }
    }
}
