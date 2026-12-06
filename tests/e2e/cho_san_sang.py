"""Cho he thong san sang chay E2E: gateway len, identity cap token, seed xong.

Dung sau `docker compose -f docker-compose.demo.yml up -d` (CI va may dev). Thoat 1 neu qua han.
    python cho_san_sang.py [so_giay_toi_da]
"""

import os
import sys
import time

import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import G, PW, seed_id  # noqa: E402
from tai_khoan_e2e import mo_rong_gioi_han  # noqa: E402

HAN = int(sys.argv[1]) if len(sys.argv) > 1 else 600


TOKEN: dict[str, dict] = {}


def doi_soat_lai_ngay_seed(admin: dict) -> None:
    """Moi service tu seed doc lap, khong thu tu: payment-svc co the doi soat cac ngay seed (lui ve qua khu) TRUOC khi
    ledger-svc seed xong lan nap → ngay do bi ghi "lech" du hai ben thuc ra khop. Khi moi service da san sang thi doi
    soat lai cac ngay lech (nut "doi soat lai" cua admin, kien truc 3.48) va cho ket qua moi."""
    try:
        ds = requests.get(G + "/payments/admin/reconciliation?days=60", headers=admin, timeout=10).json()
        lech = sorted({d["day"] for d in ds if d["provider"] == "*" and d["ledgerStatus"] != "khop"})
        for ngay in lech:
            requests.post(G + f"/payments/admin/reconciliation/run?day={ngay}", headers=admin, timeout=10).raise_for_status()
        han = time.time() + 60
        while lech and time.time() < han:
            ds = requests.get(G + "/payments/admin/reconciliation?days=60", headers=admin, timeout=10).json()
            con = [d["day"] for d in ds if d["provider"] == "*" and d["day"] in lech and d["ledgerStatus"] != "khop"]
            if not con:
                break
            time.sleep(2)
        if lech:
            print(f"doi soat lai ngay seed: {', '.join(lech)}", flush=True)
    except (requests.RequestException, KeyError, ValueError) as ex:
        print(f"doi soat lai ngay seed: loi {ex}", flush=True)


def dang_nhap(email: str) -> dict | None:
    """Dang nhap MOT lan roi nho token: gateway gioi han 20 lan dang nhap / phut / IP (truoc khi E2E
    nang han muc) — hoi lai moi 5 giay ma dang nhap lai moi lan thi tu chan minh."""
    if email in TOKEN:
        return TOKEN[email]
    try:
        r = requests.post(G + "/auth/login", json={"email": email, "password": PW}, timeout=5)
        if r.status_code == 200:
            TOKEN[email] = {"Authorization": "Bearer " + r.json()["accessToken"]}
            return TOKEN[email]
    except requests.RequestException:
        pass
    return None


def kiem() -> list[str]:
    """Danh sach dieu kien CHUA dat (rong = san sang)."""
    chua = []
    biz = dang_nhap("nguoithue1@crowd.local")
    if biz is None or dang_nhap("admin@crowd.local") is None:
        return ["dang nhap (identity + seed tai khoan)"]
    try:
        # Du an seed tim theo ID tat dinh (seed_id) — ten la ten tieng Viet that, khong con tien to "[Seed]".
        co = [requests.get(G + "/projects/" + seed_id("project:" + k), headers=biz, timeout=5).status_code == 200
              for k in ("p1", "p2", "p3", "p4", "p5", "p6", "p7")]
        if not all(co):
            chua.append("du an seed (project-svc)")
        lab = dang_nhap("labeler1@crowd.local")
        if lab is None or requests.get(G + "/quality/me", headers=lab, timeout=5).status_code != 200:
            chua.append("quality-svc")
        if requests.get(G + "/admin/settings", headers=dang_nhap("admin@crowd.local"), timeout=5).status_code != 200:
            chua.append("admin-svc")
        if requests.get(G + "/ledger/me/balance", headers=biz, timeout=5).status_code != 200:
            chua.append("ledger-svc")
        if requests.get(G + "/notifications/me/unread-count", headers=biz, timeout=5).status_code != 200:
            chua.append("notification-svc")
        # media-svc: token rac → 403 tu chinh media-svc (502 / 404 = chua len hoac gateway chua co route).
        if requests.get(G + "/media/v/kiem-tra", timeout=5).status_code != 403:
            chua.append("media-svc")
        idv = requests.get(G + "/me/identity-verification", headers=biz, timeout=5)
        if idv.status_code != 200 or idv.json().get("status") != "verified":
            chua.append("xac minh danh tinh nguoi thue seed (identity-svc)")
    except (requests.RequestException, KeyError, ValueError) as ex:
        chua.append(f"loi goi API: {ex}")
    return chua


bat_dau = time.time()
cuoi = None
while time.time() - bat_dau < HAN:
    chua = kiem()
    if not chua:
        # Them vai giay de cac event seed (dataset.ingested → task, project.published → quality...) di het.
        time.sleep(15)
        # Moi truong chay E2E (CI / demo): nang gioi han tan suat cua gateway — E2E dang nhap hang tram lan tu mot IP.
        mo_rong_gioi_han(dang_nhap("admin@crowd.local"))
        doi_soat_lai_ngay_seed(dang_nhap("admin@crowd.local"))
        print(f"san sang sau {time.time() - bat_dau:.0f} giay", flush=True)
        sys.exit(0)
    if chua != cuoi:
        print(f"[{time.time() - bat_dau:4.0f}s] chua san sang: {', '.join(chua)}", flush=True)
        cuoi = chua
    time.sleep(5)

print(f"QUA HAN {HAN} giay, con: {', '.join(kiem())}", flush=True)
sys.exit(1)
