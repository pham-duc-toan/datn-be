using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crowd.Labeling;

namespace Crowd.Seeding.Tests
{
    /// <summary>
    /// Kich ban seed phai DUNG LUAT NGHIEP VU — neu khong, seed se nem loi luc
    /// service khoi dong (domain tu chan), kho tim nguyen nhan hon nhieu. Test
    /// nay bat loi ngay khi ai do sua kich ban.
    /// </summary>
    public sealed class KichBanSeedTests
    {
        /// <summary>Phia cua cau tra loi tot hon trong mau cap.</summary>
        private static readonly string[] HaiPhia = new string[] { "a", "b" };

        private static readonly string[] TiengViet = new string[] { "vi" };

        private static readonly string[] TiengAnh = new string[] { "en" };

        [Fact]
        public void SeedIds_cung_ten_cung_id_khac_ten_khac_id()
        {
            Assert.Equal(SeedIds.Tu("project:p1"), SeedIds.Tu("project:p1"));
            Assert.NotEqual(SeedIds.Tu("project:p1"), SeedIds.Tu("project:p2"));
        }

        [Fact]
        public void Moi_id_trong_kich_ban_la_duy_nhat()
        {
            List<Guid> ids = new List<Guid>();
            ids.AddRange(KichBanSeed.Users.Select(u => u.Id));
            ids.AddRange(KichBanSeed.Deposits.Select(d => d.IntentId));

            foreach (SeedProject p in KichBanSeed.Projects)
            {
                ids.Add(p.Id);
                ids.AddRange(p.Samples.Select(s => s.Id));
                ids.AddRange(p.Gold.Select(g => g.Id));
                ids.AddRange(p.Attempts.Select(b => b.AttemptId));
            }

            Assert.Equal(ids.Count, ids.Distinct().Count());
        }

        [Fact]
        public void Ky_quy_bang_so_suat_nhan_thuong_cong_phi()
        {
            foreach (SeedProject p in KichBanSeed.Projects)
            {
                // Cung cong thuc LabelingProject.ChiPhiUocTinhVnd (khong co cong link).
                Assert.Equal(p.Slots * (p.RewardVnd + p.PlatformFeePerPassVnd), p.EscrowVnd);
                Assert.InRange(p.PassThresholdPercent, 60, 95);
            }
        }

        [Fact]
        public void Tien_nap_du_cho_moi_khoan_ky_quy()
        {
            foreach (SeedUser u in KichBanSeed.Users)
            {
                long nap = KichBanSeed.Deposits.Where(d => d.BusinessId == u.Id && d.DaThanhToan).Sum(d => d.AmountVnd);
                long kyQuy = KichBanSeed.Projects.Where(p => p.OwnerId == u.Id && p.DaKyQuy).Sum(p => p.EscrowVnd);
                Assert.True(nap >= kyQuy, u.Key + ": nap " + nap + " < ky quy " + kyQuy);
            }
        }

        [Fact]
        public void Du_an_can_test_co_du_cau_vang_cho_test()
        {
            foreach (SeedProject p in KichBanSeed.Projects.Where(x => x.RequireEntranceTest))
            {
                Assert.True(p.Gold.Count(g => g.ForEntranceTest) >= p.EntranceQuestionCount, p.Key);
            }
        }

        [Fact]
        public void Moi_cong_cu_cua_du_an_seed_deu_co_cau_hoi()
        {
            // Thieu cau hoi thi du an nhap seed khong publish duoc (chua_co_cau_hoi — kien truc 3.35).
            foreach (SeedProject p in KichBanSeed.Projects)
            {
                Assert.True(LabelSchema.Doc(p.LabelSchemaJson).CongCuThieuCauHoi().Count == 0, p.Key);
            }
        }

        [Fact]
        public void Han_chot_trong_gioi_han_mac_dinh_tinh_tu_luc_tao()
        {
            // project.max_duration_days mac dinh 30 (kien truc 3.38): domain kiem han chot tinh tu LUC TAO du an,
            // ma du an seed tao lui vai ngay — vuot thi project-svc nem loi ngay luc seed.
            const int HanToiDaNgay = 30;
            DateTimeOffset bayGio = DateTimeOffset.UtcNow;

            foreach (SeedProject p in KichBanSeed.Projects)
            {
                DateTimeOffset lucTao = bayGio - p.CreatedAgo;
                Assert.True(p.Deadline(bayGio) <= lucTao.AddDays(HanToiDaNgay), p.Key + ": han chot qua " + HanToiDaNgay + " ngay tu luc tao");
                Assert.True(p.Deadline(bayGio) > bayGio, p.Key + ": han chot da qua");
            }
        }

        [Fact]
        public void Moc_thoi_gian_vong_doi_dung_thu_tu()
        {
            DateTimeOffset bayGio = DateTimeOffset.UtcNow;

            foreach (SeedProject p in KichBanSeed.Projects)
            {
                DateTimeOffset lucTao = bayGio - p.CreatedAgo;

                Assert.Equal(p.DaKyQuy, p.EscrowedAgo.HasValue);
                Assert.Equal(p.DaChay, p.PublishedAgo.HasValue);

                if (p.DaKyQuy)
                {
                    Assert.True(p.LucKyQuy(bayGio) >= lucTao, p.Key + ": ky quy truoc khi tao");
                }

                if (p.DaChay)
                {
                    Assert.True(p.LucDuyet(bayGio) >= p.LucKyQuy(bayGio), p.Key + ": duyet truoc khi ky quy");
                }
                else
                {
                    Assert.Empty(p.Attempts);
                }

                if (p.Stage == SeedStage.Completed)
                {
                    Assert.NotNull(p.GradedAgo);
                    Assert.NotNull(p.CompletedAgo);
                    Assert.True(p.GradedAgo >= p.CompletedAgo, p.Key + ": hoan thanh truoc khi cham");
                    Assert.True(p.PublishedAgo >= p.GradedAgo, p.Key + ": cham truoc khi chay");
                }
            }
        }

        [Fact]
        public void Bai_lam_hop_le_voi_cau_hoi_va_thanh_vien()
        {
            DateTimeOffset bayGio = DateTimeOffset.UtcNow;

            foreach (SeedProject p in KichBanSeed.Projects)
            {
                HashSet<Guid> labeler = new HashSet<Guid>(p.Members.Where(m => m.Role == SeedMemberRole.Labeler).Select(m => m.UserId));
                int soVangKiemTra = p.Gold.Count(g => !g.ForEntranceTest);

                // Moi labeler toi da MOT bai mot du an; bai da nop khong vuot so suat.
                Assert.Equal(p.Attempts.Count, p.Attempts.Select(b => b.LabelerId).Distinct().Count());
                Assert.True(p.Attempts.Count(b => b.State == SeedAttemptState.Submitted) <= p.Slots, p.Key + ": vuot so suat");

                foreach (SeedAttempt b in p.Attempts)
                {
                    Assert.Equal(p.Id, b.ProjectId);
                    Assert.Contains(b.LabelerId, labeler);
                    Assert.True(bayGio - b.StartedAgo > p.LucDuyet(bayGio), p.Key + ": lam bai truoc khi du an chay");
                    Assert.InRange(b.GoldCorrect, 0, b.GoldTotal);
                    Assert.Equal(soVangKiemTra, b.GoldTotal);

                    foreach (SeedAnswer a in b.Answers)
                    {
                        Assert.Contains(p.Samples, s => s.Id == a.SampleId);
                        // Nhan kiem nhu API that: tap nhan + metadata mau.
                        LabelPayload nhan = SeedEvents.NhanCua(p, a);
                        Assert.Equal(p.Modality, nhan.TaskType);
                    }

                    if (b.State == SeedAttemptState.Submitted)
                    {
                        Assert.NotNull(b.SubmittedAgo);
                        Assert.True(b.SubmittedAgo <= b.StartedAgo, "nop truoc khi bat dau");
                    }
                    else
                    {
                        Assert.Null(b.SubmittedAgo);
                    }

                    // Ket qua cham chi co o du an Completed, va dung luat: dat = du nguong VA dung het cau vang.
                    Assert.Equal(p.Stage == SeedStage.Completed, b.Result != null);
                    if (b.Result != null)
                    {
                        bool dat = b.Result.AgreementPercent >= p.PassThresholdPercent && b.GoldCorrect == b.GoldTotal;
                        Assert.Equal(dat, b.Result.Passed);
                    }
                }
            }
        }

        [Fact]
        public void Du_lieu_that_doc_duoc_va_khong_trung_dau_van_tay_trong_mot_du_an()
        {
            foreach (SeedProject p in KichBanSeed.Projects)
            {
                foreach (SeedSample s in p.Samples.Where(x => Modalities.LaFile(x.Modality)))
                {
                    Assert.NotNull(s.DataFile);
                    Assert.NotNull(s.ContentType);
                    byte[] b = DuLieuThat.DocTep(s.DataFile!);

                    if (s.Modality == Modalities.Image)
                    {
                        // JPEG bat dau bang FF D8 FF; khoa MinIO mang duoi .jpg nhu anh nap tu ZIP.
                        Assert.Equal("image/jpeg", s.ContentType);
                        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, b.Take(3).ToArray());
                        Assert.EndsWith(".jpg", s.StorageKey, StringComparison.Ordinal);
                    }
                    else if (s.Modality == Modalities.Video)
                    {
                        // MP4: hop "ftyp" nam ngay sau 4 byte do dai.
                        Assert.Equal("video/mp4", s.ContentType);
                        Assert.Equal("ftyp", Encoding.ASCII.GetString(b, 4, 4));
                        Assert.EndsWith(".mp4", s.StorageKey, StringComparison.Ordinal);
                        Assert.True(s.Metadata.Fps > 0 && s.Metadata.Width > 0 && s.Metadata.Height > 0, p.Key + ": video thieu kich thuoc / fps");
                    }
                    else
                    {
                        Assert.Equal("audio/wav", s.ContentType);
                        Assert.Equal("RIFF", Encoding.ASCII.GetString(b, 0, 4));
                        Assert.Equal("WAVE", Encoding.ASCII.GetString(b, 8, 4));
                    }
                }

                // project-svc UNIQUE (project_id, sha256): hai mau trung dau van tay → loi luc
                // seed. Cung cong thuc voi ProjectSeeder.
                List<string> sha = p.Samples.Select(DauVanTay).ToList();
                Assert.Equal(sha.Count, sha.Distinct().Count());
            }
        }

        [Fact]
        public void Nhan_goc_cua_bo_du_lieu_nam_trong_tap_nhan_cua_du_an()
        {
            foreach (SeedProject p in KichBanSeed.Projects)
            {
                LabelSchema tapNhan = p.TapNhan();

                foreach (SeedSample s in p.Samples)
                {
                    if (s.Modality == Modalities.Image)
                    {
                        // Anh phan loai (P1, P2, P4): nhan goc phai la mot lop cua cong cu phan loai dau tien.
                        ToolDefinition dau = tapNhan.Tools[0];
                        if (dau.Kind == ToolKinds.Classification)
                        {
                            Assert.True(dau.CoLop(s.TrueLabel!), p.Key + ": lop '" + s.TrueLabel + "' khong co trong tap nhan");
                        }

                        Assert.True(s.Metadata.Width > 0 && s.Metadata.Height > 0, p.Key + ": thieu kich thuoc anh");
                    }

                    if (s.Modality == Modalities.Pair && tapNhan.Tools[0].Kind == ToolKinds.Pairwise)
                    {
                        Assert.Contains(s.TrueLabel, HaiPhia);
                        Assert.False(string.IsNullOrWhiteSpace(s.Question), p.Key + ": cap thieu yeu cau");
                    }
                }
            }

            // Danh muc du lieu that du cho kich ban va moi nhan deu la ma lop hop le (a-z, 0-9, _).
            Assert.Equal(41, DuLieuThat.RacThai.Count);
            Assert.Equal(9, DuLieuThat.LaDau.Count);
            Assert.Equal(12, DuLieuThat.ThuCung.Count);
            Assert.All(DuLieuThat.RacThai.Concat(DuLieuThat.LaDau).Concat(DuLieuThat.ThuCung), a => Assert.Matches("^[a-z][a-z0-9_]*$", a.Label));
            Assert.All(DuLieuThat.TieuDeBao.Concat(DuLieuThat.BinhLuan), v => Assert.False(string.IsNullOrWhiteSpace(v.Text)));
        }

        [Fact]
        public void Tap_nhan_mau_va_cau_vang_hop_le_theo_loai_du_lieu()
        {
            foreach (SeedProject p in KichBanSeed.Projects)
            {
                LabelSchema tapNhan = p.TapNhan();
                Assert.Equal(p.Modality, tapNhan.Modality);

                foreach (SeedSample s in p.Samples)
                {
                    Assert.Equal(p.Modality, s.Modality);

                    // File (anh, am thanh) co khoa thuoc du an; text / pair co noi dung.
                    if (Modalities.LaFile(s.Modality))
                    {
                        Assert.NotNull(s.StorageKey);
                        Assert.StartsWith(p.Id + "/", s.StorageKey, StringComparison.Ordinal);
                        Assert.Null(s.ContentJson);
                    }
                    else
                    {
                        Assert.Null(s.StorageKey);
                        Assert.NotNull(s.ContentJson);
                    }
                }

                // Dap an vang kiem nhu POST /gold-items that.
                foreach (SeedGold g in p.Gold)
                {
                    LabelPayload dapAn = LabelPayload.Tao(tapNhan, g.PayloadJson, p.Mau(g.SampleId).Metadata);
                    Assert.Equal(p.Modality, dapAn.TaskType);
                }
            }
        }

        [Fact]
        public void Am_thanh_cat_doan_dung_segmentSeconds()
        {
            SeedProject p6 = KichBanSeed.Project("p6");
            int? seg = p6.TapNhan().SegmentSeconds;
            Assert.NotNull(seg);

            foreach (SeedSample s in p6.Samples.Where(x => x.Metadata.SegmentStart.HasValue))
            {
                Assert.True(s.Metadata.SegmentEnd - s.Metadata.SegmentStart <= seg.Value);
                Assert.Equal(s.Metadata.SegmentEnd - s.Metadata.SegmentStart, s.Metadata.DurationSec);
                Assert.True(s.Metadata.SegmentEnd <= s.FileSeconds);
            }

            // Do dai trong danh muc khop file WAV that (16 kHz, mono, 16 bit: 32.000 byte / giay, header 44 byte).
            foreach (GhiAmThat g in DuLieuThat.GhiAm)
            {
                byte[] wav = DuLieuThat.DocTep(g.File);
                double giay = (wav.Length - 44) / 32000.0;
                Assert.InRange(giay, g.Seconds - 0.01, g.Seconds + 0.01);
            }
        }

        [Fact]
        public void The_ngon_ngu_khop_du_lieu_cap_tra_loi_giu_nguyen_ban_goc_tieng_Anh()
        {
            Dictionary<string, SeedProject> duAn = KichBanSeed.Projects.ToDictionary(p => p.Key);
            Assert.Equal(TiengAnh, duAn["p7"].Languages);
            Assert.Equal(TiengViet, duAn["p3"].Languages);
            Assert.Equal(TiengViet, duAn["p5"].Languages);
            Assert.Equal(TiengViet, duAn["p6"].Languages);
            Assert.Empty(duAn["p1"].Languages);

            foreach (CapThat cap in DuLieuThat.CapTraLoi)
            {
                Assert.StartsWith("Intel/orca_dpo_pairs", cap.Source, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void Lenh_nap_va_du_an_khong_co_truoc_tai_khoan()
        {
            // IdentitySeeder tao tai khoan luc now - 228 gio.
            TimeSpan tuoiTaiKhoan = TimeSpan.FromHours(228);
            Assert.All(KichBanSeed.Projects, p => Assert.True(p.CreatedAgo < tuoiTaiKhoan, p.Key));
            Assert.All(KichBanSeed.Deposits, d => Assert.True(d.CreatedAgo < tuoiTaiKhoan, d.IdempotencyKey));

            // Ky quy phai sau lan nap tien cua chinh chu du an.
            foreach (SeedProject p in KichBanSeed.Projects.Skip(14).Where(x => x.DaKyQuy))
            {
                Assert.Contains(KichBanSeed.Deposits, d => d.BusinessId == p.OwnerId && d.DaThanhToan && d.CreatedAgo > p.EscrowedAgo);
            }
        }

        [Fact]
        public void Kich_ban_co_du_sau_loai_du_lieu_va_du_cong_cu()
        {
            Assert.Equal(37, KichBanSeed.Projects.Count);

            string[] loai = new string[] { Modalities.Image, Modalities.Text, Modalities.Audio, Modalities.Video, Modalities.Pair, Modalities.List };
            foreach (string l in loai)
            {
                Assert.Contains(KichBanSeed.Projects, p => p.Modality == l && p.DaChay);
            }

            string[] congCu = new string[]
            {
                ToolKinds.Classification, ToolKinds.Bbox, ToolKinds.Polygon, ToolKinds.Span, ToolKinds.Transcription, ToolKinds.TemporalSegment,
                ToolKinds.Pairwise, ToolKinds.FreeText, ToolKinds.Number, ToolKinds.Keypoint, ToolKinds.Polyline, ToolKinds.Mask, ToolKinds.Track,
                ToolKinds.Ranking,
            };
            foreach (string c in congCu)
            {
                Assert.Contains(KichBanSeed.Projects, p => p.DaChay && p.TapNhan().Tools.Any(t => t.Kind == c));
            }
        }

        [Fact]
        public void Du_an_them_co_linh_vuc_va_moi_doan_nam_trong_file()
        {
            foreach (SeedProject p in KichBanSeed.Projects.Skip(14))
            {
                Assert.NotEmpty(p.Domains);
                Assert.NotEmpty(p.Samples);
                int? seg = p.TapNhan().SegmentSeconds;

                foreach (SeedSample s in p.Samples.Where(x => x.Modality == Modalities.Audio || x.Modality == Modalities.Video))
                {
                    Assert.True(s.Metadata.DurationSec > 0, p.Key + ": thieu thoi luong");
                    if (s.Modality == Modalities.Audio)
                    {
                        byte[] wav = DuLieuThat.DocTep(s.DataFile!);
                        double giay = (double)(wav.Length - 44) / BitConverter.ToInt32(wav, 28);
                        Assert.InRange(giay, s.FileSeconds - 0.05, s.FileSeconds + 0.05);
                    }

                    if (s.Metadata.SegmentStart.HasValue)
                    {
                        Assert.NotNull(seg);
                        Assert.True(s.Metadata.DurationSec <= seg.Value + 0.001, p.Key + ": doan dai hon segmentSeconds");
                        Assert.True(s.Metadata.SegmentEnd <= s.Metadata.SourceDurationSec, p.Key + ": doan vuot qua file");
                    }
                }
            }
        }

        /// <summary>Du an phan loai da cham: ket qua ghi trong kich ban = dem lai theo da so, va da so = nhan goc.</summary>
        [Theory]
        [InlineData("p25")]
        [InlineData("p35")]
        public void Du_an_da_cham_dem_lai_khop_ket_qua(string khoa)
        {
            SeedProject p = KichBanSeed.Project(khoa);
            Dictionary<Guid, string> daSo = new Dictionary<Guid, string>();
            foreach (SeedSample s in p.Samples)
            {
                daSo[s.Id] = p.Attempts.Select(b => LopChon(b, s.Id)).GroupBy(x => x).Single(g => g.Count() >= 2).Key;
                Assert.Equal(s.TrueLabel, daSo[s.Id]);
            }

            foreach (SeedAttempt b in p.Attempts)
            {
                int giong = p.Samples.Count(s => LopChon(b, s.Id) == daSo[s.Id]);
                Assert.Equal(p.Samples.Count, b.Result!.ComparableCount);
                Assert.Equal(giong, b.Result.MatchedCount);
            }
        }

        private static string LopChon(SeedAttempt b, Guid mau)
        {
            using JsonDocument d = JsonDocument.Parse(b.Answers.Single(a => a.SampleId == mau).PayloadJson);
            // {"cong_cu":{"labelIds":["Dao on"]}} — du an cham mau chi co mot cong cu phan loai.
            JsonProperty congCu = d.RootElement.EnumerateObject().Single();
            return congCu.Value.GetProperty("labelIds")[0].GetString()!;
        }

        private static string DauVanTay(SeedSample s)
        {
            if (s.Modality == Modalities.Image)
            {
                return Bam(DuLieuThat.DocTep(s.DataFile!));
            }

            if (s.Modality == Modalities.Audio || s.Modality == Modalities.Video)
            {
                string sha = Bam(DuLieuThat.DocTep(s.DataFile!));
                return s.Metadata.SegmentStart.HasValue
                    ? Bam(Encoding.UTF8.GetBytes(sha + "#" + s.Metadata.SegmentStart.Value.ToString("0.###", CultureInfo.InvariantCulture)))
                    : sha;
            }

            return Bam(Encoding.UTF8.GetBytes(s.ContentJson!));
        }

        private static string Bam(byte[] b)
        {
            return Convert.ToHexStringLower(SHA256.HashData(b));
        }
    }
}
