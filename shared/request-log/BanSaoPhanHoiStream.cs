using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Crowd.BuildingBlocks.RequestLog
{
    /// <summary>
    /// Stream "chu T" dat thay body phan hoi: moi byte ghi cho client van di thang xuong stream that (khong cho, khong
    /// dem ca phan hoi), dong thoi chay qua BoGomBody (hash + ban sao neu la chu). Content-type xet luc ghi khuc dau
    /// tien — luc do header da chot.
    /// </summary>
    public sealed class BanSaoPhanHoiStream : Stream
    {
        private readonly Stream _that;
        private readonly Func<string?> _contentType;
        private BoGomBody? _gom;

        public BanSaoPhanHoiStream(Stream that, Func<string?> contentType)
        {
            if (that == null)
            {
                throw new ArgumentNullException(nameof(that));
            }

            if (contentType == null)
            {
                throw new ArgumentNullException(nameof(contentType));
            }

            _that = that;
            _contentType = contentType;
        }

        /// <summary>Body da ghi cho client (goi sau khi xu ly xong request).</summary>
        public KetQuaBody KetQua()
        {
            if (_gom == null)
            {
                return KetQuaBody.Rong;
            }

            return _gom.KetQua();
        }

        private void Gom(ReadOnlySpan<byte> khuc)
        {
            if (khuc.Length == 0)
            {
                return;
            }

            if (_gom == null)
            {
                _gom = new BoGomBody(_contentType(), BoGomBody.TranPhanHoi);
            }

            _gom.Them(khuc);
        }

        public override bool CanRead
        {
            get { return false; }
        }

        public override bool CanSeek
        {
            get { return false; }
        }

        public override bool CanWrite
        {
            get { return true; }
        }

        public override long Length
        {
            get { throw new NotSupportedException(); }
        }

        public override long Position
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override void Flush()
        {
            _that.Flush();
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            return _that.FlushAsync(cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Gom(new ReadOnlySpan<byte>(buffer, offset, count));
            _that.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Gom(buffer);
            _that.Write(buffer);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Gom(new ReadOnlySpan<byte>(buffer, offset, count));
            return _that.WriteAsync(buffer, offset, count, cancellationToken);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Gom(buffer.Span);
            return _that.WriteAsync(buffer, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _gom != null)
            {
                _gom.Dispose();
                _gom = null;
            }

            base.Dispose(disposing);
        }
    }
}
