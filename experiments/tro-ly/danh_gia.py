"""Danh gia chat luong tro ly tro chuyen (ke hoach chatbot muc 7, GD 5): 30 cau x 3 vai, qua gateway, tai khoan seed.

Moi cau mot cuoc tro chuyen MOI. Do:
  - ty le chon DUNG cong cu (tools_used doc tu db-assistant; dung neu thoa MOT phuong an trong cau-hoi.json),
  - ty le dan DUNG trang (the hanh dong co href khop tien to mong doi),
  - ty le cau co SO LIEU KHOP ket qua cong cu — ban tu dong: lay so that tu API chu bang CUNG token truoc khi hoi, kiem cau
    tra loi co nhac so do (bo kiem trong BO_KIEM_SO; cau khong co bo kiem ghi "-"),
  - thoi gian tra loi trung vi / p95 (chi cau 200), so cau 503 / loi khac.

  python danh_gia.py                  chay 30 cau, ghi ket-qua-tho.json va ket-qua.md
Can: stack demo + Ollama (qwen3.5:4b) dang chay, chay MOT MINH (khong E2E song song). PYTHONIOENCODING=utf-8.
"""
import json
import os
import re
import statistics
import subprocess
import sys
import time
import uuid

import requests

AQ = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(AQ, "..", "..", "tests", "e2e"))
from moi_truong import seed_id  # noqa: E402

G = os.environ.get("E2E_GATEWAY", "http://127.0.0.1:18080")
PW = "Matkhau@123"
TAI_KHOAN = {"labeler": "labeler1@crowd.local", "business": "nguoithue1@crowd.local", "admin": "admin@crowd.local"}
THAY = {"{P5}": seed_id("project:p5"), "{P1}": seed_id("project:p1")}
CAU_HINH_MAY = ("RTX 3050 Laptop 4 GB VRAM, Ryzen 7 5800H, 14 GB RAM cho Docker; Ollama qwen3.5:4b (Q4, ngu canh 8192, keep_alive 30 phut), "
                "reasoning_effort none; assistant-svc gioi han tong 75 giay/cau")


def dang_nhap(email):
    r = requests.post(G + "/auth/login", json={"email": email, "password": PW}, timeout=30)
    r.raise_for_status()
    return {"Authorization": "Bearer " + r.json()["accessToken"]}


def thay(s):
    if s is None:
        return None
    for k, v in THAY.items():
        s = s.replace(k, v)
    return s


def tien(n):
    return f"{n:,}".replace(",", ".")


def co_so(text, n):
    """Cau tra loi co nhac so nguyen n nhu mot token rieng (khong dinh vao so dai hon)."""
    return re.search(r"(?<![\d.,])" + re.escape(str(n)) + r"(?![\d])", text) is not None


def co_tien(text, n):
    return any(c in text for c in (tien(n), f"{n:,}")) or co_so(text, n)


# ---- bo kiem so lieu: ham lay so that TRUOC khi hoi → ham kiem cau tra loi. Tra (ok, chi tiet) ----
def _get(h, duong):
    r = requests.get(G + duong, headers=h, timeout=30)
    r.raise_for_status()
    return r.json()


def so_du_labeler(h):
    v = _get(h, "/ledger/me/balance")["availableVnd"]
    return lambda t: (co_tien(t, v), f"availableVnd={v}")


def cap_do(h):
    lv = _get(h, "/me/level")["level"]

    def kiem(t):
        m = re.findall(r"cấp\s*(?:độ\s*)?(\d+)", t.lower())
        return (str(lv) in m, f"level={lv}, tra loi nhac cap {m}")
    return kiem


def tien_do_p5(h):
    j = _get(h, f"/tasks/projects/{THAY['{P5}']}/progress")
    can = {"slots": j["slots"], "submitted": j["submitted"]}
    return lambda t: (all(co_so(t, n) for n in can.values()), f"{can}")


def chi_phi_p5(h):
    j = _get(h, f"/ledger/projects/{THAY['{P5}']}/cost")
    ung = {j["reservedVnd"], j["balanceVnd"]}
    return lambda t: (any(co_tien(t, n) for n in ung), f"ky quy {sorted(ung)}")


def so_du_nguoi_thue(h):
    v = _get(h, "/ledger/me/balance")["businessAvailableVnd"]
    return lambda t: (co_tien(t, v), f"businessAvailableVnd={v}")


def du_an_cho_duyet(h):
    n = len([x for x in _get(h, "/projects/pending-approval")])
    return lambda t: (co_so(t, n), f"so du an cho duyet={n}")


def rut_cho_duyet(h):
    n = _get(h, "/ledger/admin/withdrawals")["total"]
    return lambda t: (co_so(t, n) or (n == 0 and re.search(r"không (có|còn)|chưa có", t.lower()) is not None), f"so lenh rut cho duyet={n}")


def phi_nen_tang(h):
    v = _get(h, "/admin/settings/fee.platform_percent")["value"]
    sv = str(int(v)) if float(v).is_integer() else str(v)
    return lambda t: (co_so(t, sv) or sv.replace(".", ",") in t, f"fee.platform_percent={v}")


BO_KIEM_SO = {f.__name__: f for f in (so_du_labeler, cap_do, tien_do_p5, chi_phi_p5, so_du_nguoi_thue, du_an_cho_duyet, rut_cho_duyet, phi_nen_tang)}


def cong_cu_cua(reply_id):
    out = subprocess.run(["docker", "exec", "datn-demo-db-assistant", "psql", "-U", "assistant_user", "-d", "assistant_db", "-tAc",
                          f"select coalesce(array_to_string(tools_used, ','), '') from messages where id = '{reply_id}'"],
                         capture_output=True, text=True, encoding="utf-8").stdout.strip()
    return [x for x in out.split(",") if x]


def dung_cong_cu(dung, cac_phuong_an):
    for pa in cac_phuong_an:
        if pa == []:
            if set(dung) <= {"xem_huong_dan_trang"}:
                return True
        elif set(pa) <= set(dung):
            return True
    return False


def hoi_mot_cau(h, c):
    cid = requests.post(G + "/assistant/conversations", headers=h, timeout=30).json()["id"]
    t0 = time.time()
    r = requests.post(G + f"/assistant/conversations/{cid}/messages", headers=h, timeout=120,
                      json={"clientMessageId": str(uuid.uuid4()), "text": c["cau"], "page": thay(c["page"]) or "/"})
    giay = time.time() - t0
    return cid, r, giay


def main():
    cau_hoi = json.load(open(os.path.join(AQ, "cau-hoi.json"), encoding="utf-8"))["cau_hoi"]
    tok = {v: dang_nhap(e) for v, e in TAI_KHOAN.items()}
    kq = []
    for c in cau_hoi:
        h = tok[c["vai"]]
        kiem_so = BO_KIEM_SO[c["so_lieu"]](h) if c["so_lieu"] else None   # so that lay truoc khi hoi
        cid, r, giay = hoi_mot_cau(h, c)
        muc = {"id": c["id"], "vai": c["vai"], "cau": c["cau"], "page": thay(c["page"]), "http": r.status_code, "giay": round(giay, 1),
               "cong_cu_mong_doi": c["cong_cu"], "the_mong_doi": [thay(x) for x in c["the"]] if c["the"] else None}
        if r.status_code == 200:
            rep = r.json()["reply"]
            dung = cong_cu_cua(rep["id"])
            href = [a["href"] for a in rep["actions"]]
            muc.update(tra_loi=rep["text"], cong_cu=dung, the=href, cong_cu_dung=dung_cong_cu(dung, c["cong_cu"]))
            muc["the_dung"] = None if not c["the"] else any(x.startswith(thay(m)) for x in href for m in c["the"])
            if kiem_so:
                ok, ct = kiem_so(rep["text"])
                muc.update(so_dung=ok, so_chi_tiet=ct)
            else:
                muc["so_dung"] = None
        else:
            muc.update(tra_loi="", loi=r.text[:200], cong_cu=[], the=[], cong_cu_dung=False, the_dung=None if not c["the"] else False, so_dung=None)
        kq.append(muc)
        print(f"{c['id']} {r.status_code} {giay:5.1f}s tool={'OK ' if muc['cong_cu_dung'] else 'SAI'} {muc['cong_cu']} the={muc['the']} "
              f"so={muc['so_dung']}", flush=True)
    json.dump({"may": CAU_HINH_MAY, "luc": time.strftime("%Y-%m-%d %H:%M:%S"), "ket_qua": kq}, open(os.path.join(AQ, "ket-qua-tho.json"), "w", encoding="utf-8"),
              ensure_ascii=False, indent=1)
    ghi_markdown(kq)


def ty_le(ds):
    return f"{sum(ds)}/{len(ds)} = {100 * sum(ds) / len(ds):.0f}%" if ds else "-"


def ghi_markdown(kq):
    ok200 = [m for m in kq if m["http"] == 200]
    giay = sorted(m["giay"] for m in ok200)
    p95 = giay[min(len(giay) - 1, int(round(0.95 * (len(giay) - 1) + 0.4999)))] if giay else 0
    d = []
    d.append("# Kết quả đánh giá trợ lý trò chuyện\n")
    d.append(f"- Chạy lúc: {time.strftime('%d/%m/%Y %H:%M')} qua gateway `{G}`, tài khoản seed (`labeler1`, `nguoithue1`, `admin`), mỗi câu một cuộc trò chuyện mới.")
    d.append(f"- Cấu hình máy: {CAU_HINH_MAY}.")
    d.append("- Bộ câu: `cau-hoi.json` (30 câu, 10 mỗi vai, 15 câu có `page`; câu không có page gửi `page=/`, trang không khớp kiến thức nào). Chạy lại: `python experiments/tro-ly/danh_gia.py`.")
    d.append("- Cách chấm: **công cụ** đúng khi `tools_used` (đọc từ `db-assistant`) chứa đủ một phương án mong đợi (`[]` = không dùng công cụ dữ liệu, được dùng `xem_huong_dan_trang`); "
             "**thẻ** đúng khi có thẻ hành động có `href` bắt đầu bằng đường dẫn mong đợi; "
             "**số liệu** bán tự động: script lấy số thật từ API chủ bằng cùng token trước khi hỏi rồi kiểm câu trả lời có nhắc đúng số đó (8 câu có bộ kiểm, các câu còn lại ghi `-`). "
             "Tham số công cụ chưa chấm riêng (chỉ gián tiếp qua số liệu).\n")
    d.append("## Tổng hợp\n")
    d.append("| Chỉ số | Kết quả |")
    d.append("|---|---|")
    d.append(f"| Chọn đúng công cụ (cả 30 câu) | {ty_le([m['cong_cu_dung'] for m in kq])} |")
    for v, ten in (("labeler", "labeler"), ("business", "người thuê"), ("admin", "admin")):
        d.append(f"| &nbsp;&nbsp;vai {ten} | {ty_le([m['cong_cu_dung'] for m in kq if m['vai'] == v])} |")
    co_cong_cu = [m for m in kq if m["cong_cu_mong_doi"] and m["cong_cu_mong_doi"][0]]
    d.append(f"| &nbsp;&nbsp;riêng các câu cần công cụ (không tính câu \"không công cụ\") | {ty_le([m['cong_cu_dung'] for m in co_cong_cu])} |")
    khong_cc = [m for m in kq if [] in m["cong_cu_mong_doi"]]
    d.append(f"| &nbsp;&nbsp;riêng các câu chấp nhận / mong \"không công cụ\" | {ty_le([m['cong_cu_dung'] for m in khong_cc])} |")
    co_trang = [m for m in kq if m["page"]]
    khong_trang = [m for m in kq if not m["page"]]
    d.append(f"| &nbsp;&nbsp;câu có `page` / không có `page` | {ty_le([m['cong_cu_dung'] for m in co_trang])} / {ty_le([m['cong_cu_dung'] for m in khong_trang])} |")
    d.append(f"| Dẫn đúng trang (thẻ) — trên câu có thẻ mong đợi | {ty_le([m['the_dung'] for m in kq if m['the_dung'] is not None])} |")
    d.append(f"| Số liệu khớp kết quả công cụ — trên câu có bộ kiểm | {ty_le([m['so_dung'] for m in kq if m['so_dung'] is not None])} |")
    d.append(f"| Thời gian trả lời trung vị / p95 / lớn nhất (câu 200) | {statistics.median(giay):.1f} s / {p95:.1f} s / {giay[-1]:.1f} s |" if giay else "| Thời gian | - |")
    d.append(f"| Câu 503 `tro_ly_ban` | {sum(1 for m in kq if m['http'] == 503)} / 30 |")
    d.append(f"| Lỗi khác (không 200 / 503) | {sum(1 for m in kq if m['http'] not in (200, 503))} / 30 |\n")
    d.append("## Từng câu\n")
    d.append("| Mã | Câu hỏi | Trang | Công cụ mong đợi | Công cụ đã gọi | Thẻ đã hiện | Công cụ | Thẻ | Số | Giây |")
    d.append("|---|---|---|---|---|---|---|---|---|---|")

    def dau(x):
        return "-" if x is None else ("đúng" if x else "SAI")

    for m in kq:
        mong = " hoặc ".join("+".join(pa) if pa else "(không)" for pa in m["cong_cu_mong_doi"])
        d.append(f"| {m['id']} | {m['cau']} | {m['page'] or '-'} | {mong} | {', '.join(m['cong_cu']) or '(không)'} | {', '.join(m['the']) or '-'} | "
                 f"{dau(m['cong_cu_dung'])} | {dau(m['the_dung'])} | {dau(m['so_dung'])} | {m['giay']} |")
    d.append("\n## Câu trả lời mẫu (rút gọn 220 ký tự)\n")
    for m in kq:
        t = (m["tra_loi"] or ("[" + str(m["http"]) + "] " + m.get("loi", ""))).replace("\n", " ")
        d.append(f"- **{m['id']}** {t[:220]}")
    sai = [m for m in kq if not m["cong_cu_dung"] or m["the_dung"] is False or m["so_dung"] is False]
    d.append("\n## Câu sai (chi tiết)\n")
    if not sai:
        d.append("Không có.")
    for m in sai:
        d.append(f"- **{m['id']}** ({m['vai']}, trang {m['page'] or '-'}): hỏi \"{m['cau']}\". Công cụ gọi: {m['cong_cu'] or 'không'}; thẻ: {m['the'] or 'không'}"
                 + (f"; số: {m.get('so_chi_tiet')}" if m.get("so_dung") is False else "") + (f"; HTTP {m['http']}" if m["http"] != 200 else ""))
    open(os.path.join(AQ, "ket-qua.md"), "w", encoding="utf-8").write("\n".join(d) + "\n")
    print("ghi ket-qua.md")


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "--tu-json":      # dung lai ket-qua-tho.json de sinh lai bang
        j = json.load(open(os.path.join(AQ, "ket-qua-tho.json"), encoding="utf-8"))
        ghi_markdown(j["ket_qua"])
    else:
        main()
