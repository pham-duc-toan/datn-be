using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Crowd.Admin.Api.Dtos
{
    /// <summary>
    /// Mot dong trong danh sach lich su request (kien truc 3.57): cac cot loc cua bang + vai truong tom tat tach tu JSON
    /// request / response — khong kem header / body (xem chi tiet).
    /// </summary>
    public sealed class RequestLogItem
    {
        public required string Id { get; init; }

        public required DateTimeOffset Time { get; init; }

        /// <summary>in (nguoi dung → he thong) | out (he thong → dich vu ben ngoai).</summary>
        public required string Direction { get; init; }

        public required string UserId { get; init; }

        public required string CorrelationId { get; init; }

        /// <summary>Ma tra ve; 0 = khong nhan duoc tra loi (xem Error).</summary>
        public required int Status { get; init; }

        /// <summary>http | websocket | smtp</summary>
        public required string Protocol { get; init; }

        public required string From { get; init; }

        public required string To { get; init; }

        /// <summary>Service da ghi ban ghi (gateway, gate, payment, notification...).</summary>
        public required string Service { get; init; }

        public required string ClientIp { get; init; }

        public required string Method { get; init; }

        public required string Url { get; init; }

        public required long DurationMs { get; init; }

        public required string Error { get; init; }

        /// <summary>none | text | file | text_large</summary>
        public required string RequestBodyKind { get; init; }

        public required long RequestBodySize { get; init; }

        public required string ResponseBodyKind { get; init; }

        public required long ResponseBodySize { get; init; }
    }

    /// <summary>Trang danh sach: moi nhat truoc, phan trang bang con tro (khong dem tong — bang rat lon).</summary>
    public sealed class RequestLogPage
    {
        public required IReadOnlyList<RequestLogItem> Items { get; init; }

        /// <summary>Truyen vao ?before= de lay trang cu hon; null = het.</summary>
        public string? NextCursor { get; init; }
    }

    /// <summary>
    /// Chi tiet day du mot lan trao doi: hai cot JSON request / response NGUYEN VAN — header dang cap [ten, gia tri] (giu
    /// thu tu, giu header lap lai, ke ca Authorization / Cookie), body chu nguyen van, body file chi size + sha256.
    /// </summary>
    public sealed class RequestLogDetail
    {
        public required RequestLogItem Summary { get; init; }

        /// <summary>{protocol, from, to, service, client_ip, method, url, headers, content_type, body}</summary>
        public required JsonNode? Request { get; init; }

        /// <summary>{status, duration_ms, error, headers, content_type, body}</summary>
        public required JsonNode? Response { get; init; }
    }
}
