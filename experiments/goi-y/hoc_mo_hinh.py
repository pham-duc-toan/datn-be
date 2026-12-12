"""Hoc logistic cho mo phong goi y bang CHINH services/ml/app/reco_hoc.py (khong chep lai thuat toan).

C# (MoPhongGoiY) ghi hai file nhi phan roi goi script nay:
    --start  dong = float64 giay | float32 x 21 dac trung | uint8 nhan "bat dau trong 24 gio"
    --pass   dong = nhu tren, nhan = bai dat (1) / truot (0), dac trung = luot hien luc bam bat dau
Ket qua: --ra file JSON mo hinh (dung dinh dang MoHinhHocMay.Doc ben C#), --so-lieu JSON so do (AUC kiem, so dong...).
Cach chon mo hinh giong ml-svc (reco_job.chay_mot_lan): LightGBM chi chay khi du nguong luot hien / bat dau
VA cai dat duoc `lightgbm`; neu khong thi logistic.
"""

from __future__ import annotations

import argparse
import importlib.util
import json
import sys
from pathlib import Path

import numpy as np

GOC = Path(__file__).resolve().parents[2]
DUONG_DAN_RECO_HOC = GOC / "services" / "ml" / "app" / "reco_hoc.py"
SO_DAC_TRUNG = 21
KIEU_DONG = np.dtype([("t", "<f8"), ("f", "<f4", (SO_DAC_TRUNG,)), ("y", "u1")])


def nap_reco_hoc():
    """Nap reco_hoc.py truc tiep tu duong dan (khong can cai ml-svc / FastAPI)."""
    spec = importlib.util.spec_from_file_location("reco_hoc", DUONG_DAN_RECO_HOC)
    mod = importlib.util.module_from_spec(spec)
    sys.modules["reco_hoc"] = mod  # dataclass can module nam trong sys.modules
    spec.loader.exec_module(mod)
    return mod


def doc_du_lieu(hoc, duong_dan: Path):
    a = np.fromfile(duong_dan, dtype=KIEU_DONG)
    return hoc.DuLieu(a["f"].astype(float), a["y"].astype(int), a["t"].astype(float))


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--start", required=True)
    ap.add_argument("--pass", dest="pass_", required=True)
    ap.add_argument("--ra", required=True)
    ap.add_argument("--so-lieu", required=True)
    ap.add_argument("--phien-ban", default="sim-logistic")
    args = ap.parse_args()

    hoc = nap_reco_hoc()
    d_start = doc_du_lieu(hoc, Path(args.start))
    d_pass = doc_du_lieu(hoc, Path(args.pass_))

    so_hien = len(d_start)
    so_bat_dau = int(d_start.y.sum())
    co_lightgbm = importlib.util.find_spec("lightgbm") is not None
    cho_lgbm = hoc.nen_hoc_lightgbm(so_hien, so_bat_dau) and co_lightgbm

    kq_start = hoc.hoc_mot_cau_hoi("start", d_start, cho_lgbm)
    kq_pass = hoc.hoc_mot_cau_hoi("pass", d_pass, cho_lgbm)
    if kq_start is None or kq_pass is None:
        print("Chua du du lieu de hoc", file=sys.stderr)
        return 3
    ung_start, g1_start, kiem_start = kq_start
    ung_pass, g1_pass, kiem_pass = kq_pass
    loai = hoc.chon_tot_nhat(list(ung_start.values())).loai
    moi_start, moi_pass = ung_start[loai], ung_pass[loai]

    file_mo_hinh = hoc.tao_file_mo_hinh(args.phien_ban, moi_start, moi_pass)
    Path(args.ra).write_text(json.dumps(file_mo_hinh, ensure_ascii=False), encoding="utf-8")

    so_lieu = {
        "loai_mo_hinh": loai,
        "co_lightgbm": co_lightgbm,
        "du_nguong_lightgbm": bool(hoc.nen_hoc_lightgbm(so_hien, so_bat_dau)),
        "so_dong_start": so_hien,
        "so_bat_dau": so_bat_dau,
        "so_dong_pass": len(d_pass),
        "so_dat": int(d_pass.y.sum()),
        "kiem_start": {"so_dong": len(kiem_start), "ti_le_duong": float(kiem_start.y.mean()),
                       "auc_mo_hinh": moi_start.auc, "log_loss_mo_hinh": moi_start.log_loss,
                       "auc_g1": g1_start.auc, "log_loss_g1": g1_start.log_loss},
        "kiem_pass": {"so_dong": len(kiem_pass), "ti_le_duong": float(kiem_pass.y.mean()),
                      "auc_mo_hinh": moi_pass.auc, "log_loss_mo_hinh": moi_pass.log_loss,
                      "auc_g1": g1_pass.auc, "log_loss_g1": g1_pass.log_loss},
        "he_so_start": dict(zip(hoc.DAC_TRUNG, moi_start.tham_so.get("coef", []))),
        "he_so_pass": dict(zip(hoc.DAC_TRUNG, moi_pass.tham_so.get("coef", []))),
    }
    Path(args.so_lieu).write_text(json.dumps(so_lieu, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Da hoc {loai}: start AUC {moi_start.auc:.4f} (G1 {g1_start.auc:.4f}), "
          f"pass AUC {moi_pass.auc:.4f} (G1 {g1_pass.auc:.4f}); {so_hien} luot hien, {so_bat_dau} bat dau")
    return 0


if __name__ == "__main__":
    sys.exit(main())
