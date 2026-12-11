# E2E SO CAI DANG "LAN CHUYEN" (transfers): mot bang lich su (from → to, so tien duong) + accounts (so du hien tai),
# khong chuoi bam, khong khoa toan cuc (khoa tung hang tai khoan / ky quy / lenh rut), so hoa don = MAX + 1.
# Kiem: hinh dang cac lan chuyen cua thuong bai dat / rut tien, rang buoc database, rut tien SONG SONG
# (nhieu nguoi, mot nguoi bam don dap, cung Idempotency-Key), lich su vi, doi soat.
# Chay: python e2e_so_cai_chuyen_khoan.py   (stack demo: E2E_PROFILE=demo)
import os, sys, time, uuid
from concurrent.futures import ThreadPoolExecutor
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403

THUONG = 200000
PHI = 60000  # fee.platform_percent = 30


CHUA_CHI = []  # lenh rut bo nay tao ma chua chi (chi o cuoi)


def rut(u, so, key=None):
    return requests.post(G + "/ledger/withdrawals", headers=dict(u["h"], **{"Idempotency-Key": key or uuid.uuid4().hex}),
                         json={"amountVnd": so, "bankAccount": "VCB-0123456789"})


def song_song(viec):
    with ThreadPoolExecutor(max_workers=len(viec)) as ex:
        return list(ex.map(lambda f: f(), viec))


try:
    print("\n[1] Nap 2.000.000d, du an 4 suat x thuong 200.000d, 4 labeler lam dung het → tra thuong")
    biz = dang_ky(["business"], "socai")
    labs = [dang_ky(["labeler"], f"socai-lab{i}") for i in range(4)]
    intent = nap_chuyen_khoan(biz, 2000000)
    kiem("nap xong: vi nguoi thue 2.000.000", cho(lambda: vi(biz)["businessAvailableVnd"] == 2000000, 20), vi(biz))
    kiem("nap = MOT lan chuyen gateway:manual_transfer → business",
         sql("ledger", f"select from_account || '>' || to_account || '=' || amount from transfers where reference = 'deposit:{intent}'")
         == f"gateway:manual_transfer>business:{biz['id']}:available=2000000")

    pid, _ = tao_du_an(biz, "So cai", {"c1": "mot", "c2": "hai"}, thuong=THUONG, suat=4)
    publish_va_duyet(biz, pid)
    esc = f"escrow:project:{pid}"
    kiem("ky quy 4 x (200.000 + 60.000) = 1.040.000", sql("ledger", f"select balance from accounts where code = '{esc}'") == "1040000",
         sql("ledger", f"select balance from accounts where code = '{esc}'"))
    for u in labs:
        tham_gia(u, pid)
        lam_het(u, pid, lambda t: "a")
    # Du 4 suat → du an tu dong thu bai va cham (khong can ket thuc som).
    kiem("4 bai duoc thuong, vao vi kha dung ngay",
         cho(lambda: all(vi(u)["availableVnd"] == THUONG for u in labs), 90), [vi(u) for u in labs])

    print("\n[2] Hinh dang cac lan chuyen cua thuong bai dat")
    dong = sql("ledger", f"select reference, to_account, amount from transfers where type = 'RewardPayout' and from_account = '{esc}' order by id")
    hang = [d.split("|") for d in dong.splitlines()]
    kiem("4 bai x 2 lan chuyen (labeler + phi), deu TU ky quy", len(hang) == 8, dong)
    kiem("moi bai: 200.000 → labeler KHA DUNG (khong treo, 3.52), 60.000 → platform:fee",
         all(sorted((h[1].endswith(":available"), int(h[2])) for h in hang if h[0] == r) == [(False, PHI), (True, THUONG)]
             for r in {h[0] for h in hang}), dong)
    kiem("khong con lan chuyen 'het treo' nao",
         sql("ledger", "select count(*) from transfers where type = 'HoldRelease'") == "0")
    kiem("chi phi du an doc tu transfers: da tra 800.000 thuong",
         requests.get(G + f"/ledger/projects/{pid}/cost", headers=biz["h"]).json()["spentRewardsVnd"] == 4 * (THUONG + PHI),
         requests.get(G + f"/ledger/projects/{pid}/cost", headers=biz["h"]).json())

    print("\n[3] Rut tien SONG SONG (khoa tung vi, khong khoa toan cuc)")
    l1, l2, l3, l4 = labs
    kq = song_song([lambda u=u: rut(u, 100000) for u in (l3, l4)])
    CHUA_CHI.extend(r.json().get("id") for r in kq if r.status_code == 200)
    kiem("2 nguoi khac nhau rut cung luc → ca 2 thanh cong", all(r.status_code == 200 for r in kq), [r.text[:120] for r in kq])
    kiem("moi nguoi con 100.000", vi(l3)["availableVnd"] == 100000 and vi(l4)["availableVnd"] == 100000, (vi(l3), vi(l4)))

    kq = song_song([lambda: rut(l1, 60000) for _ in range(6)])
    CHUA_CHI.extend(r.json().get("id") for r in kq if r.status_code == 200)
    ma = sorted(r.status_code for r in kq)
    kiem("1 nguoi bam rut 6 lan x 60.000 cung luc (co 200.000) → dung 3 lenh, 3 lan 409", ma == [200, 200, 200, 409, 409, 409],
         [(r.status_code, r.text[:80]) for r in kq])
    kiem("409 la khong_du_so_du", all(r.json().get("code") == "khong_du_so_du" for r in kq if r.status_code == 409),
         [r.text[:120] for r in kq if r.status_code == 409])
    kiem("vi con 20.000, khong am", vi(l1)["availableVnd"] == 20000, vi(l1))

    key = uuid.uuid4().hex
    kq = song_song([lambda: rut(l2, 50000, key) for _ in range(5)])
    ids = {r.json().get("id") for r in kq if r.status_code == 200}
    kiem("5 request cung Idempotency-Key cung luc → MOT lenh", len(ids) == 1 and all(r.status_code == 200 for r in kq),
         [(r.status_code, r.text[:80]) for r in kq])
    kiem("chi tru mot lan (con 150.000)", vi(l2)["availableVnd"] == 150000, vi(l2))
    w = ids.pop()
    kiem("xin rut = MOT lan chuyen labeler kha dung → payout:in_flight 50.000 (du so tien, khong khau tru)",
         sql("ledger", f"select from_account || '>' || to_account || '=' || amount from transfers "
                       f"where type = 'WithdrawalRequest' and reference = 'withdrawal:{w}'") == f"labeler:{l2['id']}:available>payout:in_flight=50000")
    time.sleep(2)
    kiem("chua chuyen khoan: tien van o payout:in_flight (chua co WithdrawalComplete)",
         sql("ledger", f"select count(*) from transfers where type = 'WithdrawalComplete' and reference = 'withdrawal:{w}'") == "0")
    chi_tien_rut(w)
    kiem("admin xac nhan da chuyen: payout:in_flight → gateway:manual_transfer",
         cho(lambda: sql("ledger", f"select count(*) from transfers where type = 'WithdrawalComplete' and reference = 'withdrawal:{w}' "
                                   "and from_account = 'payout:in_flight' and to_account = 'gateway:manual_transfer'") == "1", 60))
    kiem("ledger khong gap deadlock", "deadlock" not in subprocess.run(
        ["docker", "logs", "--since", "5m", sql_container("ledger").replace("db-", "")], capture_output=True, text=True).stderr.lower())

    print("\n[4] Lich su vi: moi lan chuyen vao / ra, kem tai khoan doi ung va mo ta")
    gd = ds(requests.get(G + "/ledger/me/transactions?pageSize=50", headers=l2["h"]).json())
    thuong = [g for g in gd if g["type"] == "rewardPayout"]
    kiem("dong thuong: +200.000 vao vi kha dung, doi ung la ky quy du an",
         len(thuong) == 1 and thuong[0]["amountVnd"] == THUONG and thuong[0]["counterpartyAccount"] == esc
         and thuong[0]["description"].startswith("Thưởng bài đạt của dự án “")
         and thuong[0]["projectName"] and thuong[0]["projectId"], thuong)
    kiem("dong thuong la lan chuyen vao vi kha dung", thuong and thuong[0]["accountCode"] == f"labeler:{l2['id']}:available", thuong)
    rut_ra = [g for g in gd if g["type"] == "withdrawalRequest"]
    kiem("xin rut: −50.000 sang payout:in_flight", len(rut_ra) == 1 and rut_ra[0]["amountVnd"] == -50000
         and rut_ra[0]["counterpartyAccount"] == "payout:in_flight", rut_ra)

    print("\n[5] Rang buoc database")
    kiem("khong con journal_entries / journal_lines / invoice_counters",
         sql("ledger", "select to_regclass('journal_entries') is null and to_regclass('journal_lines') is null "
                       "and to_regclass('invoice_counters') is null") == "t")
    loi = subprocess.run(["docker", "exec", sql_container("ledger"), "psql", "-U", "ledger_user", "-d", "ledger_db", "-tAc",
                          "insert into transfers (type, reference, from_account, to_account, amount, created_at) "
                          "values ('Deposit', 'e2e', 'a', 'b', 0, now())"], capture_output=True, text=True).stderr
    kiem("so tien 0 bi CHECK chan", "ck_transfers_amount_duong" in loi, loi)
    loi = subprocess.run(["docker", "exec", sql_container("ledger"), "psql", "-U", "ledger_user", "-d", "ledger_db", "-tAc",
                          "insert into transfers (type, reference, from_account, to_account, amount, created_at) "
                          "values ('Deposit', 'e2e', 'a', 'a', 5, now())"], capture_output=True, text=True).stderr
    kiem("chuyen vao chinh no bi CHECK chan", "ck_transfers_khac_tai_khoan" in loi, loi)
    for lenh in ("update transfers set amount = amount + 1 where id = (select max(id) from transfers)",
                 "delete from transfers where id = (select max(id) from transfers)"):
        loi = subprocess.run(["docker", "exec", sql_container("ledger"), "psql", "-U", "ledger_user", "-d", "ledger_db", "-tAc", lenh],
                             capture_output=True, text=True).stderr
        kiem(lenh.split()[0].upper() + " bi trigger tu choi (chi duoc them)", "chi duoc THEM" in loi, loi)

    print("\n[6] Doi soat")
    # 3.48: doi soat la job (ban sao ClickHouse, khep tung ngay) — API chi doc ket qua, khong quet bang luc mo trang.
    rec = requests.get(G + "/ledger/admin/reconciliation", headers=admin).json()
    kiem("doi soat lanh: cac ngay da khep deu khop", rec.get("healthy") is True and rec.get("status") == "khop"
         and all(d["status"] == "khop" for d in rec.get("days", [])), {k: rec.get(k) for k in ("status", "lastClosedDay")})
    kiem("phan hoi khong con truong chuoi bam / but toan lech / quet toan bang",
         "brokenChain" not in rec and "unbalancedEntries" not in rec and "grandTotal" not in rec, list(rec))
    kiem("tong so du moi tai khoan = 0 (moi lan chuyen tru mot ben, cong mot ben)", sql("ledger", "select sum(balance) from accounts") == "0",
         sql("ledger", "select sum(balance) from accounts"))
finally:
    # Lenh rut chi xong khi admin bam "da chuyen" (chi tay). De lai thi qua 24 gio thanh "rut tien treo" va lam
    # e2e_doi_soat (chay sau) bao lech — chi het cac lenh bo nay tao.
    for w in CHUA_CHI:
        try:
            chi_tien_rut(w)
        except AssertionError as ex:
            print("   khong chi duoc lenh rut", w, ex)
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
