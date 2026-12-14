using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crowd.Reco.Domain;

namespace Crowd.Reco.Api.Helpers
{
    /// <summary>Bo loc nguoi dung chon o trang tim kiem.</summary>
    public sealed class BoLocTimKiem
    {
        public const string XepPhuHop = "relevance";
        public const string XepThuong = "reward";
        public const string XepHan = "deadline";
        public const string XepMoi = "newest";

        public string? Q { get; init; }

        public string? Modality { get; init; }

        public string? Domain { get; init; }

        public string? Language { get; init; }

        public string? Tool { get; init; }

        public long? MinReward { get; init; }

        public int? MaxQuestions { get; init; }

        public DateTimeOffset? DeadlineBefore { get; init; }

        public bool NoEntranceTest { get; init; }

        public string Sort { get; init; } = XepPhuHop;

        public static bool XepHopLe(string? s)
        {
            return s == XepPhuHop || s == XepThuong || s == XepHan || s == XepMoi;
        }
    }

    /// <summary>
    /// Dung truy van Elasticsearch cho tim kiem du an (kien truc 3.62). Ham thuan (khong I/O) — unit test duoc.
    /// Dieu kien cua NGUOI TIM (cap do, uy tin, xac minh, du tuoi, tap loai tru, thanh vien, nguoi thue chan) ap thanh
    /// bo loc o ES — cung luat DieuKienGoiY.LamDuoc; ket qua tra ve con kiem lai LamDuoc tren RAM (chot chan thu hai).
    /// </summary>
    public static class TruyVanTimKiem
    {
        /// <summary>Do dai toi da cua chuoi tim (cat bot, khong bao loi).</summary>
        public const int DoDaiQToiDa = 200;

        /// <summary>So du an dau tien (xep "phu hop nhat") duoc nhan nhe voi diem goi y ca nhan.</summary>
        public const int SoXepLaiCaNhan = 100;

        public static readonly string[] TruongNhom = new string[] { "modality", "domains", "languages", "tool_kinds" };

        /// <summary>Truy van tim kiem. searchAfter: gia tri sort cua the cuoi trang truoc (null = trang dau).</summary>
        public static JsonObject Dung(BoLocTimKiem loc, LabelerGoiY nguoi, int kichThuoc, JsonArray? searchAfter, bool kemNhom, DateTimeOffset bayGio)
        {
            if (loc == null)
            {
                throw new ArgumentNullException(nameof(loc));
            }

            if (nguoi == null)
            {
                throw new ArgumentNullException(nameof(nguoi));
            }

            JsonObject truyVan = new JsonObject
            {
                ["size"] = kichThuoc,
                ["track_total_hits"] = true,
                ["_source"] = new JsonArray("id"),
                ["query"] = new JsonObject { ["bool"] = Bool(loc, nguoi, bayGio) },
                ["sort"] = Sort(loc.Sort),
            };

            if (searchAfter != null)
            {
                truyVan["search_after"] = searchAfter;
            }

            if (kemNhom)
            {
                JsonObject aggs = new JsonObject();
                foreach (string t in TruongNhom)
                {
                    aggs[t] = new JsonObject { ["terms"] = new JsonObject { ["field"] = t, ["size"] = 30 } };
                }

                truyVan["aggs"] = aggs;
            }

            return truyVan;
        }

        /// <summary>Goi y khi dang go: toi da 8 ten, cung bo loc nguoi tim (khong goi y du an minh khong lam duoc).</summary>
        public static JsonObject GoiY(string q, LabelerGoiY nguoi, DateTimeOffset bayGio)
        {
            JsonObject b = Bool(new BoLocTimKiem(), nguoi, bayGio);
            b["must"] = new JsonArray(new JsonObject
            {
                ["multi_match"] = new JsonObject
                {
                    ["query"] = Cat(q),
                    ["type"] = "bool_prefix",
                    ["fields"] = new JsonArray("name_goi_y", "name_goi_y._2gram", "name_goi_y._3gram"),
                },
            });
            return new JsonObject
            {
                ["size"] = 8,
                ["_source"] = new JsonArray("id", "name"),
                ["query"] = new JsonObject { ["bool"] = b },
            };
        }

        public static string Cat(string? q)
        {
            string s = (q ?? string.Empty).Trim();
            return s.Length > DoDaiQToiDa ? s.Substring(0, DoDaiQToiDa) : s;
        }

        private static JsonObject Bool(BoLocTimKiem loc, LabelerGoiY nguoi, DateTimeOffset bayGio)
        {
            JsonArray must = new JsonArray();
            string q = Cat(loc.Q);
            if (q.Length > 0)
            {
                // Khop co dau (dung chu, dung cum) dat diem cao; khong dau + go sai 1–2 ky tu van ra.
                must.Add(new JsonObject
                {
                    ["bool"] = new JsonObject
                    {
                        ["minimum_should_match"] = 1,
                        ["should"] = new JsonArray(
                            new JsonObject
                            {
                                ["multi_match"] = new JsonObject
                                {
                                    ["query"] = q,
                                    ["fields"] = new JsonArray("name^4", "name.ghep^3", "tool_questions^1.5", "description", "class_names"),
                                },
                            },
                            new JsonObject
                            {
                                ["multi_match"] = new JsonObject
                                {
                                    ["query"] = q,
                                    ["fields"] = new JsonArray("name.khong_dau^2", "tool_questions.khong_dau", "description.khong_dau", "class_names.khong_dau"),
                                    ["fuzziness"] = "AUTO",
                                    ["prefix_length"] = 1,
                                },
                            }),
                    },
                });
            }

            JsonArray filter = new JsonArray();
            JsonArray mustNot = new JsonArray();

            // Du an qua han chot ma BaiLamWorker chua kip dong (index chua kip xoa) khong lot ra: khong co han chot HOAC han con o tuong lai.
            filter.Add(KhongCoHoacConHan(bayGio));

            // ---- bo loc nguoi dung chon
            ThemTerm(filter, "modality", loc.Modality);
            ThemTerm(filter, "domains", loc.Domain);
            ThemTerm(filter, "languages", loc.Language);
            ThemTerm(filter, "tool_kinds", loc.Tool);
            if (loc.MinReward.HasValue)
            {
                filter.Add(Range("reward_vnd", "gte", loc.MinReward.Value));
            }

            if (loc.MaxQuestions.HasValue)
            {
                filter.Add(Range("question_count", "lte", loc.MaxQuestions.Value));
            }

            if (loc.DeadlineBefore.HasValue)
            {
                filter.Add(new JsonObject
                {
                    ["range"] = new JsonObject
                    {
                        ["deadline"] = new JsonObject { ["lte"] = loc.DeadlineBefore.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) },
                    },
                });
            }

            if (loc.NoEntranceTest)
            {
                filter.Add(new JsonObject { ["term"] = new JsonObject { ["require_entrance_test"] = false } });
            }

            // ---- dieu kien cua nguoi tim (cung luat DieuKienGoiY.LamDuoc)
            mustNot.Add(new JsonObject { ["term"] = new JsonObject { ["owner_id"] = nguoi.UserId.ToString() } });
            if (nguoi.LoaiTru.Count > 0)
            {
                mustNot.Add(new JsonObject { ["ids"] = new JsonObject { ["values"] = MangId(nguoi.LoaiTru) } });
            }

            if (nguoi.DoanhNghiepChan.Count > 0)
            {
                mustNot.Add(new JsonObject { ["terms"] = new JsonObject { ["owner_id"] = MangId(nguoi.DoanhNghiepChan) } });
            }

            // Rieng tu: chi khi la thanh vien.
            JsonArray rieng = new JsonArray(new JsonObject { ["term"] = new JsonObject { ["is_private"] = false } });
            if (nguoi.ThanhVien.Count > 0)
            {
                rieng.Add(new JsonObject { ["ids"] = new JsonObject { ["values"] = MangId(nguoi.ThanhVien) } });
            }

            filter.Add(new JsonObject { ["bool"] = new JsonObject { ["should"] = rieng, ["minimum_should_match"] = 1 } });

            filter.Add(KhongCoHoacToiDa("min_level", nguoi.Level));
            if (nguoi.Reputation.HasValue)
            {
                filter.Add(KhongCoHoacToiDa("min_reputation", nguoi.Reputation.Value));
            }
            else
            {
                mustNot.Add(new JsonObject { ["exists"] = new JsonObject { ["field"] = "min_reputation" } });
            }

            if (!nguoi.IdentityVerified)
            {
                mustNot.Add(new JsonObject { ["term"] = new JsonObject { ["require_verified_identity"] = true } });
                mustNot.Add(new JsonObject { ["term"] = new JsonObject { ["sensitive_content"] = true } });
            }

            if (!nguoi.Adult)
            {
                mustNot.Add(new JsonObject { ["term"] = new JsonObject { ["sensitive_content"] = true } });
            }

            JsonObject b = new JsonObject { ["filter"] = filter, ["must_not"] = mustNot };
            if (must.Count > 0)
            {
                b["must"] = must;
            }

            return b;
        }

        private static JsonArray Sort(string sort)
        {
            JsonObject tangId = new JsonObject { ["id"] = "asc" };
            switch (sort)
            {
                case BoLocTimKiem.XepThuong:
                    return new JsonArray(new JsonObject { ["reward_vnd"] = "desc" }, tangId);
                case BoLocTimKiem.XepHan:
                    return new JsonArray(new JsonObject { ["deadline"] = new JsonObject { ["order"] = "asc", ["missing"] = "_last" } }, tangId);
                case BoLocTimKiem.XepMoi:
                    return new JsonArray(new JsonObject { ["published_at"] = "desc" }, tangId);
                default:
                    return new JsonArray("_score", new JsonObject { ["published_at"] = "desc" }, tangId);
            }
        }

        private static void ThemTerm(JsonArray filter, string truong, string? giaTri)
        {
            if (!string.IsNullOrWhiteSpace(giaTri))
            {
                filter.Add(new JsonObject { ["term"] = new JsonObject { [truong] = giaTri.Trim() } });
            }
        }

        private static JsonObject Range(string truong, string phep, long giaTri)
        {
            return new JsonObject { ["range"] = new JsonObject { [truong] = new JsonObject { [phep] = giaTri } } };
        }

        /// <summary>Du an khong co han chot (truong trong) HOAC han chot sau bayGio.</summary>
        private static JsonObject KhongCoHoacConHan(DateTimeOffset bayGio)
        {
            return new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["minimum_should_match"] = 1,
                    ["should"] = new JsonArray(
                        new JsonObject
                        {
                            ["bool"] = new JsonObject
                            {
                                ["must_not"] = new JsonArray(new JsonObject { ["exists"] = new JsonObject { ["field"] = "deadline" } }),
                            },
                        },
                        new JsonObject
                        {
                            ["range"] = new JsonObject
                            {
                                ["deadline"] = new JsonObject { ["gt"] = bayGio.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) },
                            },
                        }),
                },
            };
        }

        /// <summary>Du an khong dat nguong (truong trong) HOAC nguong &lt;= gia tri cua nguoi tim.</summary>
        private static JsonObject KhongCoHoacToiDa(string truong, int giaTri)
        {
            return new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["minimum_should_match"] = 1,
                    ["should"] = new JsonArray(
                        new JsonObject
                        {
                            ["bool"] = new JsonObject
                            {
                                ["must_not"] = new JsonArray(new JsonObject { ["exists"] = new JsonObject { ["field"] = truong } }),
                            },
                        },
                        Range(truong, "lte", giaTri)),
                },
            };
        }

        private static JsonArray MangId(IEnumerable<Guid> ids)
        {
            JsonArray a = new JsonArray();
            foreach (Guid id in ids.Distinct().Take(60000))
            {
                a.Add(id.ToString());
            }

            return a;
        }

        // ------------------------------------------------------------------ con tro trang

        /// <summary>
        /// Con tro trang tim kiem. "Phu hop nhat": 100 ket qua dau da xep lai ca nhan nam trong MOT lan goi ES — con tro
        /// giu vi tri trong 100 (ViTri); qua 100 thi di tiep bang search_after (SauCung). Cac kieu xep khac: search_after.
        /// </summary>
        public sealed class ConTroTim
        {
            public int ViTri { get; init; }

            public JsonArray? SauCung { get; init; }

            public string Viet()
            {
                JsonObject o = new JsonObject { ["v"] = ViTri };
                if (SauCung != null)
                {
                    o["s"] = JsonNode.Parse(SauCung.ToJsonString());
                }

                return Convert.ToBase64String(Encoding.UTF8.GetBytes(o.ToJsonString())).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }

            public static ConTroTim? Doc(string? s)
            {
                if (string.IsNullOrWhiteSpace(s) || s.Length > 2000)
                {
                    return null;
                }

                try
                {
                    string b64 = s.Replace('-', '+').Replace('_', '/');
                    b64 = b64.PadRight(b64.Length + ((4 - (b64.Length % 4)) % 4), '=');
                    JsonNode? n = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64)));
                    if (n == null)
                    {
                        return null;
                    }

                    int viTri = n["v"] == null ? 0 : n["v"]!.GetValue<int>();
                    JsonArray? sau = n["s"] as JsonArray;
                    return new ConTroTim { ViTri = Math.Max(0, viTri), SauCung = sau == null ? null : (JsonArray)JsonNode.Parse(sau.ToJsonString())! };
                }
                catch (FormatException)
                {
                    return null;
                }
                catch (JsonException)
                {
                    return null;
                }
                catch (InvalidOperationException)
                {
                    return null;
                }
            }
        }
    }
}
