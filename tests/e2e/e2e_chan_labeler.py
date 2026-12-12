# E2E CHAN LABELER (kien truc 3.68 + 3.74: C25, C26, chan qua "Danh sach labeler"):
#   [1] 3 labeler nop bai → nguoi thue CHAN 1 nguoi khi du an con chay → bai cua nguoi do bi huy (voidedByOwner), khong
#       vao ket qua / so da so / khong thuong; 2 bai con lai cham dung; "Bai lam cua toi" van co dong bai nhung ten du an null;
#       du an bien mat voi nguoi bi chan (danh sach, mo theo id, vao lai); thong bao dung mot lan.
#   [2] Chan luc du an DANG CHAM → 409 dang_cham_khong_chan_duoc (can.blockMember tat); cham xong thi chan duoc, bai giu nguyen.
#   [3] Chan qua "Danh sach labeler" tren 4 du an (Dang chay / Tam dung / Dang cham / Hoan thanh): dung luat tung trang thai
#       (Dang cham: van chan nhung bai da nop VAN DUOC TINH), nguoi bi chan nhan DUNG MOT thong bao gop.
# Phan "Dang cham" can tat quality-svc de du an dung o trang thai cham (chi stack demo: E2E_PROFILE=demo); dev thi bo qua.
# Chay: python e2e_chan_labeler.py   (stack demo: E2E_PROFILE=demo; chay mot minh, khong song song bo khac)
import os, subprocess, sys, time
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import TIEN_TO_CONTAINER  # noqa: E402

DEMO = os.environ.get("E2E_PROFILE", "dev").lower() == "demo"
QUALITY = f"{TIEN_TO_CONTAINER}quality"
GIA = 10000
SUAT = 5
VANG = [("v1", "a", "qualityCheck"), ("v2", "b", "qualityCheck")]
TIEU_DE_CHAN_DU_AN = "Bạn đã bị chặn khỏi dự án"
TIEU_DE_CHAN_DANH_SACH = "Bạn đã bị người thuê chặn"


def docker(*lenh):
    subprocess.run(["docker", *lenh], check=True, capture_output=True)


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def nap(u, so):
    nap_chuyen_khoan(u, so)
    assert cho(lambda: vi(u)["businessAvailableVnd"] >= so, 30), vi(u)


def mau_du_an(tien_to, so_that=4):
    """{ten: van ban}: so_that cau that (dap an a) + 2 cau vang (v1 → a, v2 → b). Van ban rieng tung du an (khong trung noi dung)."""
    mau = {f"t{i}": f"{tien_to} cau {i} {TAG}" for i in range(1, so_that + 1)}
    mau["v1"] = f"{tien_to} vang 1 {TAG}"
    mau["v2"] = f"{tien_to} vang 2 {TAG}"
    return mau


def dap_an(text):
    return "b" if " vang 2 " in text else "a"


def du_an_moi(chu, ten, so_that=4):
    """Tao + dang + duyet mot du an chan thu nghiem; tra pid. Khong de mo phong "du suat thi dong" tu ket thuc du an."""
    pid, _ = tao_du_an(chu, ten, mau_du_an(ten, so_that), thuong=GIA, suat=SUAT, vang=VANG)
    publish_va_duyet(chu, pid)
    khong_tu_dong(pid)
    return pid


def nop_dung(u, pid):
    """Vao du an + lam dung het + nop. Tra attemptId."""
    tham_gia(u, pid)
    b, r = lam_bai(u, pid, dap_an)
    assert r.status_code == 200, r.text
    return b["attemptId"]


def trang_thai(chu, pid):
    return requests.get(G + f"/projects/{pid}", headers=chu["h"]).json()["status"]


def tien_do(chu, pid):
    return requests.get(G + f"/tasks/projects/{pid}/progress", headers=chu["h"]).json()


def thanh_vien(chu, pid):
    return {m["userId"]: m for m in requests.get(G + f"/projects/{pid}/members", headers=chu["h"]).json()}


def tb(u):
    return [(x["title"], x["body"]) for x in requests.get(G + "/notifications/me?pageSize=100", headers=u["h"]).json()["items"]]


def dem_tb(u, tieu_de):
    return sum(1 for t, _ in tb(u) if t == tieu_de)


def co_trong_danh_sach(u, pid):
    """GET /projects (mac dinh) lat het cac trang xem du an co hien voi nguoi nay khong."""
    for trang in range(1, 40):
        j = requests.get(G + "/projects", headers=u["h"], params={"page": trang, "pageSize": 100}).json()
        if any(x["id"] == pid for x in j["items"]):
            return True
        if trang * 100 >= j.get("total", 0) or not j["items"]:
            return False
    return False


def kha_dung(u):
    return vi(u).get("availableVnd", 0)


try:
    biz = dang_ky(["business"], "cl-biz")
    nap(biz, 2_000_000)
    L1, L2, L3 = (dang_ky(["labeler"], f"cl-l{i}") for i in (1, 2, 3))

    # =================================================================================
    print("\n[1] Chan khi du an DANG CHAY (C26): huy ca bai da nop; 2 bai con lai cham dung (C25: bai cua toi giu dong)")
    A = du_an_moi(biz, "chan-chay")
    a1, a2, a3 = nop_dung(L1, A), nop_dung(L2, A), nop_dung(L3, A)
    kiem("3 labeler da nop bai", tien_do(biz, A)["submitted"] == 3, tien_do(biz, A))
    kiem("truoc khi chan: L3 xem duoc du an (200), thay du an trong danh sach",
         requests.get(G + f"/projects/{A}", headers=L3["h"]).status_code == 200 and co_trong_danh_sach(L3, A))

    r = requests.post(G + f"/projects/{A}/members/{L3['id']}/block", headers=biz["h"])
    kiem("chu du an chan L3 luc dang chay → 200, trang thai blocked", r.status_code == 200 and r.json()["state"] == "blocked", r.text)
    td = tien_do(biz, A)
    kiem("tien do: 2 bai da nop con tinh, 1 bai bi huy do chu chan (voidedByOwner), khong dem vao da nop",
         td["submitted"] == 2 and td["voidedByOwner"] == 1, td)

    b3 = bai_cua_toi(L3, A)
    kiem("C25: 'Bai lam cua toi' cua L3 VAN CO dong bai nay, state voidedByOwner",
         b3 is not None and b3["state"] == "voidedByOwner" and b3["attemptId"] == a3, b3)
    kiem("C25: ten du an null + projectAvailable false (du an da chan nguoi nay) nhung van du so lieu bai",
         b3 is not None and b3.get("projectName") is None and b3["projectAvailable"] is False
         and b3["questionCount"] > 0 and b3["rewardVnd"] == GIA, b3)
    b1 = bai_cua_toi(L1, A)
    kiem("C25: nguoi KHONG bi chan van thay ten du an va projectAvailable true",
         b1 is not None and b1.get("projectName") and b1["projectAvailable"] is True, b1)
    r = requests.get(G + f"/tasks/attempts/{a3}", headers=L3["h"])
    kiem("mo noi dung bai bi huy → 403 bai_bi_huy_do_chan", r.status_code == 403 and code(r) == "bai_bi_huy_do_chan", r.text)
    r = requests.get(G + f"/projects/{A}", headers=L3["h"])
    kiem("du an chan nguoi nay: mo theo id → 404 (khong con la du an cua nguoi do)", r.status_code == 404, (r.status_code, r.text[:200]))
    kiem("du an chan nguoi nay: khong con trong GET /projects", not co_trong_danh_sach(L3, A))
    kiem("L1 van thay du an (200) va trong danh sach", requests.get(G + f"/projects/{A}", headers=L1["h"]).status_code == 200 and co_trong_danh_sach(L1, A))
    r = requests.post(G + f"/projects/{A}/join", headers=L3["h"])
    kiem("L3 tu vao lai → 404 (khong 409 bi_chan: du an da an voi nguoi bi chan)", r.status_code == 404, (r.status_code, r.text[:200]))
    ls = requests.get(G + f"/annotations/attempts/{a3}/history", headers=biz["h"])
    hanh_dong = [x["action"] for x in ls.json()] if ls.status_code == 200 else []
    kiem("lich su bai bi huy: da nop roi bi huy (voided_by_owner)", hanh_dong == ["submitted", "voided_by_owner"], (ls.status_code, ls.text[:300]))
    kiem("L3 nhan thong bao 'da bi chan khoi du an' kem 'bai da nop khong duoc tinh'",
         cho(lambda: any(t == TIEU_DE_CHAN_DU_AN and "bài đã nộp không được tính" in b for t, b in tb(L3)), 30), tb(L3))

    ket_thuc_som(biz, A)
    g1, g2 = cho_cham(L1, A, 90), cho_cham(L2, A, 90)
    kiem("L1, L2 cham dung: dat + duoc thuong (2 bai < 3 → chi xet cau vang, ca hai dung 2/2)",
         g1 and g2 and g1["passed"] and g2["passed"] and g1["rewarded"] and g2["rewarded"]
         and g1["goldCorrect"] == 2 and g2["goldCorrect"] == 2, (g1, g2))
    kiem("L1, L2 nhan dung thuong vao vi", cho(lambda: kha_dung(L1) == GIA and kha_dung(L2) == GIA, 30), (vi(L1), vi(L2)))
    b3 = bai_cua_toi(L3, A)
    kiem("bai bi chan KHONG duoc cham: van voidedByOwner, passed / rewarded / gradedAt rong",
         b3["state"] == "voidedByOwner" and b3.get("passed") is None and b3.get("rewarded") is None and b3.get("gradedAt") is None, b3)
    time.sleep(3)
    kiem("L3 khong nhan dong thuong nao (du bai cua L3 tra loi dung het)", kha_dung(L3) == 0, vi(L3))
    kiem("ledger: dung 2 khoan thuong bai cho du an (L1, L2), khong co khoan cho L3",
         sql("ledger", f"select count(*) from earnings where project_id='{A}' and kind='ProjectReward'") == "2",
         sql("ledger", f"select kind, count(*) from earnings where project_id='{A}' group by kind"))
    nhan = requests.get(G + f"/annotations/projects/{A}?pageSize=200", headers=biz["h"]).json()["items"]
    chap_nhan = [x for x in nhan if x["status"] == "accepted"]
    kiem("ket qua: chi nhan cua L1, L2 duoc chot (2 bai x 4 cau that = 8), khong nhan nao cua L3",
         len(chap_nhan) == 8 and {x["labelerId"] for x in chap_nhan} == {L1["id"], L2["id"]}, (len(chap_nhan), {x["labelerId"] for x in chap_nhan}))
    kiem("nhan cua L3 (neu con trong kho) deu o trang thai excluded, khong co nhan nao accepted / submitted",
         all(x["status"] == "excluded" for x in nhan if x["labelerId"] == L3["id"]),
         [x["status"] for x in nhan if x["labelerId"] == L3["id"]])
    kq = requests.get(G + f"/annotations/projects/{A}/results", headers=biz["h"]).json()
    ds_kq = kq.get("samples", kq.get("items", []))
    kiem("ket qua gop: moi cau that chi co 2 nguoi ung ho (khong tinh L3)", len(ds_kq) == 4 and all(s["approvedCount"] == 2 for s in ds_kq), str(kq)[:400])
    tq = requests.get(G + f"/quality/projects/{A}/summary", headers=biz["h"]).json()
    kiem("quality chi cham 2 bai (khong co bai cua L3), 2 bai dat", tq.get("attemptsGraded") == 2 and tq.get("attemptsPassed") == 2, tq)
    kiem("thong bao chan chi gui dung MOT lan", dem_tb(L3, TIEU_DE_CHAN_DU_AN) == 1, tb(L3))

    # =================================================================================
    print("\n[2] Chan luc du an DANG CHAM → 409; cham xong thi chan duoc va bai giu nguyen (Hoan thanh: chi chan)")
    if not DEMO:
        print("  SKIP phan dang cham: can tat quality-svc (docker) — chi chay o stack demo (E2E_PROFILE=demo)")
    else:
        B = du_an_moi(biz, "chan-cham")
        nop_dung(L1, B)
        nop_dung(L2, B)
        docker("stop", QUALITY)
        try:
            ket_thuc_som(biz, B)
            kiem("quality tat: du an o lai trang thai 'grading'", trang_thai(biz, B) == "grading", trang_thai(biz, B))
            ct = requests.get(G + f"/projects/{B}", headers=biz["h"]).json()
            kiem("khoi can: nut Chan tat (can.blockMember.allowed = false, co ma + cau giai thich)",
                 ct["can"]["blockMember"]["allowed"] is False and ct["can"]["blockMember"]["code"] == "dang_cham_khong_chan_duoc"
                 and ct["can"]["blockMember"]["reason"], ct["can"]["blockMember"])
            r = requests.post(G + f"/projects/{B}/members/{L2['id']}/block", headers=biz["h"])
            kiem("chan L2 luc dang cham → 409 dang_cham_khong_chan_duoc kem cau thong bao",
                 r.status_code == 409 and code(r) == "dang_cham_khong_chan_duoc" and "đang chấm" in r.text, (r.status_code, r.text[:300]))
            kiem("L2 van la thanh vien dang hoat dong, bai van 'submitted'",
                 thanh_vien(biz, B)[L2["id"]]["state"] == "active" and bai_cua_toi(L2, B)["state"] == "submitted",
                 (thanh_vien(biz, B)[L2["id"]]["state"], bai_cua_toi(L2, B)))
        finally:
            docker("start", QUALITY)
        kiem("quality chay lai → du an cham xong (completed)", cho(lambda: trang_thai(biz, B) == "completed", 150), trang_thai(biz, B))
        x2 = cho_cham(L2, B, 90)
        kiem("bai L2 duoc cham: dat + duoc thuong", x2 and x2["passed"] and x2["rewarded"], x2)
        r = requests.post(G + f"/projects/{B}/members/{L2['id']}/block", headers=biz["h"])
        kiem("cham xong → chan L2 duoc (200)", r.status_code == 200 and r.json()["state"] == "blocked", r.text)
        x2b = bai_cua_toi(L2, B)
        kiem("Hoan thanh: chi chan — bai da cham giu nguyen (state submitted, passed, rewarded)",
             x2b["state"] == "submitted" and x2b["passed"] is True and x2b["rewarded"] is True, x2b)
        kiem("L2 khong mat tien thuong cua du an da hoan thanh", cho(lambda: kha_dung(L2) == 2 * GIA, 30), vi(L2))

    # =================================================================================
    print("\n[3] Chan qua 'Danh sach labeler' (3.74 B): cung luat theo TUNG trang thai du an, mot thong bao gop")
    biz2 = dang_ky(["business"], "cl-biz2")
    nap(biz2, 3_000_000)
    X = dang_ky(["labeler"], "cl-x")
    ten_du_an = ["chay", "tam-dung", "xong"] + (["cham"] if DEMO else [])
    P = {ten: du_an_moi(biz2, "ds-" + ten) for ten in ten_du_an}
    att = {ten: nop_dung(X, pid) for ten, pid in P.items()}

    # Hoan thanh: ket thuc som + cham xong (khi quality con chay).
    ket_thuc_som(biz2, P["xong"])
    kiem("du an 'xong': cham xong, X dat", cho(lambda: trang_thai(biz2, P["xong"]) == "completed", 90)
         and (cho_cham(X, P["xong"], 60) or {}).get("passed") is True, trang_thai(biz2, P["xong"]))
    kiem("X nhan thuong cua du an 'xong'", cho(lambda: kha_dung(X) == GIA, 30), vi(X))
    requests.post(G + f"/projects/{P['tam-dung']}/pause", headers=biz2["h"]).raise_for_status()
    kiem("du an 'tam-dung' dang Tam dung", cho(lambda: trang_thai(biz2, P["tam-dung"]) == "paused", 20), trang_thai(biz2, P["tam-dung"]))
    try:
        if DEMO:
            docker("stop", QUALITY)
            ket_thuc_som(biz2, P["cham"])
            kiem("du an 'cham' dung o trang thai grading (quality tat)", trang_thai(biz2, P["cham"]) == "grading", trang_thai(biz2, P["cham"]))
        r = requests.put(G + f"/projects/labeler-lists/{X['id']}", headers=biz2["h"], json={"kind": "blocked", "note": "e2e chan danh sach"})
        kiem(f"dua X vao danh sach chan → 200, chan o ca {len(P)} du an dang tham gia (Dang cham khong tu choi ca lenh)",
             r.status_code == 200 and r.json()["affectedProjects"] == len(P), r.text)
        kiem("X o trang thai blocked trong MOI du an (ke ca Hoan thanh)",
             all(thanh_vien(biz2, pid)[X["id"]]["state"] == "blocked" for pid in P.values()),
             {ten: thanh_vien(biz2, pid)[X["id"]]["state"] for ten, pid in P.items()})
        kiem("Dang chay: bai da nop bi huy (voidedByOwner)", bai_cua_toi(X, P["chay"])["state"] == "voidedByOwner", bai_cua_toi(X, P["chay"]))
        kiem("Tam dung: bai da nop bi huy (voidedByOwner)", bai_cua_toi(X, P["tam-dung"])["state"] == "voidedByOwner", bai_cua_toi(X, P["tam-dung"]))
        kiem("Hoan thanh: chi chan — bai da cham giu nguyen (submitted, passed)",
             bai_cua_toi(X, P["xong"])["state"] == "submitted" and bai_cua_toi(X, P["xong"])["passed"] is True, bai_cua_toi(X, P["xong"]))
        if DEMO:
            bc = bai_cua_toi(X, P["cham"])
            kiem("Dang cham: VAN chan nhung bai da nop van duoc tinh (state submitted, khong bi huy)", bc["state"] == "submitted", bc)
        kiem("X nhan DUNG MOT thong bao gop 'bi nguoi thue chan' (nhac so du an + bai da nop o du an chua ket thuc khong duoc tinh)",
             cho(lambda: dem_tb(X, TIEU_DE_CHAN_DANH_SACH) >= 1, 30), tb(X))
        time.sleep(3)
        gop = [b for t, b in tb(X) if t == TIEU_DE_CHAN_DANH_SACH]
        kiem(f"dung 1 thong bao gop: '{len(P)} du an', 'bai da nop o cac du an chua ket thuc khong duoc tinh'",
             len(gop) == 1 and f"{len(P)} dự án" in gop[0] and "bài đã nộp ở các dự án chưa kết thúc không được tính" in gop[0], gop)
        kiem("KHONG co thong bao rieng tung du an (chan qua danh sach khong bao tung du an)", dem_tb(X, TIEU_DE_CHAN_DU_AN) == 0, tb(X))
        r = requests.put(G + f"/projects/labeler-lists/{X['id']}", headers=biz2["h"], json={"kind": "blocked", "note": "doi ghi chu"})
        kiem("chan lai (doi ghi chu): 200, khong chan them du an nao", r.status_code == 200 and r.json()["affectedProjects"] == 0, r.text)
        time.sleep(3)
        kiem("chan lai KHONG sinh them thong bao", dem_tb(X, TIEU_DE_CHAN_DANH_SACH) == 1, tb(X))
    finally:
        if DEMO:
            docker("start", QUALITY)
    if DEMO:
        kiem("quality chay lai → du an 'cham' cham xong", cho(lambda: trang_thai(biz2, P["cham"]) == "completed", 150), trang_thai(biz2, P["cham"]))
        bc = cho_cham(X, P["cham"], 90)
        kiem("bai da nop luc Dang cham VAN DUOC CHAM va duoc thuong (dat)", bc and bc["passed"] is True and bc["rewarded"] is True, bc)
        kiem("X co thuong cua 2 du an da cham (xong + cham), khong co thuong cua Dang chay / Tam dung",
             cho(lambda: kha_dung(X) == 2 * GIA, 30), vi(X))
    else:
        kiem("X chi co thuong cua du an da cham (xong), khong co cua Dang chay / Tam dung", kha_dung(X) == GIA, vi(X))
finally:
    if DEMO:
        try:
            docker("start", QUALITY)
        except subprocess.CalledProcessError:
            pass
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e chan labeler: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
