using System;
using System.Security.Cryptography;
using System.Text;

namespace Crowd.Ledger.Domain.DoiSoat
{
    /// <summary>
    /// Ma viec CO DINH theo noi dung (kieu UUID v5 tu SHA-256): job doi soat chay lai bao nhieu lan, cung mot lenh rut
    /// treo / cung mot du an con ky quy chi thanh MOT viec cho admin (admin-svc ON CONFLICT (action_id) DO NOTHING).
    /// </summary>
    public static class MaCoDinh
    {
        public static Guid Tu(string khoa)
        {
            if (string.IsNullOrEmpty(khoa))
            {
                throw new ArgumentException("Thieu khoa.", nameof(khoa));
            }

            byte[] bam = SHA256.HashData(Encoding.UTF8.GetBytes(khoa));
            byte[] b = new byte[16];
            Array.Copy(bam, b, 16);

            // Danh dau version 5 + variant RFC 4122 de ma trong nhu UUID binh thuong.
            b[6] = (byte)((b[6] & 0x0F) | 0x50);
            b[8] = (byte)((b[8] & 0x3F) | 0x80);
            return new Guid(b, bigEndian: true);
        }
    }
}
