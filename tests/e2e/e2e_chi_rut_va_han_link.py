# E2E CHI RUT TIEN (accountLocked / lockedOnly / ?id — kien truc 3.67 C13 + 3.66) VA HAN LINK XEM FILE (3.73 + MediaLinks.TinhHetHan).
#   [1] Man Chi tien rut: moi dong kem accountLocked / accountLockReason (identity v_user_status); ?lockedOnly=true chi lenh cua
#       tai khoan dang bi khoa; ?id={lenh} mo dung mot lenh (bo qua status / lockedOnly); khoa roi mo khoa thi cot doi theo.
#   [2] Han link: link xem file o BAI TEST DAU VAO va o PHIEN CONG LINK song bang han bai / phien (toi da 1 gio), khong chet theo
#       storage.view_link_ttl (10 giay trong bo nay); link thuong (chu du an xem mau) het han dung 10 giay → 410 link_het_han.
# (Tra ma nguoi xem cua admin da nam trong e2e_bao_ve_du_lieu.py muc [8]. Tran 1 gio cua link: unit test HanLinkXemTests, khong the
#  doi 1 gio trong E2E.)
# Chay: python e2e_chi_rut_va_han_link.py   (stack demo: E2E_PROFILE=demo; chay mot minh)
import os, sys, time, uuid
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from e2e_kafka_helpers import *  # noqa: E402,F401,F403
import e2e_cong_cu_helpers as h  # noqa: E402

GIA = 10000
VANG = [("v1", "a", "qualityCheck"), ("v2", "b", "qualityCheck")]
KHOA_LY_DO = "e2e khoa tai khoan de kiem man chi tien"


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def dap_an(text):
    return "b" if " vang 2 " in text else "a"


def tim_lenh(wid, **loc):
    """Tim lenh chi `wid` qua cac trang cua GET /payments/admin/payouts (loc: status, lockedOnly). Tra dong lenh hoac None."""
    for trang in range(1, 60):
        j = requests.get(G + "/payments/admin/payouts", headers=admin, params=dict(loc, page=trang, pageSize=100)).json()
        for x in j["items"]:
            if x["id"] == wid:
                return x
        if not j["items"] or not j.get("hasMore"):
            return None
    return None


def tai(url, range_=None):
    """Tai link xem file qua gateway (doi host trong link bang gateway E2E cho khoi vuong IPv6 localhost)."""
    return requests.get(G + url[url.index("/media/"):], headers={"Range": range_} if range_ else {})


try:
    # =================================================================================
    print("\n[1] Man Chi tien rut: trang thai khoa tai khoan, ?lockedOnly, ?id")
    dat_va_cho("ledger.withdraw_min_vnd", 10000, ("ledger",))
    biz = dang_ky(["business"], "cr-biz")
    nap_vi(biz, 2_000_000)
    L1, L2 = dang_ky(["labeler"], "cr-l1"), dang_ky(["labeler"], "cr-l2")
    mau = {f"t{i}": f"cr cau {i} {TAG}" for i in range(1, 4)}
    mau["v1"] = f"cr vang 1 {TAG}"
    mau["v2"] = f"cr vang 2 {TAG}"
    P, _ = tao_du_an(biz, "chi rut", mau, thuong=GIA, suat=5, vang=VANG)
    publish_va_duyet(biz, P)
    khong_tu_dong(P)
    for u in (L1, L2):
        tham_gia(u, P)
        b, r = lam_bai(u, P, dap_an)
        assert r.status_code == 200, r.text
    ket_thuc_som(biz, P)
    kiem("hai labeler duoc cham dat + nhan thuong", all((cho_cham(u, P, 90) or {}).get("passed") for u in (L1, L2))
         and cho(lambda: all(vi(u)["availableVnd"] == GIA for u in (L1, L2)), 30), (vi(L1), vi(L2)))

    def rut(u):
        return requests.post(G + "/ledger/withdrawals", headers=dict(u["h"], **{"Idempotency-Key": uuid.uuid4().hex}),
                             json={"amountVnd": GIA, "bankAccount": "VCB-0123456789"})

    r1, r2 = rut(L1), rut(L2)
    kiem("hai labeler rut 10.000 (duoi nguong tu duyet) → lenh vao hang cho chi", r1.status_code == 200 and r2.status_code == 200, (r1.text, r2.text))
    w1, w2 = r1.json()["id"], r2.json()["id"]
    kiem("hai lenh chi toi payment-svc", cho(lambda: all(requests.get(G + "/payments/admin/payouts", headers=admin, params={"id": w}).json()["total"] == 1 for w in (w1, w2)), 40))

    r = requests.get(G + "/payments/admin/payouts", headers=admin, params={"id": w1}).json()
    kiem("?id: dung MOT lenh, kem accountLocked = false (tai khoan binh thuong), khong co ly do khoa",
         r["total"] == 1 and r["items"][0]["id"] == w1 and r["items"][0]["accountLocked"] is False and not r["items"][0].get("accountLockReason"), r)
    kiem("?id khong ton tai → danh sach rong (khong loi)", requests.get(G + "/payments/admin/payouts", headers=admin, params={"id": str(uuid.uuid4())}).json()["items"] == [])
    kiem("labeler vao man chi tien → 403", requests.get(G + "/payments/admin/payouts", headers=L1["h"]).status_code == 403)

    r = requests.post(G + f"/users/admin/{L1['id']}/block", headers=admin, json={"reason": KHOA_LY_DO})
    kiem("admin khoa tai khoan L1", r.status_code == 200 and r.json()["status"] == "blocked", r.text)
    kiem("danh sach mac dinh: dong cua L1 hien accountLocked = true kem ly do khoa; dong cua L2 = false",
         cho(lambda: (tim_lenh(w1) or {}).get("accountLocked") is True, 40)
         and (tim_lenh(w1) or {}).get("accountLockReason") == KHOA_LY_DO and (tim_lenh(w2) or {}).get("accountLocked") is False,
         (tim_lenh(w1), tim_lenh(w2)))
    khoa_het = []
    for trang in range(1, 60):
        j = requests.get(G + "/payments/admin/payouts", headers=admin, params={"lockedOnly": "true", "page": trang, "pageSize": 100}).json()
        khoa_het += j["items"]
        if not j["items"] or not j.get("hasMore"):
            break
    kiem("?lockedOnly=true: co lenh cua L1, KHONG co lenh cua L2, moi dong deu accountLocked = true",
         any(x["id"] == w1 for x in khoa_het) and all(x["id"] != w2 for x in khoa_het) and all(x["accountLocked"] is True for x in khoa_het),
         (len(khoa_het), [x["id"] for x in khoa_het][:5]))
    r = requests.get(G + "/payments/admin/payouts", headers=admin, params={"id": w1, "lockedOnly": "true", "status": "succeeded"}).json()
    kiem("?id bo qua status / lockedOnly: van mo dung lenh cua L1 (dang cho chi) kem trang thai khoa",
         r["total"] == 1 and r["items"][0]["id"] == w1 and r["items"][0]["accountLocked"] is True and r["items"][0]["status"] == "requested", r)
    r = requests.get(G + "/payments/admin/payouts", headers=admin, params={"id": w2, "lockedOnly": "true"}).json()
    kiem("?id + lockedOnly voi lenh cua tai khoan KHONG khoa → van tra lenh (id thang hon bo loc), accountLocked = false",
         r["total"] == 1 and r["items"][0]["id"] == w2 and r["items"][0]["accountLocked"] is False, r)
    r = requests.post(G + f"/users/admin/{L1['id']}/unblock", headers=admin)
    kiem("mo khoa L1 → cot khoa tro ve false va khong con trong ?lockedOnly",
         r.status_code == 200 and cho(lambda: (tim_lenh(w1) or {}).get("accountLocked") is False, 40)
         and all(x["id"] != w1 for x in requests.get(G + "/payments/admin/payouts", headers=admin, params={"lockedOnly": "true", "pageSize": 100}).json()["items"]),
         tim_lenh(w1))
    chi_tien_rut(w1)
    chi_tien_rut(w2)
    kiem("don dep: hai lenh da chuyen khoan → completed", cho(lambda: all(sql("ledger", f"select state from withdrawals where id='{w}'") == "Completed" for w in (w1, w2)), 40))

    # =================================================================================
    print("\n[2] Han link xem file: bai test dau vao + phien cong link song bang han bai / phien; link thuong het han dung storage.view_link_ttl")
    dat_va_cho("storage.view_link_ttl", 10, ("project", "gate"))
    dat("gate.countdown", 0)
    dat("gate.cache_refresh_interval", 2)
    cho_moi_noi_doc_lai_setting(G, admin)
    anh = [h.anh_mau(f"hl-{m}.png", m, 40, 20) for m in ("navy", "olive", "maroon", "silver", "teal")]
    tap_nhan = {"modality": "image", "tools": [{"name": "lop", "kind": "classification", "classes": ["a", "b"]}]}

    # ---- bai test dau vao ----
    DK = {"minLevel": None, "minReputation": None, "requireEntranceTest": True, "entranceQuestionCount": 2, "entrancePassPercent": 100}
    T, _, mau_t = h.du_an(biz, "han link bai test", "image", tap_nhan, files=anh[:4], dieu_kien=DK)
    ten_anh = sorted(mau_t)
    r = requests.post(G + f"/projects/{T}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": mau_t[ten_anh[i]]["id"], "purpose": "entranceTest", "expectedPayload": {"lop": {"labelIds": ["a"]}}} for i in (0, 1)]})
    kiem("them 2 cau bai test dau vao", r.status_code == 200, r.text)
    publish_va_duyet(biz, T)
    lab = dang_ky(["labeler"], "hl-lab")
    at = requests.post(G + f"/projects/{T}/entrance-test/attempts", headers=lab["h"])
    kiem("labeler bat dau bai test dau vao: 2 cau co link file qua gateway", at.status_code in (200, 201)
         and len(at.json()["questions"]) == 2 and all("/media/v/" in (q.get("fileUrl") or "") for q in at.json()["questions"]), at.text[:300])
    link_test = [q["fileUrl"] for q in at.json()["questions"]]
    kiem("link bai test xem duoc ngay", all(tai(u).status_code == 200 for u in link_test))
    link_chu = requests.get(G + f"/projects/{T}/samples?pageSize=10", headers=biz["h"]).json()["items"][0]["fileUrl"]
    kiem("link thuong (chu du an xem mau) xem duoc ngay", tai(link_chu).status_code == 200)

    # ---- phien cong link (anh) ----
    don_cong_link_khac()
    G2, _, mau_g = h.du_an(biz, "han link cong link", "image", tap_nhan, files=anh, suat=3)
    ten_g = sorted(mau_g)
    requests.patch(G + f"/projects/{G2}", headers=biz["h"], json={"channels": {
        "allowProfessional": True, "allowLinkGateway": True, "allowCollaborative": False, "gateBudgetVnd": 20000}}).raise_for_status()
    r = requests.post(G + f"/projects/{G2}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": mau_g[ten_g[i]]["id"], "purpose": "qualityCheck", "expectedPayload": {"lop": {"labelIds": ["a"]}}} for i in (0, 1)]})
    kiem("them 2 cau vang cho du an cong link anh", r.status_code == 200, r.text)
    publish_va_duyet(biz, G2)
    kiem("gate nap du an anh vao bo nho", cho(lambda: (lambda p: p is not None and p["status"] == "Running" and p["goldItems"] == 2)(cong(G2)), 60), cong(G2))
    sh, lk = tao_nguoi_chia_se("hl-sh", f"https://example.com/han-link-{TAG}")
    ss = cho(lambda: (lambda x: x.json() if x.status_code == 200 and x.json().get("questions") else None)(phien(lk["code"], ip_moi())), 40)
    kiem("phien cong link: moi cau co link file anh qua gateway", ss is not None and all("/media/v/" in (q.get("fileUrl") or "") for q in ss["questions"]), ss)
    link_phien = [q["fileUrl"] for q in (ss or {"questions": []})["questions"]]
    kiem("link phien xem duoc ngay", all(tai(u).status_code == 200 for u in link_phien) and bool(link_phien))

    time.sleep(14)   # qua storage.view_link_ttl (10 giay)
    r = tai(link_chu)
    kiem("qua 10 giay: link thuong het han → 410 link_het_han", r.status_code == 410 and code(r) == "link_het_han", (r.status_code, r.text[:200]))
    kiem("qua 10 giay: link BAI TEST van song (song bang han bai, khong theo storage.view_link_ttl)",
         all(tai(u).status_code == 200 for u in link_test), [tai(u).status_code for u in link_test])
    kiem("qua 10 giay: link PHIEN CONG LINK van song (song bang han phien)",
         all(tai(u).status_code == 200 for u in link_phien), [tai(u).status_code for u in link_phien])
    xin_lai = requests.get(G + f"/projects/{T}/samples?pageSize=10", headers=biz["h"]).json()["items"][0]["fileUrl"]
    kiem("xin lai link thuong tu API → xem duoc (link moi)", tai(xin_lai).status_code == 200)

    for p in (G2, T):
        requests.post(G + f"/projects/{p}/pause", headers=biz["h"])
        cho(lambda p=p: requests.post(G + f"/projects/{p}/cancel", headers=biz["h"], json={"reason": "e2e don dep"}).status_code == 200, 30, 1)
finally:
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e chi rut va han link: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
