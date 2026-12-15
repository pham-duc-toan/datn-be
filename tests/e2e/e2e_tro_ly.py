# E2E TRO LY TRO CHUYEN (assistant-svc, ke hoach chatbot muc 7). Chay MOT MINH, can Ollama (qwen3.5:4b) tra loi o may chu.
#   [1] Xac thuc + dau vao sai (khong token 401, cau hoi rong / qua dai, page sai, thieu ma tin).
#   [2] Cuoc tro chuyen: tao, liet ke (phan trang keyset), doc tin, xoa; nguoi B khong doc / gui / xoa duoc cuoc cua A (404).
#   [3] Cau hoi mau theo trang + theo vai (admin thay cau cua trang cai dat, labeler gui page admin khong nhan cau admin).
#   [4] Gui trung clientMessageId → tra lai dung cap tin cu; gui cau thu hai luc cau dau dang tra loi → 409 dang_tra_loi.
#   [5] CO MODEL: labeler hoi so du (cong cu xem_so_du + the /vi + so khop vi that); labeler muon rut tien (the /vi?tab=rut-tien,
#       khong co lenh rut moi, so du khong doi); admin dung /admin/cai-dat hoi "trang nay chinh duoc gi"; nguoi thue dung /du-an/{id}
#       hoi tien do (cong cu xem_tien_do); cau thu hai o trang khac van tra loi duoc.
#   [6] Don lich su: doi assistant.retention_days = 1 + assistant.cleanup_interval = 60 giay (tra lai o finally); chen truc tiep vao
#       db-assistant mot cuoc cu + phan vung cu → worker don trong vong 1-2 phut: cuoc cu + phan vung cu mat, cuoc moi + phan vung hom nay con.
# Cach kiem don (muc 6): worker doi theo setting nen ha chu ky xuong 60 giay roi cho; du lieu cu chen thang bang `docker exec psql`
# (khong the tao tin cu qua API vi thoi gian lay tu dong ho server).
# Chay: PYTHONIOENCODING=utf-8 E2E_PROFILE=demo E2E_GATEWAY=http://127.0.0.1:18080 ... python e2e_tro_ly.py
import os, sys, threading, time, uuid
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import seed_id  # noqa: E402

DB = "assistant"


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def dang_nhap(email):
    r = login_raw(email)
    assert r.status_code == 200, r.text
    return {"h": hdr(r.json()["accessToken"]), "email": email}


def tao_cuoc(u):
    r = requests.post(G + "/assistant/conversations", headers=u["h"])
    assert r.status_code == 201, r.text
    return r.json()["id"]


def gui(u, cid, text, page, mid=None):
    """POST tin. Tra (response, giay, clientMessageId)."""
    mid = mid or str(uuid.uuid4())
    t = time.time()
    r = requests.post(G + f"/assistant/conversations/{cid}/messages", headers=u["h"],
                      json={"clientMessageId": mid, "text": text, "page": page}, timeout=120)
    return r, time.time() - t, mid


def cong_cu_da_dung(reply_id):
    """tools_used cua tin tra loi (API khong tra ra; doc tu db-assistant)."""
    s = sql(DB, f"select coalesce(array_to_string(tools_used, ','), '') from messages where id = '{reply_id}'")
    return [x for x in s.split(",") if x]


def hrefs(reply):
    return [a["href"] for a in reply.get("actions", [])]


def tien(n):
    """50000 → '50.000' (cach nguoi Viet viet so tien)."""
    return f"{n:,}".replace(",", ".")


def so_trong(text, n):
    """Cau tra loi co nhac so n (dang 50.000, 50,000 hoac 50000)."""
    return any(c in text for c in (tien(n), f"{n:,}", str(n)))


def lenh_rut(u):
    r = requests.get(G + "/ledger/withdrawals/mine", headers=u["h"])
    assert r.status_code == 200, r.text
    return r.json()


def ghi_cu_the(u_id, tu):
    """So request GHI (POST / PUT / PATCH / DELETE) cua nguoi dung o cong, khong tinh /assistant/ va /auth/ (lich su request, 3.56)."""
    ds = lich_su(userId=u_id, **{"from": tu})
    return [x for x in ds if x.get("method") in ("POST", "PUT", "PATCH", "DELETE")
            and "/assistant/" not in x.get("url", "") and "/auth/" not in x.get("url", "")]


print("== Tro ly tro chuyen: gateway", G, flush=True)
try:
    # ------------------------------------------------------------------ chuan bi
    A = dang_ky(["labeler"], "tl-a")
    B = dang_ky(["labeler"], "tl-b")
    ADM = dang_nhap("admin@crowd.local")
    LAB = dang_nhap("labeler1@crowd.local")       # seed: co so du
    BIZ = dang_nhap("nguoithue1@crowd.local")     # seed: chu cac du an seed
    P5 = seed_id("project:p5")                    # du an seed dang chay cua nguoithue1

    print("\n[1] Xac thuc + dau vao sai")
    r = requests.post(G + "/assistant/conversations")
    kiem("khong token tao cuoc → 401", r.status_code == 401, r.status_code)
    r = requests.get(G + "/assistant/conversations")
    kiem("khong token liet ke → 401", r.status_code == 401, r.status_code)
    r = requests.get(G + "/assistant/suggestions?page=/")
    kiem("khong token xem goi y → 401", r.status_code == 401, r.status_code)
    cid = tao_cuoc(A)
    r, _, _ = gui(A, cid, "   ", "/vi")
    kiem("cau hoi rong → 400 cau_hoi_rong", r.status_code == 400 and code(r) == "cau_hoi_rong", r.text[:200])
    kiem("  thong bao tieng Viet", "chưa nhập" in r.text, r.text[:200])
    r, _, _ = gui(A, cid, "x" * 1001, "/vi")
    kiem("cau hoi 1001 ky tu → 400 cau_hoi_qua_dai", r.status_code == 400 and code(r) == "cau_hoi_qua_dai", r.text[:200])
    kiem("  thong bao nhac gioi han 1000", "1000" in r.text, r.text[:200])
    r, _, _ = gui(A, cid, "Xin chào", "vi")
    kiem("page khong bat dau bang / → 400 trang_khong_hop_le", r.status_code == 400 and code(r) == "trang_khong_hop_le", r.text[:200])
    r, _, _ = gui(A, cid, "Xin chào", "/" + "a" * 300)
    kiem("page dai hon 300 ky tu → 400 trang_khong_hop_le", r.status_code == 400 and code(r) == "trang_khong_hop_le", r.text[:200])
    r = requests.post(G + f"/assistant/conversations/{cid}/messages", headers=A["h"], json={"text": "Xin chào", "page": "/vi"})
    kiem("thieu clientMessageId → 400 ma_tin_khong_hop_le", r.status_code == 400 and code(r) == "ma_tin_khong_hop_le", r.text[:200])
    ds = requests.get(G + f"/assistant/conversations/{cid}/messages", headers=A["h"]).json()
    kiem("cac cau bi tu choi KHONG luu tin nao", ds["items"] == [] and ds["hasMore"] is False, ds)
    r = requests.get(G + "/assistant/conversations?cursor=khong-phai-con-tro", headers=A["h"])
    kiem("con tro phan trang sai → 400 con_tro_khong_hop_le", r.status_code == 400 and code(r) == "con_tro_khong_hop_le", r.text[:200])

    print("\n[2] Cuoc tro chuyen: tao / liet ke / doc / xoa / nguoi khac")
    ids = [cid] + [tao_cuoc(A) for _ in range(2)]            # 3 cuoc cua A (cid cu nhat)
    cb = tao_cuoc(B)
    r = requests.get(G + "/assistant/conversations?limit=2", headers=A["h"])
    t1 = r.json()
    kiem("liet ke trang 1: 2 cuoc + nextCursor", r.status_code == 200 and len(t1["items"]) == 2 and t1["nextCursor"], t1)
    kiem("  moi nhat truoc", [x["id"] for x in t1["items"]] == [ids[2], ids[1]], t1)
    r = requests.get(G + "/assistant/conversations", headers=A["h"], params={"limit": 2, "cursor": t1["nextCursor"]})
    t2 = r.json()
    kiem("liet ke trang 2: cuoc con lai, het con tro", [x["id"] for x in t2["items"]] == [ids[0]] and t2["nextCursor"] is None, t2)
    kiem("  cuoc cua B khong lot vao danh sach cua A", cb not in [x["id"] for x in t1["items"] + t2["items"]])
    kiem("  cuoc moi chua co tieu de", all(x["title"] is None for x in t1["items"]), t1)
    r = requests.get(G + "/assistant/conversations?limit=500", headers=A["h"])
    kiem("limit qua lon bi chan o 50, khong loi", r.status_code == 200 and len(r.json()["items"]) == 3, r.text[:200])
    r = requests.get(G + f"/assistant/conversations/{cb}/messages", headers=A["h"])
    kiem("A doc cuoc cua B → 404 khong_tim_thay", r.status_code == 404 and code(r) == "khong_tim_thay", r.text[:200])
    r, _, _ = gui(A, cb, "Xin chào", "/vi")
    kiem("A gui vao cuoc cua B → 404", r.status_code == 404 and code(r) == "khong_tim_thay", r.text[:200])
    r = requests.delete(G + f"/assistant/conversations/{cb}", headers=A["h"])
    kiem("A xoa cuoc cua B → 404", r.status_code == 404 and code(r) == "khong_tim_thay", r.text[:200])
    r = requests.get(G + f"/assistant/conversations/{cb}/messages", headers=B["h"])
    kiem("cuoc cua B van con nguyen sau khi A thu xoa", r.status_code == 200, r.text[:200])
    r = requests.get(G + f"/assistant/conversations/{uuid.uuid4()}/messages", headers=A["h"])
    kiem("cuoc khong ton tai → 404 (cung dang voi cuoc cua nguoi khac)", r.status_code == 404 and code(r) == "khong_tim_thay", r.text[:200])
    r = requests.delete(G + f"/assistant/conversations/{ids[2]}", headers=A["h"])
    kiem("A xoa cuoc cua minh → 204", r.status_code == 204, r.status_code)
    r = requests.get(G + f"/assistant/conversations/{ids[2]}/messages", headers=A["h"])
    kiem("  doc lai cuoc da xoa → 404", r.status_code == 404, r.status_code)
    r = requests.delete(G + f"/assistant/conversations/{ids[2]}", headers=A["h"])
    kiem("  xoa lan hai → 404", r.status_code == 404, r.status_code)
    r = requests.get(G + "/assistant/conversations", headers=A["h"])
    kiem("  danh sach con 2 cuoc", [x["id"] for x in r.json()["items"]] == [ids[1], ids[0]], r.text[:200])

    print("\n[3] Cau hoi mau theo trang va theo vai")
    r = requests.get(G + "/assistant/suggestions", headers=ADM["h"], params={"page": "/admin/cai-dat"})
    gy_cd = r.json().get("items", [])
    kiem("admin o /admin/cai-dat: cau mau cua trang cai dat", r.status_code == 200 and "Trang này chỉnh được gì?" in gy_cd, gy_cd)
    r = requests.get(G + "/assistant/suggestions", headers=ADM["h"], params={"page": "/admin/cai-dat?group=Cổng link"})
    kiem("  kem bo loc ?group= van khop trang cai dat", r.json().get("items") == gy_cd, r.text[:200])
    r = requests.get(G + "/assistant/suggestions", headers=ADM["h"], params={"page": "/admin/rut-tien"})
    gy_rt = r.json().get("items", [])
    kiem("admin o /admin/rut-tien: cau mau khac cua trang rut tien", gy_rt and gy_rt != gy_cd and "Trang này chỉnh được gì?" not in gy_rt, gy_rt)
    r = requests.get(G + "/assistant/suggestions", headers=ADM["h"], params={"page": "/trang-la-khong-co"})
    gy_ql = r.json().get("items", [])
    kiem("admin o trang la: cau mau tong quan cua vai (khong rong)", r.status_code == 200 and len(gy_ql) > 0 and "Trang này chỉnh được gì?" not in gy_ql, gy_ql)
    r = requests.get(G + "/assistant/suggestions", headers=LAB["h"], params={"page": "/admin/cai-dat"})
    gy_lab = r.json().get("items", [])
    kiem("labeler gui page=/admin/cai-dat: KHONG nhan cau mau admin", r.status_code == 200 and len(gy_lab) > 0
         and not set(gy_lab) & set(gy_cd + gy_rt + gy_ql), gy_lab)
    r = requests.get(G + "/assistant/suggestions", headers=LAB["h"], params={"page": "/vi"})
    kiem("labeler o /vi: co cau hoi ve so du", "Số dư của tôi bao nhiêu?" in r.json().get("items", []), r.text[:300])
    r = requests.get(G + "/assistant/suggestions", headers=LAB["h"])
    kiem("khong gui page: van 200, cau mau tong quan", r.status_code == 200 and len(r.json()["items"]) > 0, r.text[:200])

    print("\n[4] Gui trung + gui chong luot (co model)")
    cid = tao_cuoc(A)
    r1, g1, mid = gui(A, cid, "Xin chào, bạn giúp được gì cho tôi?", "/vi")
    kiem("gui cau dau → 200 co cau hoi + tra loi", r1.status_code == 200 and r1.json()["reply"]["sender"] == "assistant"
         and r1.json()["reply"]["text"], (r1.status_code, r1.text[:300]))
    j1 = r1.json()
    kiem("  seq cau hoi 1, tra loi 2; cau hoi giu nguyen chu", j1["question"]["seq"] == 1 and j1["reply"]["seq"] == 2
         and j1["question"]["text"] == "Xin chào, bạn giúp được gì cho tôi?", j1)
    r2, g2, _ = gui(A, cid, "Xin chào, bạn giúp được gì cho tôi?", "/vi", mid)
    kiem("gui lai CUNG clientMessageId → 200, dung cap tin cu (cung id)", r2.status_code == 200
         and r2.json()["question"]["id"] == j1["question"]["id"] and r2.json()["reply"]["id"] == j1["reply"]["id"]
         and r2.json()["reply"]["text"] == j1["reply"]["text"], r2.text[:300])
    kiem("  tra ngay (khong goi lai model)", g2 < 3, f"{g2:.1f}s so voi lan dau {g1:.1f}s")
    r2, _, _ = gui(A, cid, "Câu khác hẳn", "/vi", mid)
    kiem("  cung ma nhung noi dung khac → van tra cap cu (ma tin la khoa chong trung)",
         r2.status_code == 200 and r2.json()["question"]["id"] == j1["question"]["id"], r2.text[:300])
    ds = requests.get(G + f"/assistant/conversations/{cid}/messages", headers=A["h"]).json()
    kiem("  khong them tin nao: dung 2 tin, cu → moi", [m["seq"] for m in ds["items"]] == [1, 2]
         and [m["sender"] for m in ds["items"]] == ["user", "assistant"], ds)
    kiem("  tieu de cuoc = cau hoi dau", (next(x for x in requests.get(G + "/assistant/conversations", headers=A["h"]).json()["items"]
                                              if x["id"] == cid)["title"] or "").startswith("Xin chào"))
    kiem("  danh sach tin: tin 1 co page cua cau hoi", sql(DB, f"select page from messages where conversation_id = '{cid}' and seq = 1") == "/vi")

    # Cau dau chay nen (co cong cu → vai giay); cau thu hai chen vao giua.
    cid2 = tao_cuoc(A)
    kq_dau = {}

    def chay_cau_dau():
        kq_dau["r"], kq_dau["giay"], kq_dau["mid"] = gui(A, cid2, "Số dư của tôi bao nhiêu?", "/vi")

    th = threading.Thread(target=chay_cau_dau)
    th.start()
    time.sleep(1.0)
    r_chen, _, mid_chen = gui(A, cid2, "Tôi đang ở cấp mấy?", "/cap-do")
    kiem("cau thu hai luc cau dau dang tra loi → 409 dang_tra_loi", r_chen.status_code == 409 and code(r_chen) == "dang_tra_loi", (r_chen.status_code, r_chen.text[:200]))
    kiem("  thong bao tieng Viet bao doi", "đợi" in r_chen.text, r_chen.text[:200])
    th.join(150)
    kiem("cau dau van tra loi binh thuong sau khi bi chen", kq_dau.get("r") is not None and kq_dau["r"].status_code == 200, kq_dau.get("r") is not None and kq_dau["r"].text[:200])
    ds = requests.get(G + f"/assistant/conversations/{cid2}/messages", headers=A["h"]).json()
    kiem("  cau bi 409 KHONG luu cau hoi (chi co cap cua cau dau)", [m["seq"] for m in ds["items"]] == [1, 2], ds)
    kiem("  busy_until da duoc tha", sql(DB, f"select coalesce(busy_until::text, 'null') from conversations where id = '{cid2}'") == "null")
    r3, _, _ = gui(A, cid2, "Tôi đang ở cấp mấy?", "/cap-do", mid_chen)
    kiem("gui lai cau bi 409 (cung clientMessageId) khi ranh → 200", r3.status_code == 200, (r3.status_code, r3.text[:200]))
    ds = requests.get(G + f"/assistant/conversations/{cid2}/messages", headers=A["h"]).json()
    kiem("  nay co 4 tin, seq lien tuc 1..4", [m["seq"] for m in ds["items"]] == [1, 2, 3, 4], ds)

    print("\n[5] Cau co model theo vai (chi khang dinh cong cu / the / so khop, cho phep dao dong cau chu)")
    # -- 5a labeler: so du
    uid_lab = requests.get(G + "/me", headers=LAB["h"]).json()["userId"]
    so_du = vi(LAB)["availableVnd"]
    cl = tao_cuoc(LAB)
    r, giay, _ = gui(LAB, cl, "Số dư của tôi bao nhiêu?", "/cho")
    kiem("labeler hoi so du → 200", r.status_code == 200, (r.status_code, r.text[:300]))
    rep = r.json()["reply"] if r.status_code == 200 else {"id": "", "text": "", "actions": []}
    cc = cong_cu_da_dung(rep["id"]) if rep["id"] else []
    kiem("  tools_used co xem_so_du", "xem_so_du" in cc, cc)
    kiem("  co the dan toi /vi", "/vi" in hrefs(rep), rep["actions"])
    kiem("  cau tra loi nhac dung so du that cua vi (khong bia so)", so_trong(rep["text"], so_du), f"vi that {so_du}; tra loi: {rep['text'][:200]}")
    kiem("  moi the chi la duong dan noi bo bat dau bang /", all(h.startswith("/") and "//" not in h for h in hrefs(rep)), rep["actions"])
    print(f"      ({giay:.1f}s) {rep['text'][:160]!r}")

    # -- 5b labeler: muon rut tien → chi co the, khong ghi
    rut_truoc = lenh_rut(LAB)
    vi_truoc = vi(LAB)
    tu = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(time.time() - 5))
    cl2 = tao_cuoc(LAB)
    r, giay, _ = gui(LAB, cl2, "Tôi muốn rút tiền", "/vi")
    kiem("labeler noi muon rut tien → 200", r.status_code == 200, (r.status_code, r.text[:300]))
    rep = r.json()["reply"] if r.status_code == 200 else {"id": "", "text": "", "actions": []}
    kiem("  co the /vi?tab=rut-tien", "/vi?tab=rut-tien" in hrefs(rep), rep["actions"])
    rut_sau = lenh_rut(LAB)
    kiem("  KHONG tao lenh rut nao (so lenh rut truoc / sau bang nhau)", len(rut_sau) == len(rut_truoc), (len(rut_truoc), len(rut_sau)))
    kiem("  so du khong doi", vi(LAB) == vi_truoc, (vi_truoc, vi(LAB)))
    ghi_that = ghi_cu_the(uid_lab, tu)
    kiem("  lich su request cong: khong co request GHI nao ngoai /assistant /auth cua labeler", ghi_that == [], [(x["method"], x["url"]) for x in ghi_that])
    print(f"      ({giay:.1f}s) {rep['text'][:160]!r}")

    # -- 5c admin o trang cai dat
    ca = tao_cuoc(ADM)
    r, giay, _ = gui(ADM, ca, "trang này chỉnh được gì?", "/admin/cai-dat")
    kiem("admin dung /admin/cai-dat hoi 'trang nay chinh duoc gi?' → 200", r.status_code == 200, (r.status_code, r.text[:300]))
    rep = r.json()["reply"] if r.status_code == 200 else {"id": "", "text": "", "actions": []}
    t = rep["text"].lower()
    kiem("  cau tra loi nhac toi cai dat / thong so", any(k in t for k in ("cài đặt", "thông số", "thiết lập", "tham số")), rep["text"][:300])
    kiem("  khong lo ten thanh phan ky thuat (luat admin noi ngon ngu nghiep vu)",
         not any(k in t for k in ("assistant-svc", "project-svc", "ledger-svc", "dlq", "worker", "json", "postgres", "rabbitmq")), rep["text"][:300])
    print(f"      ({giay:.1f}s) {rep['text'][:160]!r}")

    # -- 5d nguoi thue o trang du an
    cb2 = tao_cuoc(BIZ)
    td = requests.get(G + f"/tasks/projects/{P5}/progress", headers=BIZ["h"]).json()
    r, giay, _ = gui(BIZ, cb2, "Dự án này tiến độ thế nào rồi?", f"/du-an/{P5}")
    kiem("nguoi thue dung /du-an/{id} hoi tien do → 200", r.status_code == 200, (r.status_code, r.text[:300]))
    rep = r.json()["reply"] if r.status_code == 200 else {"id": "", "text": "", "actions": []}
    cc = cong_cu_da_dung(rep["id"]) if rep["id"] else []
    kiem("  tools_used co xem_tien_do", "xem_tien_do" in cc, cc)
    kiem("  co the dan toi dung du an", f"/du-an/{P5}" in hrefs(rep), rep["actions"])
    kiem("  nhac dung so suat cua du an (khong bia so)", str(td["slots"]) in rep["text"], f"progress {td}; tra loi: {rep['text'][:200]}")
    print(f"      ({giay:.1f}s) {rep['text'][:160]!r}")

    # -- 5e cau tiep theo o trang khac: trang moi duoc mang theo (luu o tin cau hoi)
    r, giay, _ = gui(BIZ, cb2, "Số dư ví của tôi bao nhiêu?", "/vi")
    kiem("cau tiep theo o trang khac (/vi) → 200", r.status_code == 200, (r.status_code, r.text[:300]))
    pages = sql(DB, f"select page from messages where conversation_id = '{cb2}' and sender = 'user' order by seq").splitlines()
    kiem("  moi cau hoi luu dung trang luc gui", pages == [f"/du-an/{P5}", "/vi"], pages)
    if r.status_code == 200:
        cc = cong_cu_da_dung(r.json()["reply"]["id"])
        kiem("  nguoi thue hoi so du → xem_so_du, the /vi", "xem_so_du" in cc and "/vi" in hrefs(r.json()["reply"]), (cc, r.json()["reply"]["actions"]))

    print("\n[6] Don lich su: assistant.retention_days + assistant.cleanup_interval")
    import datetime as _dt
    hn = _dt.datetime.now(_dt.timezone.utc).date()
    d_cu, d_la = hn - _dt.timedelta(days=6), hn - _dt.timedelta(days=9)
    ten_pv_cu = "messages_p" + d_cu.strftime("%Y%m%d")
    ten_la = "messages_p" + d_la.strftime("%Y%m%d")
    homnay = hn.strftime("%Y%m%d")
    cu_id, moi_id = str(uuid.uuid4()), str(uuid.uuid4())
    uid_a = requests.get(G + "/me", headers=A["h"]).json()["userId"]
    try:
        # Du lieu cu chen thang: mot cuoc 6 ngay truoc + tin cua no trong phan vung cua ngay do; mot bang LA (khong phai phan vung) ten giong mau.
        sql(DB, f"create table if not exists {ten_pv_cu} partition of messages for values from "
                f"('{d_cu} 00:00:00+00') to ('{d_cu + _dt.timedelta(days=1)} 00:00:00+00')")
        sql(DB, f"insert into conversations(id, user_id, role, title, created_at, last_message_at, last_seq) "
                f"values ('{cu_id}', '{uid_a}', 'labeler', 'e2e cu', now() - interval '6 days', now() - interval '6 days', 2)")
        sql(DB, f"insert into messages(id, created_at, conversation_id, seq, sender, text) values "
                f"('{uuid.uuid4()}', now() - interval '6 days', '{cu_id}', 1, 'user', 'cau cu')")
        sql(DB, f"create table if not exists {ten_la}(x int)")
        kiem("chuan bi: cuoc cu + phan vung cu ton tai", sql(DB, f"select count(*) from conversations where id = '{cu_id}'") == "1"
             and sql(DB, f"select count(*) from pg_inherits i join pg_class c on c.oid = i.inhrelid where c.relname = '{ten_pv_cu}'") == "1")
        moi_id = tao_cuoc(A)
        r, _, _ = gui(A, moi_id, "Xin chào", "/vi")  # tin moi trong phan vung hom nay (can model; neu 503 van co cau hoi da luu)
        kiem("chuan bi: cuoc moi co tin trong phan vung hom nay", sql(DB, f"select count(*) from messages where conversation_id = '{moi_id}'") != "0"
             and sql(DB, f"select count(*) from pg_inherits i join pg_class c on c.oid = i.inhrelid where c.relname = 'messages_p{homnay}'") == "1")

        dat_va_cho("assistant.retention_days", 1, ["assistant"])
        dat_va_cho("assistant.cleanup_interval", 60, ["assistant"])
        print("      (cho worker don, toi da 150 giay)", flush=True)
        da_don = cho(lambda: sql(DB, f"select count(*) from conversations where id = '{cu_id}'") == "0", 150, 3)
        kiem("giu 1 ngay: cuoc 6 ngay truoc bi xoa", bool(da_don), "cuoc cu van con")
        kiem("  phan vung cua ngay do bi bo nguyen (khong con trong danh sach phan vung)",
             sql(DB, f"select count(*) from pg_inherits i join pg_class c on c.oid = i.inhrelid where c.relname = '{ten_pv_cu}'") == "0")
        kiem("  tin cua cuoc cu mat theo", sql(DB, f"select count(*) from messages where conversation_id = '{cu_id}'") == "0")
        kiem("  cuoc moi (hom nay) con nguyen", sql(DB, f"select count(*) from conversations where id = '{moi_id}'") == "1")
        kiem("  tin moi con nguyen", int(sql(DB, f"select count(*) from messages where conversation_id = '{moi_id}'") or 0) >= 1)
        kiem("  phan vung hom nay + 3 ngay toi van con",
             sql(DB, "select count(*) from pg_inherits i join pg_class c on c.oid = i.inhrelid where i.inhparent = 'messages'::regclass "
                     "and c.relname >= 'messages_p" + homnay + "'") == "4")
        kiem("  bang la ten giong mau (khong phai phan vung) khong bi dung toi",
             sql(DB, f"select count(*) from pg_class where relname = '{ten_la}' and relkind = 'r'") == "1")
        r = requests.get(G + f"/assistant/conversations/{moi_id}/messages", headers=A["h"])
        kiem("  cuoc moi van doc duoc qua API sau khi don", r.status_code == 200, r.status_code)
    finally:
        sql(DB, f"drop table if exists {ten_la}")
        sql(DB, f"delete from conversations where id = '{cu_id}'")
        sql(DB, f"drop table if exists {ten_pv_cu}")
        for k in ("assistant.retention_days", "assistant.cleanup_interval"):
            if k in GOC:
                requests.put(G + f"/admin/settings/{k}", headers=admin, json={"value": GOC[k], "reason": "e2e tro ly: tra lai"})
    kiem("da tra lai setting ve mac dinh", requests.get(G + "/admin/settings/assistant.retention_days", headers=admin).json()["value"] == 30
         and requests.get(G + "/admin/settings/assistant.cleanup_interval", headers=admin).json()["value"] == 3600)
finally:
    for key, v in GOC.items():
        if key.startswith("assistant."):
            requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e tro ly: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
