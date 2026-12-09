using System;
using System.Collections.Generic;
using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Primitives;

namespace Crowd.BuildingBlocks.RequestLog
{
    /// <summary>
    /// Header → danh sach cap [ten, gia tri] (kien truc 3.57). Giu nguyen, khong che gi:
    ///   - thu tu giu nhu nguon cung cap (HttpClient: thu tu da them; Kestrel: header chuan theo thu tu co dinh cua
    ///     Kestrel, header khac theo thu tu nhan);
    ///   - header lap lai (vd hai dong Set-Cookie) giu TUNG gia tri thanh mot cap rieng, khong noi bang ", ";
    ///   - ten giu nguyen chu hoa / thuong.
    /// </summary>
    public static class HeaderJson
    {
        /// <summary>JSON giu nguyen chu tieng Viet (khong doi thanh ma escape) — van hop le, doc duoc ngay.</summary>
        public static readonly JsonSerializerOptions TuyChon = new JsonSerializerOptions
        {
            WriteIndented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>Header cua ASP.NET Core (request / response o gateway).</summary>
        public static List<string[]> Tu(IEnumerable<KeyValuePair<string, StringValues>> headers)
        {
            if (headers == null)
            {
                throw new ArgumentNullException(nameof(headers));
            }

            List<string[]> ds = new List<string[]>();
            foreach (KeyValuePair<string, StringValues> h in headers)
            {
                foreach (string? v in h.Value)
                {
                    ds.Add(new string[] { h.Key, v ?? string.Empty });
                }
            }

            return ds;
        }

        /// <summary>Header cua HttpClient: header cua message roi header cua content.</summary>
        public static List<string[]> Tu(HttpHeaders headers, HttpContentHeaders? contentHeaders)
        {
            if (headers == null)
            {
                throw new ArgumentNullException(nameof(headers));
            }

            List<string[]> ds = new List<string[]>();
            Them(ds, headers);
            if (contentHeaders != null)
            {
                Them(ds, contentHeaders);
            }

            return ds;
        }

        /// <summary>Danh sach cap tu dung (SMTP: From, To, Subject...) — giu thu tu truyen vao.</summary>
        public static List<string[]> Tu(IEnumerable<KeyValuePair<string, string>> headers)
        {
            if (headers == null)
            {
                throw new ArgumentNullException(nameof(headers));
            }

            List<string[]> ds = new List<string[]>();
            foreach (KeyValuePair<string, string> h in headers)
            {
                ds.Add(new string[] { h.Key, h.Value });
            }

            return ds;
        }

        private static void Them(List<string[]> ds, HttpHeaders headers)
        {
            // NonValidated: gia tri NGUYEN VAN nhu da dat / da nhan, khong qua bo phan tich cua HttpClient.
            foreach (KeyValuePair<string, HeaderStringValues> h in headers.NonValidated)
            {
                foreach (string v in h.Value)
                {
                    ds.Add(new string[] { h.Key, v });
                }
            }
        }
    }
}
