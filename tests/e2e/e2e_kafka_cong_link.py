# E2E KAFKA CONG LINK (kien truc 3.75, G4): click.validated → topic gate.click-validated (khoa = sharerId), gate.solved → topic
# gate.solved (khoa = projectId); ledger / project doc bang consumer group rieng, ghi DB xong moi commit offset.
#   [1] luot vuot link that: khoa phan vung dung, cung khoa → cung phan vung, eventId tat dinh, 6 / 3 phan vung, nhom doc het lag
#   [2] ban ghi hong (khong phai JSON / sai loai event / thieu truong) → topic `.dlt` kem header ly do + DUNG MOT email ky thuat
#       moi ban ghi (Mailpit); ban hop le di sau cung phan vung van duoc xu ly (khong ket)
#   [3] ban ghi TRUNG (cung eventId; khac eventId nhung cung clickId) → chi tra tien MOT lan
#   [4] ca du lieu hong co ket cuc tat dinh (du an khong co ky quy) → email ky thuat, KHONG vao .dlt, khong ket
#   [5] khoi tao lai bo dem tien gate:issued khi Redis mat khoa: du an da chi → bang so ledger da chi; chua chi → 0 ngay
# Cac ban ghi tong hop duoc ghi thang vao Kafka bang console producer cua container kafka (docker exec) — dung dung duong event that.
# Bo tat / bat container nam o e2e_kafka_pha_hoai.py (bo pha hoai, chay rieng).
# Chay: python e2e_kafka_cong_link.py   (CHI stack demo: E2E_PROFILE=demo; chay mot minh)
import os, sys, time, uuid
import json
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from e2e_kafka_helpers import *  # noqa: E402,F401,F403

TIEU_DE_DLT = "Một bản ghi sự kiện không xử lý được đã chuyển sang hàng lỗi"
TIEU_DE_KHONG_TRA = "Không trả được tiền lượt vượt link"


def tim_dlt(topic_dlt, dau_hieu, giay=4):
    """Cac ban ghi o topic .dlt co noi dung chua mot trong `dau_hieu`: {dau_hieu: ban ghi}."""
    ket = {}
    for m in doc_topic(topic_dlt, giay):
        for d in dau_hieu:
            if d in m["value"]:
                ket[d] = m
    return ket


def cho_dlt(topic_dlt, dau_hieu, giay=120):
    """Cho cac ban ghi hong xuat hien o .dlt (doc lai topic moi lan; moi lan ~5 giay)."""
    het = time.time() + giay
    ket = {}
    while time.time() < het:
        ket = tim_dlt(topic_dlt, dau_hieu)
        if len(ket) == len(dau_hieu):
            return ket
        time.sleep(2)
    return ket


def ma_ca(nhom, topic, ban_dlt):
    """Ma ca email cua mot ban ghi .dlt: nhom + '.dlt:' + topic goc + phan vung goc + offset goc (KafkaEventConsumer.DayDltAsync)."""
    return f"{nhom}.dlt:{topic}:{header(ban_dlt, 'dlt-phan-vung')}:{header(ban_dlt, 'dlt-offset')}"


def email_co_ma(addr, ma, tieu_de=None):
    return [e for e in thu_gui_toi(addr, tieu_de) if ma in (e.get("Text") or "")]


try:
    ADDR_OPS = f"kafka-ops-{TAG}@crowd.local"
    if not DEMO:
        print("SKIP: bo nay can stack demo (kafka-console, docker exec, Mailpit) — dat E2E_PROFILE=demo")
        sys.exit(0)

    dat("gate.countdown", 0)
    dat("gate.cache_refresh_interval", 2)
    dat("ledger.gate_payout_mode", "perClick")
    dat("ops.alert_email", ADDR_OPS)
    cho_moi_noi_doc_lai_setting(G, admin)

    # =================================================================================
    print("\n[0] Chuan bi: topic, du an cong link (12 cau that + 2 cau vang), hai nguoi chia se")
    kiem("topic chinh 6 phan vung, topic loi .dlt 3 phan vung (ca hai event cong link)",
         (so_phan_vung(TOPIC_CLICK), so_phan_vung(TOPIC_NHAN), so_phan_vung(TOPIC_CLICK + ".dlt"), so_phan_vung(TOPIC_NHAN + ".dlt")) == (6, 6, 3, 3),
         (so_phan_vung(TOPIC_CLICK), so_phan_vung(TOPIC_NHAN), so_phan_vung(TOPIC_CLICK + ".dlt"), so_phan_vung(TOPIC_NHAN + ".dlt")))
    biz = dang_ky(["business"], "kf-biz")
    nap_vi(biz, 3_000_000)
    don_cong_link_khac()
    pid, mau = tao_du_an_cong_link(biz, "kafka cong link", so_that=12, ngan_sach=60000)
    # Moi ban gate nap catalog rieng moi gate.cache_refresh_interval (dat 2 giay o tren): cho toi da chu ky + 1,5 giay cho MOI ban thay du an moi.
    cho(lambda: ok_lien_tiep(lambda: dang_chay() == [pid]), 3.5, 0.5)
    kiem("gate chi phuc vu du an cua bo nay", dang_chay() == [pid], dang_chay())
    sh1, lk1 = tao_nguoi_chia_se("kf-sh1", f"https://example.com/kafka-1-{TAG}")
    sh2, lk2 = tao_nguoi_chia_se("kf-sh2", f"https://example.com/kafka-2-{TAG}")
    dead0 = do_dai_dead()

    # =================================================================================
    print("\n[1] Luot vuot link that: khoa phan vung, eventId tat dinh, nhom doc het lag")
    for _ in range(2):
        vuot_hop_le(lk1["code"])
        vuot_hop_le(lk2["code"])
    kiem("4 luot hop le → ledger tra du 4 khoan thu cong link", cho(lambda: so_luot_tinh_tien(pid) == 4, 60), so_luot_tinh_tien(pid))
    kiem("project-svc ghi du nhan cua 4 luot (moi luot 2 cau that)", cho(lambda: so_nhan_cong_link(pid) == 8, 60), so_nhan_cong_link(pid))
    kiem("nhom ledger doc het topic click.validated (lag 0)", cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0, 60), lag_nhom(NHOM_LEDGER, TOPIC_CLICK))
    kiem("nhom project doc het topic gate.solved (lag 0)", cho(lambda: lag_nhom(NHOM_PROJECT, TOPIC_NHAN) == 0, 60), lag_nhom(NHOM_PROJECT, TOPIC_NHAN))

    tin_click = [m for m in doc_topic(TOPIC_CLICK) if m["key"] in (sh1["id"], sh2["id"])]
    kiem("topic click.validated: dung 4 ban ghi (2 moi nguoi chia se), khoa phan vung = sharerId", len(tin_click) == 4, [m["key"] for m in tin_click])
    for sh, ten in ((sh1, "sh1"), (sh2, "sh2")):
        cua = [m for m in tin_click if m["key"] == sh["id"]]
        kiem(f"{ten}: moi luot cua cung mot nguoi chia se nam CUNG MOT phan vung (thu tu tien cua nguoi do)",
             len(cua) == 2 and len({m["partition"] for m in cua}) == 1, [(m["partition"], m["offset"]) for m in cua])
    dung_id, dung_loai, dung_khoa = True, True, True
    for m in tin_click:
        e = json.loads(m["value"])
        click_id = e["payload"]["clickId"]
        dung_loai = dung_loai and e["eventType"] == "click.validated" and header(m, "event-type") == "click.validated"
        dung_khoa = dung_khoa and e["payload"]["sharerId"] == m["key"] and e["payload"]["projectId"] == pid
        dung_id = dung_id and e["eventId"] == header(m, "event-id") == event_id_tat_dinh(click_id, "click.validated") \
            and header(m, "correlation-id") == click_id == e["correlationId"]
    kiem("envelope: eventType + header dung, payload.sharerId = khoa, projectId = du an", dung_loai and dung_khoa, [m["value"][:200] for m in tin_click[:1]])
    kiem("eventId TAT DINH = UUIDv5(click_id|click.validated), header correlation-id = click_id (gui lai khong sinh event 'moi')", dung_id)

    tin_nhan = [m for m in doc_topic(TOPIC_NHAN) if m["key"] == pid]
    kiem("topic gate.solved: >= 4 ban ghi co khoa phan vung = projectId, tat ca CUNG MOT phan vung",
         len(tin_nhan) >= 4 and len({m["partition"] for m in tin_nhan}) == 1, [(m["partition"], m["offset"]) for m in tin_nhan])
    kiem("gate.solved: eventType + eventId tat dinh = UUIDv5(click_id|gate.solved)",
         all(json.loads(m["value"])["eventType"] == "gate.solved" and json.loads(m["value"])["payload"]["projectId"] == pid
             and header(m, "event-id") == json.loads(m["value"])["eventId"] == event_id_tat_dinh(header(m, "correlation-id"), "gate.solved")
             for m in tin_nhan), [m["headers"] for m in tin_nhan[:1]])
    kiem("khong muc nao bi de rieng o gate:events:dead (Kafka chay binh thuong)", do_dai_dead() == dead0, (dead0, do_dai_dead()))

    # =================================================================================
    print("\n[2] Ban ghi HONG → .dlt + DUNG MOT email ky thuat moi ban ghi; ban hop le di sau van duoc xu ly")
    dlt0 = tong_ban_ghi(TOPIC_CLICK + ".dlt")
    khoa = sh1["id"]       # CUNG khoa voi ban hop le gui sau → cung phan vung: neu ban hong lam ket phan vung thi ban sau khong toi duoc ledger
    dau_a = f"khong-phai-json-{TAG}-a"
    eid_b, eid_c = str(uuid.uuid4()), str(uuid.uuid4())
    loi_b = phong_bi("gate.solved", 1, {"sessionId": str(uuid.uuid4()), "linkId": lk1["id"], "projectId": pid, "labels": [],
                                       "solvedAt": datetime.now(timezone.utc).isoformat()}, event_id=eid_b)
    p_c = click_validated(uuid.uuid4(), lk1["id"], sh1["id"], pid)
    del p_c["clickId"]
    loi_c = phong_bi("click.validated", 1, p_c, event_id=eid_c)
    v0, n0 = vi(sh1)["availableVnd"], so_luot_tinh_tien(pid)
    gui_kafka(TOPIC_CLICK, khoa, dau_a)
    gui_kafka(TOPIC_CLICK, khoa, dong_json(loi_b))
    gui_kafka(TOPIC_CLICK, khoa, dong_json(loi_c))
    ok_id = str(uuid.uuid4())
    gui_kafka(TOPIC_CLICK, khoa, dong_json(phong_bi("click.validated", 1, click_validated(ok_id, lk1["id"], sh1["id"], pid))))

    ban = cho_dlt(TOPIC_CLICK + ".dlt", [dau_a, eid_b, eid_c])
    kiem("ca 3 ban ghi hong deu nam o topic gate.click-validated.dlt", len(ban) == 3, list(ban))
    kiem("moi ban ghi .dlt: dung khoa, noi dung nguyen ven, header ly do (loai sai_hop_dong, topic goc, nhom doc, phan vung + offset goc)",
         len(ban) == 3 and all(m["key"] == khoa and header(m, "dlt-loai") == "sai_hop_dong" and header(m, "dlt-topic-goc") == TOPIC_CLICK
                               and header(m, "dlt-handler") == NHOM_LEDGER and (header(m, "dlt-phan-vung") or "").isdigit()
                               and (header(m, "dlt-offset") or "").isdigit() and header(m, "dlt-ly-do") for m in ban.values()),
         [m["headers"][:300] for m in ban.values()])
    kiem("khoa phan vung goc cua ca 3 ban hong la cung mot phan vung (cung khoa sharerId)",
         len({header(m, "dlt-phan-vung") for m in ban.values()}) == 1, {k: header(m, "dlt-phan-vung") for k, m in ban.items()})
    kiem("topic .dlt tang dung 3 ban ghi", tong_ban_ghi(TOPIC_CLICK + ".dlt") == dlt0 + 3, (dlt0, tong_ban_ghi(TOPIC_CLICK + ".dlt")))
    kiem("ban hop le gui SAU ban hong (cung phan vung) van duoc tra tien: +1 khoan thu, +2.000 vao vi sh1",
         cho(lambda: so_luot_tinh_tien(pid) == n0 + 1 and vi(sh1)["availableVnd"] == v0 + 2000, 60),
         (so_luot_tinh_tien(pid), n0, vi(sh1)["availableVnd"], v0))
    kiem("nhom ledger khong ket: lag ve 0", cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0, 60), lag_nhom(NHOM_LEDGER, TOPIC_CLICK))

    cac_ma = [ma_ca(NHOM_LEDGER, TOPIC_CLICK, m) for m in ban.values()]
    kiem("moi ban ghi hong co MOT email ky thuat toi ops.alert_email (ma ca = nhom.dlt:topic:phan vung:offset)",
         all(cho(lambda ma=ma: len(email_co_ma(ADDR_OPS, ma, TIEU_DE_DLT)) >= 1, 90) for ma in cac_ma), cac_ma)
    time.sleep(6)       # de yen them: ban nao gui trung se hien ra
    kiem("DUNG MOT email cho moi ban ghi (khong lap lai), tong 3 email cho 3 ban ghi",
         all(len(email_co_ma(ADDR_OPS, ma, TIEU_DE_DLT)) == 1 for ma in cac_ma) and len(thu_gui_toi(ADDR_OPS, TIEU_DE_DLT)) == 3,
         ([len(email_co_ma(ADDR_OPS, ma, TIEU_DE_DLT)) for ma in cac_ma], len(thu_gui_toi(ADDR_OPS, TIEU_DE_DLT))))
    e0 = (thu_gui_toi(ADDR_OPS, TIEU_DE_DLT) or [{}])[0]
    kiem("email noi ro nguon, loai ca, topic va vi tri ban ghi (de doi ky thuat tim)",
         "ledger-svc" in (e0.get("Text") or "") and "ban_ghi_kafka_vao_dlt" in (e0.get("Text") or "") and TOPIC_CLICK in (e0.get("Text") or ""),
         (e0.get("Text") or "")[:400])

    # =================================================================================
    print("\n[3] Ban ghi TRUNG: cung eventId, hoac khac eventId nhung cung clickId → chi tra tien MOT lan")
    c1, e1 = str(uuid.uuid4()), str(uuid.uuid4())
    env1 = dong_json(phong_bi("click.validated", 1, click_validated(c1, lk2["id"], sh2["id"], pid), event_id=e1))
    v0, n0, chi0 = vi(sh2)["availableVnd"], so_luot_tinh_tien(pid), ngan_sach_da_chi(pid)
    gui_kafka(TOPIC_CLICK, sh2["id"], env1)
    gui_kafka(TOPIC_CLICK, sh2["id"], env1)
    kiem("gui CUNG mot ban ghi 2 lan → 1 khoan thu cong link, vi +2.000 mot lan",
         cho(lambda: so_luot_tinh_tien(pid) == n0 + 1 and vi(sh2)["availableVnd"] == v0 + 2000, 60), (so_luot_tinh_tien(pid), n0, vi(sh2)["availableVnd"], v0))
    env2 = dong_json(phong_bi("click.validated", 1, click_validated(c1, lk2["id"], sh2["id"], pid), event_id=str(uuid.uuid4())))
    gui_kafka(TOPIC_CLICK, sh2["id"], env2)
    kiem("gui lai voi eventId KHAC nhung cung clickId → van chi 1 khoan thu (ledger chan theo ClickId)",
         cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0, 60), lag_nhom(NHOM_LEDGER, TOPIC_CLICK))
    time.sleep(3)
    kiem("sau ca 3 ban: dung +1 khoan thu, vi +2.000, ngan sach cong link da chi tang dung 2.600 (2.000 nguoi chia se + 600 nen tang)",
         so_luot_tinh_tien(pid) == n0 + 1 and vi(sh2)["availableVnd"] == v0 + 2000 and ngan_sach_da_chi(pid) == chi0 + 2600,
         (so_luot_tinh_tien(pid), n0, vi(sh2)["availableVnd"], v0, ngan_sach_da_chi(pid), chi0))
    kiem("sql: dung mot dong earnings cho clickId do",
         sql("ledger", f"select count(*) from earnings where source_id='{c1}' and kind='GateClick'") == "1", sql("ledger", f"select count(*) from earnings where source_id='{c1}'"))

    # =================================================================================
    print("\n[4] Ca du lieu hong co ket cuc tat dinh (du an khong co ky quy): email ky thuat, KHONG vao .dlt, khong ket")
    dlt1 = tong_ban_ghi(TOPIC_CLICK + ".dlt")
    c2, du_an_la = str(uuid.uuid4()), str(uuid.uuid4())
    gui_kafka(TOPIC_CLICK, sh1["id"], dong_json(phong_bi("click.validated", 1, click_validated(c2, lk1["id"], sh1["id"], du_an_la))))
    kiem("co DUNG MOT email 'Khong tra duoc tien luot vuot link' neu ro luot do",
         cho(lambda: len(email_co_ma(ADDR_OPS, c2, TIEU_DE_KHONG_TRA)) >= 1, 90), [e["Subject"] for e in thu_gui_toi(ADDR_OPS)])
    time.sleep(5)
    kiem("moi luot chi 1 email (khong lap)", len(email_co_ma(ADDR_OPS, c2, TIEU_DE_KHONG_TRA)) == 1, len(email_co_ma(ADDR_OPS, c2, TIEU_DE_KHONG_TRA)))
    kiem("ban ghi KHONG vao topic .dlt (ca ky thuat: thu lai vo ich, da bao doi ky thuat)", tong_ban_ghi(TOPIC_CLICK + ".dlt") == dlt1, (dlt1, tong_ban_ghi(TOPIC_CLICK + ".dlt")))
    kiem("khong co khoan thu nao cho clickId do; nhom doc khong ket (lag 0)",
         sql("ledger", f"select count(*) from earnings where source_id='{c2}'") == "0" and cho(lambda: lag_nhom(NHOM_LEDGER, TOPIC_CLICK) == 0, 60),
         lag_nhom(NHOM_LEDGER, TOPIC_CLICK))

    # =================================================================================
    print("\n[5] Khoi tao lai bo dem tien gate:issued khi Redis mat khoa")
    dat("gate.budget_reseed_wait", 3)
    cho_moi_noi_doc_lai_setting(G, admin)
    khoa_issued = f"gate:issued:{pid.replace('-', '')}"
    truoc = redis("get", khoa_issued)
    chi = ngan_sach_da_chi(pid)
    kiem("bo dem co san: gate:issued la so nguyen va nho hon ledger da chi (ledger co them cac ban ghi tong hop o [2], [3])",
         truoc.isdigit() and int(truoc) < chi, (truoc, chi))
    redis("del", khoa_issued)
    kiem("Redis mat khoa: gate khoi tao lai bo dem = DUNG so ledger da chi (sau gate.budget_reseed_wait)",
         cho(lambda: redis("get", khoa_issued) == str(chi), 90, 2), (redis("get", khoa_issued), chi))
    r = cho(lambda: (lambda x: x if x.status_code == 200 else None)(phien(lk1["code"], ip_moi())), 90, 2)
    kiem("sau khi khoi tao lai gate phuc vu du an tro lai (mo duoc phien, co cau hoi)", r is not None and len(r.json()["questions"]) == 3, r.text if r is not None else None)

    pid2, _ = tao_du_an_cong_link(biz, "kafka cong link 2", so_that=4, ngan_sach=20000)
    khoa2 = f"gate:issued:{pid2.replace('-', '')}"
    kiem("du an CHUA chi dong nao: bo dem = 0", cho(lambda: redis("get", khoa2) == "0", 30), redis("get", khoa2))
    redis("del", khoa2)
    kiem("mat khoa → khoi tao lai 0 NGAY (khong cho gate.budget_reseed_wait vi chua co luot tren duong)", cho(lambda: redis("get", khoa2) == "0", 20), redis("get", khoa2))
    for p in (pid2, pid):
        requests.post(G + f"/projects/{p}/pause", headers=biz["h"])
        cho(lambda p=p: requests.post(G + f"/projects/{p}/cancel", headers=biz["h"], json={"reason": "e2e don dep"}).status_code == 200, 30, 1)

    kiem("ket thuc: khong co muc nao bi de rieng o gate:events:dead", do_dai_dead() == dead0, (dead0, do_dai_dead()))
finally:
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e kafka cong link: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
