"""Chay toan bo thi nghiem mo phong goi y (G2) bang MOT lenh:  py -3.12 experiments/goi-y/chay.py

  1. dotnet build MoPhongGoiY (chay CHINH code domain cua reco-svc, trong bo nho)
  2. chay cac chinh sach x cac hat tren the gioi ao (song song nhieu tien trinh)
     - moi-nhat | g1 | logistic (hoc bang services/ml/app/reco_hoc.py roi nap bang MoHinhHocMay.Doc)
     - 4 bien the G1 cho bang nhay cam (tat kham pha / tat he so du an moi / tat ca hai / tat phat luot qua)
  3. tinh AUC tren du lieu kiem chia theo thoi gian, gop ket qua -> ket-qua/ket-qua.json, bang.md, 2 bieu do PNG

Khong dung DB / Redis / ClickHouse: moi thu nam trong bo nho + file tam trong ket-qua/tam (xoa khi xong, tru khi --giu-tam).
"""

from __future__ import annotations

import argparse
import json
import shutil
import statistics
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from pathlib import Path

import numpy as np

THU_MUC = Path(__file__).resolve().parent
sys.path.insert(0, str(THU_MUC))
import hoc_mo_hinh  # noqa: E402  (nap reco_hoc.py that)

DU_AN_CS = THU_MUC / "MoPhongGoiY" / "MoPhongGoiY.csproj"
DLL = THU_MUC / "MoPhongGoiY" / "bin" / "Release" / "net10.0" / "MoPhongGoiY.dll"
RA = THU_MUC / "ket-qua"
HAT_MAC_DINH = [20261201, 20261202, 20261203]

# (ten, chinh sach, tham so them)
CAU_HINH = [
    ("moi-nhat", "moi-nhat", []),
    ("g1", "g1", []),
    ("logistic", "logistic", []),
    ("g1-tat-kham-pha", "g1", ["--kham-pha-moi", "0"]),
    ("g1-tat-he-so-moi", "g1", ["--nguong-du-an-moi", "0"]),
    ("g1-tat-ca-hai", "g1", ["--kham-pha-moi", "0", "--nguong-du-an-moi", "0"]),
    ("g1-tat-phat-luot-qua", "g1", ["--ngay-hoi-phuc-luot-qua", "0"]),
]
NHAN = {
    "moi-nhat": "Mới nhất",
    "g1": "G1 (công thức)",
    "logistic": "Logistic (học từ G1)",
    "g1-tat-kham-pha": "G1, tắt thẻ khám phá",
    "g1-tat-he-so-moi": "G1, tắt hệ số dự án mới",
    "g1-tat-ca-hai": "G1, tắt cả hai",
    "g1-tat-phat-luot-qua": "G1, tắt phạt lướt qua",
}
MAU = {"moi-nhat": "#257de0", "g1": "#f47230", "logistic": "#00b894"}


def chay(lenh: list[str], ten: str) -> None:
    t = time.time()
    p = subprocess.run(lenh, capture_output=True, text=True, encoding="utf-8", errors="replace")
    (RA / "tam").mkdir(parents=True, exist_ok=True)
    (RA / "tam" / f"{ten}.log").write_text(p.stdout + p.stderr, encoding="utf-8")
    if p.returncode != 0:
        raise RuntimeError(f"{ten} lỗi (mã {p.returncode}):\n{p.stdout[-2000:]}\n{p.stderr[-2000:]}")
    print(f"  xong {ten} ({time.time() - t:.0f}s)", flush=True)


def python_cho_csharp() -> str:
    # C# tu goi python de hoc; duong dan co dau cach thi dung "py -3.12".
    return sys.executable if " " not in sys.executable else "py -3.12"


def chay_mot(cau, hat: int, so_ngay: int, so_labeler: int) -> str:
    ten, chinh_sach, them = cau
    ten_run = f"{ten}-h{hat}"
    lenh = ["dotnet", str(DLL), "--chinh-sach", chinh_sach, "--ten", ten_run, "--hat", str(hat), "--ngay", str(so_ngay),
            "--labeler", str(so_labeler), "--ra", str(RA), "--python", python_cho_csharp(),
            "--kich-ban-hoc", str(THU_MUC / "hoc_mo_hinh.py")] + them
    chay(lenh, ten_run)
    return ten_run


# ---------------------------------------------------------------- gop ket qua

def lay(d: dict, duong: str):
    for k in duong.split("."):
        d = d[k]
    return d


def tom(runs: list[dict], duong: str) -> dict:
    v = [float(lay(r, duong)) for r in runs]
    return {"tb": statistics.fmean(v), "min": min(v), "max": max(v), "n": len(v), "gia_tri": v}


def auc_truc_tiep(hoc, ten_run: str, mo_hinh: dict) -> dict:
    """AUC cua cong thuc G1 va mo hinh logistic tren cac luot hien cua giai doan kiem (sau ngay hoc), chia theo thoi gian."""
    kq = {}
    for cau in ("start", "pass"):
        f = RA / "tam" / ten_run / f"danh-gia-{cau}.bin"
        a = np.fromfile(f, dtype=hoc_mo_hinh.KIEU_DONG)
        X = a["f"].astype(float)
        y = a["y"].astype(int)
        kq[cau] = {
            "so_dong": int(len(y)),
            "ti_le_duong": float(y.mean()),
            "auc_g1": float(hoc.auc(y, hoc.du_doan_g1(cau, X))),
            "auc_logistic": float(hoc.auc(y, hoc.du_doan_logistic(mo_hinh[cau], X))),
        }
    return kq


def dinh_dang_phan_tram(t: dict, so_le: int = 1) -> str:
    return f"{100 * t['tb']:.{so_le}f}% ({100 * t['min']:.{so_le}f}–{100 * t['max']:.{so_le}f})"


def dinh_dang_so(t: dict, so_le: int = 0) -> str:
    return f"{t['tb']:,.{so_le}f} ({t['min']:,.{so_le}f}–{t['max']:,.{so_le}f})"


def bang_chinh(cac_run: dict, nhom: str, nhom_phu: str, ten_cs: list[str]) -> list[str]:
    dong = ["| Chính sách | Thấy → bắt đầu | Phiên có bắt đầu | Tiền thực nhận / phút công sức (đồng) | Tiền thực nhận / phiên mở chợ (đồng) "
            "| Đạt / bài nộp | Bỏ dở / lượt bắt đầu | DA mới thấy ≥ 100 người trong 24 giờ | Trung vị số người thấy DA mới / 24 giờ "
            "| DA mới có ≥ 1 người bắt đầu trong 24 giờ | Trung vị giờ tới người bắt đầu đầu tiên |",
            "|---|---|---|---|---|---|---|---|---|---|---|"]
    for cs in ten_cs:
        rs = cac_run[cs]
        tien_phien = [lay(r, nhom + ".tien_thuc_nhan_vnd") / lay(r, nhom + ".phien") for r in rs]
        t_tp = {"tb": statistics.fmean(tien_phien), "min": min(tien_phien), "max": max(tien_phien)}
        dong.append("| " + " | ".join([
            NHAN[cs],
            dinh_dang_phan_tram(tom(rs, nhom + ".ti_le_bat_dau")),
            dinh_dang_phan_tram(tom(rs, nhom + ".ti_le_phien_co_bat_dau")),
            dinh_dang_so(tom(rs, nhom + ".tien_moi_phut_vnd")),
            dinh_dang_so(t_tp),
            dinh_dang_phan_tram(tom(rs, nhom + ".ti_le_dat")),
            dinh_dang_phan_tram(tom(rs, nhom + ".ti_le_bo_do")),
            dinh_dang_phan_tram(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.phu_theo_muc_nguoi_thay.thay_tu_100_nguoi_trong_24h")),
            dinh_dang_so(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.trung_vi_nguoi_thay_trong_24h")),
            dinh_dang_phan_tram(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.co_nguoi_bat_dau_trong_24h")),
            dinh_dang_so(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.trung_vi_gio_toi_nguoi_bat_dau_dau_tien"), 1),
        ]) + " |")
    return dong


def bang_nhay_cam(cac_run: dict, ten_cs: list[str]) -> list[str]:
    nhom_phu = "tu_ngay_3_den_29"
    dong = ["| Biến thể G1 | Thấy → bắt đầu | Tiền / phút (đồng) | DA mới thấy ≥ 50 người / 24 giờ | DA mới thấy ≥ 100 người / 24 giờ "
            "| DA mới có ≥ 1 người bắt đầu / 24 giờ | Hết hạn mà chưa ai bắt đầu | Trung vị số người thấy / 24 giờ | Trung vị giờ tới người đầu tiên |",
            "|---|---|---|---|---|---|---|---|---|"]
    for cs in ten_cs:
        rs = cac_run[cs]
        dong.append("| " + " | ".join([
            NHAN[cs],
            dinh_dang_phan_tram(tom(rs, "tong_tu_ngay_4.ti_le_bat_dau")),
            dinh_dang_so(tom(rs, "tong_tu_ngay_4.tien_moi_phut_vnd")),
            dinh_dang_phan_tram(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.phu_theo_muc_nguoi_thay.thay_tu_50_nguoi_trong_24h")),
            dinh_dang_phan_tram(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.phu_theo_muc_nguoi_thay.thay_tu_100_nguoi_trong_24h")),
            dinh_dang_phan_tram(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.co_nguoi_bat_dau_trong_24h")),
            dinh_dang_phan_tram(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.het_han_ma_chua_ai_bat_dau")),
            dinh_dang_so(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.trung_vi_nguoi_thay_trong_24h")),
            dinh_dang_so(tom(rs, f"do_phu_du_an_moi.{nhom_phu}.trung_vi_gio_toi_nguoi_bat_dau_dau_tien"), 1),
        ]) + " |")
    return dong


# ---------------------------------------------------------------- bieu do

def ve_bieu_do(cac_run: dict, ra: Path, ngay_hoc: int) -> None:
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    plt.rcParams.update({"font.family": "DejaVu Sans", "axes.spines.top": False, "axes.spines.right": False,
                         "axes.edgecolor": "#999999", "axes.labelcolor": "#444444", "xtick.color": "#666666",
                         "ytick.color": "#666666"})
    so_ngay = len(cac_run["g1"][0]["theo_ngay"])
    ngay = np.arange(1, so_ngay + 1)
    kieu = {"moi-nhat": ("o", "-"), "g1": ("s", "--"), "logistic": ("^", "-")}

    # ---- hinh 1: ti le bat dau + tien / phut theo ngay
    fig, truc = plt.subplots(2, 1, figsize=(9, 7.2), sharex=True)
    for ax, khoa, nhan_y, he_so in ((truc[0], "ti_le_bat_dau", "Tỉ lệ thấy → bắt đầu (%)", 100.0),
                                    (truc[1], "tien_moi_phut_vnd", "Tiền thực nhận / phút công sức (đồng)", 1.0)):
        cuoi = {}
        for cs in ("moi-nhat", "g1", "logistic"):
            m = np.array([[d[khoa] for d in r["theo_ngay"]] for r in cac_run[cs]]) * he_so
            tb, lo, hi = m.mean(axis=0), m.min(axis=0), m.max(axis=0)
            ax.fill_between(ngay, lo, hi, color=MAU[cs], alpha=0.15, linewidth=0)
            ax.plot(ngay, tb, color=MAU[cs], marker=kieu[cs][0], linestyle=kieu[cs][1], markersize=4.5, linewidth=1.8,
                    markeredgecolor="white", markeredgewidth=0.6, label=NHAN[cs])
            cuoi[cs] = float(tb[-5:].mean())  # vi tri nhan = trung binh 5 ngay cuoi cho do nhay
        # nhan cuoi duong, day ra xa nhau neu gan nhau
        ymax = max(cuoi.values()) * 1.15
        gian = ymax * 0.07
        vi_tri = {}
        for cs in sorted(cuoi, key=lambda c: cuoi[c]):
            y = cuoi[cs]
            if vi_tri and y - max(vi_tri.values()) < gian:
                y = max(vi_tri.values()) + gian
            vi_tri[cs] = y
        for cs, y in vi_tri.items():
            ax.text(ngay[-1] + 0.6, y, NHAN[cs], va="center", fontsize=9, color="#444444")
        ax.axvline(ngay_hoc + 0.5, color="#999999", linestyle=":", linewidth=1)
        ax.set_ylabel(nhan_y)
        ax.grid(axis="y", color="#e5e5e5", linewidth=0.8)
        ax.set_ylim(bottom=0)
        ax.set_xlim(1, so_ngay + 6)
    truc[0].text(ngay_hoc + 0.8, 0.5, f"sau ngày {ngay_hoc}: logistic thay G1", fontsize=8.5, color="#666666", va="bottom")
    truc[0].legend(loc="lower right", frameon=False, fontsize=9, bbox_to_anchor=(1.0, 0.08))
    truc[1].set_xlabel("Ngày mô phỏng")
    n = len(cac_run["g1"])
    fig.suptitle(f"Ba cách gợi ý trên cùng một thế giới ảo ({n} hạt ngẫu nhiên: đường = trung bình, vùng mờ = thấp nhất–cao nhất)",
                 fontsize=10.5, color="#333333")
    fig.tight_layout()
    fig.savefig(ra / "ti-le-bat-dau-theo-ngay.png", dpi=160)
    plt.close(fig)

    # ---- hinh 2: do phu du an moi
    nhom = "tu_ngay_3_den_29"
    chi_so = [("Thấy ≥ 100 người\ntrong 24 giờ", f"do_phu_du_an_moi.{nhom}.phu_theo_muc_nguoi_thay.thay_tu_100_nguoi_trong_24h"),
              ("Có ≥ 1 người bắt đầu\ntrong 24 giờ", f"do_phu_du_an_moi.{nhom}.co_nguoi_bat_dau_trong_24h")]
    nhom_cs = [("Ba chính sách", ["moi-nhat", "g1", "logistic"]),
               ("G1 và các biến thể", ["g1", "g1-tat-kham-pha", "g1-tat-he-so-moi", "g1-tat-ca-hai"])]
    mau_bt = {"g1": "#f47230", "g1-tat-kham-pha": "#6a4ce2", "g1-tat-he-so-moi": "#008a17", "g1-tat-ca-hai": "#666666"}
    fig, truc = plt.subplots(1, 2, figsize=(11, 4.8))
    for ax, (tieu_de, ds) in zip(truc, nhom_cs):
        rong = 0.8 / len(ds)
        for j, cs in enumerate(ds):
            gt = [tom(cac_run[cs], d)["tb"] * 100 for _, d in chi_so]
            lo = [tom(cac_run[cs], d)["min"] * 100 for _, d in chi_so]
            hi = [tom(cac_run[cs], d)["max"] * 100 for _, d in chi_so]
            x = np.arange(len(chi_so)) + (j - (len(ds) - 1) / 2) * rong
            mau = MAU.get(cs, mau_bt.get(cs, "#666666"))
            ax.bar(x, gt, width=rong * 0.88, color=mau, edgecolor="white", linewidth=1.2, label=NHAN[cs],
                   hatch=None if j % 2 == 0 else "//")
            ax.errorbar(x, gt, yerr=[np.array(gt) - np.array(lo), np.array(hi) - np.array(gt)], fmt="none", ecolor="#444444",
                        capsize=3, linewidth=1)
            for xi, v in zip(x, gt):
                ax.text(xi, v + 2.2, f"{v:.0f}%", ha="center", fontsize=8.5, color="#333333")
        ax.set_xticks(np.arange(len(chi_so)))
        ax.set_xticklabels([c for c, _ in chi_so])
        ax.set_ylim(0, 112)
        ax.set_ylabel("Tỉ lệ dự án mới (%)")
        ax.set_title(tieu_de, fontsize=10.5, color="#333333")
        ax.grid(axis="y", color="#e5e5e5", linewidth=0.8)
        ax.set_axisbelow(True)
        ax.legend(loc="lower center", frameon=False, fontsize=8.5, ncol=2, bbox_to_anchor=(0.5, -0.32))
    fig.suptitle("Độ phủ dự án mới (dự án mở từ ngày 3 đến hết ngày 29; thanh lỗi = thấp nhất–cao nhất giữa các hạt)",
                 fontsize=10.5, color="#333333")
    fig.tight_layout()
    fig.savefig(ra / "do-phu-du-an-moi.png", dpi=160, bbox_inches="tight")
    plt.close(fig)


# ---------------------------------------------------------------- main

def main() -> int:
    ap = argparse.ArgumentParser(description="Mô phỏng thuật toán gợi ý (G2)")
    ap.add_argument("--hat", type=int, nargs="+", default=HAT_MAC_DINH)
    ap.add_argument("--ngay", type=int, default=30)
    ap.add_argument("--labeler", type=int, default=2000)
    ap.add_argument("--song-song", type=int, default=4, help="số tiến trình C# chạy cùng lúc")
    ap.add_argument("--giu-tam", action="store_true", help="giữ file đặc trưng nhị phân trong ket-qua/tam")
    ap.add_argument("--bo-qua-build", action="store_true")
    args = ap.parse_args()

    bat_dau = time.time()
    RA.mkdir(exist_ok=True)
    (RA / "chay").mkdir(exist_ok=True)
    if not args.bo_qua_build:
        print("Build MoPhongGoiY (dotnet build -c Release)...", flush=True)
        p = subprocess.run(["dotnet", "build", str(DU_AN_CS), "-c", "Release", "--nologo", "-v", "q"], capture_output=True, text=True)
        if p.returncode != 0:
            print(p.stdout + p.stderr)
            return 1

    viec = [(c, h) for h in args.hat for c in CAU_HINH]
    print(f"Chạy {len(viec)} lượt mô phỏng ({len(CAU_HINH)} chính sách × {len(args.hat)} hạt), {args.song_song} tiến trình cùng lúc...", flush=True)
    with ThreadPoolExecutor(max_workers=args.song_song) as ex:
        ten_run = list(ex.map(lambda v: chay_mot(v[0], v[1], args.ngay, args.labeler), viec))
    thoi_gian_chay = time.time() - bat_dau

    cac_run: dict[str, list[dict]] = {c[0]: [] for c in CAU_HINH}
    for (c, h), ten in zip(viec, ten_run):
        cac_run[c[0]].append(json.loads((RA / "chay" / f"{ten}.json").read_text(encoding="utf-8")))

    hoc = hoc_mo_hinh.nap_reco_hoc()
    ngay_hoc = cac_run["logistic"][0]["tham_so"]["ngay_hoc_logistic"]

    # ---- AUC: (a) tren 20 % moi nhat cua du lieu hoc (do reco_hoc.py bao), (b) tren cac luot hien thuc cua giai doan sau ngay hoc
    auc = {"tren_tap_kiem_20_phan_tram_cuoi_cua_du_lieu_hoc": [], "tren_luot_hien_sau_ngay_hoc": {"g1": [], "logistic": []}}
    for (c, h), ten in zip(viec, ten_run):
        if c[0] == "logistic":
            hs = [r for r in cac_run["logistic"] if r["tham_so"]["hat"] == h][0]["hoc"]
            auc["tren_tap_kiem_20_phan_tram_cuoi_cua_du_lieu_hoc"].append({"hat": h, "start": hs["kiem_start"], "pass": hs["kiem_pass"],
                                                                           "loai_mo_hinh": hs["loai_mo_hinh"],
                                                                           "so_dong_hoc": {"start": hs["so_dong_start"], "pass": hs["so_dong_pass"]}})
    for h in args.hat:
        mo_hinh = json.loads((RA / "tam" / f"logistic-h{h}" / "mo-hinh.json").read_text(encoding="utf-8"))
        for cs in ("g1", "logistic"):
            auc["tren_luot_hien_sau_ngay_hoc"][cs].append({"hat": h, **auc_truc_tiep(hoc, f"{cs}-h{h}", mo_hinh)})
        if h == args.hat[0]:
            auc["he_so_logistic_hat_dau"] = {"start": dict(zip(hoc.DAC_TRUNG, mo_hinh["start"]["coef"])),
                                             "pass": dict(zip(hoc.DAC_TRUNG, mo_hinh["pass"]["coef"]))}
            shutil.copyfile(RA / "tam" / f"logistic-h{h}" / "mo-hinh.json", RA / "mo-hinh-logistic-mau.json")

    # ---- ket-qua.json
    tong_hop = {}
    for cs, rs in cac_run.items():
        tong_hop[cs] = {
            "nhan": NHAN[cs],
            "tong_30_ngay": {k: tom(rs, "tong." + k) for k in ("ti_le_bat_dau", "ti_le_phien_co_bat_dau", "tien_moi_phut_vnd", "ti_le_dat",
                                                                "ti_le_bo_do", "tien_thuc_nhan_vnd", "luot_hien", "bat_dau")},
            "tu_ngay_4": {k: tom(rs, "tong_tu_ngay_4." + k) for k in ("ti_le_bat_dau", "tien_moi_phut_vnd", "ti_le_dat")},
            "tu_ngay_11": {k: tom(rs, "tong_tu_ngay_11." + k) for k in ("ti_le_bat_dau", "ti_le_phien_co_bat_dau", "tien_moi_phut_vnd",
                                                                         "ti_le_dat", "ti_le_bo_do")},
            "do_phu_tu_ngay_3_den_29": {
                "thay_tu_25": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.phu_theo_muc_nguoi_thay.thay_tu_25_nguoi_trong_24h"),
                "thay_tu_50": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.phu_theo_muc_nguoi_thay.thay_tu_50_nguoi_trong_24h"),
                "thay_tu_100": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.phu_theo_muc_nguoi_thay.thay_tu_100_nguoi_trong_24h"),
                "thay_tu_200": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.phu_theo_muc_nguoi_thay.thay_tu_200_nguoi_trong_24h"),
                "co_nguoi_bat_dau_24h": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.co_nguoi_bat_dau_trong_24h"),
                "het_han_chua_ai_bat_dau": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.het_han_ma_chua_ai_bat_dau"),
                "trung_vi_gio_toi_nguoi_dau": tom(rs, "do_phu_du_an_moi.tu_ngay_3_den_29.trung_vi_gio_toi_nguoi_bat_dau_dau_tien"),
            },
            "do_phu_sau_ngay_hoc": {
                "thay_tu_100": tom(rs, "do_phu_du_an_moi.sau_ngay_hoc.phu_theo_muc_nguoi_thay.thay_tu_100_nguoi_trong_24h"),
                "co_nguoi_bat_dau_24h": tom(rs, "do_phu_du_an_moi.sau_ngay_hoc.co_nguoi_bat_dau_trong_24h"),
            },
            "theo_ngay_ti_le_bat_dau_tb": [statistics.fmean(r["theo_ngay"][i]["ti_le_bat_dau"] for r in rs) for i in range(args.ngay)],
            "theo_ngay_tien_moi_phut_tb": [statistics.fmean(r["theo_ngay"][i]["tien_moi_phut_vnd"] for r in rs) for i in range(args.ngay)],
            "du_an_mo_trung_binh": tom(rs, "tong.du_an_mo_trung_binh"),
            "vi_tri_trung_binh_the_duoc_bam": [
                sum(i * v for i, v in enumerate(r["phan_bo_vi_tri_bat_dau"])) / max(1, sum(r["phan_bo_vi_tri_bat_dau"])) for r in rs],
            "thoi_gian_chay_giay": [r["thoi_gian_chay_giay"] for r in rs],
        }
    ket_qua = {
        "ngay_chay": datetime.now().isoformat(timespec="seconds"),
        "tham_so_the_gioi": cac_run["g1"][0]["tham_so"] | {"hat": args.hat, "ghi_chu_hat": "mỗi hạt = một thế giới khác nhau; mọi chính sách chạy trên cùng thế giới của hạt đó"},
        "thoi_gian_chay_toan_bo_giay": thoi_gian_chay,
        "so_du_an_moi_hat": [r["so_du_an_tong"] for r in cac_run["g1"]],
        "tong_hop": tong_hop,
        "auc": auc,
        "tung_lan_chay": {ten: str((RA / "chay" / f"{ten}.json").relative_to(THU_MUC)) for ten in ten_run},
    }
    (RA / "ket-qua.json").write_text(json.dumps(ket_qua, ensure_ascii=False, indent=2), encoding="utf-8")

    ve_bieu_do(cac_run, RA, ngay_hoc)
    viet_bang_md(cac_run, ket_qua, args, ngay_hoc, thoi_gian_chay)

    if not args.giu_tam:
        shutil.rmtree(RA / "tam", ignore_errors=True)
    print(f"Xong. Tổng thời gian {thoi_gian_chay / 60:.1f} phút. Kết quả: {RA}")
    return 0


def viet_bang_md(cac_run: dict, kq: dict, args, ngay_hoc: int, thoi_gian: float) -> None:
    ts = kq["tham_so_the_gioi"]
    n_hat = len(args.hat)
    d: list[str] = []
    d.append("# Mô phỏng thuật toán gợi ý (G2) — kết quả\n")
    d.append(f"Chạy lúc {kq['ngay_chay']}. Toàn bộ trong bộ nhớ (không DB / Redis / ClickHouse), dùng đúng mã miền của reco-svc "
             f"(`ChamDiem`, `DacTrung`, `HanhVi`, `SoThich` / `BoDem`, `XepLai`, `PhatLuotQua`, `MoHinhG1`, `MoHinhHocMay`) "
             f"và `services/ml/app/reco_hoc.py` cho phần học. **Tổng thời gian chạy: {thoi_gian / 60:.1f} phút** "
             f"({len(CAU_HINH) * n_hat} lượt mô phỏng, {args.song_song} tiến trình cùng lúc).\n")
    d.append("Cách chạy: `py -3.12 experiments/goi-y/chay.py` (xem README). Mỗi ô là **trung bình qua "
             f"{n_hat} hạt ngẫu nhiên**, trong ngoặc là thấp nhất–cao nhất giữa các hạt. Mỗi hạt là một thế giới khác nhau "
             "(labeler, dự án, sở thích ẩn khác); trong cùng một hạt, mọi chính sách chạy trên đúng cùng thế giới.\n")

    d.append("## 1. Tham số thế giới ảo\n")
    d.append("| Tham số | Giá trị |\n|---|---|")
    d.append(f"| Labeler | {ts['so_labeler']:,}, mỗi người có sở thích ẩn theo từng thẻ (12 lĩnh vực, 6 ngôn ngữ, 6 loại dữ liệu, 14 loại công cụ), "
             "kỹ năng ẩn theo loại công cụ, tốc độ làm, độ nhạy với tiền, mức hoạt động; 75% chọn sở thích lúc đăng ký (khớp một phần, có nhiễu) |")
    d.append(f"| Dự án | ~{ts['du_an_moi_moi_ngay']} dự án mới mỗi ngày, sống 3–7 ngày, đóng sớm khi đủ suất; luôn khoảng 300–500 dự án đang mở "
             f"(trung bình {tom(cac_run['g1'], 'tong.du_an_mo_trung_binh')['tb']:.0f} dưới G1); thưởng 10.000–300.000 đồng, 3–80 câu, suất trung vị 35 |")
    d.append(f"| Thời gian | {ts['so_ngay']} ngày; mỗi labeler trung bình {ts['phien_trung_binh_moi_ngay']} lần mở chợ mỗi ngày (lệch theo người, cuối tuần +15%, giờ cao điểm tối) |")
    d.append(f"| Trang chợ | {ts['the_moi_trang']} thẻ đầu; người dùng lướt tiếp thẻ kế với xác suất {0.93}, bấm một thẻ thì phiên kết thúc |")
    d.append("| Hành vi ẩn | logit(bắt đầu) = −3,3 + 6,0 × (mức hợp ẩn − 0,3) + 0,6 × độ nhạy tiền × ln(tiền mỗi phút / 3.500) − 0,05 × vị trí + nhiễu riêng từng cặp (độ lệch 0,5); "
             "bắt đầu → bỏ dở theo thời lượng và mức hợp; nộp → đạt theo kỹ năng ẩn so với độ khó ẩn của dự án |")
    d.append(f"| Hồ sơ | cập nhật bằng `HanhVi.ThayDoi` + `BoDem.Cong` (quên dần chu kỳ 90 ngày) cho: hiện thẻ, không quan tâm, bắt đầu, nộp, đạt / trượt, bỏ dở; phạt lướt qua (`PhatLuotQua`) như relay thật |")
    d.append(f"| Chính sách | Mới nhất (sắp theo thời điểm mở); G1 (`MoHinhG1` + `ChamDiem` + `XepLai`, tham số mặc định: khám phá mỗi 10 thẻ, ngưỡng dự án mới 200 người thấy, hồi phục lướt qua 3 ngày); "
             f"Logistic = G1 {ngay_hoc} ngày đầu, học bằng `reco_hoc.hoc_logistic`, nạp bằng `MoHinhHocMay.Doc` rồi chạy tiếp {ts['so_ngay'] - ngay_hoc} ngày |")
    d.append(f"| Hạt | {', '.join(str(h) for h in args.hat)} |\n")

    d.append("## 2. So sánh ba chính sách\n")
    d.append("Độ phủ dự án mới tính trên nhóm dự án mở từ ngày 3 đến hết ngày 29 (bỏ 2 ngày khởi động nguội và ngày cuối); "
             "\"thấy ≥ 100 người\" coi cả dự án đã đủ suất trong 24 giờ là đã phủ. Tiền / phút = tổng tiền thưởng các bài đạt ÷ tổng phút công sức "
             "(kể cả bài trượt và bài bỏ dở giữa chừng).\n")
    d.append("### 2.1. Toàn bộ 30 ngày\n")
    d += bang_chinh(cac_run, "tong", "tu_ngay_3_den_29", ["moi-nhat", "g1", "logistic"])
    d.append("")
    d.append(f"### 2.2. Chỉ giai đoạn sau ngày học (ngày {ngay_hoc + 1}–{ts['so_ngay']}) — lúc Logistic thực sự khác G1\n")
    d.append(f"Độ phủ ở bảng này tính trên dự án mở từ ngày {ngay_hoc + 1} đến hết ngày 29.\n")
    d += bang_chinh(cac_run, "tong_tu_ngay_11", "sau_ngay_hoc", ["moi-nhat", "g1", "logistic"])
    d.append("")
    d.append("### 2.3. Theo ngày (trung bình qua các hạt)\n")
    d.append("| Ngày | Mới nhất: thấy → bắt đầu | G1 | Logistic | Mới nhất: đồng / phút | G1 | Logistic |\n|---|---|---|---|---|---|---|")
    tg = kq["tong_hop"]
    for i in [0, 1, 2, 4, 6, 9, 10, 11, 14, 19, 24, 29]:
        if i >= args.ngay:
            continue
        d.append(f"| {i + 1} | " + " | ".join(f"{100 * tg[c]['theo_ngay_ti_le_bat_dau_tb'][i]:.1f}%" for c in ("moi-nhat", "g1", "logistic")) + " | "
                 + " | ".join(f"{tg[c]['theo_ngay_tien_moi_phut_tb'][i]:,.0f}" for c in ("moi-nhat", "g1", "logistic")) + " |")
    d.append("\nSố liệu đủ 30 ngày ở `ket-qua.json` (`tong_hop.*.theo_ngay_*`) và biểu đồ `ti-le-bat-dau-theo-ngay.png`.\n")
    d.append("![Tỉ lệ bắt đầu và tiền / phút theo ngày](ti-le-bat-dau-theo-ngay.png)\n")

    d.append("## 3. AUC\n")
    d.append("AUC = xác suất một mẫu dương được chấm cao hơn một mẫu âm (`reco_hoc.auc`). Câu hỏi \"bắt đầu\": mỗi lượt hiện của một thẻ, nhãn = bắt đầu trong 24 giờ; "
             "câu hỏi \"đạt\": mỗi bài đã chấm, nhãn = đạt. Dữ liệu kiểm luôn **chia theo thời gian**.\n")
    d.append(f"**(a) Tập kiểm = 20% mới nhất của dữ liệu {ngay_hoc} ngày đầu chạy G1** (đúng cách `reco_hoc.hoc_mot_cau_hoi` chia 80/20):\n")
    d.append("| Hạt | Câu hỏi | Số dòng kiểm | Tỉ lệ dương | AUC G1 (công thức) | AUC logistic |\n|---|---|---|---|---|---|")
    for e in kq["auc"]["tren_tap_kiem_20_phan_tram_cuoi_cua_du_lieu_hoc"]:
        for cau, ten in (("start", "bắt đầu"), ("pass", "đạt")):
            k = e[cau]
            d.append(f"| {e['hat']} | {ten} | {k['so_dong']:,} | {100 * k['ti_le_duong']:.1f}% | {k['auc_g1']:.3f} | {k['auc_mo_hinh']:.3f} |")
    d.append("")
    d.append(f"**(b) Tập kiểm = toàn bộ lượt hiện thực sự xảy ra từ ngày {ngay_hoc + 1} đến ngày {ts['so_ngay'] - 1}** "
             "(sau thời điểm học; lượt hiện trong 24 giờ cuối bị bỏ vì chưa đủ thời gian biết nhãn). Mỗi dòng là lượt hiện do chính sách ghi ở cột đầu tạo ra "
             "(nên bị chọn lọc theo cách chính sách đó xếp thẻ):\n")
    d.append("| Lượt hiện sinh bởi | Câu hỏi | AUC G1 (công thức) | AUC logistic | Số dòng (trung bình) |\n|---|---|---|---|---|")
    for cs, nhan in (("g1", "chạy G1"), ("logistic", "chạy logistic")):
        for cau, ten in (("start", "bắt đầu"), ("pass", "đạt")):
            es = [e[cau] for e in kq["auc"]["tren_luot_hien_sau_ngay_hoc"][cs]]
            a1 = [e["auc_g1"] for e in es]
            a2 = [e["auc_logistic"] for e in es]
            d.append(f"| {nhan} | {ten} | {statistics.fmean(a1):.3f} ({min(a1):.3f}–{max(a1):.3f}) | "
                     f"{statistics.fmean(a2):.3f} ({min(a2):.3f}–{max(a2):.3f}) | {statistics.fmean(e['so_dong'] for e in es):,.0f} |")
    d.append("")
    d.append("Hệ số logistic học được (hạt đầu, đã chuẩn hoá; dương = tăng khả năng bắt đầu / đạt) nằm ở `ket-qua.json` mục `auc.he_so_logistic_hat_dau`.\n")

    d.append("## 4. Bảng nhạy cảm: tắt thẻ khám phá / hệ số dự án mới (G1)\n")
    d.append("Cách tắt (chỉ đổi `ThongSoGoiY`, không sửa mã sản phẩm): tắt thẻ khám phá = `KhamPhaMoi = 0`; tắt hệ số dự án mới = `NguongDuAnMoi = 0` "
             "(không dự án nào được coi là \"mới\" nên không có hệ số 1,5, cũng không có thẻ khám phá vì lý do dự án mới); tắt phạt lướt qua = `NgayHoiPhucLuotQua = 0`. "
             "Số liệu tính từ ngày 4 (bỏ 3 ngày khởi động).\n")
    d += bang_nhay_cam(cac_run, ["g1", "g1-tat-kham-pha", "g1-tat-he-so-moi", "g1-tat-ca-hai", "g1-tat-phat-luot-qua"])
    d.append("")
    d.append("![Độ phủ dự án mới](do-phu-du-an-moi.png)\n")

    nx = THU_MUC / "nhan-xet.md"
    if nx.exists():
        d.append(nx.read_text(encoding="utf-8").rstrip() + "\n")
    (RA / "bang.md").write_text("\n".join(d), encoding="utf-8")


if __name__ == "__main__":
    sys.exit(main())
