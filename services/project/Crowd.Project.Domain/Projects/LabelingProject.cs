using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Labeling;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Members;

namespace Crowd.Project.Domain.Projects
{
    /// <summary>
    /// AGGREGATE ROOT: mot du an gan nhan.
    ///
    /// Moi thay doi deu di qua mot phuong thuc co ten nghiep vu (YeuCauPublish,
    /// TamDung...) — khong co setter public nao. Phuong thuc tu kiem luat roi
    /// moi doi trang thai, nen KHONG THE dua du an vao trang thai sai du goi tu
    /// controller, consumer hay worker nao.
    ///
    /// Ten la LabelingProject chu khong phai Project: trong namespace
    /// Crowd.Project.*, chu "Project" bi hieu la namespace Crowd.Project truoc
    /// khi toi kieu — cung loi da khien namespace contract phai la Crowd.Contracts.Tasking.
    ///
    /// Thanh vien, dataset, cau hoi vang KHONG nam trong aggregate nay: moi thu
    /// co the len toi hang nghin dong, nap het vao bo nho chi de them mot
    /// labeler la lang phi. Chung tham chieu toi du an bang ProjectId.
    /// </summary>
    public sealed class LabelingProject
    {



        /// <summary>EF Core dung constructor nay de dung lai doi tuong tu database.</summary>
        private List<string> _domains;
        private List<string> _languages;
        private Dictionary<string, double> _matchThresholds;

        private LabelingProject()
        {
            Modality = string.Empty;
            Name = string.Empty;
            Description = string.Empty;
            _domains = new List<string>();
            _languages = new List<string>();
            _matchThresholds = new Dictionary<string, double>(StringComparer.Ordinal);
            PreviewEnabled = true;
        }

        public Guid Id { get; private set; }

        /// <summary>Nguoi thue tao du an. Cung duoc ghi thanh dong 'owner' trong project_members.</summary>
        public Guid OwnerId { get; private set; }

        public string Name { get; private set; }

        public string Description { get; private set; }

        /// <summary>
        /// LOAI DU LIEU cua du an: image | text | audio | video | pair
        /// (Crowd.Labeling.Modalities). Moi mau cua du an deu thuoc loai nay; nhan
        /// va dap an mang loai nay. Chon luc tao, khong doi duoc.
        /// </summary>
        public string Modality { get; private set; }

        public ProjectStatus Status { get; private set; }

        public ProjectVisibility Visibility { get; private set; }

        /// <summary>
        /// Tap nhan: danh sach cong cu (classification, bbox, span, transcription...)
        /// cho loai du lieu cua du an — xem Crowd.Labeling.LabelSchema. null = chua dinh nghia.
        /// </summary>
        public LabelSchema? LabelSchema { get; private set; }

        // ---- Cau hinh tien (FB-14) — theo CA DU AN (docs 3.18). Tien la long, so nguyen dong (VD-M-07). ----

        /// <summary>
        /// Tien thuong cho MOT labeler lam DAT ca du an (moi labeler lam het cac cau trong mot bai).
        /// 0 = chua cau hinh. Khong con don gia moi nhan.
        /// </summary>
        public long RewardVnd { get; private set; }

        /// <summary>So suat: toi da bay nhieu labeler lam bai. 0 = chua cau hinh.</summary>
        public int Slots { get; private set; }

        // ---- THONG SO CHAM DA CHOT (kien truc 3.70) ----
        // Nguoi thue khong chon cach cham: cac so duoi day la setting CHUNG cua admin, chot vao du an luc nguoi thue
        // DANG du an (YeuCauPublish) va khong doi nua — du an dang chay giu luat da chot khi admin doi setting. Khi
        // con Nhap, cac cot nay chi la gia tri tam (dich vu dung ThongSoChamDangDung de hien / xem truoc theo setting luc nay).

        /// <summary>
        /// t — ti le % cau tra loi giong da so toi thieu de DAT (cung voi: khong sai cau vang nao).
        /// Setting project.pass_threshold_percent luc dang du an.
        /// </summary>
        public int PassThresholdPercent { get; private set; }

        /// <summary>
        /// Lap suat trong: cham xong ma so bai DAT it hon so suat thi cac suat con lai trao cho bai giong da so
        /// nhieu nhat (cung % thi nop som hon), bai phai dung het cau vang va giong da so tu muc nay tro len.
        /// null = khong lap (bai khong dat thi khong duoc thuong). Setting project.fill_slots_* luc dang du an.
        /// </summary>
        public int? FillSlotsMinPercent { get; private set; }

        /// <summary>
        /// Cong cu so: lech toi da van tinh khop, % khoang [min, max] cua cong cu (labeling.number_tolerance_percent
        /// luc dang du an).
        /// </summary>
        public double NumberTolerancePercent { get; private set; }

        /// <summary>
        /// Cong cu dang danh sach: F1 toi thieu de mot nguoi tinh la khop khi gop ket qua (quality.consensus_min_f1 luc dang
        /// du an, kien truc 3.74). quality-svc va gop ket qua giao nguoi thue deu dung gia tri da chot nay.
        /// </summary>
        public double ConsensusMinF1 { get; private set; } = ThongSoCham.F1GopMacDinh;

        /// <summary>Nguong khop theo loai cong cu (labeling.threshold.* luc dang du an): khung, da giac, diem moc...</summary>
        public IReadOnlyDictionary<string, double> MatchThresholds
        {
            get { return _matchThresholds; }
        }

        /// <summary>Thong so cham da chot trong du an (khi con Nhap: gia tri tam — xem ThongSoChamDangDung).</summary>
        public ThongSoCham ThongSoChamDaChot()
        {
            return new ThongSoCham(PassThresholdPercent, FillSlotsMinPercent, _matchThresholds, NumberTolerancePercent, ConsensusMinF1);
        }

        /// <summary>
        /// Thong so cham dang CO HIEU LUC: du an da dang (tu Cho ky quy tro di) giu ban da chot; du an con Nhap chua chot
        /// nen theo setting luc nay (hienHanh) — de xem truoc / bai test cua du an Nhap cham dung nhu se cham sau khi dang.
        /// </summary>
        public ThongSoCham ThongSoChamDangDung(ThongSoCham hienHanh)
        {
            if (hienHanh == null)
            {
                throw new ArgumentNullException(nameof(hienHanh));
            }

            return ThongSoChamChuaChot() ? hienHanh : ThongSoChamDaChot();
        }

        /// <summary>
        /// Du an con Nhap: cach cham chua chot (cot luu chi la gia tri tam ghi luc tao / lan chot truoc), noi nao hien hay
        /// cham thu cho du an nay phai theo setting luc nay. Dich vu doc setting co the bo qua khi ham nay tra false.
        /// </summary>
        public bool ThongSoChamChuaChot()
        {
            return Status == ProjectStatus.Draft;
        }

        /// <summary>
        /// Chot thong so cham vao du an. Chi khi con Nhap hoac dang Cho ky quy (luc dang du an): sau do du an co the da co
        /// nguoi nop bai theo luat nay nen khong doi giua chung. Seed goi sau YeuCauPublish de ghi nguong rieng cua kich ban.
        /// </summary>
        public void ChotThongSoCham(ThongSoCham thongSo, DateTimeOffset luc)
        {
            if (thongSo == null)
            {
                throw new ArgumentNullException(nameof(thongSo));
            }

            if (Status != ProjectStatus.Draft && Status != ProjectStatus.PendingEscrow)
            {
                throw new RuleViolationException(
                    "khong_doi_thong_so_cham",
                    "Dự án đã đăng, cách chấm đã chốt — không đổi giữa chừng để không đổi luật với người đã nộp bài.");
            }

            PassThresholdPercent = thongSo.NguongDatPhanTram;
            FillSlotsMinPercent = thongSo.SanLapSuatPhanTram;
            NumberTolerancePercent = thongSo.SaiLechSoPhanTram;
            ConsensusMinF1 = thongSo.F1GopToiThieu;
            _matchThresholds = new Dictionary<string, double>(thongSo.NguongKhopTheoLoai, StringComparer.Ordinal);
            UpdatedAt = luc;
        }

        public DateTimeOffset? Deadline { get; private set; }

        /// <summary>So cau that (mau khong phai cau vang) CHOT luc bam publish — hien o cho du an.</summary>
        public int QuestionCount { get; private set; }

        // ---- Kenh phan phoi (FB-17) ----

        public bool AllowProfessional { get; private set; }

        public bool AllowLinkGateway { get; private set; }

        public bool AllowCollaborative { get; private set; }

        /// <summary>
        /// Cong vuot link (kenh phu): tinh tien theo LUOT khach gan (khach chi lam 1-3 cau), khong theo
        /// ca bai. Gia moi nhan khach gan va ngan sach rieng cho cong link (nam trong ky quy).
        /// </summary>
        public long GateUnitPriceVnd { get; private set; }

        public long GateBudgetVnd { get; private set; }

        // ---- Dieu kien tham gia (FB-15) ----

        /// <summary>
        /// null = khong gioi han. Loc theo cap do / uy tin cua identity-svc (hoi qua gRPC) luc vao du an va
        /// luc mo bai (LyDoLabelerKhongDuDieuKien).
        /// </summary>
        public int? MinLevel { get; private set; }

        /// <summary>Thang 0-100. null = khong gioi han.</summary>
        public int? MinReputation { get; private set; }

        public bool RequireEntranceTest { get; private set; }

        /// <summary>So cau moi lan lam bai test.</summary>
        public int EntranceQuestionCount { get; private set; }

        /// <summary>Phan tram dung toi thieu de dau, 1-100.</summary>
        public int EntrancePassPercent { get; private set; }

        // ---- Bao ve nguoi gan nhan va du lieu (muc 2.9, FP-01, FP-05) ----

        /// <summary>
        /// Noi dung nhay cam (kiem duyet noi dung bao luc, kinh di...): chi labeler DA XAC MINH DU TUOI
        /// vao duoc, phai dong y canh bao truoc khi vao, frontend lam mo mac dinh, ep nghi giua phien luc lam bai.
        /// </summary>
        public bool SensitiveContent { get; private set; }

        /// <summary>Loi canh bao hien cho labeler truoc khi dong y (bat buoc khi SensitiveContent).</summary>
        public string? ContentWarning { get; private set; }

        /// <summary>Phai ky thoa thuan bao mat (NDA dien tu) truoc khi vao du an (FP-01).</summary>
        public bool NdaRequired { get; private set; }

        public string? NdaText { get; private set; }

        /// <summary>Tang moi lan sua van ban NDA — chu ky gan voi phien ban da ky.</summary>
        public int NdaVersion { get; private set; }

        /// <summary>Chi labeler da xac minh danh tinh (claim identity_verified) moi vao duoc (FP-05).</summary>
        public bool RequireVerifiedIdentity { get; private set; }

        // ---- Luu tru sau khi dong (muc 3.14) ----

        /// <summary>
        /// Nguoi thue DONG Y xoa file du lieu goc (anh / am thanh / video trong kho) khi du an da dong qua
        /// project.closed_data_retention. Mac dinh KHONG xoa: du lieu la tai san cua nguoi thue.
        /// </summary>
        public bool DeleteFilesAfterClose { get; private set; }

        /// <summary>Luc da xoa file trong kho; null = chua.</summary>
        public DateTimeOffset? FilesPurgedAt { get; private set; }

        /// <summary>
        /// Luc nguoi thue bam "Xoa du an" voi du an DA KET THUC (kien truc 3.36): du an chi bi AN voi chu du an —
        /// khong con trong danh sach, mo theo id thi 404 — con dong du an va moi du lieu (ky quy, bai lam, nhan,
        /// hoa don, uy tin labeler) giu nguyen. null = chua an.
        /// </summary>
        public DateTimeOffset? HiddenByOwnerAt { get; private set; }

        // ---- Nhan de goi y du an (FL-02): so khop voi ho so ky nang cua labeler ----

        public IReadOnlyList<string> Domains
        {
            get { return _domains; }
        }

        public IReadOnlyList<string> Languages
        {
            get { return _languages; }
        }

        // ---- Mau xem truoc tren cho du an (P1, kien truc 3.39) ----

        /// <summary>
        /// Nguoi thue CHO PHEP hien mau xem truoc tren the cho du an (mac dinh bat). He thong tu lay MOT mau that (khong
        /// phai cau vang) — khong chon tay. Du an NDA / noi dung nhay cam / rieng tu KHONG BAO GIO hien mau du co nay bat
        /// (view v_reco_preview_samples loc lai lan nua). Cau hoi + cong cu luon hien (trang chi tiet du an da cong khai).
        /// </summary>
        public bool PreviewEnabled { get; private set; }

        /// <summary>Du an co duoc phep hien mau xem truoc khong (null = duoc; khac null = ma ly do).</summary>
        public string? LyDoKhongChoXemTruoc()
        {
            if (NdaRequired)
            {
                return "xem_truoc_khi_co_nda";
            }

            if (SensitiveContent)
            {
                return "xem_truoc_noi_dung_nhay_cam";
            }

            if (Visibility == ProjectVisibility.Private)
            {
                return "xem_truoc_du_an_rieng_tu";
            }

            return null;
        }

        /// <summary>Mau xem truoc THAT SU hien tren the cho: nguoi thue bat va du an duoc phep.</summary>
        public bool HienMauXemTruoc()
        {
            return PreviewEnabled && LyDoKhongChoXemTruoc() == null;
        }

        /// <summary>
        /// Bat / tat mau xem truoc — doi duoc bat cu luc nao truoc khi du an ket thuc (khong phai luat cua labeler nen khong
        /// bi khoa sau publish). Bat khi du an co NDA / nhay cam / rieng tu → loi kem ly do.
        /// </summary>
        public void DatXemTruoc(bool bat, DateTimeOffset luc)
        {
            Nem(ChanDatXemTruoc());

            if (bat)
            {
                string? lyDo = LyDoKhongChoXemTruoc();
                if (lyDo != null)
                {
                    throw new InvalidValueException(lyDo, "Dự án có NDA, nội dung nhạy cảm hoặc riêng tư không cho xem trước mẫu.");
                }
            }

            PreviewEnabled = bat;
            UpdatedAt = luc;
        }

        // ---- Dau vet vong doi ----

        /// <summary>Ly do cua lan chuyen trang thai gan nhat (bi tu choi, bi huy...).</summary>
        public string? StatusReason { get; private set; }

        /// <summary>
        /// Phan tram phi nen tang CHOT luc publish (VD-M-15: phi CONG THEM vao ky
        /// quy, khong tru vao thu lao). Chot lai de admin doi phi ve sau khong lam
        /// thay doi hop dong da ky voi du an dang chay. 0 = chua publish.
        /// </summary>
        public int PlatformFeePercent { get; private set; }

        /// <summary>
        /// true tu luc ledger xac nhan giu tien. Huy luc do thi phai hoan tien. Ve Nhap (tu choi / huy gui duyet / qua han)
        /// thi ky quy da tra ve vi → false lai.
        /// </summary>
        public bool WasEscrowed { get; private set; }

        /// <summary>
        /// Lan gui duyet (1, 2, 3...): moi lan publish tang 1, kem trong project.publish_requested. Ledger ky quy theo
        /// (du an, lan gui). 0 = chua tung publish.
        /// </summary>
        public int SubmissionRound { get; private set; }

        /// <summary>
        /// Nguyen nhan du an dang o Nhap sau khi bi rut ve (VeNhapBoi: admin_rejected / owner_withdrew / approval_expired /
        /// escrow_rejected); ly do chu nam o StatusReason. Xoa khi publish lai. null = Nhap binh thuong.
        /// </summary>
        public string? ReturnedBy { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        /// <summary>Luc vao hang cho duyet — moc tinh 72 gio tu huy.</summary>
        public DateTimeOffset? SubmittedForApprovalAt { get; private set; }

        public DateTimeOffset? PublishedAt { get; private set; }

        public DateTimeOffset? ClosedAt { get; private set; }

        /// <summary>Nguoi thue da bam "Ket thuc som" (dong thu bai ngay, sang cham). null = chua.</summary>
        public DateTimeOffset? FinishRequestedAt { get; private set; }

        /// <summary>Luc dong thu bai, bat dau cham (project.collection_finished).</summary>
        public DateTimeOffset? GradingStartedAt { get; private set; }

        // =====================================================================
        // TAO VA CAU HINH — chi khi con Nhap
        // =====================================================================

        public static LabelingProject Tao(
            Guid ownerId,
            string name,
            string? description,
            string modality,
            ProjectVisibility visibility,
            DateTimeOffset luc,
            QuyDinhDuAn quyDinh)
        {
            if (ownerId == Guid.Empty)
            {
                throw new InvalidValueException("owner_rong", "Thiếu chủ sở hữu.");
            }

            if (!Modalities.HopLe(modality))
            {
                throw new InvalidValueException(
                    "loai_du_lieu_khong_hop_le",
                    "Loại dữ liệu phải là một trong: " + string.Join(", ", Modalities.TatCa) + ".");
            }

            LabelingProject duAn = new LabelingProject();

            duAn.Id = Guid.CreateVersion7();
            duAn.OwnerId = ownerId;
            duAn.Modality = modality;
            duAn.Status = ProjectStatus.Draft;
            duAn.CreatedAt = luc;
            duAn.GanThongTin(name, description, visibility, luc, quyDinh);

            // Mac dinh hop ly de nguoi thue khong phai dien het moi thu.
            duAn.AllowProfessional = true;
            duAn.EntranceQuestionCount = quyDinh.SoCauTestMacDinh;
            duAn.EntrancePassPercent = quyDinh.NguongDauMacDinh;
            duAn.ChotThongSoCham(quyDinh.ThongSoChamHienHanh, luc);

            return duAn;
        }

        public void CapNhatThongTin(string name, string? description, ProjectVisibility visibility, DateTimeOffset luc, QuyDinhDuAn quyDinh)
        {
            ChiKhiNhap("sửa thông tin");
            GanThongTin(name, description, visibility, luc, quyDinh);
        }

        public void DatLabelSchema(LabelSchema schema, DateTimeOffset luc)
        {
            if (schema == null)
            {
                throw new ArgumentNullException(nameof(schema));
            }

            ChiKhiNhap("đổi tập nhãn");

            // Tap nhan cho anh khong dung duoc cho du an am thanh.
            if (schema.Modality != Modality)
            {
                throw new InvalidValueException(
                    "loai_du_lieu_khong_khop",
                    "Tập nhãn dành cho dữ liệu " + schema.Modality + ", dự án là dữ liệu " + Modality + ".");
            }

            LabelSchema = schema;
            UpdatedAt = luc;
        }

        /// <summary>
        /// Tien theo CA DU AN (docs 3.18): thuong moi nguoi dat, so suat, han chot.
        /// Ky quy = so suat x (thuong + phi) (+ ngan sach cong link) — tinh tu dong, khong nhap tay.
        /// Nguong dat t va lap suat trong KHONG con do nguoi thue chon (kien truc 3.70): setting chung, chot luc dang du an.
        /// </summary>
        public void DatCauHinhGia(
            long rewardVnd,
            int slots,
            DateTimeOffset deadline,
            DateTimeOffset luc,
            QuyDinhDuAn quyDinh)
        {
            ChiKhiNhap("đổi cấu hình giá");

            if (rewardVnd <= 0)
            {
                throw new InvalidValueException("thuong_khong_hop_le", "Tiền thưởng phải lớn hơn 0.");
            }

            if (rewardVnd < quyDinh.ThuongToiThieu)
            {
                throw new InvalidValueException(
                    "thuong_duoi_toi_thieu",
                    "Tiền thưởng tối thiểu của nền tảng là " + quyDinh.ThuongToiThieu + "đ cho mỗi người làm đạt.");
            }

            if (slots < quyDinh.SoSuatToiThieu || slots > quyDinh.SoSuatToiDa)
            {
                throw new InvalidValueException(
                    "so_suat_khong_hop_le",
                    "Số suất thưởng phải từ " + quyDinh.SoSuatToiThieu + " đến " + quyDinh.SoSuatToiDa + " người.");
            }

            if (deadline <= luc)
            {
                throw new InvalidValueException("deadline_da_qua", "Hạn chót phải ở tương lai.");
            }

            if (HanChotQuaXa(deadline, luc, quyDinh))
            {
                throw new InvalidValueException(
                    "han_chot_qua_xa",
                    "Hạn chót tối đa " + quyDinh.HanChotToiDaNgay + " ngày kể từ hôm nay.");
            }

            RewardVnd = rewardVnd;
            Slots = slots;
            Deadline = deadline;
            UpdatedAt = luc;
        }

        /// <param name="gateUnitPriceVnd">Gia moi nhan khach vuot link gan (chi khi bat cong link).</param>
        /// <param name="gateBudgetVnd">Ngan sach rieng cua cong link (chi khi bat cong link).</param>
        public void DatKenhPhanPhoi(
            bool professional, bool linkGateway, bool collaborative, long? gateUnitPriceVnd, long? gateBudgetVnd, DateTimeOffset luc)
        {
            ChiKhiNhap("đổi kênh phân phối");

            if (!professional && !linkGateway && !collaborative)
            {
                throw new InvalidValueException("khong_co_kenh", "Phải chọn ít nhất một kênh phân phối.");
            }

            long gia = gateUnitPriceVnd ?? 0;
            long nganSach = gateBudgetVnd ?? 0;
            if (gia < 0 || nganSach < 0)
            {
                throw new InvalidValueException("gia_cong_link_khong_hop_le", "Giá và ngân sách cổng link không được âm.");
            }

            if (linkGateway && nganSach > 0 && gia > 0 && nganSach < gia)
            {
                throw new InvalidValueException("ngan_sach_cong_link_qua_nho", "Ngân sách cổng link phải đủ ít nhất một nhãn.");
            }

            AllowProfessional = professional;
            AllowLinkGateway = linkGateway;
            AllowCollaborative = collaborative;
            GateUnitPriceVnd = linkGateway ? gia : 0;
            GateBudgetVnd = linkGateway ? nganSach : 0;
            UpdatedAt = luc;
        }

        /// <summary>
        /// Don gia nhan khach vang lai do ADMIN dat (setting gate.unit_price_vnd), nguoi thue khong co quyen sua. Goi luc
        /// nguoi thue bat kenh cong link va chot lai luc publish (nhu phi nen tang): du an dang chay giu muc da chot.
        /// </summary>
        public void GhimGiaCongLink(long giaVnd, DateTimeOffset luc)
        {
            ChiKhiNhap("chốt đơn giá cổng link");

            if (!AllowLinkGateway)
            {
                return;
            }

            if (giaVnd <= 0)
            {
                throw new InvalidValueException("gia_cong_link_khong_hop_le", "Đơn giá cổng link (do admin đặt) phải lớn hơn 0.");
            }

            GateUnitPriceVnd = giaVnd;
            UpdatedAt = luc;
        }

        /// <summary>
        /// Xoa HAN duoc: du an CHUA TUNG co tien — con Nhap, hoac da huy ma chua tung ky quy / publish. Khong co so cai,
        /// bai lam, nhan nao cua ben khac de mat.
        /// </summary>
        public bool XoaHanDuoc()
        {
            return Status == ProjectStatus.Draft || (Status == ProjectStatus.Cancelled && !WasEscrowed && PublishedAt == null);
        }

        /// <summary>
        /// "Xoa du an" cua nguoi thue voi du an DA KET THUC (Hoan thanh / Da huy sau khi publish): chi AN voi chu du an
        /// (kien truc 3.36). Du an da publish co ky quy, bai lam, nhan, hoa don va uy tin cua labeler — du lieu cua nhieu
        /// ben — nen dong du an giu nguyen. Du an chua ket thuc (cho ky quy / cho duyet / dang chay / tam dung / dang cham)
        /// thi chua xoa duoc: phai huy hoac ket thuc truoc. An roi bam lai: khong lam gi.
        /// </summary>
        public void AnVoiChu(DateTimeOffset luc)
        {
            Nem(ChanXoa());

            if (HiddenByOwnerAt.HasValue)
            {
                return;
            }

            HiddenByOwnerAt = luc;
            UpdatedAt = luc;
        }

        public void DatDieuKienThamGia(
            int? minLevel,
            int? minReputation,
            bool requireEntranceTest,
            int entranceQuestionCount,
            int entrancePassPercent,
            DateTimeOffset luc,
            QuyDinhDuAn quyDinh)
        {
            ChiKhiNhap("đổi điều kiện tham gia");

            if (minLevel.HasValue && minLevel.Value < 1)
            {
                throw new InvalidValueException("cap_do_khong_hop_le", "Cấp độ tối thiểu phải từ 1.");
            }

            if (minReputation.HasValue && (minReputation.Value < 0 || minReputation.Value > 100))
            {
                throw new InvalidValueException("uy_tin_khong_hop_le", "Điểm uy tín tối thiểu phải từ 0 đến 100.");
            }

            if (entranceQuestionCount < 1 || entranceQuestionCount > quyDinh.SoCauTestToiDa)
            {
                throw new InvalidValueException(
                    "so_cau_test_khong_hop_le",
                    "Số câu test phải từ 1 đến " + quyDinh.SoCauTestToiDa + ".");
            }

            if (entrancePassPercent < 1 || entrancePassPercent > 100)
            {
                throw new InvalidValueException("nguong_dau_khong_hop_le", "Ngưỡng đậu phải từ 1 đến 100%.");
            }

            MinLevel = minLevel;
            MinReputation = minReputation;
            RequireEntranceTest = requireEntranceTest;
            EntranceQuestionCount = entranceQuestionCount;
            EntrancePassPercent = entrancePassPercent;
            UpdatedAt = luc;
        }

        /// <summary>
        /// Cau hinh bao ve (muc 2.9, FP-01, FP-05) — chi khi Nhap: labeler da dong y / da ky theo dieu
        /// khoan cu khong duoc doi luat giua chung.
        /// </summary>
        public void DatBaoVe(
            bool sensitiveContent,
            string? contentWarning,
            bool ndaRequired,
            string? ndaText,
            bool requireVerifiedIdentity,
            DateTimeOffset luc)
        {
            ChiKhiNhap("đổi cấu hình bảo vệ");

            string? canhBao = string.IsNullOrWhiteSpace(contentWarning) ? null : contentWarning.Trim();
            if (sensitiveContent && canhBao == null)
            {
                throw new InvalidValueException("thieu_canh_bao", "Dự án nội dung nhạy cảm phải có lời cảnh báo cho labeler.");
            }

            if (canhBao != null && canhBao.Length > CotDb.CanhBaoNoiDung)
            {
                throw new InvalidValueException("canh_bao_qua_dai", "Lời cảnh báo tối đa " + CotDb.CanhBaoNoiDung + " ký tự.");
            }

            string? nda = string.IsNullOrWhiteSpace(ndaText) ? null : ndaText.Trim();
            if (ndaRequired && nda == null)
            {
                throw new InvalidValueException("thieu_van_ban_nda", "Bật NDA thì phải có văn bản thoả thuận.");
            }

            if (nda != null && nda.Length > CotDb.VanBanNda)
            {
                throw new InvalidValueException("nda_qua_dai", "Văn bản NDA tối đa " + CotDb.VanBanNda + " ký tự.");
            }

            if (!string.Equals(nda, NdaText, StringComparison.Ordinal))
            {
                NdaVersion++;
            }

            SensitiveContent = sensitiveContent;
            ContentWarning = sensitiveContent ? canhBao : null;
            NdaRequired = ndaRequired;
            NdaText = nda;
            RequireVerifiedIdentity = requireVerifiedIdentity;
            UpdatedAt = luc;
        }

        /// <summary>Can dong y CA NHAN truoc khi vao (canh bao noi dung / NDA) — chu du an khong dong y thay duoc.</summary>
        public bool CanDongYCaNhan()
        {
            return SensitiveContent || NdaRequired;
        }

        /// <summary>
        /// Dieu kien bao ve cho MOT labeler: null = du. Thu tu: xac minh danh tinh → du tuoi → dong y.
        /// </summary>
        public string? LyDoKhongDuDieuKienBaoVe(bool daXacMinhDanhTinh, bool duTuoi, bool daDongYDieuKhoan)
        {
            if ((RequireVerifiedIdentity || SensitiveContent) && !daXacMinhDanhTinh)
            {
                return "can_xac_minh_danh_tinh";
            }

            if (SensitiveContent && !duTuoi)
            {
                return "chua_du_tuoi";
            }

            if (CanDongYCaNhan() && !daDongYDieuKhoan)
            {
                return "can_dong_y_dieu_khoan";
            }

            return null;
        }

        public static string GiaiThichBaoVe(string lyDo)
        {
            switch (lyDo)
            {
                case "can_xac_minh_danh_tinh":
                    return "Dự án chỉ nhận labeler đã xác minh danh tính (gửi ảnh giấy tờ ở mục Xác minh danh tính).";
                case "chua_du_tuoi":
                    return "Dự án có nội dung nhạy cảm, chỉ nhận người đã xác minh đủ tuổi.";
                case "can_dong_y_dieu_khoan":
                    return "Bạn cần đọc và đồng ý cảnh báo nội dung / ký NDA của dự án trước.";
                default:
                    return "Không đủ điều kiện bảo vệ của dự án.";
            }
        }

        /// <summary>Linh vuc / ngon ngu cua du an (FL-02). Doi duoc moi luc chua ket thuc — chi anh huong goi y.</summary>
        public void DatNhan(IReadOnlyList<string>? linhVuc, IReadOnlyList<string>? ngonNgu, DateTimeOffset luc)
        {
            Nem(ChanDoiNhan());

            _domains = ChuanHoaNhan(linhVuc, "Lĩnh vực");
            _languages = ChuanHoaNhan(ngonNgu, "Ngôn ngữ");
            UpdatedAt = luc;
        }

        private static List<string> ChuanHoaNhan(IReadOnlyList<string>? ds, string ten)
        {
            List<string> kq = new List<string>();
            HashSet<string> daCo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ds == null)
            {
                return kq;
            }

            foreach (string? muc in ds)
            {
                string v = (muc ?? string.Empty).Trim();
                if (v.Length == 0 || v.Length > 50)
                {
                    throw new InvalidValueException("nhan_khong_hop_le", ten + ": mỗi mục từ 1 đến 50 ký tự.");
                }

                if (daCo.Add(v))
                {
                    kq.Add(v);
                }
            }

            if (kq.Count > 10)
            {
                throw new InvalidValueException("nhan_khong_hop_le", ten + ": tối đa 10 mục.");
            }

            return kq;
        }

        /// <summary>Bat / tat dong y xoa file sau khi dong. Da xoa roi thi khong doi duoc nua.</summary>
        public void DatXoaFileSauKhiDong(bool dongY, DateTimeOffset luc)
        {
            Nem(ChanDatXoaFile());

            DeleteFilesAfterClose = dongY;
            UpdatedAt = luc;
        }

        /// <summary>Den han xoa file: da dong, nguoi thue dong y, qua han giu, chua xoa.</summary>
        public bool DenHanXoaFile(TimeSpan hanGiu, DateTimeOffset luc)
        {
            return DaKetThuc() && DeleteFilesAfterClose && !FilesPurgedAt.HasValue
                && ClosedAt.HasValue && hanGiu > TimeSpan.Zero && luc - ClosedAt.Value >= hanGiu;
        }

        public void DanhDauDaXoaFile(DateTimeOffset luc)
        {
            FilesPurgedAt = luc;
        }

        /// <summary>Nap dataset chi khi Nhap: ky quy tinh theo so mau luc publish.</summary>
        public void KiemTraCoTheNapDuLieu()
        {
            ChiKhiNhap("nạp thêm dữ liệu");
        }

        /// <summary>
        /// Cau hoi vang CHI sua duoc khi Nhap: moi bai lam deu cham theo cung bo cau vang — doi giua
        /// chung thi nguoi lam truoc va nguoi lam sau bi cham theo hai luat khac nhau.
        /// </summary>
        public void KiemTraCoTheSuaCauHoiVang()
        {
            Nem(ChanSuaCauHoiVang());
        }

        // =====================================================================
        // VONG DOI
        // =====================================================================

        /// <summary>
        /// Phi nen tang tinh tren mot khoan tien (thuong moi nguoi dat, hoac gia moi nhan cong link), so
        /// nguyen dong, lam tron XUONG (VD-M-07). Vd thuong 200.000d, phi 30% → 60.000d.
        /// </summary>
        public static long TinhPhiVnd(long soTienVnd, int phanTramPhi)
        {
            return checked(soTienVnd * phanTramPhi) / 100;
        }

        /// <summary>
        /// Tien ky quy (dac ta 2.11, ban du an lam trung tam):
        ///     so suat x (thuong + phi moi nguoi) + ngan sach cong link (neu bat)
        /// Vd 5 suat x (200.000 + 60.000) = 1.300.000d. Suat khong ai dat → hoan khi du an ket thuc.
        /// Dung checked: tran so la NEM LOI, khong am tham quay vong thanh so am.
        /// </summary>
        public long ChiPhiUocTinhVnd(int phanTramPhi)
        {
            long moiNguoi = checked(RewardVnd + TinhPhiVnd(RewardVnd, phanTramPhi));
            long congLink = AllowLinkGateway ? GateBudgetVnd : 0;
            return checked(Slots * moiNguoi + congLink);
        }

        /// <summary>
        /// Danh sach nhung gi con thieu de publish. Rong = san sang. Frontend hien thanh checklist.
        /// </summary>
        /// <param name="soCauThat">So mau KHONG phai cau vang (moi labeler lam het).</param>
        /// <param name="coDuLieuDangXuLy">Con lo du lieu dang xu ly — chua biet het so cau.</param>
        /// <param name="congCuChoCongLink">Loai cong cu khach vang lai lam duoc (gate.allowed_tools); null = khong kiem.</param>
        /// <summary>Cau tieng Viet ngan cho tung ma thieu (nguoi dung doc, khong lo ma).</summary>
        public static string MoTaConThieu(IReadOnlyList<string> thieu)
        {
            List<string> cau = new List<string>();
            foreach (string ma in thieu)
            {
                string? moTa;
                if (!MoTaThieu.TryGetValue(ma, out moTa))
                {
                    moTa = "còn bước cấu hình chưa xong";
                }

                if (!cau.Contains(moTa))
                {
                    cau.Add(moTa);
                }
            }

            return string.Join("; ", cau);
        }

        private static readonly Dictionary<string, string> MoTaThieu = new Dictionary<string, string>
        {
            { "chua_co_tap_nhan", "chưa có tập nhãn" },
            { "chua_co_cau_hoi", "còn công cụ chưa có câu hỏi" },
            { "chua_cau_hinh_gia", "chưa đặt tiền thưởng, số suất hoặc hạn chót" },
            { "chua_co_du_lieu", "chưa có dữ liệu" },
            { "du_lieu_dang_xu_ly", "dữ liệu đang được xử lý" },
            { "deadline_da_qua", "hạn chót đã qua" },
            { "han_chot_qua_xa", "hạn chót xa hơn mức cho phép" },
            { "thieu_cau_hoi_vang_cho_test", "thiếu câu hỏi vàng cho bài test đầu vào" },
            { "thuong_duoi_toi_thieu", "tiền thưởng mỗi suất dưới mức tối thiểu" },
            { "so_suat_khong_hop_le", "số suất nằm ngoài giới hạn" },
            { "qua_nhieu_cau", "quá nhiều câu hỏi trong một bài" },
            { "chua_cau_hinh_cong_link", "cổng link chưa có đơn giá hoặc ngân sách" },
            { "cong_cu_khong_hop_cong_link", "có công cụ không dùng được trên cổng link" },
            { "thieu_cau_vang_cong_link", "cổng link cần câu hỏi vàng để kiểm tra chất lượng" },
        };

        public IReadOnlyList<string> NhungGiConThieu(
            int soCauThat, int soCauVangChoTest, bool coDuLieuDangXuLy, QuyDinhDuAn quyDinh,
            IReadOnlyCollection<string>? congCuChoCongLink, DateTimeOffset luc)
        {
            if (quyDinh == null)
            {
                throw new ArgumentNullException(nameof(quyDinh));
            }

            List<string> thieu = new List<string>();

            if (congCuChoCongLink != null && CongCuKhongHopCongLink(congCuChoCongLink).Count > 0)
            {
                thieu.Add("cong_cu_khong_hop_cong_link");
            }

            if (AllowLinkGateway && (GateUnitPriceVnd <= 0 || GateBudgetVnd <= 0))
            {
                thieu.Add("chua_cau_hinh_cong_link");
            }

            if (coDuLieuDangXuLy)
            {
                thieu.Add("du_lieu_dang_xu_ly");
            }

            if (LabelSchema == null)
            {
                thieu.Add("chua_co_tap_nhan");
            }
            else if (LabelSchema.CongCuThieuCauHoi().Count > 0)
            {
                // Moi cong cu phai co cau hoi rieng (kien truc 3.35) — khong co huong dan Markdown hay cau hoi chung,
                // cong cu thieu cau hoi thi labeler khong biet dung no de lam gi.
                thieu.Add("chua_co_cau_hoi");
            }

            if (RewardVnd <= 0 || Slots < 1 || Deadline == null)
            {
                thieu.Add("chua_cau_hinh_gia");
            }
            else
            {
                if (Deadline.Value <= luc)
                {
                    thieu.Add("deadline_da_qua");
                }

                // Han dat luc nhap da kiem, nhung publish co the muon hon nhieu ngay → kiem lai tu luc publish.
                if (HanChotQuaXa(Deadline.Value, luc, quyDinh))
                {
                    thieu.Add("han_chot_qua_xa");
                }

                // Admin doi gioi han sau khi nguoi thue cau hinh → chan publish, nguoi thue sua lai.
                if (RewardVnd < quyDinh.ThuongToiThieu)
                {
                    thieu.Add("thuong_duoi_toi_thieu");
                }

                if (Slots < quyDinh.SoSuatToiThieu || Slots > quyDinh.SoSuatToiDa)
                {
                    thieu.Add("so_suat_khong_hop_le");
                }
            }

            if (soCauThat <= 0)
            {
                thieu.Add("chua_co_du_lieu");
            }
            else if (soCauThat > quyDinh.SoCauToiDa)
            {
                thieu.Add("qua_nhieu_cau");
            }

            if (RequireEntranceTest && soCauVangChoTest < EntranceQuestionCount)
            {
                thieu.Add("thieu_cau_hoi_vang_cho_test");
            }

            return thieu;
        }

        /// <summary>
        /// Canh bao KHONG chan publish:
        ///   - tap nhan co cau tra loi mo (freeText) → "cham_cau_tra_loi_mo_lau": khi du an ket thuc, quality-svc cho
        ///     ml-svc phan tich nghia tung cau roi moi cham (kien truc 3.19), tien cong cua labeler co muon hon;
        /// Thieu cau vang kiem tra KHONG con canh bao (10/2026): cau vang la tuy chon, nguoi thue khong can bi nhac.
        /// (C23: bo canh bao "video_khong_xu_ly_duoc" — khong con buoc chuan bi video.)
        /// </summary>
        public static IReadOnlyList<string> CanhBao(LabelSchema? tapNhan)
        {
            List<string> ds = new List<string>();
            if (tapNhan != null && tapNhan.Tools.Any(t => t.Kind == ToolKinds.FreeText))
            {
                ds.Add("cham_cau_tra_loi_mo_lau");
            }

            return ds;
        }

        /// <summary>
        /// Cong cu cua tap nhan ma khach vang lai KHONG lam duoc o trang vuot link (chi khi bat cong link). Khach
        /// chi co vai giay, khong co huong dan dai, khong co uy tin: ve da giac / mat na / chuoi khung, chep loi dai...
        /// thi gan nhu chac chan sai — bat cong link cho cac cong cu do chi dot ngan sach. Tra ten cong cu.
        /// </summary>
        public IReadOnlyList<string> CongCuKhongHopCongLink(IReadOnlyCollection<string> choPhep)
        {
            List<string> ra = new List<string>();
            if (!AllowLinkGateway || LabelSchema == null || choPhep == null)
            {
                return ra;
            }

            foreach (ToolDefinition t in LabelSchema.Tools)
            {
                if (!choPhep.Contains(t.Kind))
                {
                    ra.Add(t.Name);
                }
            }

            return ra;
        }

        /// <summary>
        /// Nguoi thue bam publish: Nhap → Cho ky quy. Service phat project.publish_requested cho ledger
        /// (saga buoc 1). Chot phi nen tang va so cau that.
        /// </summary>
        public void YeuCauPublish(
            int soCauThat, int soCauVangChoTest, int phanTramPhi, bool coDuLieuDangXuLy, QuyDinhDuAn quyDinh,
            IReadOnlyCollection<string>? congCuChoCongLink, DateTimeOffset luc)
        {
            ChiKhiNhap("publish");

            if (phanTramPhi < 0 || phanTramPhi > 100)
            {
                throw new InvalidValueException("phi_khong_hop_le", "Phí nền tảng phải từ 0 đến 100%.");
            }

            IReadOnlyList<string> thieu = NhungGiConThieu(soCauThat, soCauVangChoTest, coDuLieuDangXuLy, quyDinh, congCuChoCongLink, luc);
            if (thieu.Count > 0)
            {
                throw new RuleViolationException(
                    "chua_san_sang_publish",
                    "Chưa đăng được: " + MoTaConThieu(thieu) + ".");
            }

            PlatformFeePercent = phanTramPhi;
            QuestionCount = soCauThat;

            // CHOT cach cham theo setting chung luc nay (cung moc voi phi nen tang): tu day du an giu luat nay, admin doi setting
            // sau do chi anh huong du an dang sau. Chon moc dang (khong phai luc duyet): luc duyet nguoi thue da ky quy xong,
            // con luc dang thi chua ai nop bai nen chot o day khong doi luat cua ai; sua roi dang lai (ve Nhap) thi chot lai.
            ChotThongSoCham(quyDinh.ThongSoChamHienHanh, luc);

            // Moi lan publish la mot lan gui duyet moi; ly do tu choi / nguyen nhan ve Nhap lan truoc het hieu luc.
            SubmissionRound++;
            ReturnedBy = null;
            DoiTrangThai(ProjectStatus.PendingEscrow, null, luc);
        }

        /// <summary>Ledger da giu tien (escrow.reserved): Cho ky quy → Cho duyet.</summary>
        public void XacNhanDaKyQuy(DateTimeOffset luc)
        {
            ChiKhi(ProjectStatus.PendingEscrow, "xác nhận ký quỹ");

            WasEscrowed = true;
            SubmittedForApprovalAt = luc;
            DoiTrangThai(ProjectStatus.PendingApproval, null, luc);
        }

        /// <summary>Ledger tu choi (escrow.rejected): ve Nhap kem ly do de nguoi thue sua.</summary>
        public void KyQuyBiTuChoi(string lyDo, DateTimeOffset luc)
        {
            ChiKhi(ProjectStatus.PendingEscrow, "từ chối ký quỹ");
            ReturnedBy = VeNhapBoi.KyQuyBiTuChoi;
            DoiTrangThai(ProjectStatus.Draft, lyDo, luc);
        }

        /// <summary>Admin duyet (FM-02): Cho duyet → Dang chay.</summary>
        public void Duyet(DateTimeOffset luc)
        {
            ChiKhi(ProjectStatus.PendingApproval, "duyệt");

            if (Deadline.HasValue && Deadline.Value <= luc)
            {
                throw new RuleViolationException(
                    "deadline_da_qua",
                    "Hạn chót đã qua trong lúc chờ duyệt — nên từ chối để hoàn ký quỹ.");
            }

            PublishedAt = luc;
            DoiTrangThai(ProjectStatus.Running, null, luc);
        }

        /// <summary>
        /// Admin tu choi: Cho duyet → NHAP kem ly do (C15) — nguoi thue sua roi gui duyet lai, khong phai tao du an moi.
        /// Service phat project.returned_to_draft (khong phai project.cancelled) de ledger tra ky quy cua lan gui nay.
        /// </summary>
        public void TuChoiDuyet(string lyDo, DateTimeOffset luc)
        {
            ChiKhi(ProjectStatus.PendingApproval, "từ chối duyệt");
            if (string.IsNullOrWhiteSpace(lyDo))
            {
                throw new InvalidValueException("thieu_ly_do", "Phải ghi lý do từ chối để người thuê biết cần sửa gì (dự án sẽ về Nháp để họ sửa).");
            }

            VeNhap(VeNhapBoi.AdminTuChoi, lyDo.Trim(), luc);
        }

        /// <summary>
        /// Nguoi thue bam "Huy gui duyet" (C16): Cho ky quy / Cho duyet → NHAP, sua xong publish lai. Khong dong du an
        /// ("Huy du an" van la mot viec khac, chi o Nhap). Cho ky quy cung rut duoc: ledger xu ly dung o moi thu tu toi
        /// (kien truc 3.71), event escrow.reserved cua lan nay toi sau thi bi bo qua.
        /// </summary>
        public void RutGuiDuyet(DateTimeOffset luc)
        {
            Nem(ChanRutGuiDuyet());
            VeNhap(VeNhapBoi.NguoiThueRut, null, luc);
        }

        public RuleViolationException? ChanRutGuiDuyet()
        {
            if (Status == ProjectStatus.PendingEscrow || Status == ProjectStatus.PendingApproval)
            {
                return null;
            }

            return KhongTheKhi("huỷ gửi duyệt");
        }

        private void VeNhap(string boi, string? lyDo, DateTimeOffset luc)
        {
            WasEscrowed = false;
            SubmittedForApprovalAt = null;
            ReturnedBy = boi;
            DoiTrangThai(ProjectStatus.Draft, lyDo, luc);
        }

        /// <summary>Qua han cho duyet chua? Worker nen dung de tim du an can tu huy.</summary>
        public bool DaQuaHanChoDuyet(TimeSpan hanChoDuyet, DateTimeOffset luc)
        {
            return Status == ProjectStatus.PendingApproval
                   && SubmittedForApprovalAt.HasValue
                   && luc - SubmittedForApprovalAt.Value >= hanChoDuyet;
        }

        /// <summary>Compensation cua saga: khong ai duyet trong han → ve Nhap + hoan ky quy (nguoi thue sua roi gui lai duoc).</summary>
        public void HuyDoQuaHanChoDuyet(TimeSpan hanChoDuyet, DateTimeOffset luc)
        {
            if (!DaQuaHanChoDuyet(hanChoDuyet, luc))
            {
                throw new RuleViolationException(
                    "chua_qua_han",
                    "Dự án chưa quá hạn chờ duyệt.");
            }

            VeNhap(VeNhapBoi.QuaHanChoDuyet, "Quá hạn chờ duyệt — đã về Nháp và hoàn ký quỹ.", luc);
        }

        public void TamDung(DateTimeOffset luc)
        {
            Nem(ChanTamDung());
            DoiTrangThai(ProjectStatus.Paused, null, luc);
        }

        public void TiepTuc(DateTimeOffset luc)
        {
            Nem(ChanTiepTuc(luc));
            DoiTrangThai(ProjectStatus.Running, null, luc);
        }

        /// <summary>
        /// Nguoi thue bam "Ket thuc som" (Dang chay / Tam dung): dong thu bai NGAY, bai dang lam
        /// do bi huy, roi cham voi so bai da nop. Bam lai khi da yeu cau → 409.
        /// </summary>
        public void YeuCauKetThucSom(DateTimeOffset luc)
        {
            Nem(ChanKetThucSom());

            FinishRequestedAt = luc;
            UpdatedAt = luc;
        }

        /// <summary>
        /// Dong thu bai (het han / ket thuc som — ThuBaiService, cung transaction):
        /// Dang chay / Tam dung → Dang cham. Event den lai (da cham / da xong) → false, khong lam gi.
        /// </summary>
        public bool BatDauCham(DateTimeOffset luc)
        {
            if (Status == ProjectStatus.Grading || DaKetThuc())
            {
                return false;
            }

            if (Status != ProjectStatus.Running && Status != ProjectStatus.Paused)
            {
                throw KhongTheKhi("bắt đầu chấm");
            }

            GradingStartedAt = luc;
            DoiTrangThai(ProjectStatus.Grading, null, luc);
            return true;
        }

        /// <summary>
        /// Da cham xong, chot ngay (CollectionRound.ChotSauCham trong ThuBaiService): Dang cham → Hoan thanh.
        /// Event den lai → false.
        /// </summary>
        public bool HoanThanh(DateTimeOffset luc)
        {
            if (Status == ProjectStatus.Completed)
            {
                return false;
            }

            ChiKhi(ProjectStatus.Grading, "hoàn thành");
            ClosedAt = luc;
            DoiTrangThai(ProjectStatus.Completed, null, luc);
            return true;
        }

        /// <summary>
        /// Nguoi thue huy du an. Du an da chay phai TAM DUNG truoc va CHUA CO BAI NAO NOP (service dem
        /// attempts cung transaction) — co bai nop thi phai "ket thuc som" de cham, khong de ai lam khong cong.
        ///
        /// "Huy du an" (dong han) CHI o Nhap hoac Tam dung (va Dang chay phai tam dung truoc). Dang Cho ky quy / Cho duyet
        /// thi dung "Huy gui duyet" (RutGuiDuyet) — ve Nhap de sua, khong dong du an (C16).
        /// </summary>
        public void Huy(string? lyDo, DateTimeOffset luc)
        {
            Nem(ChanHuy());

            ClosedAt = luc;
            DoiTrangThai(ProjectStatus.Cancelled, lyDo, luc);
        }

        // =====================================================================
        // THAM GIA
        // =====================================================================

        /// <summary>
        /// Labeler tu tham gia THANG (POST /join, khong qua loi moi). Chi du an cong khai
        /// khong can duyet, dang chay, co kenh chuyen nghiep.
        /// </summary>
        public void KiemTraChoTuThamGia()
        {
            KiemTraChoXinThamGia();

            if (Visibility == ProjectVisibility.Approval)
            {
                throw new RuleViolationException(
                    "can_xin_duyet",
                    "Dự án cần chủ dự án duyệt — hãy gửi đơn xin tham gia.");
            }
        }

        /// <summary>
        /// Labeler tu tim den du an: lam bai test dau vao, gui don xin tham gia, hoac join
        /// thang. Du an phai dang chay, khong rieng tu, co kenh chuyen nghiep.
        /// </summary>
        public void KiemTraChoXinThamGia()
        {
            Nem(ChanXinThamGia());
        }

        public RuleViolationException? ChanXinThamGia()
        {
            if (Status != ProjectStatus.Running)
            {
                return new RuleViolationException("du_an_khong_chay", "Dự án không ở trạng thái nhận người.");
            }

            if (Visibility == ProjectVisibility.Private)
            {
                return new RuleViolationException("du_an_rieng_tu", "Dự án riêng tư chỉ tham gia qua lời mời.");
            }

            return ChanKenhChuyenNghiep();
        }

        /// <summary>
        /// Vao bang MA MOI cua chu du an: duoc o moi trang thai chua ket thuc (moi truoc khi
        /// publish cung duoc, nhu moi truc tiep), bo qua che do hien thi va bai test — ma moi
        /// la loi moi cua chu du an.
        /// </summary>
        /// <summary>
        /// Chu du an them thanh vien / tao ma moi: chi khi du an DA DUOC ADMIN DUYET (PublishedAt) va chua ket
        /// thuc — truoc khi duyet du an con co the bi tu choi / sua, moi nguoi vao luc do la vo nghia.
        /// </summary>
        public void KiemTraChoThemThanhVien()
        {
            Nem(ChanThemThanhVien());
        }

        public void KiemTraChoVaoBangMaMoi()
        {
            if (DaKetThuc())
            {
                throw new RuleViolationException("du_an_da_ket_thuc", "Dự án đã kết thúc.");
            }

            KiemTraKenhChuyenNghiep();
        }

        /// <summary>
        /// Labeler nay du dieu kien cua du an khong — CUNG luat va CUNG ma loi voi luc
        /// mo bai (EligibilityPolicy), de nguoi khong du dieu kien bi chan ngay luc vao chu
        /// khong phai vao roi moi bi tu choi o moi lan nhan task. null = du dieu kien.
        /// </summary>
        public string? LyDoLabelerKhongDuDieuKien(HoSoNguoiDung hoSo)
        {
            if (hoSo == null)
            {
                throw new ArgumentNullException(nameof(hoSo));
            }

            if (hoSo.BiKhoa)
            {
                return "tai_khoan_bi_khoa";
            }

            if (!hoSo.LaLabeler)
            {
                return "khong_phai_labeler";
            }

            if (MinLevel.HasValue && hoSo.CapDo < MinLevel.Value)
            {
                return "chua_du_cap_do";
            }

            if (MinReputation.HasValue && (!hoSo.UyTin.HasValue || hoSo.UyTin.Value < MinReputation.Value))
            {
                return "chua_du_uy_tin";
            }

            return null;
        }

        /// <summary>Nhu LyDoLabelerKhongDuDieuKien nhung nem 409 kem ma va loi giai thich.</summary>
        public void KiemTraLabelerDuDieuKien(HoSoNguoiDung hoSo)
        {
            string? lyDo = LyDoLabelerKhongDuDieuKien(hoSo);
            if (lyDo != null)
            {
                throw new RuleViolationException(lyDo, GiaiThichKhongDuDieuKien(lyDo, hoSo));
            }
        }

        public string GiaiThichKhongDuDieuKien(string lyDo, HoSoNguoiDung hoSo)
        {
            if (hoSo == null)
            {
                throw new ArgumentNullException(nameof(hoSo));
            }

            switch (lyDo)
            {
                case "tai_khoan_bi_khoa":
                    return "Tài khoản đang bị khoá.";
                case "khong_phai_labeler":
                    return "Tài khoản không có vai trò labeler.";
                case "chua_du_cap_do":
                    return "Dự án yêu cầu cấp độ tối thiểu " + MinLevel + ", hiện tại là " + hoSo.CapDo + ".";
                case "chua_du_uy_tin":
                    return hoSo.UyTin.HasValue
                        ? "Dự án yêu cầu uy tín tối thiểu " + MinReputation + ", hiện tại là " + hoSo.UyTin.Value + "."
                        : "Dự án yêu cầu uy tín tối thiểu " + MinReputation + ", tài khoản chưa có điểm uy tín.";
                default:
                    return "Không đủ điều kiện tham gia dự án.";
            }
        }

        public bool DaKetThuc()
        {
            return Status == ProjectStatus.Completed || Status == ProjectStatus.Cancelled;
        }

        // =====================================================================
        // Ham phu tro
        // =====================================================================

        private void GanThongTin(string name, string? description, ProjectVisibility visibility, DateTimeOffset luc, QuyDinhDuAn quyDinh)
        {
            string ten = name == null ? string.Empty : name.Trim();
            if (ten.Length == 0 || ten.Length > quyDinh.DoDaiTenToiDa)
            {
                throw new InvalidValueException(
                    "ten_khong_hop_le",
                    "Tên dự án phải từ 1 đến " + quyDinh.DoDaiTenToiDa + " ký tự.");
            }

            string moTa = description == null ? string.Empty : description.Trim();
            if (moTa.Length > quyDinh.DoDaiMoTaToiDa)
            {
                throw new InvalidValueException(
                    "mo_ta_qua_dai",
                    "Mô tả tối đa " + quyDinh.DoDaiMoTaToiDa + " ký tự.");
            }

            Name = ten;
            Description = moTa;
            Visibility = visibility;
            UpdatedAt = luc;
        }

        private void ChiKhiNhap(string hanhDong)
        {
            Nem(ChanSuaCauHinh(hanhDong));
        }

        // =====================================================================
        // QUYEN THAO TAC: moi thao tac co MOT ham "Chan..." tra ve loi se nem (null = duoc lam). Lenh that goi
        // Nem(Chan...()); GET /projects/{id} tra cung ket qua do cho giao dien (khoi `can`) — giao dien KHONG chep
        // luat, nen co va lenh khong bao gio lech nhau. Tinh trong code, khong luu o dau.
        // =====================================================================

        /// <summary>Cau hinh chi sua khi Nhap: thong tin, tap nhan, gia, kenh, dieu kien, bao ve, nap du lieu, publish.</summary>
        public RuleViolationException? ChanSuaCauHinh(string hanhDong)
        {
            return ChanKhi(ProjectStatus.Draft, hanhDong);
        }

        public RuleViolationException? ChanSuaCauHoiVang()
        {
            RuleViolationException? trangThai = ChanKhi(ProjectStatus.Draft, "sửa câu hỏi vàng");
            if (trangThai != null)
            {
                return trangThai;
            }

            return LabelSchema == null
                ? new RuleViolationException("chua_co_tap_nhan", "Phải định nghĩa tập nhãn trước khi tạo câu hỏi vàng.")
                : null;
        }

        public RuleViolationException? ChanDoiNhan()
        {
            return DaKetThuc() ? KhongTheKhi("đổi nhãn chủ đề") : null;
        }

        public RuleViolationException? ChanDatXemTruoc()
        {
            return DaKetThuc()
                ? new RuleViolationException("du_an_da_ket_thuc", "Dự án đã kết thúc, không đổi xem trước được nữa.")
                : null;
        }

        public RuleViolationException? ChanDatXoaFile()
        {
            return FilesPurgedAt.HasValue ? new RuleViolationException("file_da_xoa", "File của dự án đã bị xoá.") : null;
        }

        public RuleViolationException? ChanTamDung()
        {
            return ChanKhi(ProjectStatus.Running, "tạm dừng");
        }

        public RuleViolationException? ChanTiepTuc(DateTimeOffset luc)
        {
            RuleViolationException? trangThai = ChanKhi(ProjectStatus.Paused, "tiếp tục");
            if (trangThai != null)
            {
                return trangThai;
            }

            return Deadline.HasValue && Deadline.Value <= luc
                ? new RuleViolationException("deadline_da_qua", "Hạn chót đã qua — hãy hoàn thành dự án thay vì chạy tiếp.")
                : null;
        }

        public RuleViolationException? ChanKetThucSom()
        {
            if (Status != ProjectStatus.Running && Status != ProjectStatus.Paused)
            {
                return KhongTheKhi("kết thúc sớm");
            }

            return FinishRequestedAt.HasValue
                ? new RuleViolationException("da_yeu_cau_ket_thuc", "Đã yêu cầu kết thúc, hệ thống đang đóng thu bài.")
                : null;
        }

        /// <summary>
        /// Luat trang thai cua huy. Dieu kien "chua co bai nop" (Tam dung) can dem trong database nen service xet them
        /// (ProjectService.HuyAsync / ChiTietAsync).
        /// </summary>
        public RuleViolationException? ChanHuy()
        {
            if (Status == ProjectStatus.Running)
            {
                return CanTamDungTruoc("huỷ");
            }

            if (Status == ProjectStatus.PendingEscrow || Status == ProjectStatus.PendingApproval)
            {
                return new RuleViolationException(
                    "dang_gui_duyet_dung_huy_gui_duyet",
                    "Dự án đang trong quá trình gửi duyệt — bấm “Huỷ gửi duyệt” để đưa về Nháp (tiền ký quỹ được hoàn) rồi sửa hoặc huỷ dự án.");
            }

            bool duocHuy = Status == ProjectStatus.Draft || Status == ProjectStatus.Paused;
            return duocHuy ? null : KhongTheKhi("huỷ");
        }

        /// <summary>Xoa han (Nhap / huy truoc khi publish) hoac an voi chu (da ket thuc). Con lai: chua xoa duoc.</summary>
        public RuleViolationException? ChanXoa()
        {
            if (XoaHanDuoc() || DaKetThuc())
            {
                return null;
            }

            return new RuleViolationException(
                "khong_the_xoa_du_an",
                "Dự án chưa kết thúc — hãy huỷ gửi duyệt, huỷ hoặc kết thúc dự án trước khi xoá.");
        }

        public RuleViolationException? ChanThemThanhVien()
        {
            if (DaKetThuc())
            {
                return new RuleViolationException("du_an_da_ket_thuc", "Dự án đã kết thúc.");
            }

            return PublishedAt == null
                ? new RuleViolationException("du_an_chua_duoc_duyet", "Dự án chưa được admin duyệt — chưa thêm thành viên hay tạo mã mời được.")
                : null;
        }

        /// <summary>
        /// Chu du an CHAN mot labeler. Dang cham thi khong cho: ket qua cham da dung bai cua nguoi do de so da so voi moi
        /// bai khac, huy giua chung la phai cham lai ca du an. Cac trang thai con lai cho chan (kien truc 3.68).
        /// </summary>
        public RuleViolationException? ChanChanThanhVien()
        {
            if (Status == ProjectStatus.Grading)
            {
                return new RuleViolationException(
                    "dang_cham_khong_chan_duoc",
                    "Dự án đang chấm — chặn sau khi chấm xong (bài đã nộp sẽ được tính).");
            }

            return null;
        }

        public void KiemTraChoChanThanhVien()
        {
            Nem(ChanChanThanhVien());
        }

        /// <summary>
        /// Chan luc du an CHUA ket thuc (Dang chay / Tam dung) thi huy MOI bai cua nguoi bi chan, ke ca bai da nop.
        /// Hoan thanh / Da huy: chi chan, khong huy bai nao (ket qua va tien da tra giu nguyen). Dang cham: khong chan duoc.
        /// </summary>
        public bool ChanThiHuyBaiDaNop()
        {
            return !DaKetThuc() && Status != ProjectStatus.Grading;
        }

        private static void Nem(RuleViolationException? loi)
        {
            if (loi != null)
            {
                throw loi;
            }
        }

        private RuleViolationException? ChanKhi(ProjectStatus canCo, string hanhDong)
        {
            return Status != canCo ? KhongTheKhi(hanhDong) : null;
        }

        /// <summary>Han chot vuot tran project.max_duration_days tinh tu <paramref name="luc"/> (0 = khong gioi han).</summary>
        private static bool HanChotQuaXa(DateTimeOffset deadline, DateTimeOffset luc, QuyDinhDuAn quyDinh)
        {
            return quyDinh.HanChotToiDaNgay > 0 && deadline > luc.AddDays(quyDinh.HanChotToiDaNgay);
        }

        private void ChiKhi(ProjectStatus canCo, string hanhDong)
        {
            Nem(ChanKhi(canCo, hanhDong));
        }

        private void KiemTraKenhChuyenNghiep()
        {
            Nem(ChanKenhChuyenNghiep());
        }

        private RuleViolationException? ChanKenhChuyenNghiep()
        {
            return AllowProfessional
                ? null
                : new RuleViolationException("khong_mo_kenh_chuyen_nghiep", "Dự án không nhận labeler chuyên nghiệp.");
        }

        private static RuleViolationException CanTamDungTruoc(string hanhDong)
        {
            return new RuleViolationException(
                "can_tam_dung_truoc",
                "Hãy tạm dừng dự án trước khi " + hanhDong + ": ngừng nhận người làm và nộp bài mới.");
        }

        /// <summary>Ten trang thai cho thong bao loi (tieng Viet, khop nhan tren frontend).</summary>
        public static string TenTrangThai(ProjectStatus s)
        {
            switch (s)
            {
                case ProjectStatus.Draft:
                    return "Nháp";
                case ProjectStatus.PendingEscrow:
                    return "Chờ ký quỹ";
                case ProjectStatus.PendingApproval:
                    return "Chờ duyệt";
                case ProjectStatus.Running:
                    return "Đang chạy";
                case ProjectStatus.Paused:
                    return "Tạm dừng";
                case ProjectStatus.Grading:
                    return "Đang chấm";
                case ProjectStatus.Completed:
                    return "Hoàn thành";
                case ProjectStatus.Cancelled:
                    return "Đã huỷ";
                default:
                    return s.ToString();
            }
        }

        private RuleViolationException KhongTheKhi(string hanhDong)
        {
            return new RuleViolationException(
                "chuyen_trang_thai_khong_hop_le",
                "Không thể " + hanhDong + " khi dự án đang ở trạng thái “" + TenTrangThai(Status) + "”.");
        }

        private static void BatBuocCoLyDo(string lyDo)
        {
            if (string.IsNullOrWhiteSpace(lyDo))
            {
                throw new InvalidValueException("thieu_ly_do", "Phải ghi lý do.");
            }
        }

        private void DoiTrangThai(ProjectStatus moi, string? lyDo, DateTimeOffset luc)
        {
            Status = moi;
            StatusReason = lyDo;
            UpdatedAt = luc;
        }
    }
}
