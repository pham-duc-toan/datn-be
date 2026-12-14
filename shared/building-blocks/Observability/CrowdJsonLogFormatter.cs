using System;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>
    /// Log JSON mot dong moi ban ghi, CUNG ten truong voi formatter "json" co san (Timestamp, LogLevel, Category, Message,
    /// Exception — Filebeat giai ma vao app.* va app/log_json.py cua cac service Python dung dung bo nay), cong them
    /// <c>trace_id</c> va <c>span_id</c> cua span dang chay de nhay tu dong log tren Kibana sang trace tren Tempo va nguoc lai.
    ///
    /// Vi sao khong dung formatter "json" co san: no chi dua ma truy vet vao mang "Scopes" long sau; loc theo truong
    /// phang trace_id moi dung duoc trong Kibana.
    ///
    /// Bat khi cau hinh <c>Logging:Console:FormatterName=json</c> (compose / Helm da dat san): AddCrowdObservability doi
    /// ten formatter do sang formatter nay, khong can doi cau hinh trien khai.
    /// </summary>
    public sealed class CrowdJsonLogFormatter : ConsoleFormatter, IDisposable
    {
        /// <summary>Ten formatter trong cau hinh logging.</summary>
        public const string Ten = "crowd-json";

        private readonly IDisposable? _theoDoiTuyChon;
        private JsonConsoleFormatterOptions _tuyChon;

        public CrowdJsonLogFormatter(IOptionsMonitor<JsonConsoleFormatterOptions> tuyChon)
            : base(Ten)
        {
            if (tuyChon == null)
            {
                throw new ArgumentNullException(nameof(tuyChon));
            }

            _tuyChon = tuyChon.CurrentValue;
            _theoDoiTuyChon = tuyChon.OnChange(moi => _tuyChon = moi);
        }

        public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
        {
            if (textWriter == null)
            {
                throw new ArgumentNullException(nameof(textWriter));
            }

            string thongDiep = logEntry.Formatter == null ? string.Empty : logEntry.Formatter(logEntry.State, logEntry.Exception);
            if (logEntry.Exception == null && string.IsNullOrEmpty(thongDiep))
            {
                return;
            }

            JsonConsoleFormatterOptions o = _tuyChon;
            ArrayBufferWriter<byte> dem = new ArrayBufferWriter<byte>(512);
            JsonWriterOptions ghi = o.JsonWriterOptions;
            ghi.Indented = false;
            using (Utf8JsonWriter w = new Utf8JsonWriter(dem, ghi))
            {
                w.WriteStartObject();

                string? dinhDangGio = o.TimestampFormat;
                if (!string.IsNullOrEmpty(dinhDangGio))
                {
                    DateTimeOffset gio = o.UseUtcTimestamp ? DateTimeOffset.UtcNow : DateTimeOffset.Now;
                    w.WriteString("Timestamp", gio.ToString(dinhDangGio, System.Globalization.CultureInfo.InvariantCulture));
                }

                w.WriteString("LogLevel", TenMuc(logEntry.LogLevel));
                w.WriteString("Category", logEntry.Category);
                w.WriteString("Message", thongDiep);

                if (logEntry.Exception != null)
                {
                    w.WriteString("Exception", logEntry.Exception.ToString());
                }

                Activity? span = Activity.Current;
                if (span != null && span.IdFormat == ActivityIdFormat.W3C)
                {
                    w.WriteString("trace_id", span.TraceId.ToHexString());
                    w.WriteString("span_id", span.SpanId.ToHexString());
                }

                w.WriteEndObject();
            }

            textWriter.Write(Encoding.UTF8.GetString(dem.WrittenSpan));
            textWriter.Write(Environment.NewLine);
        }

        public void Dispose()
        {
            if (_theoDoiTuyChon != null)
            {
                _theoDoiTuyChon.Dispose();
            }
        }

        /// <summary>Ten muc giong .NET JSON formatter (Information, Warning...) de loc chung mot truong.</summary>
        private static string TenMuc(LogLevel muc)
        {
            switch (muc)
            {
                case LogLevel.Trace:
                    return "Trace";
                case LogLevel.Debug:
                    return "Debug";
                case LogLevel.Information:
                    return "Information";
                case LogLevel.Warning:
                    return "Warning";
                case LogLevel.Error:
                    return "Error";
                case LogLevel.Critical:
                    return "Critical";
                default:
                    return "None";
            }
        }
    }
}
