using System;
using System.Collections.Generic;
using Crowd.Gate.Domain;

namespace Crowd.Gate.Api.Services
{
    /// <summary>
    /// Phan bo nho du lieu tham chieu ma GateService doc tren duong nong (link, mau, du an phuc vu duoc). Co interface de
    /// test luat vuot / truot bang danh muc dung san; ban that la GateCatalog (nap tu view cua chu du lieu).
    /// </summary>
    public interface ICatalogCong
    {
        LinkCong? LayLink(string code);

        MauCong? LayMau(Guid id);

        DuAnPhucVu? LayDuAn(Guid id);

        /// <summary>Du an co the phuc vu, thu tu ngau nhien (chia deu traffic giua cac du an).</summary>
        List<DuAnPhucVu> UngVien(int soCauThat, int soCauVang);
    }
}
