using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Crowd.Labeling;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Projects;

namespace Crowd.Project.Infrastructure.Search
{
    /// <summary>
    /// Tai lieu cua mot du an trong index tim kiem (kien truc 3.62) — CHI du an DANG NHAN BAI co tai lieu. Ham thuan, khong
    /// I/O: dung tu du an + dot thu bai da doc tu CSDL.
    ///
    /// "Dang nhan bai" la dung cong thuc cot accepting cua view v_reco_projects (migration ViewChoBoGoiY):
    ///   status = Running VA allow_professional VA co dot thu bai VA dot chua dong (finish_reason null)
    ///   VA (khong han chot HOAC han chot con o tuong lai) VA da publish.
    /// </summary>
    public sealed class TaiLieuTimKiem
    {
        /// <summary>Mo ta cat o day (cung do dai voi view v_reco_projects: left(description, 300)).</summary>
        public const int DoDaiMoTaToiDa = 300;

        public required Guid Id { get; init; }

        public required JsonObject Nguon { get; init; }

        /// <summary>Du an co dang nhan bai luc bayGio khong. dot = dong project_collections cua du an (null neu chua co).</summary>
        public static bool DangNhanBai(LabelingProject p, CollectionRound? dot, DateTimeOffset bayGio)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (p.Status != ProjectStatus.Running || !p.AllowProfessional || !p.PublishedAt.HasValue)
            {
                return false;
            }

            if (dot == null || dot.FinishReason != null)
            {
                return false;
            }

            return !p.Deadline.HasValue || p.Deadline.Value > bayGio;
        }

        /// <summary>Tai lieu cua du an; null = du an KHONG dang nhan bai (worker xoa tai lieu khoi index).</summary>
        public static TaiLieuTimKiem? Dung(LabelingProject p, CollectionRound? dot, DateTimeOffset bayGio)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (!DangNhanBai(p, dot, bayGio))
            {
                return null;
            }

            IReadOnlyList<ToolDefinition> congCu = p.LabelSchema == null ? new List<ToolDefinition>() : p.LabelSchema.Tools;
            JsonObject o = new JsonObject
            {
                ["id"] = p.Id.ToString(),
                ["name"] = p.Name,
                ["name_goi_y"] = p.Name,
                ["description"] = CatMoTa(p.Description),
                ["tool_questions"] = Mang(congCu.Where(t => !string.IsNullOrWhiteSpace(t.Question)).Select(t => t.Question!)),
                ["class_names"] = Mang(congCu.SelectMany(t => t.Classes).Distinct(StringComparer.Ordinal)),
                ["modality"] = p.Modality,
                ["domains"] = Mang(p.Domains),
                ["languages"] = Mang(p.Languages),
                ["tool_kinds"] = Mang(congCu.Select(t => t.Kind).Distinct(StringComparer.Ordinal)),
                ["owner_id"] = p.OwnerId.ToString(),
                ["reward_vnd"] = p.RewardVnd,
                ["slots"] = p.Slots,
                ["question_count"] = p.QuestionCount,
                ["deadline"] = p.Deadline.HasValue ? Gio(p.Deadline.Value) : null,
                ["published_at"] = Gio(p.PublishedAt!.Value),
                ["min_level"] = p.MinLevel,
                ["min_reputation"] = p.MinReputation,
                ["require_verified_identity"] = p.RequireVerifiedIdentity,
                ["sensitive_content"] = p.SensitiveContent,
                ["is_private"] = p.Visibility == ProjectVisibility.Private,
                ["require_entrance_test"] = p.RequireEntranceTest,
            };

            return new TaiLieuTimKiem { Id = p.Id, Nguon = o };
        }

        /// <summary>Cat theo KY TU (code point) nhu left() cua Postgres — khong cat doi cap thay the.</summary>
        public static string CatMoTa(string? moTa)
        {
            if (string.IsNullOrEmpty(moTa))
            {
                return string.Empty;
            }

            if (moTa.Length <= DoDaiMoTaToiDa)
            {
                return moTa;
            }

            StringBuilder sb = new StringBuilder();
            int so = 0;
            foreach (Rune r in moTa.EnumerateRunes())
            {
                if (so == DoDaiMoTaToiDa)
                {
                    break;
                }

                sb.Append(r.ToString());
                so++;
            }

            return sb.ToString();
        }

        private static string Gio(DateTimeOffset t)
        {
            return t.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
        }

        private static JsonArray Mang(IEnumerable<string> ds)
        {
            JsonArray a = new JsonArray();
            foreach (string s in ds)
            {
                a.Add(s);
            }

            return a;
        }
    }
}
