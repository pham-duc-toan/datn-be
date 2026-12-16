# E2E TONG THE — tu tao tai khoan + du an moi moi lan chay (khong phu thuoc du lieu seed).
# Phu (kien truc 3.18 — du an lam trung tam): xac thuc, nap tien, vong doi du an + saga ky quy theo suat,
# bai test dau vao, lam bai (luu / sua / bo trong / bo bai / het suat / BOLA), kiem dinh dang luc nop,
# cham ca du an + thuong bai dat, ket qua cham la cuoi cung (khong con khieu nai), chot du an NGAY → hoan suat thua, rut tien,
# setting gioi han (x, y, suat, thoi gian giu bai), tam dung / chan thanh vien / ket thuc som, va
# kiem tra tong (doi soat). Luong chinh chi tiet hon: e2e_du_an_trung_tam.py.
# Chay: python e2e_tong_the.py   (stack demo / CI: dat E2E_PROFILE=demo — xem moi_truong.py)
import hashlib
import os, sys, time, uuid
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import dat_cau_hoi_cong_cu  # noqa: E402
from tro_giup import *  # noqa: E402,F401,F403

try:
    # =================================================================================
    print("\n[1] Xac thuc: dang ky, dang nhap, refresh mot lan, dang xuat, vai tro")
    biz = dang_ky(["business"], "biz")
    biz2 = dang_ky(["business"], "biz2")
    lab = {f"lab{i}": dang_ky(["labeler"], f"lab{i}") for i in range(1, 5)}
    r = requests.post(G + "/auth/register", json={"email": biz["email"], "username": "u" + hashlib.sha1((biz["email"]).encode()).hexdigest()[:20], "password": PW, "displayName": "x", "roles": ["business"]})
    kiem("dang ky trung email → 409", r.status_code == 409, r.text)
    r = requests.post(G + "/auth/register", json={"email": f"e2e-{TAG}-adm@crowd.local", "username": "u" + hashlib.sha1((f"e2e-{TAG}-adm@crowd.local").encode()).hexdigest()[:20], "password": PW, "displayName": "x", "roles": ["admin"]})
    kiem("tu dang ky vai tro admin → 400", r.status_code == 400, r.text)
    r = requests.post(G + "/auth/register", json={"email": f"e2e-{TAG}-ngan@crowd.local", "username": "u" + hashlib.sha1((f"e2e-{TAG}-ngan@crowd.local").encode()).hexdigest()[:20], "password": "abc", "displayName": "x", "roles": ["labeler"]})
    kiem("mat khau qua ngan → 400", r.status_code == 400, r.text)
    kiem("sai mat khau → 401", login_raw(biz["email"], "SaiMatKhau@1").status_code == 401)
    kiem("email khong ton tai → 401 (cung thong bao)", login_raw(f"khong-co-{TAG}@crowd.local").status_code == 401)
    kiem("/me khong token → 401", requests.get(G + "/me").status_code == 401)
    kiem("/me token rac → 401", requests.get(G + "/me", headers={"Authorization": "Bearer abc.def.ghi"}).status_code == 401)
    me = requests.get(G + "/me", headers=lab["lab1"]["h"]).json()
    kiem("/me tra dung vai tro labeler", me["roles"] == ["labeler"], me)
    r = requests.post(G + "/auth/refresh", json={"refreshToken": lab["lab4"]["refresh"]})
    kiem("refresh → cap token moi", r.status_code == 200 and r.json()["refreshToken"] != lab["lab4"]["refresh"], r.text)
    moi = r.json()
    r = requests.post(G + "/auth/refresh", json={"refreshToken": lab["lab4"]["refresh"]})
    kiem("dung lai refresh token cu → 401 (dung mot lan)", r.status_code == 401, r.text)
    kiem("token moi dung duoc", requests.get(G + "/me", headers=hdr(moi["accessToken"])).status_code == 200)
    r = requests.post(G + "/auth/logout", json={"refreshToken": moi["refreshToken"]})
    kiem("dang xuat → 204", r.status_code == 204, r.text)
    kiem("refresh sau dang xuat → 401", requests.post(G + "/auth/refresh", json={"refreshToken": moi["refreshToken"]}).status_code == 401)

    # =================================================================================
    print("\n[2] Nap tien chuyen khoan (admin duyet), idempotency, phan quyen")
    k = "e2e-" + uuid.uuid4().hex
    r = requests.post(G + "/payments/deposits/manual", headers=dict(biz["h"], **{"Idempotency-Key": k}), json={"amountVnd": 3000000})
    kiem("tao lenh nap 3.000.000 (co noi dung chuyen khoan)", r.status_code == 200 and bool(r.json()["transferCode"]), r.text)
    intent = r.json()["intentId"]
    r2 = requests.post(G + "/payments/deposits/manual", headers=dict(biz["h"], **{"Idempotency-Key": k}), json={"amountVnd": 3000000})
    kiem("cung Idempotency-Key → cung lenh", r2.json()["intentId"] == intent, r2.text)
    kiem("labeler nap tien → 403 (RBAC)", requests.post(G + "/payments/deposits/manual", headers=dict(lab["lab1"]["h"], **{"Idempotency-Key": uuid.uuid4().hex}),
                                                    json={"amountVnd": 100000}).status_code == 403)
    r = requests.post(G + "/payments/deposits/manual", headers=dict(biz["h"], **{"Idempotency-Key": uuid.uuid4().hex}), json={"amountVnd": 0})
    kiem("nap 0 dong → 400", r.status_code == 400, r.text)
    r = requests.post(G + "/payments/deposits", headers=dict(biz["h"], **{"Idempotency-Key": uuid.uuid4().hex}), json={"amountVnd": 100000})
    kiem("nap qua cong ma khong chon cong → 400", r.status_code == 400, r.text)
    kiem("biz2 xem lenh nap cua biz → 404 (BOLA)", requests.get(G + f"/payments/deposits/{intent}", headers=biz2["h"]).status_code == 404)
    requests.post(G + f"/payments/deposits/{intent}/transferred", headers=biz["h"]).raise_for_status()
    kiem("nguoi thue tu duyet lenh nap → 403", requests.post(G + f"/payments/admin/deposits/{intent}/approve", headers=biz["h"], json={}).status_code == 403)
    ma_ck = "E2E-TT-" + uuid.uuid4().hex[:12]
    r = requests.post(G + f"/payments/admin/deposits/{intent}/approve", headers=admin, json={"bankTxnRef": ma_ck})
    kiem("admin doi chieu sao ke va duyet", r.status_code == 200 and r.json()["status"] == "succeeded", r.text)
    ok = cho(lambda: vi(biz)["businessAvailableVnd"] == 3000000, 20)
    kiem("ledger cong 3.000.000 vao vi nguoi thue", ok, vi(biz))
    r = requests.post(G + f"/payments/admin/deposits/{intent}/approve", headers=admin, json={"bankTxnRef": ma_ck})
    time.sleep(2)
    kiem("duyet lai cung lenh → bi chan, khong cong hai lan", r.status_code >= 400 and vi(biz)["businessAvailableVnd"] == 3000000, (r.text, vi(biz)))

    # =================================================================================
    print("\n[3] Vong doi du an: tao, gia CA DU AN, ky quy theo suat (saga), duyet, thieu tien")
    dat_va_cho("task.reaper_interval", 2, ("project",))
    MAU_A = {"s1": "Hang tot nhung giao cham", "s2": "Tuyet voi", "s3": "Qua te", "s4": "Rat hai long", "s5": "That vong", "s6": "On"}
    DUNG_A = {"Hang tot nhung giao cham": "a", "Tuyet voi": "a", "Qua te": "b", "Rat hai long": "a", "That vong": "b", "On": "a"}
    THUONG_A = 60000
    r = requests.post(G + "/projects", headers=lab["lab1"]["h"], json={"name": "x", "description": "x", "modality": "text", "visibility": "public"})
    kiem("labeler tao du an → 403", r.status_code == 403, r.text)
    A, mau_a = tao_du_an(biz, "Chinh", MAU_A, thuong=THUONG_A, suat=3, nguong=70)
    r = requests.patch(G + f"/projects/{A}", headers=biz["h"], json={"pricing": {"rewardVnd": 0, "slots": 3,
                                                                          "deadline": HAN_CHOT}})
    kiem("thuong 0 → 400 thuong_khong_hop_le", r.status_code == 400 and "thuong_khong_hop_le" in r.text, r.text)
    r = requests.patch(G + f"/projects/{A}", headers=biz["h"], json={"pricing": {"rewardVnd": THUONG_A, "slots": 1,
                                                                          "deadline": HAN_CHOT}})
    rdy = requests.get(G + f"/projects/{A}/readiness", headers=biz["h"]).json()
    kiem("1 suat < toi thieu 3 → bi chan (400 hoac readiness thieu)",
         r.status_code == 400 or (not rdy["ready"] and rdy["missing"]), (r.status_code, r.text, rdy))
    dat_gia(biz, A, THUONG_A, 3, 70)
    rdy = requests.get(G + f"/projects/{A}/readiness", headers=biz["h"]).json()
    phi = rdy["platformFeePerPassVnd"]
    ky_quy_a = 3 * (THUONG_A + phi)
    kiem("ky quy = 3 suat x (60.000 + phi san), san sang publish", rdy["estimatedCostVnd"] == ky_quy_a and rdy["ready"] and phi > 0, rdy)
    kiem("biz2 sua du an cua biz → 404 (BOLA)", requests.patch(G + f"/projects/{A}", headers=biz2["h"],
                                                             json={"info": {"name": "hack"}}).status_code == 404)
    kiem("labeler xem du an nhap cua nguoi khac → 404", requests.get(G + f"/projects/{A}", headers=lab["lab1"]["h"]).status_code == 404)
    requests.post(G + f"/projects/{A}/publish", headers=biz["h"]).raise_for_status()
    ok = cho(lambda: requests.get(G + f"/projects/{A}", headers=biz["h"]).json()["status"] == "pendingApproval", 30)
    kiem("ky quy xong → cho admin duyet", ok, requests.get(G + f"/projects/{A}", headers=biz["h"]).text)
    kiem("vi nguoi thue tru dung ky quy", cho(lambda: vi(biz)["businessAvailableVnd"] == 3000000 - ky_quy_a, 10), (ky_quy_a, vi(biz)))
    kiem("admin thay du an trong hang cho duyet", any(p["id"] == A for p in ds(requests.get(G + "/projects/pending-approval?pageSize=100", headers=admin).json())))
    kiem("labeler duyet du an → 403", requests.post(G + f"/projects/{A}/approve", headers=lab["lab1"]["h"]).status_code == 403)
    kiem("chu du an tu duyet → 403", requests.post(G + f"/projects/{A}/approve", headers=biz["h"]).status_code == 403)
    r = requests.post(G + f"/projects/{A}/approve", headers=admin)
    kiem("admin duyet → running", r.status_code == 200 and cho(lambda: requests.get(G + f"/projects/{A}", headers=biz["h"]).json()["status"] == "running", 10), r.text)
    kiem("duyet lan hai → 409", requests.post(G + f"/projects/{A}/approve", headers=admin).status_code == 409)
    cho(lambda: requests.get(G + f"/tasks/projects/{A}/slots", headers=biz["h"]).status_code == 200, 30)

    T, _ = tao_du_an(biz2, "Thieu tien", {"t1": "x", "t2": "y"}, thuong=10000, suat=3)
    requests.post(G + f"/projects/{T}/publish", headers=biz2["h"]).raise_for_status()
    du = cho(lambda: (lambda p: p if p["status"] == "draft" and p.get("statusReason") else None)(requests.get(G + f"/projects/{T}", headers=biz2["h"]).json()), 30)
    kiem("biz2 khong co tien → ledger tu choi ky quy, du an ve nhap kem ly do", du is not None, requests.get(G + f"/projects/{T}", headers=biz2["h"]).text)
    R, _ = tao_du_an(biz, "Bi tu choi", {"r1": "x"}, thuong=10000, suat=3)
    truoc = vi(biz)["businessAvailableVnd"]
    requests.post(G + f"/projects/{R}/publish", headers=biz["h"]).raise_for_status()
    cho(lambda: requests.get(G + f"/projects/{R}", headers=biz["h"]).json()["status"] == "pendingApproval", 30)
    r = requests.post(G + f"/projects/{R}/reject", headers=admin, json={"reason": "Noi dung khong phu hop"})
    kiem("admin tu choi du an", r.status_code == 200, r.text)
    kiem("tu choi → hoan ky quy (compensation)", cho(lambda: vi(biz)["businessAvailableVnd"] == truoc, 20), (truoc, vi(biz)))

    # =================================================================================
    print("\n[4] Bai test dau vao (du an B)")
    MAU_B = {"b1": "Cau hoi test 1", "b2": "Cau hoi test 2", "b3": "Task that 3", "b4": "Task that 4"}
    B, mau_b = tao_du_an(biz, "Test dau vao", MAU_B, thuong=20000, suat=3,
                         dieu_kien={"minLevel": None, "minReputation": None, "requireEntranceTest": True, "entranceQuestionCount": 2, "entrancePassPercent": 100},
                         vang=[("b1", "a", "entranceTest"), ("b2", "b", "entranceTest")])
    publish_va_duyet(biz, B)
    l3 = lab["lab3"]
    r = requests.post(G + f"/projects/{B}/join", headers=l3["h"])
    kiem("join du an can test → 409 can_lam_test", r.status_code == 409 and "can_lam_test" in r.text, r.text)
    kiem("chua tham gia → mo bai 403", requests.post(G + f"/tasks/projects/{B}/attempt", headers=l3["h"]).status_code == 403)
    at = requests.post(G + f"/projects/{B}/entrance-test/attempts", headers=l3["h"]).json()
    kiem("bai test co 2 cau, khong lo dap an", len(at["questions"]) == 2 and "expectedPayload" not in json.dumps(at), at)
    at_lai = requests.post(G + f"/projects/{B}/entrance-test/attempts", headers=l3["h"]).json()
    kiem("bat dau lai khi bai test dang lam do → tra lai DUNG lan do (cung attemptId, cung cau, khong tinh them luot)",
         at_lai.get("attemptId") == at["attemptId"] and sorted(q["sampleId"] for q in at_lai.get("questions", [])) == sorted(q["sampleId"] for q in at["questions"])
         and len(requests.get(G + f"/projects/{B}/entrance-test/attempts", headers=l3["h"]).json()) == 1, at_lai)
    dung_b = {mau_b["b1"]: "a", mau_b["b2"]: "b"}
    r = requests.post(G + f"/projects/{B}/entrance-test/attempts/{at['attemptId']}/submit", headers=l3["h"],
                      json={"answers": [{"sampleId": q["sampleId"], "payload": {"labelIds": ["a"]}} for q in at["questions"]]})
    kiem("tra loi sai dinh dang → 400, chua tinh la da nop", r.status_code == 400, r.text)
    r = requests.post(G + f"/projects/{B}/entrance-test/attempts/{at['attemptId']}/submit", headers=l3["h"],
                      json={"answers": [{"sampleId": q["sampleId"], "payload": {"nhan": {"labelIds": ["a"]}}} for q in at["questions"]]})
    kiem("tra loi sai mot cau → truot 50%, con 2 lan", r.status_code == 200 and not r.json()["passed"] and r.json()["scorePercent"] == 50 and r.json()["attemptsLeft"] == 2, r.text)
    r = requests.post(G + f"/projects/{B}/entrance-test/attempts/{at['attemptId']}/submit", headers=l3["h"],
                      json={"answers": [{"sampleId": q["sampleId"], "payload": {"nhan": {"labelIds": [dung_b[q["sampleId"]]]}}} for q in at["questions"]]})
    kiem("nop lai bai da cham → 409", r.status_code == 409, r.text)
    at = requests.post(G + f"/projects/{B}/entrance-test/attempts", headers=l3["h"]).json()
    r = requests.post(G + f"/projects/{B}/entrance-test/attempts/{at['attemptId']}/submit", headers=l3["h"],
                      json={"answers": [{"sampleId": q["sampleId"], "payload": {"nhan": {"labelIds": [dung_b[q["sampleId"]]]}}} for q in at["questions"]]})
    kiem("lan 2 dung het → dau, tu thanh vien", r.status_code == 200 and r.json()["passed"] and r.json()["joinedProject"], r.text)
    kiem("lich su 2 lan lam", len(requests.get(G + f"/projects/{B}/entrance-test/attempts", headers=l3["h"]).json()) == 2)
    bb = bat_dau(l3, B)
    kiem("dau test → bai lam chi gom cau THAT (khong co cau test)",
         isinstance(bb, dict) and {q["sampleId"] for q in bb["questions"]} == {mau_b["b3"], mau_b["b4"]}, bb if isinstance(bb, dict) else bb.text)

    # =================================================================================
    print("\n[5] Lam bai (du an A, 3 suat): luu / sua / bo trong, kiem dinh dang luc nop, BOLA, bo bai, het suat")
    l1, l2, l4 = lab["lab1"], lab["lab2"], lab["lab4"]
    r = requests.post(G + f"/tasks/projects/{A}/attempt", headers=l1["h"])
    kiem("chua tham gia → 403 khong_phai_thanh_vien", r.status_code == 403 and "khong_phai_thanh_vien" in r.text, r.text)
    for u in (l1, l2, l3, l4):
        r = requests.post(G + f"/projects/{A}/join", headers=u["h"])
        assert r.status_code == 200, r.text
    kiem("join lan hai → khong loi (idempotent hoac 409)", requests.post(G + f"/projects/{A}/join", headers=l1["h"]).status_code in (200, 409))
    b1 = bat_dau(l1, A)
    kiem("mo bai: 6 cau, co noi dung, tap nhan, thuong ca du an", isinstance(b1, dict) and b1["questionCount"] == 6
         and b1["questions"][0]["content"]["text"] and b1["labelSchema"] and b1["rewardVnd"] == THUONG_A, b1)
    kiem("bam mo bai lan hai → CHINH bai dang lam", bat_dau(l1, A)["attemptId"] == b1["attemptId"])
    aid = b1["attemptId"]
    q = [x["sampleId"] for x in b1["questions"]]
    r = nop_bai(l1, aid, answers=[{"sampleId": q[0], "data": "chuoi"}])
    kiem("nop cau tra loi khong phai object → 400 cau_tra_loi_sai_dinh_dang", r.status_code == 400 and "cau_tra_loi_sai_dinh_dang" in r.text, r.text)
    luu(l1, aid, q[0], {"labelIds": ["a"]}).raise_for_status()
    luu(l1, aid, q[1], {"nhan": {"labelIds": ["khong_co"]}}).raise_for_status()
    luu(l1, aid, q[2], {"nhan": {"labelIds": ["a", "b"]}}).raise_for_status()
    r = nop_bai(l1, aid)
    sai = {x["sampleId"] for x in r.json().get("invalidAnswers", [])} if r.status_code == 400 else set()
    kiem("nop bai co 3 cau sai (thieu ten cong cu, lop la, chon hai lop) → 400 bai_chua_hop_le kem dung 3 cau",
         r.status_code == 400 and "bai_chua_hop_le" in r.text and sai == {q[0], q[1], q[2]}, r.text)
    kiem("bai van dang lam sau khi nop hong", requests.get(G + f"/tasks/attempts/{aid}", headers=l1["h"]).json()["state"] == "inProgress")
    # Nhap o frontend (localStorage) nen khong con API luu nhap de thu BOLA — nop bai la duong ghi duy nhat.
    kiem("lab2 nop bai cua lab1 (kem cau tra loi) → 404 (BOLA)",
         nop_bai(l2, aid, answers=[{"sampleId": q[0], "data": {"nhan": {"labelIds": ["a"]}}}]).status_code == 404)
    kiem("lab2 bo bai cua lab1 → 404", requests.post(G + f"/tasks/attempts/{aid}/abandon", headers=l2["h"]).status_code == 404)
    kiem("lab2 xem bai cua lab1 → 404", requests.get(G + f"/tasks/attempts/{aid}", headers=l2["h"]).status_code == 404)
    kiem("backend khong giu nhap: bai dang lam answeredCount = 0",
         requests.get(G + f"/tasks/attempts/{aid}", headers=l1["h"]).json()["answeredCount"] == 0)
    r = requests.post(G + f"/tasks/attempts/{aid}/abandon", headers=l1["h"])
    kiem("lab1 bo bai → tra suat", r.status_code in (200, 204), r.text)
    r = nop_bai(l1, aid, answers=[{"sampleId": q[3], "data": {"nhan": {"labelIds": ["a"]}}}])
    kiem("nop bai da bo → 409", r.status_code == 409, r.text)
    b1 = bat_dau(l1, A)
    kiem("bo bai roi mo lai → bai MOI, chua tra loi cau nao", b1["attemptId"] != aid and b1["answeredCount"] == 0, b1)

    def tra_loi_l2(text):
        return "b" if text == MAU_A["s1"] else DUNG_A[text]

    # l1 dung het; l2 khac o s1 (5/6); l3 chon 'a' het (4/6) — nguong 70%.
    _, r = lam_bai(l1, A, lambda x: DUNG_A[x])
    kiem("lab1 nop ca bai 6/6", r.status_code == 200 and r.json()["answeredCount"] == 6, r.text)
    kiem("nop lai → 409", nop_bai(l1, b1["attemptId"]).status_code == 409)
    kiem("mo bai sau khi da nop → 409 da_nop_bai", "da_nop_bai" in requests.post(G + f"/tasks/projects/{A}/attempt", headers=l1["h"]).text)
    _, r = lam_bai(l2, A, tra_loi_l2)
    kiem("lab2 nop", r.status_code == 200, r.text)
    b3, _ = lam_bai(l3, A, lambda _: "a", nop=False)
    sl = requests.get(G + f"/tasks/projects/{A}/slots", headers=l4["h"]).json()
    kiem("suat: labeler thay 3 suat thuong, KHONG thay so nguoi lam (3.38)",
         sl["slots"] == 3 and not {"submitted", "inProgress", "available", "maxParticipants"} & set(sl), sl)
    r = requests.post(G + f"/tasks/projects/{A}/attempt", headers=l4["h"])
    kiem("nguoi thu tu van mo bai duoc (khong gioi han nguoi lam)", r.status_code in (200, 201), r.text)
    if r.status_code in (200, 201):
        requests.post(G + f"/tasks/attempts/{r.json()['attemptId']}/abandon", headers=l4["h"]).raise_for_status()
    t = requests.get(G + f"/tasks/projects/{A}/progress", headers=biz["h"]).json()
    kiem("tien do: 2 bai nop, 1 dang lam, dang mo", t["submitted"] == 2 and t["inProgress"] == 1 and t["phase"] == "open", t)
    kiem("labeler xem tien do → 404", requests.get(G + f"/tasks/projects/{A}/progress", headers=l1["h"]).status_code == 404)

    # =================================================================================
    print("\n[6] Du suat → cham MOT lan ca du an, thuong bai dat, khong con khieu nai, cham xong chot NGAY → hoan suat thua")
    truoc = vi(biz)["businessAvailableVnd"]   # truoc luc du suat: cham xong la chot + hoan ngay
    r = nop_bai(l3, b3["attemptId"])
    kiem("lab3 nop bai thu ba → du suat", r.status_code == 200, r.text)
    g1 = cho_cham(l1, A)
    g2 = cho_cham(l2, A)
    g3 = cho_cham(l3, A)
    kiem("lab1 dat 100%", g1 and g1["passed"] and g1["agreementPercent"] == 100, g1)
    kiem("lab2 dat 83% (lech s1)", g2 and g2["passed"] and g2["agreementPercent"] == 83, g2)
    kiem("lab3 truot 66% < 70%, ket qua cuoi cung (khong con truong khieu nai)", g3 and not g3["passed"] and g3["agreementPercent"] == 66
         and not any(k.startswith("appeal") or k == "canAppeal" for k in g3), g3)
    kiem("lab1, lab2 nhan thuong 60.000 vao so du kha dung", cho(lambda: vi(l1)["availableVnd"] == THUONG_A and vi(l2)["availableVnd"] == THUONG_A, 30),
         (vi(l1), vi(l2)))
    kiem("ledger: moi bai dat mot khoan ProjectReward (2)",
         sql("ledger", f"select count(*) from earnings where project_id='{A}' and kind='ProjectReward'") == "2")
    kiem("ket qua chi gom nhan bai dat: 2 x 6 = 12",
         cho(lambda: requests.get(G + f"/annotations/projects/{A}?status=accepted&pageSize=1", headers=biz["h"]).json()["total"] == 12, 30))
    kiem("nhan bai truot bi loai (6)", requests.get(G + f"/annotations/projects/{A}?status=excluded&pageSize=1", headers=biz["h"]).json()["total"] == 6)
    res = requests.get(G + f"/annotations/projects/{A}/results", headers=biz["h"])
    kiem("ket qua du an 200, du 6 mau", res.status_code == 200 and res.json()["sampleCount"] == 6, res.text[:300])
    # Tao file ket qua chay nen (3.41 / 3.46): 202 → bo chay viec nen JobWorker (bang jobs) tao file → tai qua API.
    r = requests.post(G + f"/annotations/projects/{A}/exports", headers=biz["h"], json={"format": "csv"})
    kiem("tao file CSV → 202 queued (khong tao trong request)", r.status_code == 202 and r.json()["status"] in ("queued", "processing")
         and r.headers.get("Location", "").endswith("/exports/" + r.json()["id"]), (r.status_code, r.text[:200]))
    job = r.json() if r.status_code == 202 else {}
    r2 = requests.post(G + f"/annotations/projects/{A}/exports", headers=biz["h"], json={"format": "csv"})
    kiem("bam tao lan nua khi dang tao → tra lai cung lan", r2.status_code == 202 and r2.json()["id"] == job.get("id"), r2.text[:200])
    xong = cho(lambda: (lambda j: j if j["status"] in ("ready", "failed") else None)(
        requests.get(G + f"/annotations/projects/{A}/exports/{job.get('id')}", headers=biz["h"]).json()), 60) or {}
    kiem("lan tao file chuyen ready kem so mau + duong tai", xong.get("status") == "ready" and xong.get("sampleCount") == 6
         and xong.get("downloadPath", "").endswith("/file"), xong)
    csv = requests.get(G + xong["downloadPath"], headers=biz["h"]) if xong.get("downloadPath") else None
    kiem("xuat CSV: tieu de + 6 dong", csv is not None and csv.status_code == 200 and len(csv.text.strip().splitlines()) == 7, csv.text[:200] if csv is not None else xong)
    kiem("biz2 tai file cua du an A → 404", xong.get("downloadPath") and requests.get(G + xong["downloadPath"], headers=biz2["h"]).status_code == 404)
    j1 = xuat_file(biz["h"], A, "json")
    kiem("xuat JSON", j1.status_code == 200 and j1.json()["sampleCount"] == 6, j1.text[:200])
    j2 = requests.post(G + f"/annotations/projects/{A}/exports", headers=biz["h"], json={"format": "json"})
    j2 = cho(lambda: (lambda j: j if j["status"] in ("ready", "failed") else None)(
        requests.get(G + f"/annotations/projects/{A}/exports/{j2.json()['id']}", headers=biz["h"]).json()), 60) or {}
    ds_file = requests.get(G + f"/annotations/projects/{A}/exports", headers=biz["h"]).json()
    kiem("tao lai khi ket qua chua doi → dung lai file, moi dinh dang chi giu lan moi nhat",
         j2.get("status") == "ready" and [x["id"] for x in ds_file if x["format"] == "json"] == [j2.get("id")], ds_file)
    kiem("xuat COCO cho du an van ban → 400 ngay luc yeu cau",
         requests.post(G + f"/annotations/projects/{A}/exports", headers=biz["h"], json={"format": "coco"}).status_code == 400)
    kiem("biz2 xem nhan du an A → 404", requests.get(G + f"/annotations/projects/{A}", headers=biz2["h"]).status_code == 404)
    kiem("labeler xem tong ket chat luong → 404", requests.get(G + f"/quality/projects/{A}/summary", headers=l1["h"]).status_code == 404)
    kiem("chu du an xem tong ket chat luong", requests.get(G + f"/quality/projects/{A}/summary", headers=biz["h"]).status_code == 200)
    kiem("labeler xem chat luong cua minh", requests.get(G + "/quality/me", headers=l1["h"]).status_code == 200)

    kiem("khong con API khieu nai (bai dat / bai nguoi khac / bai truot) → 404",
         all(requests.post(G + f"/tasks/attempts/{x['attemptId']}/appeal", headers=h, json={"message": "x"}).status_code in (404, 405)
             for x, h in ((b1, l1["h"]), (b3, l2["h"]), (b3, l3["h"]))))
    kiem("khong con hang khieu nai / phan xu cua admin → 404",
         requests.get(G + "/tasks/admin/appeals", headers=admin).status_code in (404, 405)
         and requests.post(G + f"/tasks/admin/attempts/{b3['attemptId']}/appeal/resolve", headers=admin,
                           json={"accept": True, "note": "x"}).status_code in (404, 405))
    kiem("cham xong → du an Completed NGAY (khong cho han khieu nai)",
         cho(lambda: requests.get(G + f"/projects/{A}", headers=biz["h"]).json()["status"] == "completed", 30),
         requests.get(G + f"/projects/{A}", headers=biz["h"]).json()["status"])
    kiem("hoan 1 suat (bai truot) ve vi nguoi thue", cho(lambda: vi(biz)["businessAvailableVnd"] == truoc + THUONG_A + phi, 30), (truoc, vi(biz)))
    kiem("lab3 khong nhan gi", vi(l3)["availableVnd"] == 0, vi(l3))

    # =================================================================================
    print("\n[7] Rut tien: toi thieu, so du, idempotency, tu duyet, admin duyet / tu choi")
    dat_va_cho("ledger.withdraw_min_vnd", 10000, ("ledger",))
    dat_va_cho("ledger.withdraw_auto_approve_max_vnd", 15000, ("ledger",))
    goc = vi(l1)["availableVnd"]
    kiem("so du goc lab1 = thuong mot bai dat", goc == THUONG_A, vi(l1))

    def rut(u, so, key=None):
        return requests.post(G + "/ledger/withdrawals", headers=dict(u["h"], **{"Idempotency-Key": key or uuid.uuid4().hex}),
                             json={"amountVnd": so, "bankAccount": "VCB-0123456789"})

    kiem("rut 5.000 < toi thieu → 400", rut(l1, 5000).status_code == 400)
    kiem("rut qua so du → 409 khong_du_so_du", rut(l1, 10000000).status_code == 409)
    kiem("nguoi thue rut → 403", rut(biz, 10000).status_code == 403)
    key = uuid.uuid4().hex
    r = rut(l1, 10000, key)
    kiem("rut 10.000 ≤ nguong 15.000 → tu duyet", r.status_code == 200 and r.json()["state"] in ("requested", "completed"), r.text)
    w1 = r.json()["id"]
    kiem("cung Idempotency-Key → cung lenh, khong tru hai lan", rut(l1, 10000, key).json()["id"] == w1)
    kiem("chua chuyen khoan → van requested (cho admin chi)", sql("ledger", f"select state from withdrawals where id='{w1}'") == "Requested")
    kiem("labeler vao hang chi tien → 403", requests.get(G + "/payments/admin/payouts", headers=l1["h"]).status_code == 403)
    chi_tien_rut(w1)
    kiem("admin xac nhan da chuyen → completed", cho(lambda: sql("ledger", f"select state from withdrawals where id='{w1}'") == "Completed", 30))
    r = rut(l1, 20000)
    kiem("rut 20.000 > nguong → pendingApproval", r.status_code == 200 and r.json()["state"] == "pendingApproval", r.text)
    w2 = r.json()["id"]
    kiem("labeler vao hang duyet rut → 403", requests.get(G + "/ledger/admin/withdrawals", headers=l1["h"]).status_code == 403)
    kiem("admin duyet", requests.post(G + f"/ledger/admin/withdrawals/{w2}/approve", headers=admin).status_code == 200)
    kiem("duyet lai → 409", requests.post(G + f"/ledger/admin/withdrawals/{w2}/approve", headers=admin).status_code == 409)
    chi_tien_rut(w2)
    kiem("lenh admin duyet + da chuyen → completed", cho(lambda: sql("ledger", f"select state from withdrawals where id='{w2}'") == "Completed", 30))
    w3 = rut(l1, 20000).json()["id"]
    kiem("dang cho duyet: tien da bi giu (goc - 50.000)", vi(l1)["availableVnd"] == goc - 50000, (goc, vi(l1)))
    kiem("tu choi khong ly do → 400", requests.post(G + f"/ledger/admin/withdrawals/{w3}/reject", headers=admin, json={"reason": ""}).status_code == 400)
    kiem("tu choi co ly do", requests.post(G + f"/ledger/admin/withdrawals/{w3}/reject", headers=admin, json={"reason": "Sai so tai khoan"}).status_code == 200)
    kiem("tu choi → but toan dao, tien ve vi (goc - 30.000)", cho(lambda: vi(l1)["availableVnd"] == goc - 30000, 15), (goc, vi(l1)))
    w4 = rut(l1, 10000).json()["id"]
    kiem("lenh tu duyet: tien da tru (goc - 40.000)", vi(l1)["availableVnd"] == goc - 40000, (goc, vi(l1)))
    cho(lambda: requests.post(G + f"/payments/admin/payouts/{w4}/fail", headers=admin, json={"reason": ""}).status_code == 400, 30)
    r = requests.post(G + f"/payments/admin/payouts/{w4}/fail", headers=admin, json={"reason": "Số tài khoản không tồn tại"})
    kiem("admin bao khong chuyen duoc (co ly do)", r.status_code == 200 and r.json()["status"] == "failed", r.text)
    kiem("khong chuyen duoc → tien tra lai vi (goc - 30.000), lenh failed",
         cho(lambda: vi(l1)["availableVnd"] == goc - 30000 and sql("ledger", f"select state from withdrawals where id='{w4}'") == "Failed", 20),
         (goc, vi(l1), sql("ledger", f"select state from withdrawals where id='{w4}'")))
    r = requests.post(G + f"/payments/admin/payouts/{w4}/paid", headers=admin, json={"bankTxnRef": "E2E-SAU-" + uuid.uuid4().hex[:8]})
    kiem("lenh da chot khong xac nhan lai duoc → 409", r.status_code == 409, r.text)
    ls = ds(requests.get(G + "/ledger/withdrawals/mine", headers=l1["h"]).json())
    kiem("lich su rut 4 lenh", len(ls) == 4, ls)
    gd = requests.get(G + "/ledger/me/transactions?pageSize=50", headers=l1["h"]).json()
    kiem("so giao dich vi co ban ghi", len(ds(gd)) >= 4, str(gd)[:300])

    # =================================================================================
    print("\n[8] Setting gioi han du an: nguong dat chung (khong con khoang x / y), thoi gian giu bai, RBAC")
    kiem("hai setting khoang nguong (project.pass_threshold_min / max) da bo → 404 (nguong dat la mot setting chung, 3.70)",
         requests.get(G + "/admin/settings/project.pass_threshold_min", headers=admin).status_code == 404
         and requests.get(G + "/admin/settings/project.pass_threshold_max", headers=admin).status_code == 404)
    r = requests.put(G + "/admin/settings/project.pass_threshold_percent", headers=admin, json={"value": 0, "reason": "e2e"})
    kiem("nguong dat chung = 0 → 400 (toi thieu 1)", r.status_code == 400, r.text)
    r = requests.put(G + "/admin/settings/project.pass_threshold_percent", headers=admin, json={"value": 101, "reason": "e2e"})
    kiem("nguong dat chung = 101 → 400 (toi da 100)", r.status_code == 400, r.text)
    r = dat("task.attempt_duration", 60)
    kiem("thoi gian giu bai < 10 phut → 400", r.status_code == 400, r.text)
    kiem("labeler doi setting → 403", requests.put(G + "/admin/settings/project.pass_threshold_percent", headers=l1["h"],
                                                   json={"value": 50, "reason": "x"}).status_code == 403)
    # T (cua biz2) van la nhap sau khi ky quy that bai.
    r = requests.patch(G + f"/projects/{T}", headers=biz2["h"], json={"pricing": {"rewardVnd": 10000, "slots": 3, "passThresholdPercent": 50,
                                                                           "deadline": HAN_CHOT}})
    rdy = requests.get(G + f"/projects/{T}/readiness", headers=biz2["h"]).json()
    nguong_chung = requests.get(G + "/admin/settings/project.pass_threshold_percent", headers=admin).json()["value"]
    kiem("nguoi thue gui t = 50 → duoc nhan roi BO QUA (khong chan, khong doi): du an van dung nguong chung cua admin",
         r.status_code == 200 and requests.get(G + f"/projects/{T}", headers=biz2["h"]).json()["passThresholdPercent"] == nguong_chung and rdy["ready"] is not None,
         (r.status_code, r.text[:200], nguong_chung, rdy))

    # =================================================================================
    print("\n[9] Quan ly du an dang chay: tam dung, chan thanh vien, ket thuc som, huy")
    C, _ = tao_du_an(biz, "Quan ly", {f"c{i}": f"Mau quan ly {i}" for i in range(5)}, thuong=10000, suat=3)
    publish_va_duyet(biz, C)
    for u in (l1, l2, l3):
        requests.post(G + f"/projects/{C}/join", headers=u["h"])

    def mo(u):
        return requests.post(G + f"/tasks/projects/{C}/attempt", headers=u["h"])

    def ban_sao(trang_thai):
        """Tam dung / chay tiep ghi NGAY trong project-svc (cung database voi bai lam) — chi doc lai cho chac."""
        cot = "paused_at is not null" if trang_thai == "Paused" else "paused_at is null"
        return cho(lambda: sql("project", f"select {cot} from project_collections where project_id='{C}'") == "t", 20)

    r = requests.post(G + f"/projects/{C}/pause", headers=biz["h"])
    kiem("tam dung du an", r.status_code == 200, r.text)
    ban_sao("Paused")
    # l3 chua co bai o C (nguoi DANG co bai van mo lai duoc bai cua minh, chi khong nop duoc).
    kiem("dang tam dung → mo bai moi 403 du_an_khong_chay", cho(lambda: "du_an_khong_chay" in mo(l3).text, 15), mo(l3).text[:300])
    kiem("nguoi khac chay tiep → 404", requests.post(G + f"/projects/{C}/resume", headers=biz2["h"]).status_code == 404)
    requests.post(G + f"/projects/{C}/resume", headers=biz["h"]).raise_for_status()
    ban_sao("Running")
    kiem("chay tiep → mo bai duoc", cho(lambda: mo(l1).status_code in (200, 201), 15))
    r = requests.post(G + f"/projects/{C}/members/{l2['id']}/block", headers=biz["h"])
    kiem("chan lab2", r.status_code in (200, 204), r.text)
    kiem("bi chan → mo bai 403 bi_chan_khoi_du_an", cho(lambda: "bi_chan_khoi_du_an" in mo(l2).text, 15))
    requests.post(G + f"/projects/{C}/members/{l2['id']}/unblock", headers=biz["h"])
    kiem("bo chan → mo bai lai duoc", cho(lambda: mo(l2).status_code in (200, 201), 15))
    _, r = lam_bai(l1, C, lambda _: "a")
    kiem("lab1 nop bai", r.status_code == 200, r.text)
    bai2, _ = lam_bai(l2, C, lambda _: "a", nop=False)

    def dong(hanh_dong):
        return requests.post(G + f"/projects/{C}/{hanh_dong}", headers=biz["h"], json={"reason": "e2e"})

    kiem("huy du an da co bai nop → bi tu choi", dong("cancel").status_code in (400, 409))
    requests.post(G + f"/projects/{C}/pause", headers=biz["h"]).raise_for_status()
    ban_sao("Paused")
    kiem("dang tam dung: nop bai → 409 du_an_tam_dung (bai van giu)",
         cho(lambda: "du_an_tam_dung" in nop_bai(l2, bai2["attemptId"]).text, 15), nop_bai(l2, bai2["attemptId"]).text[:300])
    kiem("tam dung van khong huy duoc (co bai nop)", dong("cancel").status_code in (400, 409))
    requests.post(G + f"/projects/{C}/resume", headers=biz["h"]).raise_for_status()
    ban_sao("Running")
    kiem("chay tiep → nop duoc bai dang giu", cho(lambda: nop_bai(l2, bai2["attemptId"]).status_code == 200, 15),
         nop_bai(l2, bai2["attemptId"]).text[:300])
    r = dong("finish")
    kiem("ket thuc som (2/3 suat)", r.status_code in (200, 202), r.text)
    kiem("du an di qua grading (hoac da completed)", cho(lambda: requests.get(G + f"/projects/{C}", headers=biz["h"]).json()["status"] in ("grading", "completed"), 30))
    kiem("ket thuc lai → bi tu choi", dong("finish").status_code in (400, 409))
    kiem("da dong thu bai → lab3 mo bai bi tu choi", cho(lambda: mo(l3).status_code in (403, 409), 15))
    x1, x2 = cho_cham(l1, C), cho_cham(l2, C)
    kiem("it hon 3 bai, khong co cau vang → ca hai dat", x1 and x2 and x1["passed"] and x2["passed"], (x1, x2))
    kiem("cham xong → Completed ngay", cho(lambda: requests.get(G + f"/projects/{C}", headers=biz["h"]).json()["status"] == "completed", 30))
    kiem("chay tiep du an da xong → 409", requests.post(G + f"/projects/{C}/resume", headers=biz["h"]).status_code == 409)
    kiem("dot thu bai cua du an C da chot",
         cho(lambda: sql("project", f"select settled_at is not null from project_collections where project_id='{C}'") == "t", 20))

    H, _ = tao_du_an(biz, "Huy", {"h1": "x", "h2": "y"}, thuong=10000, suat=3)
    publish_va_duyet(biz, H)
    truoc = vi(biz)["businessAvailableVnd"]
    kiem("huy du an dang chay (chua tam dung) → 409", requests.post(G + f"/projects/{H}/cancel", headers=biz["h"], json={"reason": "e2e"}).status_code == 409)
    requests.post(G + f"/projects/{H}/pause", headers=biz["h"]).raise_for_status()
    j = cho(lambda: (lambda x: x.json() if x.status_code == 200 else None)(
        requests.post(G + f"/projects/{H}/cancel", headers=biz["h"], json={"reason": "e2e"})), 30, 1)
    kiem("tam dung, chua co bai nop → huy 200", j is not None and j["status"] == "cancelled", j)
    kiem("huy → hoan ky quy", cho(lambda: vi(biz)["businessAvailableVnd"] > truoc, 20), (truoc, vi(biz)))

    # Endpoint noi bo: khong qua gateway, can khoa.
    kiem("endpoint noi bo qua gateway → 404", requests.post(G + "/internal/users/lookup", json={"userIds": [str(C)]}).status_code == 404)

    # =================================================================================
    print("\n[10] Kiem dinh dang nhan luc NOP bai: span van ban, so sanh cap (du an moi)")

    def du_an_cong_cu(modality, cong_cu, rows):
        r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-tong] {modality} {TAG}", "description": "e2e", "modality": modality, "visibility": "public"})
        p = r.json()["id"]
        r = requests.patch(G + f"/projects/{p}", headers=biz["h"], json={"labelSchema": {"modality": modality, "tools": cong_cu}})
        assert r.status_code == 200, r.text
        dat_cau_hoi_cong_cu(biz["h"], p)
        dat_gia(biz, p, 10000, 3)
        nap_mau(p, biz["h"], rows)
        publish_va_duyet(biz, p)
        requests.post(G + f"/projects/{p}/join", headers=l1["h"]).raise_for_status()
        return p

    def thu(bai, sid, payload):
        """Luu payload cho cau sid roi nop: tra ma loi cua cau do (None = nop duoc)."""
        luu(l1, bai["attemptId"], sid, payload).raise_for_status()
        r = nop_bai(l1, bai["attemptId"])
        if r.status_code == 200:
            return None
        return next((x["code"] for x in r.json().get("invalidAnswers", []) if x["sampleId"] == sid), r.text)

    VB = du_an_cong_cu("text", [{"name": "cam_xuc", "kind": "classification", "classes": ["tich_cuc", "tieu_cuc"]},
                                {"name": "thuc_the", "kind": "span", "classes": ["DIA_DIEM", "TEN"], "required": False}],
                       [{"text": "Toi o Ha Noi", "name": "v1"}, {"text": "Ban Lan rat vui", "name": "v2"}])
    bai = bat_dau(l1, VB)
    q0, q1 = bai["questions"]
    n = len(q0["content"]["text"])
    luu(l1, bai["attemptId"], q1["sampleId"], {"cam_xuc": {"labelIds": ["tieu_cuc"]}}).raise_for_status()
    kiem("span vuot do dai van ban → bi chan", thu(bai, q0["sampleId"], {"cam_xuc": {"labelIds": ["tich_cuc"]}, "thuc_the": [{"labelId": "TEN", "start": 0, "end": n + 1}]}) is not None)
    kiem("span start >= end → bi chan", thu(bai, q0["sampleId"], {"cam_xuc": {"labelIds": ["tich_cuc"]}, "thuc_the": [{"labelId": "TEN", "start": 3, "end": 3}]}) is not None)
    kiem("span nhan la → bi chan", thu(bai, q0["sampleId"], {"cam_xuc": {"labelIds": ["tich_cuc"]}, "thuc_the": [{"labelId": "XYZ", "start": 0, "end": 2}]}) is not None)
    kiem("thieu cong cu bat buoc → bi chan", thu(bai, q0["sampleId"], {"thuc_the": []}) is not None)
    kiem("cong cu khong co trong tap nhan → bi chan", thu(bai, q0["sampleId"], {"cam_xuc": {"labelIds": ["tich_cuc"]}, "la": {}}) is not None)
    kiem("span hop le + cau kia bo trong cong cu khong bat buoc → nop 200",
         thu(bai, q0["sampleId"], {"cam_xuc": {"labelIds": ["tich_cuc"]}, "thuc_the": [{"labelId": "DIA_DIEM", "start": 0, "end": min(3, n)}]}) is None)

    CAP = du_an_cong_cu("pair", [{"name": "tot_hon", "kind": "pairwise", "allowTie": False},
                                 {"name": "an_toan", "kind": "classification", "classes": ["an_toan", "khong_an_toan"]}],
                        [{"question": "Thu do Viet Nam?", "a": "Ha Noi", "b": "Hue", "name": "c1"}])
    bai = bat_dau(l1, CAP)
    qc = bai["questions"][0]
    kiem("cau so sanh cap co content a / b + cau hoi rieng (khong nam trong content)",
         qc["content"].get("a") and qc["content"].get("b") and qc["question"] == "Thu do Viet Nam?" and "prompt" not in qc["content"], qc)
    kiem("choice ngoai a/b/tie → bi chan", thu(bai, qc["sampleId"], {"tot_hon": {"choice": "c"}, "an_toan": {"labelIds": ["an_toan"]}}) is not None)
    kiem("tie khi allowTie=false → bi chan", thu(bai, qc["sampleId"], {"tot_hon": {"choice": "tie"}, "an_toan": {"labelIds": ["an_toan"]}}) is not None)
    kiem("so sanh cap hop le → nop 200", thu(bai, qc["sampleId"], {"tot_hon": {"choice": "a"}, "an_toan": {"labelIds": ["an_toan"]}}) is None)

    # =================================================================================
    print("\n[11] Kiem tra tong")
    time.sleep(5)
    rec = requests.get(G + "/ledger/admin/reconciliation", headers=admin).json()
    kiem("doi soat so cai lanh (can bang, khop so du, khong am, chuoi bam nguyen ven)",
         rec.get("healthy") is True and all(d["status"] != "lech" for d in rec.get("days", [])), rec)
    kiem("labeler khong xem doi soat → 403", requests.get(G + "/ledger/admin/reconciliation", headers=l1["h"]).status_code == 403)

finally:
    print("\n[12] Tra setting ve gia tri ban dau")
    for key, v in GOC.items():
        r = requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e tong the: tra lai"})
        if r.status_code != 200:
            print("  KHONG tra lai duoc", key, r.text)
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
