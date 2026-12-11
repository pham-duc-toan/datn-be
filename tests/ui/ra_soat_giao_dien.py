"""Ra soat giao dien (B7): dang nhap tung vai tro, mo tung trang, lay chu HIEN THI, loc "chu cua dev" (ma UUID, ma tai
khoan so cai, ma_gach_duoi, cau khong dau, JSON, tu ky thuat) va dem o sua duoc tren cac tab sua cua du an.

Can: stack demo + frontend dang chay; pip install playwright requests && playwright install chromium.
Chay:
    python tests/ui/ra_soat_giao_dien.py                 # ca ba vai; so voi moc → co dau hieu MOI thi exit 1
    python tests/ui/ra_soat_giao_dien.py business admin  # chi mot so vai
    python tests/ui/ra_soat_giao_dien.py --ghi-moc       # chap nhan dau hieu hien tai lam moc (sau khi da xem tung dong)
Bien moi truong: FE_URL (mac dinh http://localhost:5173), GATEWAY (mac dinh http://127.0.0.1:18080),
UI_OUT (thu muc ket qua, mac dinh tests/ui/ket-qua — khong commit).
Ket qua: <UI_OUT>/bao_cao.json + anh chup <UI_OUT>/<vai>/<trang>.png; moc: tests/ui/moc.json (commit).
"""
import json, os, re, sys, time
import requests
from playwright.sync_api import sync_playwright

FE = os.environ.get("FE_URL", "http://localhost:5173")
API = os.environ.get("GATEWAY", "http://127.0.0.1:18080")
PW = "Matkhau@123"
DAY = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get("UI_OUT", os.path.join(DAY, "ket-qua"))
MOC = os.path.join(DAY, "moc.json")
os.makedirs(OUT, exist_ok=True)

MAU = [
    ("ma_uuid", re.compile(r"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b")),
    ("ma_tai_khoan_so_cai", re.compile(r"\b(business|labeler|escrow|platform|gate|bank|clearing|referral)(:[\w-]+)+")),
    ("snake_case", re.compile(r"\b[a-z]{2,}_[a-z0-9_]{2,}\b")),
    ("camelCase", re.compile(r"\b[a-z]{2,}[A-Z][a-zA-Z]{2,}\b")),
    ("PascalCase_ghep", re.compile(r"\b[A-Z][a-z]+[A-Z][a-z]+[A-Za-z]*\b")),
    ("tu_tieng_anh_trang_thai", re.compile(r"\b(pending|approved|rejected|running|paused|draft|completed|cancelled|canceled|failed|succeeded|active|inactive|queued|processing|requested|resolved|true|false|null|undefined|NaN|Invalid Date|object Object|Error|Exception|http_\d+)\b")),
    ("json_tho", re.compile(r"[{\[]\s*\"[a-zA-Z]+\"\s*:")),
    # Cau tieng Viet KHONG DAU (>= 3 tu lien tiep trong bo tu hay gap) — chu cua dev lot ra man hinh.
    ("tieng_viet_khong_dau", re.compile(r"\b(?:(?:khong|duoc|nguoi|tien|so|du|an|ky|quy|hay|nap|can|chua|da|cho|thu|lai|sau|truoc|vi|ban|cua|la|va|mot|het|han|huy|hoan|tu|dong|kha|dung|them|tra|thuong|bai|lam)\s+){3,}\w+", re.I)),
    ("tu_ky_thuat_tieng_anh", re.compile(r"\b(publish|published|escrow|slot|slots|gold|worker|queue|event|payload|webhook|consumer|DLQ|outbox|ledger|traceId|correlation|endpoint|request|response|timeout|retry)\b", re.I)),
]
# Tu dung hop le (ten thuong hieu, thuat ngu nguoi dung biet) — khong bao loi.
BO_QUA = {"YouTube", "TikTok", "JavaScript", "TypeScript", "LightGBM", "PostgreSQL", "GitHub", "OpenAI", "iPhone", "WhatsApp",
          "LinkedIn", "PayPal", "MoMo", "ZaloPay", "VietQR", "MinIO", "ClickHouse"}


def token(email):
    return requests.post(API + "/auth/login", json={"email": email, "password": PW}).json()["accessToken"]


def du_an_theo_trang_thai(email):
    h = {"Authorization": "Bearer " + token(email)}
    kq = {}
    for st in ["draft", "pendingApproval", "running", "paused", "grading", "completed", "cancelled"]:
        r = requests.get(API + "/projects", headers=h, params={"mine": "true", "status": st, "pageSize": 5})
        items = r.json().get("items", []) if r.status_code == 200 else []
        mine = [p for p in items if p.get("isOwner", True)]
        if mine:
            kq[st] = mine[0]["id"]
    return kq


def du_an_cho_duyet_admin():
    h = {"Authorization": "Bearer " + token("admin@crowd.local")}
    r = requests.get(API + "/projects", headers=h, params={"status": "pendingApproval", "pageSize": 5})
    items = r.json().get("items", []) if r.status_code == 200 else []
    return items[0]["id"] if items else None


def bai_lam(email):
    h = {"Authorization": "Bearer " + token(email)}
    r = requests.get(API + "/tasks/me/attempts", headers=h)
    ds = r.json() if r.status_code == 200 else []
    return ds[0]["attemptId"] if ds else None, ds[0]["projectId"] if ds else None


def dang_nhap(page, email):
    for lan in range(3):
        try:
            _dang_nhap(page, email)
            return
        except Exception as ex:  # noqa: BLE001
            print(f"  (dang nhap {email} that bai lan {lan + 1}: {str(ex)[:80]})")
    raise RuntimeError("khong dang nhap duoc " + email)


def _dang_nhap(page, email):
    page.goto(FE + "/dang-nhap", wait_until="domcontentloaded", timeout=90000)
    try:
        page.wait_for_load_state("networkidle", timeout=15000)
    except Exception:  # noqa: BLE001
        pass
    time.sleep(2)   # cho React gan xu ly vao form (dien som qua thi bam Dang nhap khong co tac dung)
    page.fill("input[autocomplete=username]", email)
    page.fill("input[autocomplete=current-password]", PW)
    page.click("button[type=submit]")
    het = time.time() + 60
    while time.time() < het:
        if not page.evaluate("location.pathname").startswith("/dang-nhap"):
            return
        time.sleep(0.5)
    raise TimeoutError("van o /dang-nhap sau 60 giay")


def quet(page, vai, duong, ket_qua, kiem_sua=False):
    try:
        page.goto(FE + duong, wait_until="domcontentloaded", timeout=30000)
        try:
            page.wait_for_load_state("networkidle", timeout=10000)
        except Exception:
            pass
        time.sleep(1.2)
        chu = page.locator("main").first.inner_text(timeout=5000) if page.locator("main").count() else page.inner_text("body")
        toast = " | ".join(page.locator("[data-sonner-toast]").all_inner_texts())
    except Exception as ex:  # noqa: BLE001
        ket_qua.append({"vai": vai, "trang": duong, "loi_mo_trang": str(ex)[:200]})
        return
    ten = re.sub(r"[^a-zA-Z0-9]+", "_", duong).strip("_") or "goc"
    os.makedirs(os.path.join(OUT, vai), exist_ok=True)
    page.screenshot(path=os.path.join(OUT, vai, ten + ".png"), full_page=True)
    phat_hien = []
    for nhan, re_ in MAU:
        for m in re_.finditer(chu + "\n" + toast):
            if m.group(0) in BO_QUA:
                continue
            a, b = max(0, m.start() - 50), m.end() + 50
            phat_hien.append({"loai": nhan, "khop": m.group(0), "ngu_canh": (chu + "\n" + toast)[a:b].replace("\n", " ⏎ ")})
    muc = {"vai": vai, "trang": duong, "phat_hien": phat_hien, "toast": toast}
    ket_qua_tam = ket_qua
    if kiem_sua:
        main = page.locator("main")
        muc["o_go_duoc"] = main.locator("input:not([disabled]):not([type=hidden]):not([readonly]), textarea:not([disabled]):not([readonly])").count()
        muc["cong_tac_bat_duoc"] = main.locator("[role=switch]:not([disabled]), [role=radio]:not([disabled]), [role=slider]:not([data-disabled])").count()
        muc["nut_luu_hien"] = main.locator("button:has-text('Lưu')").count()
        muc["nut_luu_bam_duoc"] = main.locator("button:has-text('Lưu'):not([disabled])").count()
    ket_qua.append(muc)
    with open(os.path.join(OUT, "bao_cao.json"), "w", encoding="utf-8") as f:
        json.dump({"ket_qua": ket_qua}, f, ensure_ascii=False, indent=1)
    print(f"  {vai:8} {duong:60} {len(phat_hien):3} dau hieu" + (f"  | go duoc {muc['o_go_duoc']}, cong tac {muc['cong_tac_bat_duoc']}, nut Luu {muc['nut_luu_bam_duoc']}/{muc['nut_luu_hien']}" if kiem_sua else ""))


TAB = ["tong-quan", "cau-hinh", "du-lieu", "cau-vang", "thanh-vien", "ket-qua", "chat-luong", "bao-loi"]


def main():
    ket_qua = []
    da = du_an_theo_trang_thai("nguoithue1@crowd.local")
    print("Du an cua nguoithue1 theo trang thai:", da)
    cho_duyet = du_an_cho_duyet_admin()
    aid, pid_lab = bai_lam("labeler1@crowd.local")
    with sync_playwright() as p:
        tr = p.chromium.launch(channel="chrome", headless=True, args=["--host-resolver-rules=MAP localhost 127.0.0.1"])

        def phien(email):
            ctx = tr.new_context(viewport={"width": 1440, "height": 900}, locale="vi-VN")
            pg = ctx.new_page()
            dang_nhap(pg, email)
            return ctx, pg

        vai_chay = [a for a in sys.argv[1:] if not a.startswith("--")] or ["business", "labeler", "admin"]
        # ---- nguoi thue
        ctx, pg = phien("nguoithue1@crowd.local") if "business" in vai_chay else (None, None)
        for d in ([] if pg is None else ["/tong-quan", "/du-an", "/du-an/moi", "/labeler-cua-toi", "/vi?tab=nap-tien", "/vi?tab=giao-dich", "/hoa-don", "/tai-khoan/ho-so", "/tai-khoan/xac-minh",
                  "/tai-khoan/bao-mat", "/tai-khoan/thong-bao", "/thong-bao"]):
            quet(pg, "business", d, ket_qua)
        for st, pid in (da.items() if pg is not None else []):
            for t in TAB:
                quet(pg, "business", f"/du-an/{pid}?tab={t}#{st}", ket_qua, kiem_sua=(t in ("cau-hinh", "du-lieu", "cau-vang", "thanh-vien")))
        if ctx:
            ctx.close()

        # ---- labeler
        if "labeler" in vai_chay:
            ctx, pg = phien("labeler1@crowd.local")
        else:
            ctx, pg = None, None
        for d in ([] if pg is None else ["/tong-quan", "/cho", "/da-thich", "/join", "/viec-cua-toi", "/vi?tab=rut-tien", "/vi?tab=thu-nhap", "/vi?tab=giao-dich", "/cap-do", "/tai-khoan/ho-so",
                  "/tai-khoan/xac-minh", "/tai-khoan/bao-mat", "/tai-khoan/thong-bao", "/thong-bao", "/link", "/link/thong-ke", "/link/api",
                  "/link/gioi-thieu"]):
            quet(pg, "labeler", d, ket_qua)
        if pid_lab and pg is not None:
            quet(pg, "labeler", f"/cho/{pid_lab}", ket_qua)
        if aid and pg is not None:
            quet(pg, "labeler", f"/bai-lam/{aid}", ket_qua)
        if ctx:
            ctx.close()

        # ---- admin
        if "admin" not in vai_chay:
            tr.close()
            tr = None
        ctx, pg = phien("admin@crowd.local") if tr is not None else (None, None)
        for d in ([] if pg is None else ["/admin", "/admin/du-an", "/admin/xac-minh", "/admin/khieu-nai", "/admin/rut-tien", "/admin/chi-tien", "/admin/nap-tien",
                  "/admin/hoa-don", "/admin/doi-soat", "/admin/nguoi-dung", "/admin/gian-lan", "/admin/link", "/admin/thong-bao", "/admin/mau",
                  "/admin/the", "/admin/cai-dat", "/admin/lich-su-request", "/admin/watermark", "/admin/viec-tay", "/thong-bao"]):
            quet(pg, "admin", d, ket_qua)
        if cho_duyet and pg is not None:
            quet(pg, "admin", f"/admin/du-an/{cho_duyet}", ket_qua)
        if ctx:
            ctx.close()
        if tr is not None:
            tr.close()

    with open(os.path.join(OUT, "bao_cao.json"), "w", encoding="utf-8") as f:
        json.dump({"du_an": da, "ket_qua": ket_qua}, f, ensure_ascii=False, indent=1)
    tong = sum(len(m.get("phat_hien", [])) for m in ket_qua)
    print(f"\nXong: {len(ket_qua)} trang, {tong} dau hieu. Bao cao: {os.path.join(OUT, 'bao_cao.json')}")
    return so_voi_moc(ket_qua)


def khoa_dau_hieu(m, x):
    """(loai, chuoi khop, trang) da bo id — cung mot loi tren du an khac van la mot dau hieu."""
    khop = re.sub(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", "<uuid>", x["khop"])
    trang = re.sub(r"[0-9a-f]{8}-[0-9a-f-]{27}", "<id>", m["trang"])
    return x["loai"] + " | " + khop + " | " + trang


def so_voi_moc(ket_qua):
    hien = set()
    loi_mo = []
    for m in ket_qua:
        if "loi_mo_trang" in m:
            loi_mo.append(f"{m['vai']} {m['trang']}: {m['loi_mo_trang'][:120]}")
            continue
        for x in m["phat_hien"]:
            hien.add(khoa_dau_hieu(m, x))
    if GHI_MOC:
        with open(MOC, "w", encoding="utf-8") as f:
            json.dump(sorted(hien), f, ensure_ascii=False, indent=1)
        print(f"Da ghi moc: {len(hien)} dau hieu → {MOC}")
        return 0
    moc = set(json.load(open(MOC, encoding="utf-8"))) if os.path.exists(MOC) else set()
    moi = sorted(hien - moc)
    het = sorted(moc - hien)
    for s in loi_mo:
        print("KHONG MO DUOC TRANG:", s)
    for s in moi:
        print("MOI:", s)
    if het:
        print(f"({len(het)} dau hieu trong moc da het — chay --ghi-moc de don moc)")
    print(f"So voi moc: {len(moi)} dau hieu moi, {len(loi_mo)} trang khong mo duoc.")
    return 1 if moi or loi_mo else 0


GHI_MOC = "--ghi-moc" in sys.argv

if __name__ == "__main__":
    sys.exit(main())
