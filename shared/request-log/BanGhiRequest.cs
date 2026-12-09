using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Crowd.BuildingBlocks.RequestLog
{
    /// <summary>
    /// MOT lan trao doi (kien truc 3.57): client goi he thong (chieu "in", ghi o gateway) hoac he thong goi ben thu ba
    /// (chieu "out": HttpClient, SMTP). Giu NGUYEN moi thong tin lam bang chung khi tra vet — header (ke ca
    /// Authorization, Cookie), body dang chu day du. Body dang file (anh, video, zip...) chi giu SHA-256 + kich thuoc:
    /// hash du chung minh dung byte nao da gui, doi chieu duoc voi file goc trong kho.
    ///
    /// Message Kafka = JSON cua lop nay, khop MOT dong bang ClickHouse admin.request_log:
    ///   id, time_ms, direction, user_id, correlation_id   → cot loc (co chi muc)
    ///   request                                            → cot JSON request  (giu nguyen tung byte JSON)
    ///   response                                           → cot JSON response (status cung tach ra cot loc)
    /// </summary>
    public sealed class BanGhiRequest
    {
        public BanGhiRequest()
        {
            Id = Guid.CreateVersion7().ToString();
            Direction = ChieuRequest.Vao;
            CorrelationId = string.Empty;
            UserId = string.Empty;
            Request = new PhanRequest();
            Response = new PhanResponse();
        }

        [JsonPropertyName("id")]
        public string Id { get; set; }

        /// <summary>Luc bat dau, mili giay Unix (UTC).</summary>
        [JsonPropertyName("time_ms")]
        public long TimeMs { get; set; }

        /// <summary>"in" (client → he thong) | "out" (he thong → ben thu ba).</summary>
        [JsonPropertyName("direction")]
        public string Direction { get; set; }

        /// <summary>Nguoi dung (sub cua token da kiem); rong = chua dang nhap / he thong tu goi.</summary>
        [JsonPropertyName("user_id")]
        public string UserId { get; set; }

        [JsonPropertyName("correlation_id")]
        public string CorrelationId { get; set; }

        [JsonPropertyName("request")]
        public PhanRequest Request { get; set; }

        [JsonPropertyName("response")]
        public PhanResponse Response { get; set; }
    }

    /// <summary>Phan gui di cua lan trao doi.</summary>
    public sealed class PhanRequest
    {
        public PhanRequest()
        {
            Protocol = GiaoThuc.Http;
            From = string.Empty;
            To = string.Empty;
            Service = string.Empty;
            ClientIp = string.Empty;
            Method = string.Empty;
            Url = string.Empty;
            Headers = new List<string[]>();
            ContentType = string.Empty;
            Body = NoiDungBody.Khong();
        }

        /// <summary>"http" | "websocket" | "smtp".</summary>
        [JsonPropertyName("protocol")]
        public string Protocol { get; set; }

        /// <summary>Ben gui: "client:{ip}" voi chieu vao, ten service voi chieu ra.</summary>
        [JsonPropertyName("from")]
        public string From { get; set; }

        /// <summary>Ben nhan: service dich (chieu vao) hoac host ben thu ba (chieu ra).</summary>
        [JsonPropertyName("to")]
        public string To { get; set; }

        /// <summary>Service da ghi ban ghi nay (gateway, gate, notification...).</summary>
        [JsonPropertyName("service")]
        public string Service { get; set; }

        [JsonPropertyName("client_ip")]
        public string ClientIp { get; set; }

        [JsonPropertyName("method")]
        public string Method { get; set; }

        /// <summary>Dia chi day du, ke ca query (khong che).</summary>
        [JsonPropertyName("url")]
        public string Url { get; set; }

        /// <summary>Header dang danh sach cap [ten, gia tri] — giu thu tu, header lap lai giu tung gia tri, khong che.</summary>
        [JsonPropertyName("headers")]
        public List<string[]> Headers { get; set; }

        [JsonPropertyName("content_type")]
        public string ContentType { get; set; }

        [JsonPropertyName("body")]
        public NoiDungBody Body { get; set; }
    }

    /// <summary>Phan nhan ve cua lan trao doi.</summary>
    public sealed class PhanResponse
    {
        public PhanResponse()
        {
            Error = string.Empty;
            Headers = new List<string[]>();
            ContentType = string.Empty;
            Body = NoiDungBody.Khong();
        }

        /// <summary>Ma tra ve (HTTP status, 101 voi WebSocket, 250 voi SMTP gui duoc); 0 = khong nhan duoc tra loi.</summary>
        [JsonPropertyName("status")]
        public int Status { get; set; }

        [JsonPropertyName("duration_ms")]
        public long DurationMs { get; set; }

        /// <summary>Loi phia minh (mat ket noi, het gio...) — rong neu co tra loi.</summary>
        [JsonPropertyName("error")]
        public string Error { get; set; }

        [JsonPropertyName("headers")]
        public List<string[]> Headers { get; set; }

        [JsonPropertyName("content_type")]
        public string ContentType { get; set; }

        [JsonPropertyName("body")]
        public NoiDungBody Body { get; set; }
    }

    /// <summary>
    /// Body cua mot chieu: kind "none" | "text" (text = nguyen van) | "file" (chi size + sha256) | "text_large" (dang chu
    /// nhung qua gioi han mot message Kafka — chi size + sha256, xem GhiRequestKafka.ThanhByte).
    /// </summary>
    public sealed class NoiDungBody
    {
        public NoiDungBody()
        {
            Kind = LoaiBody.Khong;
            Sha256 = string.Empty;
        }

        [JsonPropertyName("kind")]
        public string Kind { get; set; }

        /// <summary>So byte cua TOAN BO body.</summary>
        [JsonPropertyName("size")]
        public long Size { get; set; }

        /// <summary>SHA-256 (hex) cua toan bo byte body — ca dang chu lan dang file.</summary>
        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; }

        /// <summary>Noi dung nguyen van (chi kind "text"); cac loai khac khong co truong nay.</summary>
        [JsonPropertyName("text")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Text { get; set; }

        public static NoiDungBody Khong()
        {
            return new NoiDungBody();
        }

        /// <summary>Tu ket qua doc body.</summary>
        public static NoiDungBody Tu(KetQuaBody kq)
        {
            if (kq == null)
            {
                throw new ArgumentNullException(nameof(kq));
            }

            NoiDungBody b = new NoiDungBody();
            b.Kind = kq.Loai;
            b.Size = kq.KichThuoc;
            b.Sha256 = kq.Sha256;
            b.Text = kq.Loai == LoaiBody.VanBan ? kq.NoiDung : null;
            return b;
        }
    }

    public static class ChieuRequest
    {
        public const string Vao = "in";
        public const string Ra = "out";
    }

    public static class GiaoThuc
    {
        public const string Http = "http";
        public const string WebSocket = "websocket";
        public const string Smtp = "smtp";
    }
}
