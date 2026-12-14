# E2E KAFKA PHA HOAI (kien truc 3.75, G4) — BO PHA HOAI: TAT / BAT CONTAINER THAT (db-ledger, db-project, kafka) bang
# `docker compose -f docker-compose.demo.yml stop|start <dich vu>`. Chi chay tren stack demo, MOT MINH (khong chay song song bo nao,
# khong chay luc do tai). Xong luon bat lai du moi dich vu da tat (ke ca khi bo bi ngat giua chung: chay lai `docker compose start`).
#   [1] tat DB ledger ~10 giay giua luc khach vuot link: ledger dung doc (giu offset), DB len lai thi tra DU moi luot, khong mat luot nao
#   [2] tat DB project: tien van tra binh thuong; nhan duoc ghi DU sau khi DB project len lai (project dung doc, khong bo ban ghi)
#   [3] tat Kafka: khach van qua link; relay gate GIU luot trong Redis (khong de rieng, khong mat); Kafka len lai → tien + nhan toi du
#   [4] sau ca ba lan: khong co ban ghi nao vao .dlt, khong tra tien trung, doi soat so cai lanh
# Chay: python e2e_kafka_pha_hoai.py   (CHI stack demo: E2E_PROFILE=demo)
import os, sys, time
import json
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from e2e_kafka_helpers import *  # noqa: E402,F401,F403
from datetime import datetime, timezone  # noqa: E402

DB_LEDGER = TIEN_TO_CONTAINER + "db-ledger"
DB_PROJECT = TIEN_TO_CONTAINER + "db-project"
LEDGER = TIEN_TO_CONTAINER + "ledger"
PROJECT = TIEN_TO_CONTAINER + "project"
SO_LUOT = 3


def nhieu_luot(code, so):
    """Vuot link hop le `so` lan (moi lan mot IP moi). Moi lan phai dat (assert trong vuot_hop_le)."""
    for _ in range(so):
        vuot_hop_le(code)


def log_tu(container, luc):
    r = subprocess.run(["docker", "logs", "--since", luc, container], capture_output=True, text=True, encoding="utf-8", errors="replace")
    return (r.stdout or "") + (r.stderr or "")


def bay_gio_utc():
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


try:
    if not DEMO:
        print("SKIP: bo pha hoai chi chay tren stack demo (docker compose stop/start) — dat E2E_PROFILE=demo")
        sys.exit(0)

    dat("gate.countdown", 0)
    dat("gate.cache_refresh_interval", 2)
    dat("ledger.gate_payout_mode", "perClick")
    cho_moi_noi_doc_lai_setting(G, admin)

    print("\n[0] Chuan bi: du an cong link (12 cau that + 2 cau vang, ngan sach 60.000), mot nguoi chia se")
    biz = dang_ky(["business"], "kh-biz")
    nap_vi(biz, 3_000_000)
    don_cong_link_khac()
    pid, mau = tao_du_an_cong_link(biz, "kafka tat bat", so_that=12, ngan_sach=60000)
    # Moi ban gate nap catalog rieng moi gate.cache_refresh_interval (dat 2 giay o tren): cho toi da chu ky + 1,5 giay cho MOI ban thay du an moi.
    cho(lambda: ok_lien_tiep(lambda: dang_chay() == [pid]), 3.5, 0.5)
    kiem("gate chi phuc vu du an cua bo nay", dang_chay() == [pid], dang_chay())
    sh, lk = tao_nguoi_chia_se("kh-sh", f"https://example.com/tat-bat-{TAG}")
    nhieu_luot(lk["code"], 1)
    kiem("luot khoi dong: ledger tra 1, project ghi 2 nhan (duong binh thuong truoc khi pha)",
         cho(lambda: so_luot_tinh_tien(pid) == 1 and so_nhan_cong_link(pid) == 2, 60), (so_luot_tinh_tien(pid), so_nhan_cong_link(pid)))
    kiem("nhom ledger va project da doc het (lag 0)", cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0 and lag_nhom(NHOM_PROJECT, TOPIC_NHAN) == 0, 60),
         (lag_nhom(NHOM_LEDGER, TOPIC_CLICK), lag_nhom(NHOM_PROJECT, TOPIC_NHAN)))
    dead0 = do_dai_dead()
    dlt_click0, dlt_nhan0 = tong_ban_ghi(TOPIC_CLICK + ".dlt"), tong_ban_ghi(TOPIC_NHAN + ".dlt")
    chi_tong = 0   # so luot da gui tinh tu luc bat dau bo pha hoai (ke ca luot khoi dong)
    chi_tong += 1

    # =================================================================================
    print("\n[1] Tat DB ledger: ledger dung doc, khong mat luot; DB len lai thi tra du")
    luc = bay_gio_utc()
    n0, nh0 = so_luot_tinh_tien(pid), so_nhan_cong_link(pid)
    kq = compose("stop", "db-ledger")
    kiem("tat db-ledger", kq.returncode == 0, kq.stderr[-300:])
    try:
        time.sleep(2)
        nhieu_luot(lk["code"], SO_LUOT)
        # Giu DB tat toi khi ledger that su vap vao (log "dung doc"): gate chuyen luot sang Kafka mat vai giay, tat qua ngan thi consumer khong thay loi.
        cho(lambda: "dung doc" in log_tu(LEDGER, luc), 60, 2)
    finally:
        compose("start", "db-ledger")
    kiem("db-ledger len lai (healthy)", bool(cho_khoe(DB_LEDGER, 120)), trang_thai_container(DB_LEDGER))
    chi_tong += SO_LUOT
    kiem(f"ledger tra DU {SO_LUOT} luot da gui luc DB sap (khong mat luot nao, khong tra trung)",
         cho(lambda: so_luot_tinh_tien(pid) == n0 + SO_LUOT, 180), (so_luot_tinh_tien(pid), n0 + SO_LUOT))
    kiem(f"project van ghi du {2 * SO_LUOT} nhan (duong gate.solved khong phu thuoc DB ledger)",
         cho(lambda: so_nhan_cong_link(pid) == nh0 + 2 * SO_LUOT, 90), (so_nhan_cong_link(pid), nh0 + 2 * SO_LUOT))
    kiem("nhom ledger doc het sau khi DB len (lag 0)", cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0, 90), lag_nhom(NHOM_LEDGER, TOPIC_CLICK))
    nhat_ky = log_tu(LEDGER, luc)
    kiem("log ledger: da 'dung doc, cho CSDL song lai' roi 'CSDL da song lai' (khong bo ban ghi)",
         "dung doc" in nhat_ky and "da song lai" in nhat_ky, nhat_ky[-500:])

    # =================================================================================
    print("\n[2] Tat DB project: tien van tra; nhan duoc ghi du sau khi DB project len lai")
    luc = bay_gio_utc()
    n0, nh0 = so_luot_tinh_tien(pid), so_nhan_cong_link(pid)
    kq = compose("stop", "db-project")
    kiem("tat db-project", kq.returncode == 0, kq.stderr[-300:])
    try:
        time.sleep(2)
        nhieu_luot(lk["code"], SO_LUOT)
        kiem("DB project tat: ledger van tra tien du (tien khong phu thuoc DB project)",
             cho(lambda: so_luot_tinh_tien(pid) == n0 + SO_LUOT, 60), (so_luot_tinh_tien(pid), n0 + SO_LUOT))
        cho(lambda: "dung doc" in log_tu(PROJECT, luc), 60, 2)  # giu DB tat toi khi project-svc that su vap vao
    finally:
        compose("start", "db-project")
    kiem("db-project len lai (healthy)", bool(cho_khoe(DB_PROJECT, 120)), trang_thai_container(DB_PROJECT))
    chi_tong += SO_LUOT
    kiem(f"project ghi DU {2 * SO_LUOT} nhan cua cac luot luc DB sap (khong mat ban ghi)",
         cho(lambda: so_nhan_cong_link(pid) == nh0 + 2 * SO_LUOT, 180), (so_nhan_cong_link(pid), nh0 + 2 * SO_LUOT))
    kiem("nhom project doc het (lag 0)", cho(lambda: lag_nhom(NHOM_PROJECT, TOPIC_NHAN) == 0, 90), lag_nhom(NHOM_PROJECT, TOPIC_NHAN))
    nhat_ky = log_tu(PROJECT, luc)
    kiem("log project: da 'dung doc, cho CSDL song lai' roi 'CSDL da song lai'", "dung doc" in nhat_ky and "da song lai" in nhat_ky, nhat_ky[-500:])

    # =================================================================================
    print("\n[3] Tat Kafka: khach van qua link, relay giu luot trong Redis (khong de rieng); Kafka len lai → tien + nhan toi du")
    n0, nh0 = so_luot_tinh_tien(pid), so_nhan_cong_link(pid)
    kq = compose("stop", "kafka")
    kiem("tat kafka", kq.returncode == 0, kq.stderr[-300:])
    try:
        time.sleep(3)
        nhieu_luot(lk["code"], SO_LUOT)        # vuot_hop_le assert: khach van dat + duoc cap link dich du Kafka sap
        time.sleep(8)
        kiem("Kafka tat: tien CHUA toi ledger (luot dang cho trong Redis stream gate:events)", so_luot_tinh_tien(pid) == n0, (so_luot_tinh_tien(pid), n0))
        kiem("Kafka tat: gate van khong de rieng muc nao (gate:events:dead khong tang — de Kafka sap thi giu nguyen, khong bo)",
             do_dai_dead() == dead0, (dead0, do_dai_dead()))
    finally:
        compose("start", "kafka")
    kiem("kafka len lai (healthy)", bool(cho_khoe(KAFKA, 180)), trang_thai_container(KAFKA))
    chi_tong += SO_LUOT
    kiem(f"Kafka len lai: relay gui tiep, ledger tra DU {SO_LUOT} luot (khong mat, khong trung)",
         cho(lambda: so_luot_tinh_tien(pid) == n0 + SO_LUOT, 240), (so_luot_tinh_tien(pid), n0 + SO_LUOT))
    kiem(f"project ghi du {2 * SO_LUOT} nhan",
         cho(lambda: so_nhan_cong_link(pid) == nh0 + 2 * SO_LUOT, 240), (so_nhan_cong_link(pid), nh0 + 2 * SO_LUOT))
    kiem("nhom ledger va project doc het (lag 0)",
         cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0 and lag_nhom(NHOM_PROJECT, TOPIC_NHAN) == 0, 120),
         (lag_nhom(NHOM_LEDGER, TOPIC_CLICK), lag_nhom(NHOM_PROJECT, TOPIC_NHAN)))

    # =================================================================================
    print("\n[4] Tong ket: khong ban ghi nao vao .dlt, khong tra trung, khong muc de rieng, doi soat so cai lanh")
    kiem("topic .dlt khong tang (khong ban ghi nao bi coi la hong khi DB / Kafka sap)",
         (tong_ban_ghi(TOPIC_CLICK + ".dlt"), tong_ban_ghi(TOPIC_NHAN + ".dlt")) == (dlt_click0, dlt_nhan0),
         ((dlt_click0, dlt_nhan0), (tong_ban_ghi(TOPIC_CLICK + ".dlt"), tong_ban_ghi(TOPIC_NHAN + ".dlt"))))
    kiem("gate:events:dead khong tang", do_dai_dead() == dead0, (dead0, do_dai_dead()))
    kiem(f"tong cong dung {chi_tong} khoan thu cong link cho {chi_tong} luot (moi luot dung mot lan)", so_luot_tinh_tien(pid) == chi_tong, (so_luot_tinh_tien(pid), chi_tong))
    kiem("nguoi chia se nhan DUNG tong tien cua cac luot (moi luot 1 khoan thu, khong trung)",
         sql("ledger", f"select count(distinct source_id) from earnings where project_id='{pid}' and kind='GateClick'") == str(chi_tong),
         sql("ledger", f"select count(*), count(distinct source_id) from earnings where project_id='{pid}' and kind='GateClick'"))
    kiem("tat ca container da bat lai (healthy)",
         all(bool(cho_khoe(c, 60)) for c in (DB_LEDGER, DB_PROJECT, KAFKA, LEDGER, PROJECT)),
         {c: trang_thai_container(c) for c in (DB_LEDGER, DB_PROJECT, KAFKA, LEDGER, PROJECT)})
    luc_dc = datetime.now(timezone.utc)
    requests.post(G + "/ledger/admin/reconciliation/run?full=true", headers=admin)
    rec, day = {}, {}
    for _ in range(90):
        rec = requests.get(G + "/ledger/admin/reconciliation", headers=admin).json()
        day = rec.get("lastFullCheck") or {}
        if day.get("checkedAt") and datetime.fromisoformat(day["checkedAt"]) > luc_dc:
            break
        time.sleep(1)
    kiem("doi soat so cai toan bo sau cac lan tat / bat: lanh (khop, khong lech)", rec.get("healthy") is True and day.get("status") == "khop", rec)

    for p in (pid,):
        requests.post(G + f"/projects/{p}/pause", headers=biz["h"])
        cho(lambda p=p: requests.post(G + f"/projects/{p}/cancel", headers=biz["h"], json={"reason": "e2e don dep"}).status_code == 200, 30, 1)
finally:
    # Du bo bi ngat o dau, luon bat lai moi dich vu da tat (start tren container dang chay la khong lam gi).
    if DEMO:
        compose("start", "db-ledger", "db-project", "kafka")
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e kafka pha hoai: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
