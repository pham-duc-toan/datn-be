using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Crowd.BuildingBlocks.Observability
{
    /// <summary>
    /// Kiem tra mot dich vu (broker) con nhan ket noi TCP khong — dung cho /health/ready.
    ///
    /// Vi sao chi TCP: mo that mot ket noi AMQP / Kafka moi lan probe (vai giay mot lan, moi ban sao) ton hon nhieu so voi
    /// y nghia cua no; ket noi TCP duoc la du de biet broker con song. Dang nhap sai / queue thieu da co log va so lieu
    /// rieng cua consumer.
    /// </summary>
    public static class KiemTraTcp
    {
        /// <summary>
        /// Noi thu <paramref name="host"/>:<paramref name="cong"/>. Tra true neu noi duoc trong <paramref name="han"/>.
        /// ct bi huy (probe bi huy) thi nem OperationCanceledException de ben goi quyet dinh.
        /// </summary>
        public static async Task<bool> NoiDuocAsync(string host, int cong, TimeSpan han, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }

            using (TcpClient khach = new TcpClient())
            using (CancellationTokenSource gioiHan = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                gioiHan.CancelAfter(han);
                try
                {
                    await khach.ConnectAsync(host, cong, gioiHan.Token).ConfigureAwait(false);
                    return true;
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return false;
                }
                catch (SocketException)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Lay may chu dau tien trong danh sach "host1:port1,host2:port2" (dia chi bootstrap cua Kafka). Khong co cong thi dung
        /// <paramref name="congMacDinh"/>.
        /// </summary>
        public static bool TachDiaChiDauTien(string? danhSach, int congMacDinh, out string host, out int cong)
        {
            host = string.Empty;
            cong = congMacDinh;
            if (string.IsNullOrWhiteSpace(danhSach))
            {
                return false;
            }

            string dau = danhSach.Split(',')[0].Trim();
            int hai = dau.LastIndexOf(':');
            if (hai < 0)
            {
                host = dau;
                return host.Length > 0;
            }

            host = dau.Substring(0, hai);
            int c;
            if (!int.TryParse(dau.AsSpan(hai + 1), out c))
            {
                return false;
            }

            cong = c;
            return host.Length > 0;
        }
    }
}
