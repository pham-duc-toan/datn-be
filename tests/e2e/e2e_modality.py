# E2E da loai du lieu qua gateway. In PASS / FAIL tung buoc.
import hashlib, json, os, subprocess, sys, time
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import G, GOC_REPO, RABBIT_MGMT, URL_GATE, URL_LINK, dat_cau_hoi_cong_cu, rabbit_container, seed_id, sql_container  # noqa: E402,F401


def xuat_file(h, pid, dinh_dang, giay=120):
    """Tao file ket qua chay nen (3.41) roi tai. KHONG import tro_giup: no boc requests.post (mo phong dong thu bai) —
    bo nay tu dieu khien vong doi du an."""
    r = requests.post(G + "/annotations/projects/%s/exports" % pid, headers=h, json={"format": dinh_dang})
    if r.status_code != 202:
        return r
    jid = r.json()["id"]
    het = time.time() + giay
    while time.time() < het:
        j = requests.get(G + "/annotations/projects/%s/exports/%s" % (pid, jid), headers=h).json()
        if j["status"] == "ready":
            return requests.get(G + j["downloadPath"], headers=h)
        if j["status"] == "failed":
            raise AssertionError("tao file %s that bai: %s" % (dinh_dang, j))
        time.sleep(0.5)
    raise AssertionError("tao file %s chua xong sau %s giay" % (dinh_dang, giay))
import tao_media  # noqa: E402

# Han chot trong gioi han project.max_duration_days (mac dinh 30 ngay — kien truc 3.38).
HAN_CHOT = time.strftime("%Y-%m-%dT00:00:00Z", time.gmtime(time.time() + 20 * 86400))

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), "media")
tao_media.dam_bao(M)
PW = "Matkhau@123"
KET_QUA = {"pass": 0, "fail": 0}


def kiem(ten, dk, chi_tiet=""):
    if dk:
        KET_QUA["pass"] += 1
        print("  PASS", ten)
    else:
        KET_QUA["fail"] += 1
        print("  FAIL", ten, "|", str(chi_tiet)[:600])


def login(email):
    r = requests.post(G + "/auth/login", json={"email": email, "password": PW})
    r.raise_for_status()
    return {"Authorization": "Bearer " + r.json()["accessToken"]}


def cho(dk, giay=30, buoc=0.5):
    het = time.time() + giay
    while time.time() < het:
        v = dk()
        if v:
            return v
        time.sleep(buoc)
    return None


admin = login("admin@crowd.local")
biz1 = login("nguoithue1@crowd.local")
lab1 = login("labeler1@crowd.local")
lab2 = login("labeler2@crowd.local")


def nhan_task(h, pid, cho_dong_bo=False, chon=None):
    """Bai lam (3.18): mo / tiep tuc bai cua labeler, tra MOT cau chua lam (chon(q) → True de chon cau cu the).
    Bai da nop / du an dong thu bai / chua dong bo → None."""
    r = requests.post(G + "/tasks/projects/%s/attempt" % pid, headers=h)
    if r.status_code == 403 and cho_dong_bo:
        return None  # member.added / project.published chua xu ly xong
    if r.status_code in (403, 409):
        return None
    r.raise_for_status()
    b = r.json()
    for q in b["questions"]:
        if q.get("answer") is None and (chon is None or chon(q)):
            return dict(q, assignmentId="%s|%s" % (b["attemptId"], q["sampleId"]), attemptId=b["attemptId"],
                        labelSchema=b["labelSchema"], questions=b["questions"])
    return None


# Nhap (cau dang lam do) chi nam o frontend (localStorage) — test giu nhap cuc bo theo bai, nop gui ca bai.
_NHAP = {}


def luu_cau(h, aid, payload):
    attempt_id, sid = aid.split("|")
    _NHAP.setdefault(attempt_id, {})[sid] = payload


def nop(h, aid, payload):
    """Luu cau roi NOP CA BAI (cau con lai bo trong). Nhan sai → 400 bai_chua_hop_le, bai van mo de sua."""
    luu_cau(h, aid, payload)
    attempt_id = aid.split("|")[0]
    tra_loi = [{"sampleId": s, "data": d} for s, d in _NHAP.get(attempt_id, {}).items()]
    r = requests.post(G + "/tasks/attempts/%s/submit" % attempt_id, headers=h, json={"answers": tra_loi})
    if r.status_code == 200:
        _NHAP.pop(attempt_id, None)
    return r


def lop(task, cong_cu, i=0):
    """Ten lop thu i cua cong cu trong tap nhan THAT cua cau (seed doi ma lop sang ten hien thi — TenLopMau)."""
    for c in task["labelSchema"]["tools"]:
        if c["name"] == cong_cu:
            return c["classes"][i]
    raise Exception("khong co cong cu " + cong_cu)


def du_an_seed(khoa):
    # Du an seed (ten tieng Viet that) tim theo ID tat dinh cua kich ban — cung cong thuc SeedIds.Tu.
    r = requests.get(G + "/projects/" + seed_id("project:" + khoa), headers=biz1)
    if r.status_code != 200:
        raise Exception("khong thay du an seed " + khoa + ": " + r.text[:200])
    return r.json()


# =====================================================================
print("\n[1] Du lieu cu sau migration doc duoc")
r = requests.get(G + "/projects/3d904a1a-3920-530b-b055-793baae64f1b", headers=biz1)
kiem("GET du an P1 (anh cu) 200", r.status_code == 200, r.text)
ls = r.json().get("labelSchema") if r.status_code == 200 else None
kiem("P1 labelSchema dang tools, modality image", ls is not None and ls.get("modality") == "image" and ls["tools"][0]["name"] == "label", ls)
# P7 (seed Completed): nhan cua bai dat da vao ket qua (status accepted).
r = requests.get(G + "/annotations/projects/12d52faa-09b4-5cd1-b21d-16984c952fec/results", headers=biz1)
kiem("ket qua P7 (du an da cham) gop duoc", r.status_code == 200 and r.json()["sampleCount"] > 0, r.text)
r = requests.get(G + "/annotations/projects/12d52faa-09b4-5cd1-b21d-16984c952fec?status=accepted", headers=biz1)
kiem("danh sach nhan accepted doc duoc payload", r.status_code == 200 and r.json()["items"] and r.json()["items"][0]["payload"]["data"].get("tot_hon") is not None, r.text)

# =====================================================================
print("\n[2] P5 van ban: cam xuc + NER (span)")
p5 = du_an_seed("p5")
t = nhan_task(lab1, p5["id"])
if t is None:
    print("  SKIP P5 seed het task cho lab1 (cac ca kiem tra da phu bang du an moi: e2e_tong_the 11b, muc [6] ben duoi)")
else:
    kiem("lab1 nhan task P5", t["modality"] == "text" and t["content"]["text"], t)
if t:
    text = t["content"]["text"]
    kiem("task co labelSchema 2 cong cu", len(t["labelSchema"]["tools"]) == 2, t["labelSchema"])
    kiem("task khong co fileUrl (text)", t.get("fileUrl") is None, t)
    r = nop(lab1, t["assignmentId"], {"cam_xuc": {"labelIds": [lop(t, "cam_xuc")]}, "thuc_the": [{"labelId": lop(t, "thuc_the", 1), "start": 0, "end": len(text) + 5}]})
    kiem("span vuot do dai van ban → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"cam_xuc": {"labelIds": ["vui_ve"]}, "thuc_the": []})
    kiem("lop khong co trong tap nhan → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"cam_xuc": {"labelIds": [lop(t, "cam_xuc")]}, "thuc_the": [{"labelId": lop(t, "thuc_the", 1), "start": 0, "end": min(3, len(text))}]})
    kiem("nop hop le 200", r.status_code == 200, r.text)

# =====================================================================
print("\n[3] P6 am thanh: chep loi + doan thoi gian")
p6 = du_an_seed("p6")
t = nhan_task(lab1, p6["id"])
if t is None:
    print("  SKIP P6 seed het task cho lab1 (cac ca kiem tra da phu bang du an moi: e2e_tong_the 11b, muc [6] ben duoi)")
else:
    kiem("lab1 nhan task P6", t["modality"] == "audio" and t["fileUrl"], t)
if t:
    md = t["metadata"]
    dai = md["durationSec"]
    kiem("metadata co durationSec", dai > 0, md)
    am = requests.get(t["fileUrl"])
    # C23 (3.73): khong con ban FLAC nhung dau chim — fileUrl la FILE GOC cua mau (co Range de tua), khong ma hoa lai.
    kiem("fileUrl tai duoc am thanh = file goc (khong con ban FLAC watermark rieng tung nguoi), co Accept-Ranges",
         am.status_code == 200 and am.headers.get("Content-Type", "").startswith("audio/") and len(am.content) > 100
         and am.headers.get("Accept-Ranges") == "bytes", (am.status_code, am.headers.get("Content-Type"), am.content[:4]))
    am2 = requests.get(t["fileUrl"])
    kiem("tai lai (cung link) → cung noi dung: khong con dau chim rieng moi lan phat", am2.status_code == 200 and am2.content == am.content)
    rg = requests.get(t["fileUrl"], headers={"Range": "bytes=0-99"})
    kiem("tua am thanh: Range bytes=0-99 → 206 dung 100 byte dau cua file", rg.status_code == 206 and rg.content == am.content[:100]
         and rg.headers.get("Content-Range", "").startswith("bytes 0-99/"), (rg.status_code, rg.headers.get("Content-Range"), len(rg.content)))
    r = nop(lab1, t["assignmentId"], {"loi_noi": {"text": "xin chao"}, "doan": [{"labelId": lop(t, "doan"), "start": 0, "end": dai + 3}]})
    kiem("doan vuot thoi luong mau → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"loi_noi": {"text": "xin chao"}, "doan": [{"labelId": lop(t, "doan"), "start": 0, "end": min(2, dai)}]})
    kiem("nop hop le 200", r.status_code == 200, r.text)

# =====================================================================
print("\n[4] P7 cap cau tra loi (pairwise)")
p7 = du_an_seed("p7")
t = nhan_task(lab1, p7["id"])
if t is None:
    print("  SKIP P7 seed het task cho lab1 (cac ca kiem tra da phu bang du an moi: e2e_tong_the 11b, muc [6] ben duoi)")
else:
    kiem("lab1 nhan task P7", t["modality"] == "pair" and t["content"].get("a"), t)
if t:
    r = nop(lab1, t["assignmentId"], {"tot_hon": {"choice": "c"}, "an_toan": {"labelIds": ["an_toan"]}})
    kiem("choice sai → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"tot_hon": {"choice": "b"}, "an_toan": {"labelIds": ["an_toan"]}})
    kiem("nop hop le 200", r.status_code == 200, r.text)
r = requests.get(G + "/annotations/projects/%s/results" % p7["id"], headers=biz1)
kiem("ket qua P7: majority tot_hon = a (2 phieu seed)", r.status_code == 200 and any(
    s["tools"]["tot_hon"].get("final") == {"choice": "a"} for s in r.json()["samples"]), r.text)


# =====================================================================
def du_an_moi(ten, modality, tap_nhan, so_mau_du_kien_toi_thieu=1):
    r = requests.post(G + "/projects", headers=biz1, json={"name": ten, "description": "e2e", "modality": modality, "visibility": "public"})
    kiem("tao du an " + modality, r.status_code in (200, 201), r.text)
    pid = r.json()["id"]
    r = requests.patch(G + "/projects/%s" % pid, headers=biz1, json={"labelSchema": tap_nhan})
    kiem("dat tap nhan", r.status_code == 200, r.text)
    dat_cau_hoi_cong_cu(biz1, pid)
    kiem("dat cau hoi cho moi cong cu", all(t.get("question") for t in requests.get(G + "/projects/%s" % pid, headers=biz1).json()["labelSchema"]["tools"]))
    return pid


def upload(pid, files):
    r = requests.post(G + "/projects/%s/uploads" % pid, headers=biz1,
                      json={"files": [{"name": os.path.basename(f), "sizeBytes": os.path.getsize(f)} for f in files]})
    kiem("xin link upload %d file" % len(files), r.status_code == 200, r.text)
    keys = []
    for slot, f in zip(r.json(), files):
        with open(f, "rb") as fh:
            put = requests.put(slot["uploadUrl"], data=fh.read())
        kiem("PUT thang len MinIO " + os.path.basename(f), put.status_code == 200, put.text)
        keys.append(slot["key"])
    return keys


def nap_manifest(pid, rows):
    """Gui dong du lieu, cho worker nap xong, tra ve tom tat kieu cu (sampleCount = ready, skippedCount, errorSummary)."""
    r = requests.post(G + "/projects/%s/samples" % pid, headers=biz1, json={"rows": rows})
    kiem("them mau → 202", r.status_code == 202, r.text)
    body = r.json()

    def xong():
        t = requests.get(G + "/projects/%s/samples/status" % pid, headers=biz1).json()
        return t if t["queued"] + t["processing"] == 0 else None

    t = cho(xong, 60)
    kiem("worker nap xong het mau", t is not None, t)
    ds = requests.get(G + "/projects/%s/samples?page=1&pageSize=100" % pid, headers=biz1).json()["items"]
    san = [m for m in ds if m["ingestState"] == "ready"]
    loi = [m for m in ds if m["ingestState"] == "failed"]
    ly_do = list(body["errors"]) + [m["ingestError"] for m in loi]
    return {"sampleCount": len(san), "skippedCount": body["skipped"] + len(loi), "errorSummary": "\n".join(ly_do) or None}


def mau(pid):
    return requests.get(G + "/projects/%s/samples?page=1&pageSize=100&trangThai=san_sang" % pid, headers=biz1).json()["items"]


def chay_du_an(pid, so_mau, ngan_sach=None, chon=None):
    r = requests.patch(G + "/projects/%s" % pid, headers=biz1,
                     json={"pricing": {"rewardVnd": 10000, "slots": 3, "deadline": HAN_CHOT}})
    kiem("dat gia (ca du an)", r.status_code == 200, r.text)
    # Video nap xong la san sang ngay (3.73: khong con cat HLS / video.prepared) → bam Dang khong phai cho gi tu media-svc.
    rd = requests.get(G + "/projects/%s/readiness" % pid, headers=biz1).json()
    kiem("readiness khong con videoPreparingCount / videoFailedCount", not ({"videoPreparingCount", "videoFailedCount"} & set(rd)), rd)
    r = requests.post(G + "/projects/%s/publish" % pid, headers=biz1)
    kiem("publish", r.status_code == 200, r.text)
    st = cho(lambda: (lambda s: s if s == "pendingApproval" else None)(
        requests.get(G + "/projects/" + pid, headers=biz1).json()["status"]), 20)
    kiem("ky quy xong → pendingApproval", st == "pendingApproval", requests.get(G + "/projects/" + pid, headers=biz1).text)
    r = requests.post(G + "/projects/%s/approve" % pid, headers=admin)
    kiem("admin duyet", r.status_code == 200, r.text)
    r = requests.post(G + "/projects/%s/join" % pid, headers=lab1)
    kiem("lab1 tham gia", r.status_code == 200, r.text)
    # Cho du an san sang (duyet + thanh vien + du lieu nap xong).
    t = cho(lambda: nhan_task(lab1, pid, True, chon), 20, 1)
    kiem("lab1 mo duoc bai", t is not None, t)
    return t


def duyet_tat_ca(pid):
    """Khong con duyet tung nhan: ket thuc som → cham → nhan bai dat vao ket qua."""
    requests.post(G + "/projects/%s/finish" % pid, headers=biz1).raise_for_status()

    def ds():
        items = requests.get(G + "/annotations/projects/%s?status=accepted" % pid, headers=biz1).json()["items"]
        return items if items else None
    items = cho(ds, 60) or []
    kiem("cham xong: %d nhan vao ket qua" % len(items), len(items) > 0)
    return items


# =====================================================================
print("\n[5] Du an ANH moi: bbox + polygon + phan loai, upload thang + manifest")
subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "lavfi", "-i", "color=c=blue:size=300x200:duration=1", "-frames:v", "1", os.path.join(M, "anh2.png")], check=True)
pid = du_an_moi("[e2e] Anh khung", "image", {
    "modality": "image",
    "tools": [
        {"name": "loai", "kind": "classification", "classes": ["ngoai_troi", "trong_nha"]},
        {"name": "vat", "kind": "bbox", "classes": ["xe", "nguoi"], "required": False},
        {"name": "vung", "kind": "polygon", "classes": ["duong"], "required": False},
    ]})
r = requests.post(G + "/projects/%s/uploads" % pid, headers=biz1, json={"files": [{"name": "virus.exe", "sizeBytes": 10}]})
kiem("upload duoi .exe cho du an anh → 400", r.status_code == 400, r.text)
keys = upload(pid, [os.path.join(M, "anh.png"), os.path.join(M, "anh2.png"), os.path.join(M, "gia-mao.png")])
d = nap_manifest(pid, [{"file": keys[0], "name": "do.png"}, {"file": keys[1], "name": "xanh.png"},
                            {"file": keys[2], "name": "gia-mao.png"}, {"file": "khac-du-an/x.png"}])
kiem("2 mau, bo qua 2 (gia mao + khac du an)", d and d["sampleCount"] == 2 and d["skippedCount"] == 2, d)
kiem("ErrorSummary neu ro ly do", d and "không phải ảnh" in (d.get("errorSummary") or "") and "không thuộc dự án" in d["errorSummary"], d)
ms = mau(pid)
kiem("mau anh co metadata width/height that", sorted((m["metadata"]["width"], m["metadata"]["height"]) for m in ms) == [(200, 150), (300, 200)], [m["metadata"] for m in ms])
mau_do = [m for m in ms if m["metadata"]["width"] == 200][0]
r = requests.post(G + "/projects/%s/gold-items" % pid, headers=biz1, json={"items": [{
    "sampleId": mau_do["id"], "purpose": "qualityCheck",
    "expectedPayload": {"loai": {"labelIds": ["ngoai_troi"]}, "vat": [{"labelId": "xe", "x": 500, "y": 0, "w": 10, "h": 10}]}}]})
kiem("cau vang khung ngoai anh → 400", r.status_code == 400, r.text)
r = requests.post(G + "/projects/%s/gold-items" % pid, headers=biz1, json={"items": [{
    "sampleId": mau_do["id"], "purpose": "qualityCheck",
    "expectedPayload": {"loai": {"labelIds": ["ngoai_troi"]}, "vat": [{"labelId": "xe", "x": 10, "y": 10, "w": 50, "h": 40}]}}]})
kiem("cau vang bbox hop le", r.status_code == 200, r.text)
t = chay_du_an(pid, 2, chon=lambda q: q["metadata"]["width"] == 300)
if t:
    kiem("bai co 2 cau: anh xanh 300x200 + cau vang (khong phan biet duoc)", len(t["questions"]) == 2 and t["metadata"]["width"] == 300, t["metadata"])
    # Tra loi DUNG cau vang (anh do 200x150) de bai dat → nhan vao ket qua.
    vang = [q for q in t["questions"] if q["metadata"]["width"] == 200][0]
    luu_cau(lab1, "%s|%s" % (t["attemptId"], vang["sampleId"]),
            {"loai": {"labelIds": ["ngoai_troi"]}, "vat": [{"labelId": "xe", "x": 10, "y": 10, "w": 50, "h": 40}]})
    r = nop(lab1, t["assignmentId"], {"loai": {"labelIds": ["ngoai_troi"]}, "vat": [{"labelId": "xe", "x": 250, "y": 150, "w": 100, "h": 100}]})
    kiem("bbox tran ra ngoai anh → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"loai": {"labelIds": ["ngoai_troi"]}, "vung": [{"labelId": "duong", "points": [[0, 0], [10, 0]]}]})
    kiem("polygon < 3 dinh → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {
        "loai": {"labelIds": ["ngoai_troi"]},
        "vat": [{"labelId": "xe", "x": 20, "y": 30, "w": 100, "h": 50}, {"labelId": "nguoi", "x": 150, "y": 20, "w": 30, "h": 80}],
        "vung": [{"labelId": "duong", "points": [[0, 200], [300, 200], [300, 150], [0, 150]]}]})
    kiem("nop bbox + polygon hop le", r.status_code == 200, r.text)
    duyet_tat_ca(pid)
    r = requests.get(G + "/annotations/projects/%s/results" % pid, headers=biz1)
    kiem("results: phan bo vat {xe:1,nguoi:1}", r.status_code == 200 and r.json()["labelDistribution"]["vat"] == {"nguoi": 1, "xe": 1}, r.text)
    r = xuat_file(biz1, pid, "coco")
    ok = r.status_code == 200
    coco = r.json() if ok else {}
    kiem("export COCO: 1 anh, 3 annotation, 3 danh muc", ok and len(coco["images"]) == 1 and len(coco["annotations"]) == 3 and len(coco["categories"]) == 3, r.text[:400])
    if ok:
        poly = [a for a in coco["annotations"] if a["segmentation"]][0]
        kiem("COCO polygon: area 15000, bbox [0,150,300,50]", poly["area"] == 15000 and poly["bbox"] == [0, 150, 300, 50], poly)
        kiem("COCO image co width/height", coco["images"][0]["width"] == 300 and coco["images"][0]["height"] == 200, coco["images"])
    r = xuat_file(biz1, pid, "csv")
    kiem("export CSV co cot tung cong cu", r.status_code == 200 and "loai,vat,vung" in r.content.decode("utf-8-sig").splitlines()[0], r.text[:300])

# =====================================================================
print("\n[6] Du an AM THANH moi: cat doan 10 giay (file 23 giay)")
pid = du_an_moi("[e2e] Am thanh cat doan", "audio", {
    "modality": "audio", "segmentSeconds": 10,
    "tools": [{"name": "chep", "kind": "transcription"}, {"name": "doan", "kind": "temporalSegment", "classes": ["noi", "im"], "required": False}]})
r = requests.post(G + "/projects/%s/uploads" % pid, headers=biz1, json={"files": [{"name": "a.zip", "sizeBytes": 4}]})
kiem("xin link upload ZIP cho du an audio → 400 (duoi file khong hop)", r.status_code == 400 and "duoi_file_khong_hop_le" in r.text, r.text)
r = requests.post(G + "/projects/%s/samples/zip" % pid, headers=biz1, json={"key": pid + "/zip/x.zip", "name": "a.zip"})
kiem("dang ky ZIP cho du an audio → tu choi (zip_chi_cho_anh)", r.status_code in (400, 409) and "zip_chi_cho_anh" in r.text, r.text)
keys = upload(pid, [os.path.join(M, "cuoc-goi.wav")])
d = nap_manifest(pid, [{"file": keys[0], "name": "cuoc-goi.wav"}])
kiem("23 giay → 3 doan (0-10, 10-20, 20-23)", d and d["sampleCount"] == 3, d)
ms = sorted(mau(pid), key=lambda m: m["metadata"].get("segmentStart", 0))
kiem("metadata doan dung (ffprobe that)", [(m["metadata"].get("segmentStart"), m["metadata"].get("segmentEnd")) for m in ms] == [(0, 10), (10, 20), (20, 23)], [m["metadata"] for m in ms])
# fileUrl la link media-svc (token rieng tung link, khong lo khoa file) → so NOI DUNG tai ve.
kiem("ca 3 doan dung chung mot file", len({hashlib.sha256(requests.get(m["fileUrl"]).content).hexdigest() for m in ms}) == 1)
t = chay_du_an(pid, 3)
if t:
    dai = t["metadata"]["durationSec"]
    r = nop(lab1, t["assignmentId"], {"chep": {"text": "a" * 6000}})
    kiem("ban chep vuot maxLength → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"chep": {"text": "xin chao"}, "doan": [{"labelId": "noi", "start": 0, "end": dai + 3}]})
    kiem("doan thoi gian vuot thoi luong doan → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"chep": {"text": "xin chao"}, "doan": [{"labelId": "nhac", "start": 0, "end": 1}]})
    kiem("lop doan khong co trong tap nhan → 400", r.status_code == 400, r.text)
    r = nop(lab1, t["assignmentId"], {"chep": {"text": "xin chao cac ban"}, "doan": [{"labelId": "noi", "start": 0.5, "end": dai - 0.5}]})
    kiem("nop hop le", r.status_code == 200, r.text)

# =====================================================================
print("\n[7] Du an VIDEO moi: ffprobe doc kich thuoc + thoi luong")
pid = du_an_moi("[e2e] Video", "video", {
    "modality": "video", "tools": [{"name": "canh", "kind": "classification", "classes": ["ngay", "dem"]},
                                   {"name": "su_kien", "kind": "temporalSegment", "classes": ["xe_qua"], "required": False}]})
r = requests.post(G + "/projects/%s/uploads" % pid, headers=biz1, json={"files": [{"name": "a.wav", "sizeBytes": 10}]})
kiem("xin link .wav cho du an video → 400 (loc so bo theo duoi)", r.status_code == 400, r.text)
keys = upload(pid, [os.path.join(M, "clip.mp4"), os.path.join(M, "am-thanh-gia.mp4")])
d = nap_manifest(pid, [{"file": keys[0]}, {"file": keys[1]}])
kiem("mp4 that nhan, WAV doi ten .mp4 bi ffprobe loai (khong co hinh)", d and d["sampleCount"] == 1 and "không phải video" in (d.get("errorSummary") or ""), d)
tt = requests.get(G + "/projects/%s/samples/status" % pid, headers=biz1).json()
kiem("trang thai nap khong con preparingVideo (3.73)", "preparingVideo" not in tt and tt["ready"] == 1, tt)
ms = mau(pid)
kiem("metadata video 320x240, ~12 giay", ms and ms[0]["metadata"]["width"] == 320 and ms[0]["metadata"]["height"] == 240 and abs(ms[0]["metadata"]["durationSec"] - 12) < 0.5, ms and ms[0]["metadata"])
t = chay_du_an(pid, 1)
if t:
    r = nop(lab1, t["assignmentId"], {"canh": {"labelIds": ["ngay"]}, "su_kien": [{"labelId": "xe_qua", "start": 2, "end": 4.5}]})
    kiem("nop video hop le", r.status_code == 200, r.text)

# =====================================================================
print("\n[8] Du an TEXT moi: gui dong JSON (trung noi dung / dong khong phai object bi bo qua)")
pid = du_an_moi("[e2e] Van ban dong json", "text", {
    "modality": "text", "tools": [{"name": "y_dinh", "kind": "classification", "classes": ["hoi", "khen", "che"]}]})
r = requests.post(G + "/projects/%s/uploads" % pid, headers=biz1, json={"files": [{"name": "cau.jsonl", "sizeBytes": 10}]})
kiem("du an van ban khong upload file (khong con manifest .jsonl) → 400", r.status_code == 400, r.text)
d = nap_manifest(pid, [{"text": "San pham tot qua"}, {"text": "Giao hang cham"}, {"text": "Shop mo cua may gio?"}, {"text": "San pham tot qua"}, "khong phai object"])
kiem("4 dong hop le → 3 mau (1 trung), 2 bo qua", d and d["sampleCount"] == 3 and d["skippedCount"] == 2, d)
ms = mau(pid)
kiem("mau text co content + length, ready ngay (khong qua hang doi)", all(m["content"]["text"] and m["metadata"]["length"] == len(m["content"]["text"]) and m["ingestState"] == "ready" for m in ms), ms)

print("\nTONG: %d PASS, %d FAIL" % (KET_QUA["pass"], KET_QUA["fail"]))
sys.exit(1 if KET_QUA["fail"] else 0)
