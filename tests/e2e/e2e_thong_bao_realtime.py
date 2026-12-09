# E2E THONG BAO: ngon ngu thong bao / email (FC-08); day realtime qua WebSocket (ve ky HMAC khong luu, qua gateway);
# 2FA → thong bao + email BAT BUOC; loi moi email chua co tai khoan → email kem link dang ky;
# han giu thong bao; thong bao PHAT CHUNG (kien truc 3.55): mot dong cho ca doi tuong, doc / da doc theo con tro,
# day realtime theo vai tro, dot email bo qua nguoi tat email va co gioi han toc do.
# Chay: python e2e_thong_bao_realtime.py   (stack demo: E2E_PROFILE=demo)
import base64, hashlib, hmac, json, os, struct, sys, time, uuid
import requests
import websocket

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import RABBIT_MGMT, RABBIT_PASSWORD, RABBIT_USER  # noqa: E402
from tai_khoan_e2e import thu_moi_nhat  # noqa: E402
from moi_truong import MAILPIT as MAILPIT_URL  # noqa: E402

WS = G.replace("http://", "ws://").replace("https://", "wss://")


def nap(u, so):
    nap_chuyen_khoan(u, so)
    assert cho(lambda: vi(u)["businessAvailableVnd"] >= so, 30), vi(u)


def totp(secret_b32):
    key = base64.b32decode(secret_b32 + "=" * (-len(secret_b32) % 8))
    h = hmac.new(key, struct.pack(">Q", int(time.time()) // 30), hashlib.sha1).digest()
    o = h[-1] & 0x0F
    return "%06d" % ((struct.unpack(">I", h[o:o + 4])[0] & 0x7FFFFFFF) % 1000000)


def ve(u):
    r = requests.post(G + "/notifications/me/realtime-ticket", headers=u["h"])
    assert r.status_code == 200, r.text
    return r.json()["ticket"]


def ma_dong(ws):
    """Doc khung dau tien: khung DONG → ma dong (2 byte dau); khong phai → None."""
    op, data = ws.recv_data(control_frame=True)
    ws.close()
    return struct.unpack(">H", data[:2])[0] if op == websocket.ABNF.OPCODE_CLOSE and len(data) >= 2 else None


def mo_ws(ticket):
    return websocket.create_connection(f"{WS}/notifications/realtime?ticket={ticket}", timeout=20)


def b64url(b):
    return base64.urlsafe_b64encode(b).decode().rstrip("=")


def doi_nguoi_trong_ve(ticket, user_id):
    """Ke xau sua phan than ve sang nguoi khac, giu nguyen chu ky cu."""
    than = json.dumps({"u": user_id, "r": ["labeler", "business"], "e": int(time.time() * 1000) + 3600_000}).encode()
    return b64url(than) + "." + ticket.split(".", 1)[1]


def ws_san_sang(u):
    ws = mo_ws(ve(u))
    assert json.loads(ws.recv()).get("kind") == "connected"
    return ws


def khung_tiep(ws, giay):
    """Khung JSON tiep theo trong `giay` giay; het gio → None."""
    ws.settimeout(giay)
    try:
        return json.loads(ws.recv())
    except websocket.WebSocketTimeoutException:
        return None


def ds_tb(u):
    return requests.get(G + "/notifications/me?pageSize=100", headers=u["h"]).json()["items"]


def chua_doc(u):
    return requests.get(G + "/notifications/me/unread-count", headers=u["h"]).json()["count"]


MA_LABELER = "00000000-0000-0000-0000-000000000002"
MA_BUSINESS = "00000000-0000-0000-0000-000000000003"


try:
    u = dang_ky(["labeler"], "tbrt")

    # =================================================================================
    print("\n[1] Ngon ngu thong bao (FC-08)")
    kiem("mac dinh tieng Viet", requests.get(G + "/notifications/me/language", headers=u["h"]).json()["language"] == "vi")
    kiem("ngon ngu la → 400", requests.put(G + "/notifications/me/language", headers=u["h"], json={"language": "fr"}).status_code == 400)
    r = requests.put(G + "/notifications/me/language", headers=u["h"], json={"language": "EN"})
    kiem("chon tieng Anh", r.status_code == 200 and r.json()["language"] == "en", r.text)

    # =================================================================================
    print("\n[2] WebSocket realtime qua gateway")
    kiem("ve sai → dong ngay, ma 4401", ma_dong(mo_ws("khong-hop-le")) == 4401)
    t = ve(u)
    ws = mo_ws(t)
    chao = json.loads(ws.recv())
    kiem("mo WebSocket bang ve → khung connected", chao.get("kind") == "connected", chao)
    ws2 = mo_ws(t)
    kiem("ve ky khong luu: dung lai trong han van mo duoc (danh doi 3.55)", json.loads(ws2.recv()).get("kind") == "connected")
    ws2.close()
    kiem("sua than ve sang nguoi khac (giu chu ky cu) → dong ngay, ma 4401",
         ma_dong(mo_ws(doi_nguoi_trong_ve(t, str(uuid.uuid4())))) == 4401)
    kiem("ve gom hai phan base64url, khong chua + / =", t.count(".") == 1 and not any(c in t for c in "+/="), t)
    kiem("khong con bang realtime_tickets", sql("notification", "select to_regclass('realtime_tickets') is null") == "t")

    # Bat 2FA → user.two_factor_changed → thong bao BaoMat (tieng Anh) day qua WebSocket.
    secret = requests.post(G + "/me/2fa/setup", headers=u["h"]).json()["secret"]
    requests.post(G + "/me/2fa/enable", headers=u["h"], json={"code": totp(secret)}).raise_for_status()
    ws.settimeout(30)
    khung = json.loads(ws.recv())
    tb = khung.get("notification") or {}
    kiem("nhan thong bao realtime ngay (khong can hoi lai)", khung.get("kind") == "notification" and tb.get("type") == "bao_mat", khung)
    kiem("noi dung theo ngon ngu da chon (tieng Anh)", tb.get("title") == "Two-factor authentication enabled", tb.get("title"))
    ws.close()
    kiem("cung thong bao co trong danh sach", any(x["id"] == tb.get("id") for x in requests.get(G + "/notifications/me", headers=u["h"]).json()["items"]))
    kiem("email bao mat BAT BUOC (tieng Anh)", thu_moi_nhat(u["email"], "Two-factor authentication enabled") is not None)

    # =================================================================================
    print("\n[3] Loi moi email chua co tai khoan → email kem link dang ky")
    biz = dang_ky(["business"], "tbrt-biz")
    nap(biz, 100_000)
    P, _ = tao_du_an(biz, "loi moi email", {"c0": "cau 0"}, 1, 1, 1000)
    kiem("du an chua duyet: moi → 409 du_an_chua_duoc_duyet",
         requests.post(G + f"/projects/{P}/members", headers=biz["h"], json={"email": f"e2e-{TAG}-som@crowd.local", "role": "labeler"}).status_code == 409)
    publish_va_duyet(biz, P)
    moi = f"e2e-{TAG}-moi-moi@crowd.local"
    r = requests.post(G + f"/projects/{P}/members", headers=biz["h"], json={"email": moi, "role": "labeler"})
    kiem("moi email chua co tai khoan → 202", r.status_code == 202, r.text)
    thu = cho(lambda: (lambda m: m if m else None)(
        requests.get(f"{MAILPIT_URL}/api/v1/search", params={"query": f'to:"{moi}"', "limit": 5}).json().get("messages")), 45)
    noi = requests.get(f"{MAILPIT_URL}/api/v1/message/{thu[0]['ID']}").json()["Text"] if thu else ""
    kiem("email loi moi co link dang ky kem email + ma loi moi", "/dang-ky?email=" in noi and "invitation=" in noi, noi[:300])

    print("\n[4] Han giu thong bao")
    cu = str(uuid.uuid4())
    sql("notification", f"insert into notifications (id, user_id, type, title, body, created_at, email_state, email_attempts, merged_count) "
                        f"values ('{cu}', '{u['id']}', 'he_thong', 'cu', 'cu', now() - interval '400 days', 'Skipped', 0, 1)")
    dat_va_cho("notification.cleanup_interval", 60, ["notification"])
    kiem("thong bao qua han giu (400 ngay > 180) bi xoa", cho(lambda: sql("notification", f"select count(*) from notifications where id = '{cu}'") == "0", 90))
    kiem("thong bao moi van con", sql("notification", f"select count(*) from notifications where id = '{tb.get('id')}'") == "1")
    nguoi_cu = str(uuid.uuid4())
    sql("notification", f"insert into broadcast_cursors (user_id, read_upto) values ('{nguoi_cu}', now() - interval '400 days')")
    kiem("con tro da doc phat chung cu hon han giu bi xoa",
         cho(lambda: sql("notification", f"select count(*) from broadcast_cursors where user_id = '{nguoi_cu}'") == "0", 90))

    # =================================================================================
    print("\n[5] Ve het han")
    dat_va_cho("notification.realtime_ticket_ttl", 5, ["notification"])
    t_cu = ve(u)
    time.sleep(6)
    kiem("ve qua han (5 giay) → dong ngay, ma 4401", ma_dong(mo_ws(t_cu)) == 4401)
    dat_va_cho("notification.realtime_ticket_ttl", GOC["notification.realtime_ticket_ttl"], ["notification"])

    # =================================================================================
    print("\n[6] Thong bao phat chung (kien truc 3.55): MOT dong cho ca doi tuong")
    lab_tat = dang_ky(["labeler"], "tbrt-tat")
    r = requests.put(G + "/notifications/me/preferences", headers=lab_tat["h"], json={"items": [{"type": "he_thong", "emailEnabled": False}]})
    kiem("labeler tat email thong bao he thong", r.status_code == 200, r.text)
    ws_l = ws_san_sang(u)
    ws_b = ws_san_sang(biz)
    chua_doc_truoc = chua_doc(u)
    # Thong bao phat chung CU HON con trong han giu (bo khac da gui) — nguoi moi dang ky cung thay la chua doc. Doc mot
    # thong bao phat chung moi hon thi con tro vuot qua chung luon (3.55: con tro chi mot moc).
    phat_chung_cu = sum(1 for x in ds_tb(u) if x["readAt"] is None and x["type"] == "he_thong")
    tieu_de = f"Bao tri phat chung {TAG}"
    r = requests.post(G + "/admin/announcements", headers=admin,
                      json={"title": tieu_de, "body": "He thong tam ngung 30 phut.", "audience": "labeler", "sendEmail": True})
    kiem("admin gui thong bao cho labeler → 201", r.status_code == 201, r.text)

    k = khung_tiep(ws_l, 30)
    tb_pc = (k or {}).get("notification") or {}
    kiem("labeler nhan qua WebSocket ngay", tb_pc.get("title") == tieu_de and tb_pc.get("type") == "he_thong" and tb_pc.get("readAt") is None, k)
    k_b = khung_tiep(ws_b, 5)
    kiem("nguoi thue (khong thuoc doi tuong) khong nhan khung nao", k_b is None, k_b)
    ws_l.close()
    ws_b.close()

    dong = sql("notification", f"select count(*) || '|' || min(user_id::text) from notifications where title = '{tieu_de}'")
    kiem("CHI MOT dong trong bang notifications, user_id = ma danh rieng cua labeler", dong == "1|" + MA_LABELER, dong)
    pc = next((x for x in ds_tb(u) if x["title"] == tieu_de), None)
    kiem("labeler thay trong danh sach, chua doc", pc is not None and pc["readAt"] is None, pc)
    kiem("dem chua doc tang 1", chua_doc(u) == chua_doc_truoc + 1, (chua_doc_truoc, chua_doc(u)))
    kiem("loc chi chua doc van co", any(x["title"] == tieu_de for x in
                                       requests.get(G + "/notifications/me?unreadOnly=true&pageSize=100", headers=u["h"]).json()["items"]))
    kiem("nguoi thue khong thay trong danh sach", all(x["title"] != tieu_de for x in ds_tb(biz)))
    kiem("nguoi thue danh dau da doc thong bao cua labeler → 404",
         requests.post(G + f"/notifications/me/{pc['id']}/read", headers=biz["h"]).status_code == 404)

    r = requests.post(G + f"/notifications/me/{pc['id']}/read", headers=u["h"])
    kiem("labeler danh dau da doc → 204", r.status_code == 204, r.text)
    pc2 = next((x for x in ds_tb(u) if x["title"] == tieu_de), {})
    kiem("da doc: readAt co gia tri, dem chua doc giam 1 (va bot ca thong bao phat chung cu hon, con tro mot moc)",
         pc2.get("readAt") is not None and chua_doc(u) == chua_doc_truoc - phat_chung_cu, (pc2, chua_doc_truoc, phat_chung_cu, chua_doc(u)))
    kiem("da doc luu bang con tro (1 dong broadcast_cursors cua labeler), dong phat chung khong doi",
         sql("notification", f"select count(*) from broadcast_cursors where user_id = '{u['id']}'") == "1"
         and sql("notification", f"select read_at is null from notifications where title = '{tieu_de}'") == "t")

    lab_sau = dang_ky(["labeler"], "tbrt-sau")
    pc3 = next((x for x in ds_tb(lab_sau) if x["title"] == tieu_de), None)
    kiem("labeler dang ky SAU van thay thong bao (chua doc)", pc3 is not None and pc3["readAt"] is None, pc3)
    r = requests.post(G + "/notifications/me/read-all", headers=lab_sau["h"])
    kiem("doc het → dem cua thong bao phat chung, chua doc ve 0",
         r.status_code == 200 and r.json()["updated"] >= 1 and chua_doc(lab_sau) == 0, r.text)

    kiem("dot email gui xong (Sent)", cho(lambda: sql("notification", f"select email_state from notifications where title = '{tieu_de}'") == "Sent", 120))
    kiem("labeler nhan email thong bao he thong", thu_moi_nhat(u["email"], tieu_de) is not None)
    kiem("labeler da tat email loai nay khong nhan email", thu_moi_nhat(lab_tat["email"], tieu_de, 3) is None)
    kiem("nguoi thue khong nhan email", thu_moi_nhat(biz["email"], tieu_de, 3) is None)

    print("\n[7] Gioi han toc do gui email phat chung")
    dat_va_cho("notification.broadcast_email_per_minute", 1, ["notification"])
    tieu_de2 = f"Thu toc do {TAG}"
    requests.post(G + "/admin/announcements", headers=admin,
                  json={"title": tieu_de2, "body": "x", "audience": "business", "sendEmail": True}).raise_for_status()
    kiem("lo dau gui xong: co con tro email_cursor",
         cho(lambda: sql("notification", f"select email_cursor is not null from notifications where title = '{tieu_de2}'") == "t", 60))
    cho_lai = sql("notification", f"select email_state || '|' || extract(epoch from email_next_at - now())::int from notifications where title = '{tieu_de2}'")
    trang_thai, giay = (cho_lai.split("|") + ["0"])[:2]
    kiem("1 email/phut: dot chua xong, lo sau hen ~1 phut", trang_thai == "Pending" and 30 <= int(giay) <= 61, cho_lai)
    dat_va_cho("notification.broadcast_email_per_minute", 1000000, ["notification"])
    kiem("bo gioi han → dot gui tiep va xong",
         cho(lambda: sql("notification", f"select email_state from notifications where title = '{tieu_de2}'") == "Sent", 150))
finally:
    for k, v in GOC.items():
        requests.put(G + f"/admin/settings/{k}", headers=admin, json={"value": v, "reason": "tra lai sau e2e"})
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
