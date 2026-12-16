# E2E BAO LOI THEO CAU + CAU LOAI KHONG VAO KET QUA + FILE TRUNG BO HAN (kien truc 3.65: C14, C18, C22)
#
# Phu:
#   [1] Labeler bao loi cau: 2 nguoi bao CUNG cau (ly do khac nhau) + 1 nguoi bao cau khac → man bao loi cua nguoi thue
#       gop THEO CAU (2 dong, reportCount / reasons dung, total = 2 cau, totalReports = 3, khong co id nguoi bao);
#       KHONG tu loai du co nhieu nguoi bao (task.report_auto_exclude da bo).
#   [2] Nguoi thue xu ly theo cau: dismiss cau 2 → dismissed (bao lai sau do van dismissed); exclude cau 1 → excluded; goi lai khong doi gi; hanh dong la
#       → 400; labeler / nguoi thue khac → bi chan; API xu ly tung luot (/tasks/reports/{id}/resolve) da bo.
#   [3] Du an co cau bi loai chay toi Hoan thanh: ket qua (API ket qua + file xuat JSON / CSV) KHONG co cau do.
#   [4] Nap hai file anh GIONG HET nhau → chi con 1 cau, skippedDuplicates = 1; ?state=ready chi tra cau san sang,
#       state=failed tra cau loi, trangThai cu van nhan; them cau vang bang cau loi → 400 mau_chua_san_sang.
# Tu tao tai khoan + du an moi. Chay: python e2e_bao_loi_theo_cau.py   (stack demo: E2E_PROFILE=demo)
import io, os, sys
import requests
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import dat_cau_hoi_cong_cu  # noqa: E402
from tro_giup import *  # noqa: E402,F401,F403


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def anh(mau):
    """Anh 40x30 mot mau — cung mau = cung noi dung (sha256)."""
    buf = io.BytesIO()
    Image.new("RGB", (40, 30), mau).save(buf, "PNG")
    return buf.getvalue()


def bao(u, aid, sid, ly_do, ghi_chu=None):
    body = {"sampleId": sid, "reason": ly_do}
    if ghi_chu:
        body["note"] = ghi_chu
    return requests.post(G + f"/tasks/attempts/{aid}/reports", headers=u["h"], json=body)


def ds_bao_loi(chu, pid, trang_thai=None):
    q = "" if trang_thai is None else f"?status={trang_thai}"
    return requests.get(G + f"/tasks/projects/{pid}/reports{q}", headers=chu["h"])


def xu_ly(chu, pid, sid, hanh_dong):
    return requests.post(G + f"/tasks/projects/{pid}/samples/{sid}/reports/resolve", headers=chu["h"], json={"action": hanh_dong})


CAU = {"s1": "Cau thu nhat bi bao hai lan", "s2": "Cau thu hai bi bao mot lan", "s3": "Cau thu ba binh thuong",
       "s4": "Cau thu tu binh thuong", "v1": "Cau vang mot", "v2": "Cau vang hai"}

try:
    biz = dang_ky(["business"], "blc-biz")
    biz2 = dang_ky(["business"], "blc-biz2")
    lab = [dang_ky(["labeler"], f"blc-l{i}") for i in (1, 2, 3)]
    nap_chuyen_khoan(biz, 600000)
    cho(lambda: vi(biz)["businessAvailableVnd"] >= 600000, 30)

    # =================================================================================
    print("\n[1] Ba lan bao loi tren hai cau → man bao loi gop THEO CAU, khong tu loai")
    P, ids = tao_du_an(biz, "Bao loi theo cau", CAU, thuong=10000, suat=3, vang=[("v1", "a", "qualityCheck"), ("v2", "b", "qualityCheck")])
    publish_va_duyet(biz, P)
    khong_tu_dong(P)   # giu thu bai mo toi khi ta chu dong ket thuc som
    bai = []
    for u in lab:
        tham_gia(u, P)
        bai.append(bat_dau(u, P, 20))
    kiem("3 labeler da vao bai (6 cau = 4 that + 2 vang, khong lo cau vang)", all(len(b["questions"]) == 6 for b in bai), [len(b["questions"]) for b in bai])
    r = ds_bao_loi(biz, P)
    kiem("chua ai bao → danh sach rong", r.status_code == 200 and r.json()["total"] == 0 and r.json()["totalReports"] == 0 and r.json()["items"] == [], r.text)

    r1 = bao(lab[0], bai[0]["attemptId"], ids["s1"], "broken", "khong doc duoc")
    r2 = bao(lab[1], bai[1]["attemptId"], ids["s1"], "unclear", "cau hoi kho hieu")
    r3 = bao(lab[2], bai[2]["attemptId"], ids["s2"], "inappropriate")
    kiem("ba luot bao deu 200 (bai van mo, labeler chi thay luot cua minh)", all(x.status_code == 200 for x in (r1, r2, r3)),
         [x.text for x in (r1, r2, r3)])
    kiem("labeler thay luot bao cua chinh minh (khong lo so nguoi bao khac)",
         r2.json()["sampleId"] == ids["s1"] and r2.json()["state"] == "open" and r2.json()["reason"] == "unclear" and "reportCount" not in r2.text, r2.text)

    r = ds_bao_loi(biz, P)
    d = r.json()
    items = {x["sampleId"]: x for x in d.get("items", [])}
    kiem("danh sach: 2 dong (moi CAU mot dong), total = 2 cau, totalReports = 3",
         r.status_code == 200 and len(d["items"]) == 2 and d["total"] == 2 and d["totalReports"] == 3 and set(items) == {ids["s1"], ids["s2"]}, r.text[:500])
    c1, c2 = items.get(ids["s1"], {}), items.get(ids["s2"], {})
    kiem("cau 1: 2 luot bao, hai ly do (broken 1 + unclear 1), con mo, co ten cau + noi dung",
         c1.get("reportCount") == 2 and sorted((x["reason"], x["count"]) for x in c1.get("reasons", [])) == [("broken", 1), ("unclear", 1)]
         and c1.get("status") == "open" and c1.get("sampleName") == "s1" and c1.get("lastReportedAt"), c1)
    kiem("cau 2: 1 luot bao (inappropriate), con mo",
         c2.get("reportCount") == 1 and c2.get("reasons") == [{"reason": "inappropriate", "count": 1}] and c2.get("status") == "open", c2)
    ma_nguoi = [u["id"] for u in lab]
    kiem("KHONG co id / ten nguoi bao trong man hinh nguoi thue",
         not any(m in r.text for m in ma_nguoi) and not any(k in r.text for k in ("reporterId", "labelerId", "userId", "reporter")), r.text[:300])
    kiem("khong tu loai du 2 nguoi bao cung cau (3.65): excluded_at van null",
         sql("project", f"select count(*) from samples where project_id='{P}' and excluded_at is not null") == "0")
    kiem("loc status=open → 2 cau; dismissed / excluded → rong",
         ds_bao_loi(biz, P, "open").json()["total"] == 2 and ds_bao_loi(biz, P, "dismissed").json()["total"] == 0
         and ds_bao_loi(biz, P, "excluded").json()["total"] == 0)
    kiem("labeler xem man bao loi → 404 (khong phai chu du an)", ds_bao_loi(lab[0], P).status_code in (403, 404))
    kiem("nguoi thue khac xem man bao loi cua du an nay → 404", ds_bao_loi(biz2, P).status_code in (403, 404))

    # =================================================================================
    print("\n[2] Nguoi thue xu ly theo cau: bo qua cau 2, loai cau 1, goi lai khong doi gi")
    r = xu_ly(biz, P, ids["s2"], "dismiss")
    kiem("bo qua cau 2 → dismissed, dong 1 luot", r.status_code == 200 and r.json()["status"] == "dismissed" and r.json()["closedReports"] == 1
         and r.json()["sampleId"] == ids["s2"], r.text)
    kiem("cau 2 o lai (khong bi loai)", sql("project", f"select excluded_at is null from samples where id='{ids['s2']}'") == "t")
    items = {x["sampleId"]: x for x in ds_bao_loi(biz, P, "all").json()["items"]}
    kiem("danh sach: cau 2 dismissed, cau 1 van open", items[ids["s2"]]["status"] == "dismissed" and items[ids["s1"]]["status"] == "open",
         {k: v["status"] for k, v in items.items()})
    r = xu_ly(biz, P, ids["s1"], "exclude")
    kiem("loai cau 1 → excluded, dong 2 luot", r.status_code == 200 and r.json()["status"] == "excluded" and r.json()["closedReports"] == 2, r.text)
    kiem("cau 1 co excluded_at; moi luot bao cua cau 1 la excluded",
         sql("project", f"select excluded_at is not null from samples where id='{ids['s1']}'") == "t"
         and sql("project", f"select string_agg(distinct state::text, ',') from sample_reports where sample_id='{ids['s1']}'").lower() == "excluded")
    items = {x["sampleId"]: x for x in ds_bao_loi(biz, P, "all").json()["items"]}
    kiem("danh sach (all): cau 1 excluded, cau 2 dismissed; totalReports = 3",
         items[ids["s1"]]["status"] == "excluded" and items[ids["s2"]]["status"] == "dismissed"
         and ds_bao_loi(biz, P, "all").json()["totalReports"] == 3, {k: v["status"] for k, v in items.items()})

    truoc = sql("project", f"select count(*) || ':' || count(excluded_at) from samples where project_id='{P}'")
    r_lai = xu_ly(biz, P, ids["s1"], "exclude")
    kiem("loai lai cau 1 → 200, khong dong them luot nao, van excluded",
         r_lai.status_code == 200 and r_lai.json()["status"] == "excluded" and r_lai.json()["closedReports"] == 0, r_lai.text)
    r_lai = xu_ly(biz, P, ids["s2"], "dismiss")
    kiem("bo qua lai cau 2 → 200, khong dong them luot nao, van dismissed",
         r_lai.status_code == 200 and r_lai.json()["status"] == "dismissed" and r_lai.json()["closedReports"] == 0, r_lai.text)
    kiem("goi lai khong doi gi trong CSDL", sql("project", f"select count(*) || ':' || count(excluded_at) from samples where project_id='{P}'") == truoc)
    kiem("loc status=excluded → 1 cau; dismissed → 1 cau; open → rong",
         ds_bao_loi(biz, P, "excluded").json()["total"] == 1 and ds_bao_loi(biz, P, "dismissed").json()["total"] == 1
         and ds_bao_loi(biz, P, "open").json()["total"] == 0)

    r = xu_ly(biz, P, ids["s3"], "xoa")
    kiem("hanh dong la → 400 hanh_dong_khong_hop_le", r.status_code == 400 and code(r) == "hanh_dong_khong_hop_le", r.text)
    kiem("labeler xu ly bao loi → bi chan", xu_ly(lab[0], P, ids["s3"], "exclude").status_code in (403, 404))
    kiem("nguoi thue khac xu ly du an nay → bi chan", xu_ly(biz2, P, ids["s3"], "exclude").status_code in (403, 404))
    kiem("cac thao tac bi chan khong loai them cau nao (van dung 1 cau da loai)",
         sql("project", f"select count(excluded_at) from samples where project_id='{P}'") == "1")
    kiem("API xu ly tung luot bao (/tasks/reports/{id}/resolve) da bo",
         requests.post(G + f"/tasks/reports/{uuid.uuid4()}/resolve", headers=biz["h"], json={"action": "dismiss"}).status_code in (404, 405))
    r = bao(lab[2], bai[2]["attemptId"], ids["s1"], "other", "bao cau da bi loai")
    kiem("labeler bao cau DA BI LOAI (bai lay tu truoc) → van 200", r.status_code == 200, r.text)
    kiem("luot bao moi tren cau da loai ghi thang excluded (bat bien: cau da loai thi moi luot bao la excluded)",
         sql("project", f"select string_agg(distinct state::text, ',') from sample_reports where sample_id='{ids['s1']}'").lower() == "excluded"
         and ds_bao_loi(biz, P, "open").json()["total"] == 0, ds_bao_loi(biz, P, "all").text[:300])
    r = bao(lab[0], bai[0]["attemptId"], ids["s2"], "broken", "bao lai cau da bo qua")
    kiem("labeler khac bao cau DA BO QUA → 200, luot moi dong theo quyet dinh 'khong sao' (dismissed)",
         r.status_code == 200 and r.json()["state"] == "dismissed", r.text)
    kiem("cau da bo qua KHONG quay lai danh sach can xu ly; loc dismissed van thay cau 2 (2 luot bao)",
         ds_bao_loi(biz, P, "open").json()["total"] == 0
         and [x["reportCount"] for x in ds_bao_loi(biz, P, "dismissed").json()["items"]] == [2], ds_bao_loi(biz, P, "all").text[:300])

    # =================================================================================
    print("\n[3] Du an co cau bi loai chay toi Hoan thanh: ket qua + file xuat KHONG co cau do")
    for u in lab:
        _, r = lam_bai(u, P, lambda t: "a" if "Cau vang hai" != t else "b")
        kiem("labeler nop bai (co ca cau da bi loai trong bai lay tu truoc) → 200", r.status_code == 200, r.text)
    ket_thuc_som(biz, P)
    kiem("du an Hoan thanh ngay sau cham", cho(lambda: requests.get(G + f"/projects/{P}", headers=biz["h"]).json()["status"] == "completed", 60),
         requests.get(G + f"/projects/{P}", headers=biz["h"]).json()["status"])
    kq = cho(lambda: (lambda x: x if x.status_code == 200 and x.json().get("sampleCount", 0) > 0 else None)(
        requests.get(G + f"/annotations/projects/{P}/results", headers=biz["h"])), 60)
    kiem("ket qua du an co 3 cau (4 cau that − 1 cau da loai)", kq is not None and kq.json()["sampleCount"] == 3, kq.text[:300] if kq is not None else None)
    txt = kq.text if kq is not None else ""
    kiem("ket qua KHONG co cau da loai (id va noi dung), co cau con lai",
         ids["s1"] not in txt and CAU["s1"] not in txt and ids["s2"] in txt and ids["s3"] in txt and ids["s4"] in txt, txt[:300])
    xj = xuat_file(biz["h"], P, "json")
    kiem("file xuat JSON: 200, 3 cau, khong co cau da loai",
         xj.status_code == 200 and xj.json()["sampleCount"] == 3 and ids["s1"] not in xj.text and CAU["s1"] not in xj.text
         and ids["s2"] in xj.text, xj.text[:300])
    xc = xuat_file(biz["h"], P, "csv")
    dong = xc.text.strip().splitlines() if xc.status_code == 200 else []
    kiem("file xuat CSV: tieu de + 3 dong, khong co cau da loai",
         xc.status_code == 200 and len(dong) == 4 and ids["s1"] not in xc.text and CAU["s1"] not in xc.text, xc.text[:300])
    dist = requests.get(G + f"/annotations/projects/{P}/distribution", headers=biz["h"])
    kiem("thong ke phan bo nhan chi tinh 3 cau (khong tinh cau da loai)", dist.status_code == 200 and dist.json()["sampleCount"] == 3, dist.text[:300])

    # =================================================================================
    print("\n[4] Nap hai file giong het nhau → bo han; loc cau theo state; cau vang phai la cau san sang")
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-bao-loi] anh trung {TAG}", "description": "e2e", "modality": "image", "visibility": "public"})
    assert r.status_code in (200, 201), r.text
    A = r.json()["id"]
    requests.patch(G + f"/projects/{A}", headers=biz["h"], json={"labelSchema": {"modality": "image", "tools": [
        {"name": "nhan", "kind": "classification", "classes": ["a", "b"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz["h"], A)
    do, xanh = anh((200, 0, 0)), anh((0, 200, 0))
    noi_dung = [do, do, xanh]    # hai file DO giong het nhau + mot file XANH khac
    r = requests.post(G + f"/projects/{A}/uploads", headers=biz["h"], json={"files": [
        {"name": f"f{i}.png", "sizeBytes": len(b)} for i, b in enumerate(noi_dung)]})
    kiem("xin link upload 3 file", r.status_code == 200 and len(r.json()) == 3, r.text)
    khoa = []
    for slot, b in zip(r.json(), noi_dung):
        requests.put(slot["uploadUrl"], data=b).raise_for_status()
        khoa.append(slot["key"])
    t0 = trang_thai_nap(A, biz["h"])
    kiem("truoc khi nap: skippedDuplicates = 0", t0.get("skippedDuplicates") == 0, t0)
    r = requests.post(G + f"/projects/{A}/samples", headers=biz["h"], json={"rows": [
        {"file": khoa[0], "name": "do-1.png"}, {"file": khoa[1], "name": "do-2.png"}, {"file": khoa[2], "name": "xanh.png"}]})
    kiem("nap 3 dong → 202", r.status_code == 202, r.text)
    t = cho_nap_xong(A, biz["h"], 90)
    kiem("nap xong: skippedDuplicates = 1 (dau vet duy nhat cua file trung)", t is not None and t.get("skippedDuplicates") == 1, t)
    ds_all = requests.get(G + f"/projects/{A}/samples?pageSize=100", headers=biz["h"]).json()
    kiem("chi con 2 cau (do + xanh), KHONG co cau loi 'trung noi dung' trong danh sach",
         ds_all["total"] == 2 and all(m["ingestState"] == "ready" for m in ds_all["items"])
         and not any("trùng" in (m.get("ingestError") or "").lower() for m in ds_all["items"]), ds_all)
    ten = sorted(m["originalName"] for m in ds_all["items"])
    kiem("cau o lai la file nap truoc cua nhom trung (do-1 hoac do-2) + xanh", "xanh.png" in ten and len([n for n in ten if n.startswith("do-")]) == 1, ten)
    kiem("CSDL: dong cau trung da bi xoa han (2 dong, khong dong failed)",
         sql("project", f"select count(*) || ':' || count(*) filter (where ingest_state::text ilike 'failed') from samples where project_id='{A}'") == "2:0",
         sql("project", f"select ingest_state::text, original_name from samples where project_id='{A}'"))
    kiem("bo dem trung nam bang rieng: ingest_duplicate_counters 1 dong, skipped = 1",
         sql("project", f"select count(*) || ':' || coalesce(sum(skipped_count), -1) from ingest_duplicate_counters where project_id='{A}'") == "1:1",
         sql("project", "select * from ingest_duplicate_counters limit 3"))

    # Them mot cau LOI that su (dia chi noi bo bi chan khi tai) de co cau failed.
    r = requests.post(G + f"/projects/{A}/samples/import", headers=biz["h"], json={"source": "urls", "urls": ["http://169.254.169.254/latest/meta-data/"]})
    kiem("nhap URL noi bo → 202 (chan luc tai)", r.status_code == 202, r.text)
    t = cho_nap_xong(A, biz["h"], 90)
    kiem("co 1 cau failed, skippedDuplicates van 1 (loi tai khong tinh la trung)", t is not None and t.get("failed") == 1 and t.get("skippedDuplicates") == 1, t)

    def lay(q):
        r = requests.get(G + f"/projects/{A}/samples?pageSize=100{q}", headers=biz["h"])
        return r.status_code, (r.json() if r.status_code == 200 else r.text)

    ma, san = lay("&state=ready")
    kiem("state=ready: chi 2 cau san sang", ma == 200 and san["total"] == 2 and all(m["ingestState"] == "ready" for m in san["items"]), san)
    ma, hong = lay("&state=failed")
    kiem("state=failed: chi cau loi (1)", ma == 200 and hong["total"] == 1 and hong["items"][0]["ingestState"] == "failed", hong)
    ma, tat = lay("&state=all")
    kiem("state=all: ca 3 cau", ma == 200 and tat["total"] == 3, tat)
    ma, mac_dinh = lay("")
    kiem("khong gui state: mac dinh all (man Du lieu thay ca cau loi)", ma == 200 and mac_dinh["total"] == 3, mac_dinh)
    ma, cu = lay("&trangThai=san_sang")
    kiem("tham so cu trangThai=san_sang van nhan (2 cau)", ma == 200 and cu["total"] == 2, cu)
    ma, cu2 = lay("&trangThai=loi")
    kiem("tham so cu trangThai=loi van nhan (1 cau)", ma == 200 and cu2["total"] == 1, cu2)
    ma, xu = lay("&state=processing")
    kiem("state=processing: khong con cau nao dang xu ly", ma == 200 and xu["total"] == 0, xu)

    id_loi = hong["items"][0]["id"]
    id_tot = san["items"][0]["id"]
    r = requests.post(G + f"/projects/{A}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": id_loi, "purpose": "qualityCheck", "expectedPayload": {"nhan": {"labelIds": ["a"]}}}]})
    kiem("chon cau vang la cau LOI → 400 mau_chua_san_sang (nem ten cau, khong bao nham 'khong thuoc du an')",
         r.status_code == 400 and code(r) == "mau_chua_san_sang" and hong["items"][0]["originalName"] in r.text, r.text)
    r = requests.post(G + f"/projects/{A}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": str(uuid.uuid4()), "purpose": "qualityCheck", "expectedPayload": {"nhan": {"labelIds": ["a"]}}}]})
    kiem("cau khong ton tai → 400 mau_khong_thuoc_du_an (khac voi cau chua san sang)", r.status_code == 400 and code(r) == "mau_khong_thuoc_du_an", r.text)
    r = requests.post(G + f"/projects/{A}/gold-items", headers=biz["h"], json={"items": [
        {"sampleId": id_tot, "purpose": "qualityCheck", "expectedPayload": {"nhan": {"labelIds": ["a"]}}}]})
    kiem("cau san sang → them cau vang duoc", r.status_code == 200, r.text)
except Exception:  # noqa: BLE001
    import traceback
    traceback.print_exc()
    KQ["fail"] += 1
    KQ["loi"].append("ngoai le — xem traceback")
finally:
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
