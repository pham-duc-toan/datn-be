# E2E GUI DUYET LAI (kien truc 3.71: C15 + C16):
#   admin tu choi → du an ve NHAP kem ly do, ky quy lan do duoc hoan; sua → gui duyet lai (lan 2) → ky quy theo TUNG lan
#   (project_escrows khoa (du an, lan), chi mot ky quy hieu luc); nguoi thue "Huy gui duyet" ve Nhap + hoan; rut ngay luc
#   Cho ky quy (ledger xu ly dung moi thu tu); qua han cho duyet → worker dua ve Nhap + hoan + thong bao; "Huy du an" sai
#   trang thai → 409 (dang gui duyet phai dung Huy gui duyet); du an tu choi roi huy → xoa han duoc.
# Chay: python e2e_gui_duyet_lai.py   (stack demo: E2E_PROFILE=demo)
import os, sys, time
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403

GIA = 10000
SUAT = 3
LY_DO = "Cau hoi chua ro rang, can viet lai"


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def nap(u, so):
    nap_chuyen_khoan(u, so)
    assert cho(lambda: vi(u)["businessAvailableVnd"] >= so, 30), vi(u)


def ky_quy_khadung(u):
    return vi(u)["businessAvailableVnd"]


def du_an(pid, chu):
    return requests.get(G + f"/projects/{pid}", headers=chu["h"]).json()


def trang_thai(pid, chu):
    return du_an(pid, chu)["status"]


def ky_quy(pid):
    """["1:Returned", "2:Active", ...] — cac dong project_escrows cua du an, theo lan gui."""
    return sql("ledger", f"select submission_round || ':' || state from project_escrows where project_id='{pid}' order by submission_round").split()


def so_ky_quy_hieu_luc(pid):
    return sql("ledger", f"select count(*) from project_escrows where project_id='{pid}' and state <> 'Returned'")


def tb(u):
    return [(x["title"], x["body"]) for x in requests.get(G + "/notifications/me?pageSize=100", headers=u["h"]).json()["items"]]


def dem_tb(u, tieu_de):
    return sum(1 for t, _ in tb(u) if t == tieu_de)


def gui_duyet(chu, pid):
    """Bam Dang: 200 roi doi ky quy xong → cho duyet. Tra ProjectResponse."""
    r = requests.post(G + f"/projects/{pid}/publish", headers=chu["h"])
    assert r.status_code == 200, r.text
    assert cho(lambda: trang_thai(pid, chu) == "pendingApproval", 40), du_an(pid, chu)
    return du_an(pid, chu)


try:
    biz = dang_ky(["business"], "gd-biz")
    nap(biz, 2_000_000)
    W0 = ky_quy_khadung(biz)
    P, _ = tao_du_an(biz, "gui duyet lai", {f"m{i}": f"Mau gui duyet {i} {TAG}" for i in range(1, 6)}, thuong=GIA, suat=SUAT)
    khong_tu_dong(P)
    CP = requests.get(G + f"/projects/{P}/readiness", headers=biz["h"]).json()["estimatedCostVnd"]
    kiem("chi phi ky quy uoc tinh > 0 va nho hon so du", 0 < CP < W0, (CP, W0))

    # =================================================================================
    print("\n[1] Gui duyet lan 1: giu ky quy; dang gui duyet thi 'Huy du an' bi tu choi, chi co 'Huy gui duyet'")
    p = gui_duyet(biz, P)
    kiem("lan gui 1, cho duyet", p["status"] == "pendingApproval" and p["submissionRound"] == 1, p)
    kiem("vi bi tru dung ky quy lan 1", cho(lambda: ky_quy_khadung(biz) == W0 - CP, 30), (ky_quy_khadung(biz), W0 - CP))
    kiem("ledger: ky quy lan 1 dang giu (1 dong, khong Returned)", ky_quy(P) == ["1:Active"] or so_ky_quy_hieu_luc(P) == "1", ky_quy(P))
    can = p["can"]
    kiem("khoi can: 'Huy gui duyet' mo, 'Huy du an' dong kem cau chi sang 'Huy gui duyet'",
         can["withdrawSubmission"]["allowed"] is True and can["cancel"]["allowed"] is False
         and "Huỷ gửi duyệt" in (can["cancel"].get("reason") or ""), (can["withdrawSubmission"], can["cancel"]))
    r = requests.post(G + f"/projects/{P}/cancel", headers=biz["h"], json={"reason": "e2e"})
    kiem("'Huy du an' luc cho duyet → 409 dang_gui_duyet_dung_huy_gui_duyet",
         r.status_code == 409 and code(r) == "dang_gui_duyet_dung_huy_gui_duyet", r.text)
    r = requests.post(G + f"/projects/{P}/reject", headers=admin, json={"reason": ""})
    kiem("admin tu choi KHONG ly do → 400 thieu_ly_do (du an van cho duyet)",
         r.status_code == 400 and code(r) == "thieu_ly_do" and trang_thai(P, biz) == "pendingApproval", r.text)

    # =================================================================================
    print("\n[2] Admin tu choi (C15): ve NHAP kem ly do, hoan ky quy lan 1, thong bao nguoi thue; sua duoc")
    r = requests.post(G + f"/projects/{P}/reject", headers=admin, json={"reason": LY_DO})
    kiem("admin tu choi co ly do → 200, du an ve 'draft' (khong dong han 'cancelled')",
         r.status_code == 200 and r.json()["status"] == "draft", r.text)
    p = du_an(P, biz)
    kiem("Nhap kem ly do (statusReason) + returnedBy = admin_rejected, van o lan gui 1",
         p["statusReason"] == LY_DO and p["returnedBy"] == "admin_rejected" and p["submissionRound"] == 1, p)
    kiem("vi hoan du ky quy lan 1", cho(lambda: ky_quy_khadung(biz) == W0, 30), (ky_quy_khadung(biz), W0))
    kiem("ledger: ky quy lan 1 'Returned', khong con ky quy hieu luc",
         cho(lambda: ky_quy(P) == ["1:Returned"], 30), ky_quy(P))
    kiem("thong bao nguoi thue: 'Du an bi tu choi' kem ly do + 'da ve Nhap, ky quy da hoan'",
         cho(lambda: any(t == "Dự án bị từ chối" and LY_DO in b and "đã về Nháp" in b for t, b in tb(biz)), 30), tb(biz)[:3])
    kiem("khoi can: sua duoc, publish duoc, khong con 'Huy gui duyet'",
         p["can"]["editInfo"]["allowed"] and p["can"]["publish"]["allowed"] and not p["can"]["withdrawSubmission"]["allowed"], p["can"])
    r = requests.post(G + f"/projects/{P}/withdraw-submission", headers=biz["h"])
    kiem("'Huy gui duyet' luc Nhap → 409", r.status_code == 409, r.text)
    r = requests.post(G + f"/projects/{P}/approve", headers=admin)
    kiem("admin duyet du an dang Nhap → 409", r.status_code == 409, r.text)
    r = requests.patch(G + f"/projects/{P}", headers=biz["h"], json={"info": {"name": f"[e2e-gd] sua sau tu choi {TAG}", "description": "da sua", "visibility": "public"}})
    kiem("nguoi thue sua du an sau khi bi tu choi → 200", r.status_code == 200, r.text)

    # =================================================================================
    print("\n[3] Gui duyet LAI (lan 2): ky quy theo tung lan, ly do cu bi xoa")
    p = gui_duyet(biz, P)
    kiem("lan gui 2: cho duyet, ly do tu choi + returnedBy bi xoa", p["submissionRound"] == 2 and p["statusReason"] is None and p["returnedBy"] is None, p)
    kiem("vi bi tru dung ky quy MOT lan (khong dong moi bi bo qua do 'da ky quy tu truoc')",
         cho(lambda: ky_quy_khadung(biz) == W0 - CP, 30), (ky_quy_khadung(biz), W0 - CP))
    kiem("ledger: lan 1 Returned, lan 2 dang giu — chi MOT ky quy hieu luc",
         cho(lambda: ky_quy(P) == ["1:Returned", "2:Active"], 30) and so_ky_quy_hieu_luc(P) == "1", ky_quy(P))
    so_du_tk = sql("ledger", f"select balance from accounts where code='escrow:project:{P}'")
    kiem("tai khoan ky quy cua du an chi giu tien lan 2 (= chi phi, khong cong don hai lan)", so_du_tk == str(CP), (so_du_tk, CP))

    # =================================================================================
    print("\n[4] Nguoi thue 'Huy gui duyet' (C16): ve Nhap, hoan ky quy, khong thong bao tu choi")
    truoc_tb = dem_tb(biz, "Dự án bị từ chối")
    r = requests.post(G + f"/projects/{P}/withdraw-submission", headers=biz["h"])
    kiem("rut gui duyet luc Cho duyet → 200, ve Nhap", r.status_code == 200 and r.json()["status"] == "draft", r.text)
    p = du_an(P, biz)
    kiem("returnedBy = owner_withdrew, khong co ly do, van lan gui 2", p["returnedBy"] == "owner_withdrew" and p["statusReason"] is None and p["submissionRound"] == 2, p)
    kiem("hoan du ky quy lan 2 ve vi; ledger lan 2 Returned, khong con ky quy hieu luc",
         cho(lambda: ky_quy_khadung(biz) == W0 and ky_quy(P) == ["1:Returned", "2:Returned"] and so_ky_quy_hieu_luc(P) == "0", 30),
         (ky_quy_khadung(biz), ky_quy(P)))
    time.sleep(3)
    kiem("nguoi thue tu rut thi KHONG co thong bao 'bi tu choi' moi", dem_tb(biz, "Dự án bị từ chối") == truoc_tb, tb(biz)[:3])

    # =================================================================================
    print("\n[5] Rut NGAY sau khi gui (co the con Cho ky quy): ledger xu ly dung moi thu tu, khong giu tien cho lan da rut")
    r = requests.post(G + f"/projects/{P}/publish", headers=biz["h"])
    kiem("gui duyet lan 3 → 200", r.status_code == 200 and r.json()["submissionRound"] == 3, r.text)
    r = requests.post(G + f"/projects/{P}/withdraw-submission", headers=biz["h"])
    kiem("rut ngay (Cho ky quy hoac Cho duyet) → 200, ve Nhap", r.status_code == 200 and r.json()["status"] == "draft", r.text)
    kiem("vi ve du, ledger khong con ky quy hieu luc nao (lan 3 'Returned' du event toi truoc hay sau)",
         cho(lambda: ky_quy_khadung(biz) == W0 and so_ky_quy_hieu_luc(P) == "0" and ky_quy(P)[-1:] == ["3:Returned"], 40),
         (ky_quy_khadung(biz), ky_quy(P)))
    time.sleep(3)
    kiem("de yen them vai giay: van khong ky quy hieu luc nao, vi van du (event ky quy toi muon bi bo qua)",
         ky_quy_khadung(biz) == W0 and so_ky_quy_hieu_luc(P) == "0", (ky_quy_khadung(biz), ky_quy(P)))

    # =================================================================================
    print("\n[6] Qua han cho duyet (project.approval_timeout): worker dua ve Nhap + hoan + thong bao")
    dat_va_cho("project.approval_scan_interval", 10, ("project",))
    p = gui_duyet(biz, P)
    kiem("gui duyet lan 4", p["submissionRound"] == 4 and cho(lambda: ky_quy_khadung(biz) == W0 - CP, 30), p)
    sql("project", f"update projects set submitted_for_approval_at = now() - interval '4 days' where id='{P}'")
    kiem("worker quet: qua han (4 ngay > 3 ngay) → ve Nhap, returnedBy = approval_expired",
         cho(lambda: trang_thai(P, biz) == "draft", 60) and du_an(P, biz)["returnedBy"] == "approval_expired", du_an(P, biz))
    kiem("hoan ky quy lan 4", cho(lambda: ky_quy_khadung(biz) == W0 and so_ky_quy_hieu_luc(P) == "0", 30), (ky_quy_khadung(biz), ky_quy(P)))
    kiem("thong bao 'Du an cho duyet qua han' (da ve Nhap, ky quy da hoan)",
         cho(lambda: any(t == "Dự án chờ duyệt quá hạn" and "đã về Nháp" in b for t, b in tb(biz)), 30), tb(biz)[:3])
    dat_va_cho("project.approval_scan_interval", GOC["project.approval_scan_interval"], ("project",))

    # =================================================================================
    print("\n[7] Duyet that (lan 5) roi huy sai trang thai → 409")
    p = gui_duyet(biz, P)
    requests.post(G + f"/projects/{P}/approve", headers=admin).raise_for_status()
    kiem("duyet lan 5 → running", cho(lambda: trang_thai(P, biz) == "running", 30), trang_thai(P, biz))
    p = du_an(P, biz)
    kiem("ledger: 4 lan truoc Returned, lan 5 dang giu (Active) — chi MOT hieu luc",
         cho(lambda: ky_quy(P) == ["1:Returned", "2:Returned", "3:Returned", "4:Returned", "5:Active"], 30), ky_quy(P))
    r = requests.post(G + f"/projects/{P}/withdraw-submission", headers=biz["h"])
    kiem("'Huy gui duyet' khi du an dang chay → 409", r.status_code == 409, r.text)
    kiem("khoi can: dang chay → withdrawSubmission dong", p["can"]["withdrawSubmission"]["allowed"] is False, p["can"]["withdrawSubmission"])
    r = requests.post(G + f"/projects/{P}/cancel", headers=biz["h"], json={"reason": "e2e"})
    kiem("'Huy du an' khi dang chay (chua tam dung) → 409", r.status_code == 409, r.text)
    r = requests.post(G + f"/projects/{P}/reject", headers=admin, json={"reason": "muon"})
    kiem("admin tu choi du an da duyet / dang chay → 409", r.status_code == 409, r.text)
    kiem("vi van bi tru ky quy lan 5 (cac lan 'Returned' khong tru chong)", ky_quy_khadung(biz) == W0 - CP, (ky_quy_khadung(biz), W0 - CP))
    # Don dep: tam dung roi huy (chua co bai nop) → hoan ky quy lan 5, khong de du an chay tiep tren stack demo.
    requests.post(G + f"/projects/{P}/pause", headers=biz["h"]).raise_for_status()
    j = cho(lambda: (lambda x: x.json() if x.status_code == 200 else None)(
        requests.post(G + f"/projects/{P}/cancel", headers=biz["h"], json={"reason": "e2e don dep"})), 30, 1)
    kiem("tam dung roi huy du an (chua co bai nop) → cancelled, hoan ky quy lan 5",
         j is not None and j["status"] == "cancelled" and cho(lambda: ky_quy_khadung(biz) == W0, 30), (j, ky_quy_khadung(biz), W0))

    # =================================================================================
    print("\n[8] Du an bi tu choi roi huy → xoa han duoc (ky quy Nhap = 0, tien da hoan)")
    Q, _ = tao_du_an(biz, "tu choi roi huy", {f"q{i}": f"Mau huy {i} {TAG}" for i in range(1, 4)}, thuong=GIA, suat=SUAT)
    truoc = ky_quy_khadung(biz)
    gui_duyet(biz, Q)
    requests.post(G + f"/projects/{Q}/reject", headers=admin, json={"reason": "Khong phu hop"}).raise_for_status()
    kiem("bi tu choi → Nhap, vi hoan du", cho(lambda: trang_thai(Q, biz) == "draft" and ky_quy_khadung(biz) == truoc, 30), (trang_thai(Q, biz), ky_quy_khadung(biz), truoc))
    r = requests.post(G + f"/projects/{Q}/cancel", headers=biz["h"], json={"reason": "bo"})
    kiem("'Huy du an' luc Nhap → 200 cancelled", r.status_code == 200 and r.json()["status"] == "cancelled", r.text)
    kiem("huy khong hoan them dong nao (da hoan tu truoc)", ky_quy_khadung(biz) == truoc, (ky_quy_khadung(biz), truoc))
    r = requests.delete(G + f"/projects/{Q}", headers=biz["h"])
    kiem("xoa du an da huy chua tung chay → 204, mo lai → 404", r.status_code == 204 and requests.get(G + f"/projects/{Q}", headers=biz["h"]).status_code == 404, r.text)
finally:
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e gui duyet lai: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
