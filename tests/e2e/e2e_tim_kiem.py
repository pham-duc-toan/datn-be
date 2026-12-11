# E2E TIM KIEM DU AN (G8, kien truc 3.62): Elasticsearch rieng (es-search), reco-svc dong bo tu anh catalog trong RAM.
#
# Phu:
#   - co dau / khong dau / go sai 1–2 chu van ra dung du an; khop dung cum dung dau;
#   - loc theo nhom + dem nhom; sap xep theo thuong;
#   - du an rieng tu KHONG lo cho nguoi ngoai (ca ket qua lan goi y khi go);
#   - du an da "khong quan tam" va du an da nop bai bien khoi ket qua;
#   - du an tam dung bien mat trong <= 30 giay;
#   - es-search tat → 503 kem loi dan bang loi, Cho du an van chay; bat lai thi tim lai duoc.
#
# Chi chay voi stack Docker (E2E_PROFILE=demo) — can tat / bat container es-search.
import os
import subprocess
import sys
import time

import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import e2e_cong_cu_helpers as h  # noqa: E402
from moi_truong import TIEN_TO_CONTAINER  # noqa: E402
from tro_giup import G, KQ, TAG, cho, dang_ky, kiem, lam_het, nap_lai_goi_y, publish_va_duyet, tao_du_an, tham_gia  # noqa: E402

if os.environ.get("E2E_PROFILE", "dev").lower() != "demo":
    print("  SKIP e2e_tim_kiem: chi chay voi stack Docker (E2E_PROFILE=demo)")
    sys.exit(0)

ES = TIEN_TO_CONTAINER + "es-search"


def tim(u, **q):
    r = requests.get(G + "/projects/search", headers=u["h"], params=q)
    return r


def ids(r):
    return [x["id"] for x in r.json()["items"]] if r.status_code == 200 else []


def doi_tim(u, dk, giay=40, **q):
    """Cho ket qua tim thoa dk (index lam moi ~1 giay + dong bo ~2 giay)."""
    return cho(lambda: dk(ids(tim(u, **q))), giay, 1)


try:
    print("\n[1] Chuan bi: 4 du an co ten tieng Viet co dau, 1 du an rieng tu")
    biz = dang_ky(["business"], "tk-biz")
    h.nap(biz, 10_000_000)

    def du_an(ten, thuong=20000, rieng=False):
        pid, _ = tao_du_an(biz, ten, {"m1": f"{ten} mau 1", "m2": f"{ten} mau 2"}, 1, 1, 10000, thuong=thuong)
        if rieng:
            requests.patch(G + f"/projects/{pid}", headers=biz["h"], json={"info": {"visibility": "private"}}).raise_for_status()
        publish_va_duyet(biz, pid)
        return pid

    YTE = du_an("Gán nhãn ảnh y tế", thuong=30000)
    CAMXUC = du_an("Phân loại cảm xúc bình luận", thuong=50000)
    GIAOTHONG = du_an("Đếm phương tiện giao thông", thuong=10000)
    TAMDUNG = du_an("Nhận diện chữ viết tay", thuong=15000)
    RIENG = du_an("Dữ liệu nội bộ bí mật", rieng=True)
    nap_lai_goi_y()

    lab = dang_ky(["labeler"], "tk-lab", so_thich={"domains": ["Y te"], "languages": ["vi"], "modalities": ["text"]})

    print("\n[2] Co dau / khong dau / go sai")
    kiem("tim co dau 'gán nhãn y tế' → dung du an dung dau",
         doi_tim(lab, lambda d: d[:1] == [YTE], q=f"gán nhãn y tế {TAG}"), ids(tim(lab, q=f"gán nhãn y tế {TAG}")))
    kiem("tim KHONG dau 'gan nhan y te' → van ra",
         YTE in ids(tim(lab, q=f"gan nhan y te {TAG}"))[:1], ids(tim(lab, q=f"gan nhan y te {TAG}")))
    kiem("go sai 'phan loai cam xuk binh luan' → van ra du an cam xuc",
         ids(tim(lab, q=f"phan loai cam xuk binh luan {TAG}"))[:1] == [CAMXUC], ids(tim(lab, q=f"phan loai cam xuk binh luan {TAG}")))
    r = tim(lab, q=f"dem phuong tien {TAG}")
    kiem("tra the cung dang feed (ten, thuong, so phut, ma phien tim_)",
         r.status_code == 200 and r.json()["items"] and r.json()["items"][0]["id"] == GIAOTHONG
         and r.json()["items"][0]["estimatedMinutes"] >= 1 and r.json()["sessionId"].startswith("tim_"), r.text[:300])

    print("\n[3] Loc, dem nhom, sap xep")
    r = tim(lab, q=TAG)
    tat_ca = ids(r)
    kiem("tim theo ma dot thay du 4 du an cong khai", set(tat_ca) >= {YTE, CAMXUC, GIAOTHONG, TAMDUNG}, tat_ca)
    nhom = r.json().get("facets") or {}
    dem_text = next((x["count"] for x in nhom.get("modality", []) if x["key"] == "text"), 0)
    kiem("dem nhom: loai du lieu van ban >= 4", dem_text >= 4, nhom.get("modality"))
    kiem("dem nhom: cong cu phan loai co mat", any(x["key"] == "classification" for x in nhom.get("tools", [])), nhom.get("tools"))
    theo_thuong = [x for x in ids(tim(lab, q=TAG, sort="reward")) if x in (YTE, CAMXUC, GIAOTHONG, TAMDUNG)]
    kiem("sap xep thuong cao truoc: cam xuc (50k) > y te (30k) > chu viet (15k) > giao thong (10k)",
         theo_thuong == [CAMXUC, YTE, TAMDUNG, GIAOTHONG], theo_thuong)
    kiem("loc thuong toi thieu 40.000 → chi con du an cam xuc",
         [x for x in ids(tim(lab, q=TAG, minReward=40000)) if x in (YTE, CAMXUC, GIAOTHONG, TAMDUNG)] == [CAMXUC])
    kiem("loc loai du lieu anh → khong co du an van ban nao", ids(tim(lab, q=TAG, modality="image")) == [])
    kiem("sap xep la → 400", tim(lab, q=TAG, sort="abc").status_code == 400)

    print("\n[4] Du an rieng tu khong lo cho nguoi ngoai")
    kiem("ket qua tim khong co du an rieng tu", RIENG not in ids(tim(lab, q=f"du lieu noi bo bi mat {TAG}")))
    g = requests.get(G + "/projects/search/suggest", headers=lab["h"], params={"q": "du lieu noi bo"})
    kiem("goi y khi go khong co du an rieng tu", g.status_code == 200 and all(x["id"] != RIENG for x in g.json()), g.text[:200])
    g = requests.get(G + "/projects/search/suggest", headers=lab["h"], params={"q": "gan nhan anh y"})
    kiem("goi y khi go ra ten du an (go khong dau, chua het chu)", g.status_code == 200 and any(x["id"] == YTE for x in g.json()), g.text[:300])
    kiem("chu du an khong tu thay du an cua minh khi tim", YTE not in ids(tim(biz, q=f"gán nhãn y tế {TAG}")) or tim(biz, q=TAG).status_code == 403)

    print("\n[5] 'Khong quan tam' va da nop bai thi bien khoi ket qua")
    r = requests.post(G + "/reco/events", headers=lab["h"], json={"events": [{"kind": "not_interested", "projectId": GIAOTHONG, "position": 0}]})
    kiem("gui 'khong quan tam'", r.status_code == 200, r.text)
    kiem("du an da 'khong quan tam' bien mat", doi_tim(lab, lambda d: GIAOTHONG not in d, 30, q=f"dem phuong tien {TAG}"))
    tham_gia(lab, CAMXUC)
    lam_het(lab, CAMXUC, lambda _t: "a")
    kiem("du an da nop bai bien mat", doi_tim(lab, lambda d: CAMXUC not in d, 30, q=f"phan loai cam xuc {TAG}"))

    print("\n[6] Du an tam dung bien mat trong <= 30 giay")
    kiem("truoc khi tam dung: tim thay", TAMDUNG in ids(tim(lab, q=f"chu viet tay {TAG}")))
    t0 = time.time()
    requests.post(G + f"/projects/{TAMDUNG}/pause", headers=biz["h"]).raise_for_status()
    mat = doi_tim(lab, lambda d: TAMDUNG not in d, 30, q=f"chu viet tay {TAG}")
    kiem(f"tam dung → bien khoi ket qua sau {time.time() - t0:.1f}s (<= 30)", mat)

    print("\n[7] Cum tim kiem tat → 503 bang loi, Cho du an van chay")
    subprocess.run(["docker", "stop", ES], capture_output=True)
    try:
        r = tim(lab, q=TAG)
        kiem("tim kiem → 503 ma tim_kiem_tam_ngung", r.status_code == 503 and r.json().get("code") == "tim_kiem_tam_ngung", r.text[:300])
        kiem("loi dan bang loi tieng Viet, khong lo ten he thong",
             "Tìm kiếm đang tạm ngừng" in r.text and "elastic" not in r.text.lower(), r.text[:300])
        f = requests.get(G + "/projects/feed", headers=lab["h"], params={"pageSize": 5})
        kiem("Cho du an van tra 200", f.status_code == 200, f.text[:200])
    finally:
        subprocess.run(["docker", "start", ES], capture_output=True)
    kiem("bat lai → tim lai duoc", cho(lambda: tim(lab, q=TAG).status_code == 200, 180, 3))
    kiem("sau khi bat lai van dung ket qua", doi_tim(lab, lambda d: YTE in d, 60, q=f"gán nhãn y tế {TAG}"))
except Exception:
    import traceback
    traceback.print_exc()
    KQ["fail"] += 1
    KQ["loi"].append("ngoai le — xem traceback")
finally:
    subprocess.run(["docker", "start", ES], capture_output=True)
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
sys.exit(1 if KQ["fail"] else 0)
