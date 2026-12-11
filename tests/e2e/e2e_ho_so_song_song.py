# E2E HO SO SO THICH SONG SONG (G9): mot labeler bam "thich" va "lam bai" tren nhieu du an CUNG LUC — hai duong
# ghi khac nhau (thich: hang doi hanh vi → relay cong theo lo; bat dau lam: tin attempt.started → consumer) cung
# cong vao MOT dong ho so. Moi lan ghi khoa dong (FOR UPDATE) nen khong lan nao de mat lan kia.
#
# Ky vong: modality:text tang dung K × (0,3 thich + 0,2 bat dau) = 0,5K (quen dan trong vai phut ~ 0).
import os
import sys
import threading
import time

import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import e2e_cong_cu_helpers as h  # noqa: E402
from tro_giup import G, KQ, bat_dau, cho, dang_ky, ho_so, ho_so_a, kiem, nap_lai_goi_y, publish_va_duyet, sql, tao_du_an  # noqa: E402

K = int(os.environ.get("HO_SO_K", "8"))

try:
    print(f"\n[1] Chuan bi {K} du an van ban + mot labeler chon 'text' luc dang ky")
    biz = dang_ky(["business"], "hsss-biz")
    h.nap(biz, 5_000_000)
    duan = []
    for i in range(K):
        pid, _ = tao_du_an(biz, f"HSSS-{i}", {f"m{i}a": f"cau {i} a", f"m{i}b": f"cau {i} b"}, 1, 1, 10000)
        publish_va_duyet(biz, pid)
        duan.append(pid)
    lab = dang_ky(["labeler"], "hsss-lab", so_thich={"domains": ["Y te"], "languages": ["vi"], "modalities": ["text"]})
    kiem("ho so khoi dau co modality:text = 2", cho(lambda: abs(ho_so_a(lab["id"], "modality:text") - 2) < 1e-3, 30),
         ho_so(lab["id"]))
    nap_lai_goi_y()
    for pid in duan:
        requests.post(G + f"/projects/{pid}/join", headers=lab["h"])
    a0 = ho_so_a(lab["id"], "modality:text")
    v0 = int(sql("reco", f"select version from labeler_profile where user_id = '{lab['id']}'") or 0)

    print(f"\n[2] {2 * K} thao tac cung luc: thich {K} du an + bat dau lam {K} du an")
    loi = []
    rao = threading.Barrier(2 * K)

    def thich(pid):
        rao.wait()
        r = requests.put(G + f"/reco/likes/{pid}", headers=lab["h"])
        if r.status_code != 200:
            loi.append(("thich", r.status_code, r.text[:200]))

    def lam(pid):
        rao.wait()
        b = bat_dau(lab, pid)
        if not isinstance(b, dict):
            loi.append(("lam", getattr(b, "status_code", b), getattr(b, "text", "")[:200]))

    luong = [threading.Thread(target=thich, args=(p,)) for p in duan] + [threading.Thread(target=lam, args=(p,)) for p in duan]
    for t in luong:
        t.start()
    for t in luong:
        t.join(60)
    kiem("moi thao tac deu thanh cong", not loi, loi)

    ky_vong = a0 + 0.5 * K
    dat = cho(lambda: ho_so_a(lab["id"], "modality:text") >= ky_vong - 0.01, 60, 1)
    time.sleep(5)
    a1 = ho_so_a(lab["id"], "modality:text")
    kiem(f"khong mat lan cong nao: text {a0:.3f} → {a1:.3f} (ky vong {ky_vong:.3f})", dat and abs(a1 - ky_vong) < 0.01, (a0, a1, ky_vong))
    v1 = int(sql("reco", f"select version from labeler_profile where user_id = '{lab['id']}'") or 0)
    kiem("ho so van la MOT dong, duoc ghi nhieu lan", sql("reco", f"select count(*) from labeler_profile where user_id = '{lab['id']}'") == "1"
         and v1 > v0, (v0, v1))
    print(f"     so lan ghi dong ho so: {v1 - v0} (thich gom theo lo nen it hon {2 * K})")

    print("\n[3] Feed doc lai ho so moi (cache da xoa)")
    r = requests.get(G + "/projects/feed", headers=lab["h"], params={"pageSize": 10})
    kiem("feed tra 200 sau khi ho so doi", r.status_code == 200, r.text[:200])
except Exception:
    import traceback
    traceback.print_exc()
    KQ["fail"] += 1
    KQ["loi"].append("ngoai le — xem traceback")
finally:
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
sys.exit(1 if KQ["fail"] else 0)
