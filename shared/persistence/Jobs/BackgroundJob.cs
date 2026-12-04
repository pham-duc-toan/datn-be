using System;
using System.Text.Json;

namespace Crowd.BuildingBlocks.Persistence.Jobs
{
    /// <summary>
    /// MOT VIEC NEN (kien truc 3.46) — bang "jobs" dung chung cho moi loai viec cua MOT service (project-svc: tao file
    /// ket qua, giai nen ZIP anh; quality-svc co bang cung khuon cho xem lai bai). Moi service mot bang trong database
    /// cua no (database-per-service), khong co bang viec chung toan he thong.
    ///
    ///   queued → processing → done | failed
    ///             ↑    │ loi ky thuat, con luot thu: quay ve queued, next_attempt_at lui dan
    ///             └────┘ worker chet giua chung: qua jobs.lease thi worker khac lay lai
    ///
    /// Phan chung (trang thai, so lan thu, han thu lai, tien do, loi, moc thoi gian) la cot; phan rieng tung loai nam
    /// trong payload (dau vao) va result (dau ra) dang jsonb — moi loai doc / ghi bang lop kieu rieng cua no.
    ///
    /// Khac outbox: outbox la TIN can gui (gui xong la het vai tro, bi don), con day la TRANG THAI viec ma giao dien
    /// hoi lai nhieu lan va giu toi khi het dung.
    /// </summary>
    public sealed class BackgroundJob
    {
        public const int DoDaiLoiToiDa = 1000;

        public const int DoDaiKhoaToiDa = 300;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private BackgroundJob()
        {
            Kind = string.Empty;
            DedupeKey = string.Empty;
            State = TrangThaiViec.ChoXuLy;
            Payload = "{}";
        }

        public Guid Id { get; private set; }

        /// <summary>Loai viec: "export", "zip_import"... — worker chon handler theo cot nay.</summary>
        public string Kind { get; private set; }

        public Guid ProjectId { get; private set; }

        /// <summary>
        /// Khoa chong trung trong (loai, du an): vd dinh dang file ("coco"), khoa file ZIP. Moi (kind, project_id,
        /// dedupe_key) chi MOT viec dang cho / dang chay (UNIQUE tung phan).
        /// </summary>
        public string DedupeKey { get; private set; }

        /// <summary>TrangThaiViec: queued | processing | done | failed.</summary>
        public string State { get; private set; }

        /// <summary>Dau vao rieng cua loai viec (jsonb).</summary>
        public string Payload { get; private set; }

        /// <summary>Dau ra rieng cua loai viec khi done (jsonb).</summary>
        public string? Result { get; private set; }

        /// <summary>Tien do de giao dien hien (vd so file trong ZIP da doc).</summary>
        public int Progress { get; private set; }

        public Guid? RequestedBy { get; private set; }

        /// <summary>So lan worker da nhan viec nay (ke ca lan bi lay lai vi qua han).</summary>
        public int Attempts { get; private set; }

        /// <summary>Thu lai som nhat luc nao (null = ngay).</summary>
        public DateTimeOffset? NextAttemptAt { get; private set; }

        /// <summary>Ly do khi failed — ngon ngu nguoi dung.</summary>
        public string? Error { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset? StartedAt { get; private set; }

        public DateTimeOffset? FinishedAt { get; private set; }

        /// <summary>Ket qua dung toi luc nao (null = khong het han). Quality dung cho ket qua xem lai bai.</summary>
        public DateTimeOffset? ExpiresAt { get; private set; }

        public static BackgroundJob Tao(string kind, Guid projectId, string dedupeKey, object payload, Guid? nguoiYeuCau, DateTimeOffset luc)
        {
            if (string.IsNullOrWhiteSpace(kind) || kind.Length > 30)
            {
                throw new ArgumentException("Thieu loai viec.", nameof(kind));
            }

            if (string.IsNullOrWhiteSpace(dedupeKey) || dedupeKey.Length > DoDaiKhoaToiDa)
            {
                throw new ArgumentException("Thieu khoa chong trung.", nameof(dedupeKey));
            }

            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            BackgroundJob j = new BackgroundJob();
            j.Id = Guid.CreateVersion7();
            j.Kind = kind;
            j.ProjectId = projectId;
            j.DedupeKey = dedupeKey;
            j.State = TrangThaiViec.ChoXuLy;
            j.Payload = JsonSerializer.Serialize(payload, payload.GetType(), Json);
            j.RequestedBy = nguoiYeuCau;
            j.CreatedAt = luc;
            return j;
        }

        public T DocThamSo<T>()
            where T : class
        {
            T? v = JsonSerializer.Deserialize<T>(Payload, Json);
            if (v == null)
            {
                throw new InvalidOperationException("Viec " + Id + " khong co tham so.");
            }

            return v;
        }

        public T? DocKetQua<T>()
            where T : class
        {
            return Result == null ? null : JsonSerializer.Deserialize<T>(Result, Json);
        }

        public bool DangCho()
        {
            return State == TrangThaiViec.ChoXuLy || State == TrangThaiViec.DangXuLy;
        }

        public bool DaXong()
        {
            return State == TrangThaiViec.Xong || State == TrangThaiViec.Loi;
        }

        /// <summary>
        /// Nhan viec — cung nghia voi cau SQL nhan viec cua JobWorker (processing, attempts + 1, progress = 0). Worker
        /// dung SQL (FOR UPDATE SKIP LOCKED); ham nay cho test va noi lam viec tren entity da nap.
        /// </summary>
        public void NhanViec(DateTimeOffset luc)
        {
            if (DaXong())
            {
                throw new InvalidOperationException("Viec " + Id + " da ket thuc (" + State + ").");
            }

            State = TrangThaiViec.DangXuLy;
            StartedAt = luc;
            Attempts = Attempts + 1;
            Progress = 0;
        }

        /// <summary>Ghi tien do (chi khi dang chay).</summary>
        public void CapNhatTienDo(int tienDo)
        {
            if (State == TrangThaiViec.DangXuLy && tienDo >= 0)
            {
                Progress = tienDo;
            }
        }

        public void HoanTat(object? ketQua, DateTimeOffset luc, DateTimeOffset? hetHan = null)
        {
            if (State != TrangThaiViec.DangXuLy)
            {
                throw new InvalidOperationException("Viec " + Id + " khong dang chay (" + State + ").");
            }

            Result = ketQua == null ? null : JsonSerializer.Serialize(ketQua, ketQua.GetType(), Json);
            Error = null;
            State = TrangThaiViec.Xong;
            FinishedAt = luc;
            NextAttemptAt = null;
            ExpiresAt = hetHan;
        }

        public void Loi(string lyDo, DateTimeOffset luc)
        {
            if (DaXong())
            {
                return;
            }

            string ly = string.IsNullOrWhiteSpace(lyDo) ? "Không làm được việc này." : lyDo.Trim();
            Error = ly.Length > DoDaiLoiToiDa ? ly.Substring(0, DoDaiLoiToiDa) : ly;
            State = TrangThaiViec.Loi;
            StartedAt = StartedAt ?? luc;
            FinishedAt = luc;
            NextAttemptAt = null;
        }

        /// <summary>Loi ky thuat, con luot: ve hang cho, thu lai tu <paramref name="luc"/>.</summary>
        public void ThuLaiSau(string lyDo, DateTimeOffset luc)
        {
            if (State != TrangThaiViec.DangXuLy)
            {
                return;
            }

            string ly = string.IsNullOrWhiteSpace(lyDo) ? "Lỗi tạm thời." : lyDo.Trim();
            Error = ly.Length > DoDaiLoiToiDa ? ly.Substring(0, DoDaiLoiToiDa) : ly;
            State = TrangThaiViec.ChoXuLy;
            NextAttemptAt = luc;
            Progress = 0;
        }

        /// <summary>Service dang tat giua chung: tra viec ve hang cho, khong tinh lan thu nay.</summary>
        public void TraLai()
        {
            if (State != TrangThaiViec.DangXuLy)
            {
                return;
            }

            State = TrangThaiViec.ChoXuLy;
            Attempts = Attempts > 0 ? Attempts - 1 : 0;
            Progress = 0;
        }
    }

    /// <summary>Gia tri cua BackgroundJob.State — giong het ben quality (Python).</summary>
    public static class TrangThaiViec
    {
        public const string ChoXuLy = "queued";

        public const string DangXuLy = "processing";

        public const string Xong = "done";

        public const string Loi = "failed";
    }
}
