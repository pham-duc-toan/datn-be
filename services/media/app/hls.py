"""HLS cho video co watermark noi (FP-02): moi DOAN MAU mot danh sach phat, phan giua dung chung moi nguoi xem.

Luc nap (ban_chuan.py, MOT lan moi doan mau [a, b] cua file):
  ffmpeg cat [a, b] cua file goc, ma hoa lai H.264 + AAC, chia mang mpegts tai cac moc:
      [0, DAU_CUOI]  [DAU_CUOI, +GIUA] ... [dai - DAU_CUOI, dai]
  - mang DAU va mang CUOI de SACH (khong chu): luc phat moi nguoi xem nhan ban rieng co chu
    "nguồn: <nguoi xem> - <nguoi thue> - <domain>" (tao_mang_rieng — PyAV, chi vai chuc khung);
  - cac mang GIUA in chu dung chung "nguồn: <nguoi thue> - <domain>" (ffmpeg overlay mot lan) — moi nguoi xem
    tai cung file, khong xu ly gi them;
  - doan mau ngan hon NGAN_NHAT_DE_CHIA giay: MOT mang, ca mang la mang rieng.
  Luu tren MinIO canh file goc: "<projectId>/_wm/hls-v1/<phan con lai>/<a ms>-<b ms>/c00000.ts…" + index.json
  (xoa du an xoa theo tien to "<projectId>/" la xoa luon).

Luc phat (views.py): danh sach phat VOD rieng cho token — mang dau / cuoi tro "p/dau.ts", "p/cuoi.ts" (rieng nguoi
xem, co #EXT-X-DISCONTINUITY vi ma hoa khac lan), mang giua tro "c/00001.ts"… (dung chung). Moc 0 = dau mau.
"""

import json
import logging
import math
import os
import shutil
import subprocess
import tempfile
from dataclasses import dataclass
from pathlib import Path, PurePosixPath

import av

from app import chu_noi
from app.storage import KhongCoFile, kho
from app.watermark_av import LoiMedia, tham_do

log = logging.getLogger(__name__)

PHIEN_BAN = "hls-v1"
DAU_CUOI = 2.0          # giay — mang dau / cuoi mang chu rieng tung nguoi xem
GIUA = 6.0              # giay — mang giua dung chung
NGAN_NHAT_DE_CHIA = 2 * DAU_CUOI + 1.0
MANG_GIUA_NGAN_NHAT = 1.0
# Han cat MOT doan (tong-hop-dlq Q11): truoc day co dinh 1 gio → doan dai / do phan giai cao qua han, bi coi la loi
# ky thuat, cat lai 5 lan roi vao DLQ, nguoi thue thay "dang xu ly" mai. Nay: pha in chu chim co han (han_chu_chim),
# qua han thi phan con lai cat nhanh khong chu chim dung chung (_cat_mot_doan) — video dai van dung duoc.
HE_SO_HAN = 3.0
HAN_TOI_THIEU = 600.0
HAN_CHU_CHIM_TOI_DA = 3600.0


class LoiQuaLau(LoiMedia):
    """Ca phan cat nhanh (khong chu chim) cung qua han — may cat qua cham / file bat thuong. KHONG thu lai."""


def han_chu_chim(dai: float) -> float:
    """Giay toi da danh cho pha in chu chim dung chung cua mot doan dai `dai` giay (10 phut .. 1 gio)."""
    return min(max(HAN_TOI_THIEU, dai * HE_SO_HAN), HAN_CHU_CHIM_TOI_DA)


def han_phan_con_lai(dai: float) -> float:
    """Giay toi da de cat nhanh (khong chu chim) phan con lai dai `dai` giay."""
    return max(HAN_TOI_THIEU, dai * HE_SO_HAN)
CRF = "21"
CRF_RIENG = "20"
LOAI_MANG = "video/mp2t"


@dataclass(frozen=True)
class Mang:
    ten: str          # "c00003.ts"
    dai: float        # giay


@dataclass(frozen=True)
class ChiMuc:
    mang: list[Mang]

    @property
    def mot_mang(self) -> bool:
        return len(self.mang) == 1

    def la_mang_rieng(self, i: int) -> bool:
        return i == 0 or i == len(self.mang) - 1


# =====================================================================
# Khoa MinIO
# =====================================================================


def _ms(giay: float) -> int:
    return int(round(giay * 1000))


def thu_muc(storage_key: str, a: float, b: float) -> str:
    """Thu muc MinIO cua mot doan mau — cung tien to du an voi file goc."""
    du_an, _, con_lai = storage_key.partition("/")
    goc = f"_wm/{PHIEN_BAN}/{storage_key}" if not con_lai else f"{du_an}/_wm/{PHIEN_BAN}/{con_lai}"
    return f"{goc}/{_ms(a)}-{_ms(b)}"


def khoa_chi_muc(storage_key: str, a: float, b: float) -> str:
    return thu_muc(storage_key, a, b) + "/index.json"


def khoa_mang(storage_key: str, a: float, b: float, ten: str) -> str:
    return thu_muc(storage_key, a, b) + "/" + ten


def ten_mang(i: int) -> str:
    return f"c{i:05d}.ts"


# =====================================================================
# Cat (luc nap)
# =====================================================================


def moc_cat(dai: float) -> list[float]:
    """Moc chia mang trong doan dai `dai` giay (tinh tu dau doan). Rong = mot mang."""
    if dai < NGAN_NHAT_DE_CHIA:
        return []
    moc = [DAU_CUOI]
    t = DAU_CUOI + GIUA
    while t < dai - DAU_CUOI - MANG_GIUA_NGAN_NHAT:
        moc.append(t)
        t += GIUA
    moc.append(round(dai - DAU_CUOI, 3))
    return moc


def _so(x: float) -> str:
    return f"{x:.3f}"


def _lenh_cat(goc: Path, tu: float, dai: float, moc: list[float], lop: Path | None, preset: str,
              ra: Path, ds: str, so_dau: int, lech: float) -> list[str]:
    """Lenh ffmpeg cat [tu, tu + dai] cua `goc` thanh mang tai cac moc (tinh tu `tu`). `lop` = anh chu chim dung chung
    (None = khong in chu). so_dau / lech: so thu tu mang dau va lech thoi gian (pha 2 noi tiep pha 1)."""
    lenh = ["ffmpeg", "-v", "error", "-y", "-ss", _so(tu), "-t", _so(dai), "-i", str(goc)]
    if lop is not None and moc:
        lenh += ["-i", str(lop), "-filter_complex",
                 f"[0:v]pad=ceil(iw/2)*2:ceil(ih/2)*2[v0];[v0][1:v]overlay=0:0:enable='between(t,{_so(moc[0])},{_so(moc[-1])})'[v]",
                 "-map", "[v]"]
    else:
        lenh += ["-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-map", "0:v:0"]
    lenh += ["-map", "0:a:0?",
             "-c:v", "libx264", "-preset", preset, "-crf", CRF, "-profile:v", "high", "-pix_fmt", "yuv420p",
             "-bf", "0", "-sc_threshold", "0", "-force_key_frames", ",".join(["0"] + [_so(x) for x in moc]),
             "-c:a", "aac", "-b:a", "128k"]
    if lech > 0:
        lenh += ["-output_ts_offset", _so(lech)]
    lenh += ["-f", "segment", "-segment_format", "mpegts", "-segment_list", str(ra / ds), "-segment_list_type", "csv",
             "-segment_start_number", str(so_dau)]
    if moc:
        lenh += ["-segment_times", ",".join(_so(x) for x in moc)]
    else:
        lenh += ["-segment_time", "100000"]
    lenh.append(str(ra / "c%05d.ts"))
    return lenh


def _doc_ds(tep: Path) -> list[tuple[str, float, float]]:
    """Danh sach mang ffmpeg da DONG xong (ten, bat dau, ket thuc). Dong do dang (ffmpeg bi dung giua chung) bo qua."""
    if not tep.exists():
        return []
    kq: list[tuple[str, float, float]] = []
    for dong in tep.read_text().split():
        phan = dong.split(",")
        if len(phan) < 3:
            continue
        try:
            kq.append((phan[0], float(phan[1]), float(phan[2])))
        except ValueError:
            continue
    return kq


def _cat_mot_doan(goc: Path, a: float, b: float, chu_chung: str, ra: Path) -> ChiMuc:
    """ffmpeg cat [a, b] cua `goc` thanh cac mang trong thu muc `ra`. Tra chi muc (ten + do dai thuc).

    Q11 (tong-hop-dlq 1.3) — moi video deu nhan, ke ca rat dai:
      pha 1: cat + in chu chim dung chung, toi da han_chu_chim(dai) giay;
      qua han: giu cac mang DA xong (co chu chim), phan con lai (pha 2) cat nhanh KHONG in chu chim dung chung, noi
      tiep dung moc thoi gian. Mang dau / cuoi cua doan van co chu rieng tung nguoi xem (luc phat) → video luon dung
      duoc, khong bao gio ket "dang xu ly" hay vao DLQ vi cat lau."""
    tt = tham_do(goc)
    if not tt.co_video or tt.rong <= 0 or tt.cao <= 0:
        raise LoiMedia("file khong co hinh")
    dai = b - a
    if dai <= 0:
        raise LoiMedia("doan mau rong")
    moc = moc_cat(dai)
    rong, cao = tt.rong + tt.rong % 2, tt.cao + tt.cao % 2

    lop: Path | None = None
    if moc:
        lop = ra / "lop.png"
        lop.write_bytes(chu_noi.png_toan_khung(chu_chung, rong, cao))

    han = han_chu_chim(dai)
    xong: list[tuple[str, float, float]] = []
    try:
        r = subprocess.run(_lenh_cat(goc, a, dai, moc, lop, "veryfast", ra, "ds.csv", 0, 0.0), capture_output=True, timeout=han)
        if r.returncode != 0:
            raise LoiMedia("khong cat duoc video: " + r.stderr.decode(errors="replace")[-300:])
        xong = _doc_ds(ra / "ds.csv")
    except subprocess.TimeoutExpired:
        # Giu mang da dong xong, ket thuc dung tai mot moc (mang do dang / sau moc bo).
        da_dong = _doc_ds(ra / "ds.csv")
        t_xong = 0.0
        for ten, bd, kt in da_dong:
            moc_gan = [m for m in moc if abs(m - kt) < 0.05]
            if not moc_gan:
                break
            xong.append((ten, bd, kt))
            t_xong = moc_gan[0]
        giu = {m[0] for m in xong}
        for tep in ra.glob("c*.ts"):
            if tep.name not in giu:
                tep.unlink(missing_ok=True)
        log.warning("Doan %.0f giay: in chu chim qua han %.0f giay — giu %.0f giay dau co chu chim, phan con lai cat "
                    "khong chu chim dung chung", dai, han, t_xong)

        con_lai = dai - t_xong
        moc2 = [round(m - t_xong, 3) for m in moc if m > t_xong + 1e-6]
        han2 = han_phan_con_lai(con_lai)
        try:
            r = subprocess.run(_lenh_cat(goc, a + t_xong, con_lai, moc2, None, "ultrafast", ra, "ds2.csv", len(xong), t_xong),
                               capture_output=True, timeout=han2)
        except subprocess.TimeoutExpired as ex:
            raise LoiQuaLau(f"cat phan con lai {con_lai:.0f} giay qua han {han2:.0f} giay") from ex
        if r.returncode != 0:
            raise LoiMedia("khong cat duoc video: " + r.stderr.decode(errors="replace")[-300:])
        # Danh sach pha 2 ghi thoi diem da cong lech, rieng dong dau ghi bat dau = 0: mang do bat dau that o t_xong.
        xong = xong + [(ten, max(bd, t_xong), kt) for ten, bd, kt in _doc_ds(ra / "ds2.csv")]

    mang = [Mang(ten, max(kt - bd, 0.001)) for ten, bd, kt in xong]
    if not mang:
        raise LoiMedia("cat video khong ra mang nao")
    return ChiMuc(mang)


def _ghi_chi_muc(cm: ChiMuc) -> bytes:
    return json.dumps({"v": 1, "mang": [{"ten": m.ten, "dai": round(m.dai, 6)} for m in cm.mang]}).encode()


def doc_chi_muc(du_lieu: bytes) -> ChiMuc:
    d = json.loads(du_lieu)
    return ChiMuc([Mang(str(m["ten"]), float(m["dai"])) for m in d["mang"]])


def da_co(storage_key: str, a: float, b: float) -> bool:
    try:
        kho().thong_tin(khoa_chi_muc(storage_key, a, b))
        return True
    except KhongCoFile:
        return False


def cat_va_luu(goc: Path, storage_key: str, a: float, b: float, chu_chung: str) -> ChiMuc:
    """Cat mot doan mau tu file goc da tai ve roi ghi len MinIO (mang truoc, index.json SAU CUNG)."""
    ra = Path(tempfile.mkdtemp(prefix="media-hls-"))
    try:
        cm = _cat_mot_doan(goc, a, b, chu_chung, ra)
        for m in cm.mang:
            kho().tai_len(khoa_mang(storage_key, a, b, m.ten), str(ra / m.ten), LOAI_MANG)
        kho().ghi(khoa_chi_muc(storage_key, a, b), _ghi_chi_muc(cm), "application/json")
        return cm
    finally:
        shutil.rmtree(ra, ignore_errors=True)


def tai_goc(storage_key: str) -> Path:
    fd, duong = tempfile.mkstemp(prefix="media-goc-", suffix=PurePosixPath(storage_key).suffix)
    os.close(fd)
    try:
        kho().tai_ve(storage_key, duong)
    except BaseException:
        os.unlink(duong)
        raise
    return Path(duong)


def thoi_luong(duong_dan: Path) -> float:
    r = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(duong_dan)],
                       capture_output=True, text=True, timeout=60)
    try:
        return float(r.stdout.strip())
    except ValueError as ex:
        raise LoiMedia("khong doc duoc thoi luong video") from ex


def cat_cac_doan(storage_key: str, doan: list[tuple[float, float | None]], chu_chung: str) -> int:
    """Viec nap: cat moi doan chua co (b None = het file). Tai file goc MOT lan. Tra so doan vua cat.
    Nem LoiMedia (file hong), KhongCoFile (file goc da xoa)."""
    goc: Path | None = None
    try:
        so = 0
        for a, b in doan:
            if b is not None and da_co(storage_key, a, b):
                continue
            if goc is None:
                goc = tai_goc(storage_key)
            if b is None:
                b = thoi_luong(goc)
                if da_co(storage_key, a, b):
                    continue
            cat_va_luu(goc, storage_key, a, b, chu_chung)
            so += 1
        return so
    finally:
        if goc is not None:
            goc.unlink(missing_ok=True)


def dam_bao_doan(storage_key: str, a: float, b: float, chu_chung: str) -> ChiMuc:
    """Luc phat: doc chi muc; chua co (video nap truoc ban nay / viec nap chua chay) thi cat tai cho."""
    try:
        return doc_chi_muc(kho().doc(khoa_chi_muc(storage_key, a, b)))
    except KhongCoFile:
        pass
    log.info("Chua co HLS cua %s [%s, %s] — cat tai cho", storage_key, a, b)
    goc = tai_goc(storage_key)
    try:
        return cat_va_luu(goc, storage_key, a, b, chu_chung)
    finally:
        goc.unlink(missing_ok=True)


# =====================================================================
# Phat
# =====================================================================


def danh_sach_phat(cm: ChiMuc) -> str:
    """Danh sach phat VOD. Duong dan TUONG DOI voi ".../media/v/<token>/index.m3u8"."""
    dong = ["#EXTM3U", "#EXT-X-VERSION:3", "#EXT-X-PLAYLIST-TYPE:VOD",
            f"#EXT-X-TARGETDURATION:{max(1, math.ceil(max(m.dai for m in cm.mang)))}",
            "#EXT-X-MEDIA-SEQUENCE:0", "#EXT-X-INDEPENDENT-SEGMENTS"]
    cuoi = len(cm.mang) - 1
    for i, m in enumerate(cm.mang):
        if cm.mot_mang:
            uri = "p/ca.ts"
        elif i == 0:
            uri = "p/dau.ts"
        elif i == cuoi:
            uri = "p/cuoi.ts"
        else:
            uri = f"c/{i:05d}.ts"
        # Mang rieng ma hoa khac lan voi mang dung chung → bao trinh phat khoi tao lai bo giai ma.
        if i > 0 and (cm.la_mang_rieng(i) or cm.la_mang_rieng(i - 1)):
            dong.append("#EXT-X-DISCONTINUITY")
        dong.append(f"#EXTINF:{m.dai:.3f},")
        dong.append(uri)
    dong.append("#EXT-X-ENDLIST")
    return "\n".join(dong) + "\n"


def chi_so_mang_rieng(cm: ChiMuc, ten: str) -> int | None:
    """"dau" | "cuoi" | "ca" → vi tri mang trong chi muc; khong hop voi chi muc → None."""
    if cm.mot_mang:
        return 0 if ten == "ca" else None
    if ten == "dau":
        return 0
    if ten == "cuoi":
        return len(cm.mang) - 1
    return None


def tao_mang_rieng(sach: Path, dich: Path, chu: str) -> None:
    """Ma hoa lai MOT mang sach (dau / cuoi) co chu cua nguoi xem — PyAV trong tien trinh, giu nguyen moc thoi gian;
    am thanh chep nguyen goi."""
    try:
        with av.open(str(sach)) as vao, av.open(str(dich), "w", format="mpegts") as ra:
            vs = vao.streams.video[0]
            am = vao.streams.audio[0] if vao.streams.audio else None
            ovs = ra.add_stream("libx264", rate=vs.average_rate or vs.guessed_rate or 25)
            ovs.width = vs.codec_context.width
            ovs.height = vs.codec_context.height
            ovs.pix_fmt = "yuv420p"
            ovs.time_base = vs.time_base
            ovs.codec_context.time_base = vs.time_base
            ovs.options = {"preset": "veryfast", "crf": CRF_RIENG, "bf": "0"}
            oam = ra.add_stream_from_template(am) if am is not None else None
            lop = chu_noi.lop_chu(chu, ovs.width, ovs.height)

            luong = [vs] if am is None else [vs, am]
            for goi in vao.demux(*luong):
                if goi.stream is vs:
                    for khung in goi.decode():
                        anh = khung.to_ndarray(format="bgr24")
                        chu_noi.phu_len(anh, lop)
                        moi = av.VideoFrame.from_ndarray(anh, format="bgr24")
                        moi.pts = khung.pts
                        moi.time_base = khung.time_base
                        for g in ovs.encode(moi):
                            ra.mux(g)
                elif oam is not None and goi.dts is not None:
                    goi.stream = oam
                    ra.mux(goi)
            for g in ovs.encode(None):
                ra.mux(g)
    except av.FFmpegError as ex:
        raise LoiMedia(f"khong ma hoa duoc mang rieng: {ex}") from ex
