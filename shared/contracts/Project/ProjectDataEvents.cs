using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Project
{
    /// <summary>
    /// project-svc → media-svc (kien truc 3.40): tao SAN ban xem truoc DUNG CHUNG cua the cho du an luc du an bat dau chay
    /// (duyet / tu duyet) va luc nguoi thue bat lai xem truoc. Mau = mau he thong tu lay (mau that nap som nhat, khong
    /// phai cau vang). Anh: thu nho canh dai 1080 px; video / am thanh: clip 15 giay dau doan mau, KHONG in chu len
    /// (C23). Chi gui voi mau co file (anh / video / am thanh).
    /// v1: da bo WatermarkText (C23) — chuoi cu con tren hang doi se bi tu choi, chap nhan vi chi la ban xem truoc tao lai duoc.
    /// </summary>
    public sealed record ProjectPreviewRequested : IEventPayload
    {
        public static string EventType
        {
            get { return "project.preview_requested"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid SampleId { get; init; }

        public required string Modality { get; init; }

        public required string StorageKey { get; init; }

        /// <summary>Video / am thanh cat doan: mili-giay bat dau cua mau trong file (null = 0).</summary>
        public long? SegmentStartMs { get; init; }

        /// <summary>Mili-giay ket thuc cua mau trong file (null = het file).</summary>
        public long? SegmentEndMs { get; init; }
    }
}
