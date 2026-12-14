# E2E TIM KIEM DU AN (G8, kien truc 3.62): Elasticsearch rieng (es-search); project-svc ghi index qua hang doi search_sync_queue, reco-svc chi doc.
#
# Phu:
#   - co dau / khong dau / go sai 1–2 chu van ra dung du an; khop dung cum dung dau;
#   - loc theo nhom + dem nhom; sap xep theo thuong; loc so cau toi da (maxQuestions; < 1 → 400 bo_loc_khong_hop_le);
#   - du an rieng tu KHONG lo cho nguoi ngoai (ca ket qua lan goi y khi go);
#   - du an da "khong quan tam" va du an da nop bai bien khoi ket qua;
#   - du an tam dung bien mat sau vai giay (worker project-svc ~1s + lam moi index 1s), chay lai thi hien lai;
#   - du an duoc sua ten (rut gui duyet → Nhap → doi ten → gui lai → duyet) tim ra bang ten moi sau vai giay, ten cu khong con;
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
from tro_giup import G, KQ, TAG, admin, cho, dang_ky, kiem, lam_het, nap_lai_goi_y, publish_va_duyet, tao_du_an, tham_gia  # noqa: E402

if os.environ.get("E2E_PROFILE", "dev").lower() != "demo":
    print("  SKIP e2e_tim_kiem: chi chay voi stack Docker (E2E_PROFILE=demo)")
    sys.exit(0)

ES = TIEN_TO_CONTAINER + "es-search"


def tim(u, **q):
    r = requests.get(G + "/projects/search", headers=u["h"], params=q)
    return r


def ids(r):
    return [x["id"] for x in r.json()["items"]] if r.status_code == 200 else []


def dau_la(u, id_mong, ten_goc, **q):
    """Ket qua dau la du an mong doi, HOAC mot ban cung ten cua lan chay truoc (CSDL con du an e2e cu cung ten; "Phu hop nhat" nhan
    diem ES voi diem ca nhan ±15% nen hai ban cung ten co the doi cho — khong phai loi tim kiem)."""
    r = tim(u, **q)
    items = r.json()["items"] if r.status_code == 200 else []
    return bool(items) and (items[0]["id"] == id_mong or ten_goc.lower() in items[0]["name"].lower())


GIOI_HAN_DONG_BO = 15  # giay: worker nghi search.sync_idle (1s) + index lam moi 1s + du phong mang


def doi_tim(u, dk, giay=40, **q):
    """Cho ket qua tim thoa dk (worker ~1 giay + index lam moi ~1 giay)."""
    return cho(lambda: dk(ids(tim(u, **q))), giay, 0.5)


def do_thoi_gian(u, dk, giay=GIOI_HAN_DONG_BO, **q):
    """(dat, so giay da cho) — do thoi gian tu luc goi toi khi ket qua tim thoa dk."""
    t0 = time.time()
    dat = doi_tim(u, dk, giay, **q)
    return bool(dat), time.time() - t0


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

    # Du an dai (6 cau) de kiem loc maxQuestions; 4 du an tren moi du an 2 cau.
    DAI, _ = tao_du_an(biz, "Chép lời tài liệu dài", {f"m{i}": f"Tài liệu dài mẫu {i}" for i in range(1, 7)}, 1, 1, 10000, thuong=20000)
    publish_va_duyet(biz, DAI)
    nap_lai_goi_y()

    lab = dang_ky(["labeler"], "tk-lab", so_thich={"domains": ["Y te"], "languages": ["vi"], "modalities": ["text"]})

    print("\n[2] Co dau / khong dau / go sai")
    kiem("tim co dau 'gán nhãn y tế' → dung du an dung dau",
         doi_tim(lab, lambda d: YTE in d[:3], q=f"gán nhãn y tế {TAG}") and dau_la(lab, YTE, "Gán nhãn ảnh y tế", q=f"gán nhãn y tế {TAG}"),
         ids(tim(lab, q=f"gán nhãn y tế {TAG}")))
    kiem("tim KHONG dau 'gan nhan y te' → van ra",
         dau_la(lab, YTE, "Gán nhãn ảnh y tế", q=f"gan nhan y te {TAG}"), ids(tim(lab, q=f"gan nhan y te {TAG}")))
    kiem("go sai 'phan loai cam xuk binh luan' → van ra du an cam xuc",
         dau_la(lab, CAMXUC, "Phân loại cảm xúc bình luận", q=f"phan loai cam xuk binh luan {TAG}"), f"mong doi {CAMXUC} o dau; ra {ids(tim(lab, q=f'phan loai cam xuk binh luan {TAG}'))}")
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

    print("\n[3b] Loc so cau toi da (maxQuestions)")
    BON = {YTE, CAMXUC, GIAOTHONG, TAMDUNG, DAI}
    ngan = [x for x in ids(tim(lab, q=TAG, maxQuestions=3)) if x in BON]
    kiem("maxQuestions=3 → du an 2 cau con, du an 6 cau bi loai", DAI not in ngan and {YTE, CAMXUC, TAMDUNG}.issubset(ngan), ngan)
    dai = [x for x in ids(tim(lab, q=TAG, maxQuestions=6)) if x in BON]
    kiem("maxQuestions=6 → du an 6 cau co mat (ranh gioi <= N)", DAI in dai, dai)
    kiem("khong loc so cau → du an 6 cau co mat", DAI in ids(tim(lab, q=TAG)))
    kiem("maxQuestions=1 → khong du an nao (deu >= 2 cau)", [x for x in ids(tim(lab, q=TAG, maxQuestions=1)) if x in BON] == [])
    for v in (0, -5):
        r = tim(lab, q=TAG, maxQuestions=v)
        kiem(f"maxQuestions={v} → 400 bo_loc_khong_hop_le + cau thong bao",
             r.status_code == 400 and r.json().get("code") == "bo_loc_khong_hop_le" and "Bộ lọc không hợp lệ" in r.text, r.text[:300])
    r = tim(lab, q=TAG, maxQuestions="abc")
    kiem("maxQuestions khong phai so → 400", r.status_code == 400, f"{r.status_code} {r.text[:200]}")
    r = tim(lab, q=TAG, minReward=-1)
    kiem("minReward am → 400 bo_loc_khong_hop_le", r.status_code == 400 and r.json().get("code") == "bo_loc_khong_hop_le", r.text[:300])
    r = tim(lab, q=TAG, maxQuestions=3, minReward=40000)
    kiem("ket hop maxQuestions + minReward → chi cam xuc (2 cau, 50k)", [x for x in ids(r) if x in BON] == [CAMXUC], ids(r))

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

    print(f"\n[6] Tam dung bien mat, chay lai hien lai — trong <= {GIOI_HAN_DONG_BO} giay (worker project-svc, khong con quet 30 giay)")
    kiem("truoc khi tam dung: tim thay", TAMDUNG in ids(tim(lab, q=f"chu viet tay {TAG}")))
    requests.post(G + f"/projects/{TAMDUNG}/pause", headers=biz["h"]).raise_for_status()
    mat, s_mat = do_thoi_gian(lab, lambda d: TAMDUNG not in d, q=f"chu viet tay {TAG}")
    kiem(f"tam dung → bien khoi ket qua sau {s_mat:.1f}s (<= {GIOI_HAN_DONG_BO})", mat)
    g = requests.get(G + "/projects/search/suggest", headers=lab["h"], params={"q": "nhan dien chu viet"})
    kiem("du an tam dung cung khong con trong goi y khi go", g.status_code == 200 and all(x["id"] != TAMDUNG for x in g.json()), g.text[:300])
    requests.post(G + f"/projects/{TAMDUNG}/resume", headers=biz["h"]).raise_for_status()
    hien, s_hien = do_thoi_gian(lab, lambda d: TAMDUNG in d, q=f"chu viet tay {TAG}")
    kiem(f"chay lai → hien lai trong ket qua sau {s_hien:.1f}s (<= {GIOI_HAN_DONG_BO})", hien)

    print(f"\n[6b] Doi ten du an → tim bang ten moi ra sau vai giay (<= {GIOI_HAN_DONG_BO}s)")
    # Du an Dang chay khong sua ten duoc (chi sua khi Nhap) → di vong: gui duyet → admin tu choi → Nhap → doi ten → gui lai → duyet.
    ten_cu = "Phân loại tiếng chim rừng"
    ten_moi = "Nhận dạng tiếng ếch đồng"
    DOI, _ = tao_du_an(biz, ten_cu, {"m1": "chim 1", "m2": "chim 2"}, 1, 1, 10000, thuong=20000)
    r = requests.patch(G + f"/projects/{DOI}", headers=biz["h"], json={"info": {"name": f"{ten_cu} {TAG}", "description": "e2e", "visibility": "public"}})
    r.raise_for_status()
    requests.post(G + f"/projects/{DOI}/publish", headers=biz["h"]).raise_for_status()
    cho(lambda: requests.get(G + f"/projects/{DOI}", headers=biz["h"]).json()["status"] == "pendingApproval", 30)
    kiem("du an cho duyet chua co trong ket qua tim kiem", DOI not in ids(tim(lab, q=f"tieng chim rung {TAG}")))
    requests.post(G + f"/projects/{DOI}/reject", headers=admin, json={"reason": "Doi ten cho ro hon"}).raise_for_status()
    cho(lambda: requests.get(G + f"/projects/{DOI}", headers=biz["h"]).json()["status"] == "draft", 30)
    r = requests.patch(G + f"/projects/{DOI}", headers=biz["h"], json={"info": {"name": f"{ten_moi} {TAG}", "description": "e2e", "visibility": "public"}})
    kiem("sua ten khi Nhap duoc", r.status_code == 200, r.text[:200])
    publish_va_duyet(biz, DOI)
    moi, s_moi = do_thoi_gian(lab, lambda d: d[:1] == [DOI], q=f"tiếng ếch đồng {TAG}")
    kiem(f"tim theo ten moi co dau → ra dung du an sau {s_moi:.1f}s (<= {GIOI_HAN_DONG_BO})", moi)
    kiem("tim theo ten moi khong dau 'nhan dang tieng ech dong' cung ra", DOI in ids(tim(lab, q=f"nhan dang tieng ech dong {TAG}"))[:1])
    # Khong dua TAG vao cau tim: TAG nam trong ten moi nen se khop (multi_match OR); chi dung hai tu rieng cua ten cu.
    kiem("ten cu 'chim rung' khong con ra du an nay", DOI not in ids(tim(lab, q="chim rừng")), ids(tim(lab, q="chim rừng")))
    r = requests.patch(G + f"/projects/{DOI}", headers=biz["h"], json={"info": {"name": f"Ten khac {TAG}", "description": "x", "visibility": "public"}})
    kiem("sua ten khi dang chay → bi tu choi (chi sua khi Nhap)", r.status_code in (400, 409), f"{r.status_code} {r.text[:300]}")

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
