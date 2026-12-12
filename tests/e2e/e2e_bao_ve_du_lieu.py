# E2E BAO VE DU LIEU (media-svc + identity, kien truc 3.73 — C23 / C24).
# Sau C23 server KHONG con watermark: moi vai tro nhan DUNG file goc qua mot kieu phat duy nhat (/media/v/{token}, co Range,
# khong luu dem), token ma hoa het han ngan → 410, video khong con buoc cat HLS nen publish khong phai cho. Chu truy vet do
# frontend ve bang "ma nguoi xem" (C24): backend chi cap ma (GET /me/profile) va cho admin tra nguoc ma → tai khoan.
# Anh mau: data/mat.jpg (anh NASA, public domain), data/canh.png; video: media/clip.mp4. Tu tao tai khoan + du an moi.
# Chay: python e2e_bao_ve_du_lieu.py   (stack demo: E2E_PROFILE=demo)
import hashlib, io, os, re, sys, time, zipfile
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import dat_cau_hoi_cong_cu  # noqa: E402
from tro_giup import *  # noqa: E402,F401,F403

HERE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(HERE, "data")
MEDIA = os.path.join(HERE, "media")


def doc(thu_muc, ten):
    with open(os.path.join(thu_muc, ten), "rb") as f:
        return f.read()


ANH = {"mat.jpg": doc(DATA, "mat.jpg"), "canh.png": doc(DATA, "canh.png")}
CLIP = doc(MEDIA, "clip.mp4")
MA_NGUOI_XEM = re.compile(r"^[A-HJ-NP-Z2-9]{8}$")   # A-Z va 2-9, bo O / I / 0 / 1 (3.73 V1)


def code(r):
    try:
        return r.json().get("code")
    except ValueError:
        return None


def sha(b):
    return hashlib.sha256(b).hexdigest()


def zip_anh(ten_anh):
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w") as z:
        for t in ten_anh:
            z.writestr(t, ANH[t])
    return buf.getvalue()


def tai(url, range_=None):
    return requests.get(url, headers={"Range": range_} if range_ else {})


try:
    biz = dang_ky(["business"], "bvdl-biz")
    lab1 = dang_ky(["labeler"], "bvdl-lab1")
    lab2 = dang_ky(["labeler"], "bvdl-lab2")
    nap_chuyen_khoan(biz, 1000000, TAG + "bvdl")
    cho(lambda: vi(biz)["businessAvailableVnd"] >= 1000000, 30)

    # =================================================================================
    print("\n[1] Chu du an: link qua media-svc, nhan DUNG file goc, phan hoi khong cho luu dem")
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-bvdl] anh {TAG}", "description": "e2e", "modality": "image", "visibility": "public"})
    P = r.json()["id"]
    requests.patch(G + f"/projects/{P}", headers=biz["h"], json={"labelSchema": {"modality": "image", "tools": [
        {"name": "nhan", "kind": "classification", "classes": ["co_nguoi", "khong"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz["h"], P)
    dat_gia(biz, P, 10000, 3)
    ma, z = nap_zip(P, biz["h"], zip_anh(["mat.jpg", "canh.png"]))
    kiem("nap 2 anh (ZIP upload thang + giai nen nen)", ma == 202 and z.get("status") == "done" and z.get("ready") == 2, (ma, z))
    mau = {m["originalName"]: m for m in requests.get(G + f"/projects/{P}/samples?pageSize=100", headers=biz["h"]).json()["items"]}
    kiem("link xem di qua gateway /media/v/, khong lo MinIO",
         len(mau) == 2 and all("/media/v/" in m["fileUrl"] and ":9000" not in m["fileUrl"] and "X-Amz" not in m["fileUrl"] for m in mau.values()),
         [m["fileUrl"] for m in mau.values()])
    r = tai(mau["mat.jpg"]["fileUrl"])
    kiem("chu du an tai fileUrl = DUNG file goc", r.status_code == 200 and sha(r.content) == sha(ANH["mat.jpg"]), (r.status_code, len(r.content)))
    kiem("phan hoi khong cho luu dem (no-store, nosniff, inline) va bao ho tro Range",
         "no-store" in r.headers.get("Cache-Control", "") and r.headers.get("X-Content-Type-Options") == "nosniff"
         and r.headers.get("Content-Disposition") == "inline" and r.headers.get("Accept-Ranges") == "bytes", dict(r.headers))

    # =================================================================================
    print("\n[2] File goc ho tro Range (tua video / am thanh): 206 + Content-Range, Range sai thi phat ca file")
    goc = ANH["mat.jpg"]
    n = len(goc)
    url = mau["mat.jpg"]["fileUrl"]
    r = tai(url, "bytes=0-99")
    kiem("bytes=0-99 → 206, Content-Range dung, dung 100 byte dau", r.status_code == 206 and r.headers.get("Content-Range") == f"bytes 0-99/{n}"
         and r.content == goc[:100] and r.headers.get("Content-Length") == "100", (r.status_code, r.headers.get("Content-Range"), len(r.content)))
    r = tai(url, "bytes=100-299")
    kiem("khoang giua bytes=100-299 → 200 byte dung cho", r.status_code == 206 and r.content == goc[100:300], (r.status_code, len(r.content)))
    r = tai(url, "bytes=-50")
    kiem("bytes=-50 → 50 byte cuoi", r.status_code == 206 and r.content == goc[-50:] and r.headers.get("Content-Range") == f"bytes {n - 50}-{n - 1}/{n}",
         (r.status_code, r.headers.get("Content-Range")))
    r = tai(url, "bytes=1000-")
    kiem("bytes=1000- → tu byte 1000 toi het", r.status_code == 206 and r.content == goc[1000:], (r.status_code, len(r.content)))
    r = tai(url, "bytes=abc")
    kiem("Range sai cu phap → phat ca file (200)", r.status_code == 200 and r.content == goc, (r.status_code, len(r.content)))
    r = tai(url, f"bytes={n + 5}-")
    kiem("Range vuot qua kich thuoc file → phat ca file (200)", r.status_code == 200 and r.content == goc, (r.status_code, len(r.content)))

    # =================================================================================
    print("\n[3] Moi vai tro nhan file goc nhu nhau — khong con ban rieng tung nguoi xem")
    publish_va_duyet(biz, P)
    for u in (lab1, lab2):
        cho(lambda: requests.post(G + f"/projects/{P}/join", headers=u["h"]).status_code in (200, 409), 10)
    ten_theo_id = {m["id"]: n_ for n_, m in mau.items()}

    b1 = bat_dau(lab1, P)
    t1 = b1["questions"][0]
    kiem("labeler 1 mo bai: cau hoi co fileUrl qua media", "/media/v/" in (t1.get("fileUrl") or ""), t1)
    r1 = tai(t1["fileUrl"])
    ten1 = ten_theo_id[t1["sampleId"]]
    kiem("labeler nhan DUNG file goc (khong co chu noi / dau chim ve tu server)", r1.status_code == 200 and sha(r1.content) == sha(ANH[ten1]), (r1.status_code, ten1))
    kiem("tai lai cung link → cung noi dung", sha(tai(t1["fileUrl"]).content) == sha(r1.content))

    b2 = bat_dau(lab2, P)
    t2 = next(q for q in b2["questions"] if q["sampleId"] == t1["sampleId"])
    r2 = tai(t2["fileUrl"])
    kiem("CUNG cau trong bai cua labeler 2 → CUNG noi dung (file goc), nhung link (token) rieng tung nguoi",
         sha(r2.content) == sha(r1.content) and t2["fileUrl"] != t1["fileUrl"], (t1["fileUrl"][-24:], t2["fileUrl"][-24:]))
    r_chu = tai(mau[ten1]["fileUrl"])
    kiem("chu du an, labeler 1, labeler 2 deu nhan cung mot file", sha(r_chu.content) == sha(r1.content) == sha(r2.content))

    # =================================================================================
    print("\n[4] Khong con duong watermark / HLS / giai ma o server")
    r = requests.post(G + "/media/admin/watermark/decode", headers=admin, files={"file": ("x.jpg", r1.content)})
    kiem("POST /media/admin/watermark/decode (admin) → 404 (API da bo)", r.status_code in (404, 405), (r.status_code, r.text[:200]))
    r = requests.get(G + "/admin/settings/media.watermark_enabled", headers=admin)
    kiem("setting media.watermark_enabled khong con → 404", r.status_code == 404, (r.status_code, r.text[:200]))
    r = requests.get(t1["fileUrl"] + "/index.m3u8")
    kiem("duong danh sach phat HLS (/media/v/{token}/index.m3u8) → 404", r.status_code in (404, 405), (r.status_code, r.text[:200]))

    # =================================================================================
    print("\n[5] Link: bi sua → 403, het han → 410 (khong con thoi gian gia han)")
    token = t1["fileUrl"].rsplit("/", 1)[1]
    sua = token[:30] + ("B" if token[30] == "A" else "A") + token[31:]
    r = tai(t1["fileUrl"].rsplit("/", 1)[0] + "/" + sua)
    kiem("sua mot ky tu token → 403 link_khong_hop_le", r.status_code == 403 and code(r) == "link_khong_hop_le", r.text)
    kiem("token rac → 403", tai(G + "/media/v/abc").status_code == 403)
    dat_va_cho("storage.view_link_ttl", 10, ("project",))
    try:
        # Mo lai bai (GET) → link moi theo han moi.
        tt = requests.get(G + f"/tasks/attempts/{b1['attemptId']}", headers=lab1["h"]).json()["questions"][0]
        kiem("link moi xem duoc ngay", tai(tt["fileUrl"]).status_code == 200)
        time.sleep(11)
        r = tai(tt["fileUrl"])
        kiem("qua 10 giay → 410 link_het_han", r.status_code == 410 and code(r) == "link_het_han", r.text)
        r = tai(tt["fileUrl"], "bytes=0-99")
        kiem("link het han + Range → van 410 (khong co thoi gian gia han kieu HLS 6 gio)", r.status_code == 410 and code(r) == "link_het_han", (r.status_code, r.text[:200]))
        tt2 = requests.get(G + f"/tasks/attempts/{b1['attemptId']}", headers=lab1["h"]).json()["questions"][0]
        kiem("xin lai link tu API → link moi xem duoc", tai(tt2["fileUrl"]).status_code == 200)
    finally:
        dat_va_cho("storage.view_link_ttl", GOC["storage.view_link_ttl"], ("project",))

    # =================================================================================
    print("\n[6] Du an VIDEO: nap xong la san sang — publish khong phai cho media-svc cat video")
    r = requests.post(G + "/projects", headers=biz["h"], json={"name": f"[e2e-bvdl] video {TAG}", "description": "e2e", "modality": "video", "visibility": "public"})
    V = r.json()["id"]
    requests.patch(G + f"/projects/{V}", headers=biz["h"], json={"labelSchema": {"modality": "video", "tools": [
        {"name": "canh", "kind": "classification", "classes": ["ngay", "dem"]}]}}).raise_for_status()
    dat_cau_hoi_cong_cu(biz["h"], V)
    dat_gia(biz, V, 10000, 3)
    up = requests.post(G + f"/projects/{V}/uploads", headers=biz["h"], json={"files": [{"name": "clip.mp4", "sizeBytes": len(CLIP)}]})
    kiem("xin link upload clip.mp4", up.status_code == 200, up.text)
    requests.put(up.json()[0]["uploadUrl"], data=CLIP, headers={"Content-Type": "video/mp4"}).raise_for_status()
    d = nap_mau(V, biz["h"], [{"file": up.json()[0]["key"], "name": "clip.mp4"}])
    kiem("video nap xong: 1 cau san sang", d["sampleCount"] == 1, d)
    tt = trang_thai_nap(V, biz["h"])
    kiem("trang thai nap khong con 'preparingVideo' / dem video dang cat", "preparingVideo" not in tt and tt["ready"] == 1 and tt["failed"] == 0, tt)
    rd = requests.get(G + f"/projects/{V}/readiness", headers=biz["h"]).json()
    kiem("readiness khong con videoPreparingCount / videoFailedCount, va san sang dang ngay", not ({"videoPreparingCount", "videoFailedCount"} & set(rd)) and rd["ready"] is True, rd)
    mv = requests.get(G + f"/projects/{V}/samples?pageSize=10", headers=biz["h"]).json()["items"][0]
    kiem("cau video khong con mediaState / mediaError / watermarkText", not ({"mediaState", "mediaError", "watermarkText"} & set(mv)), sorted(mv))
    r = requests.post(G + f"/projects/{V}/publish", headers=biz["h"])
    kiem("bam Dang ngay sau khi nap → 200 (khong con video_dang_chuan_bi)", r.status_code == 200, (r.status_code, r.text[:200]))
    st = cho(lambda: (lambda s: s if s == "pendingApproval" else None)(requests.get(G + f"/projects/{V}", headers=biz["h"]).json()["status"]), 30)
    kiem("ky quy xong → cho duyet", st == "pendingApproval", requests.get(G + f"/projects/{V}", headers=biz["h"]).text[:200])
    requests.post(G + f"/projects/{V}/approve", headers=admin).raise_for_status()
    cho(lambda: requests.get(G + f"/tasks/projects/{V}/slots", headers=biz["h"]).status_code == 200, 30)
    cho(lambda: requests.post(G + f"/projects/{V}/join", headers=lab1["h"]).status_code in (200, 409), 10)
    bv = bat_dau(lab1, V)
    tv = bv["questions"][0]
    rv = tai(tv["fileUrl"])
    kiem("labeler mo video: fileUrl = FILE GOC (khong HLS, khong ma hoa lai), noi dung giong het clip da nap",
         rv.status_code == 200 and sha(rv.content) == sha(CLIP), (rv.status_code, len(rv.content), len(CLIP)))
    kiem("video phat voi Content-Type video/* (trinh duyet khong doan kieu vi nosniff)", "video" in rv.headers.get("Content-Type", ""), rv.headers.get("Content-Type"))
    r = tai(tv["fileUrl"], "bytes=1000-1999")
    kiem("tua video: Range bytes=1000-1999 → 206 dung 1000 byte cua file goc", r.status_code == 206 and r.content == CLIP[1000:2000]
         and r.headers.get("Content-Range") == f"bytes 1000-1999/{len(CLIP)}", (r.status_code, r.headers.get("Content-Range")))

    # =================================================================================
    print("\n[7] Ket qua: chu du an xem nhan cua bai da nop → file goc")
    for q in b1["questions"]:
        luu(lab1, b1["attemptId"], q["sampleId"], {"nhan": {"labelIds": ["co_nguoi"]}}).raise_for_status()
    kiem("labeler 1 nop ca bai", nop_bai(lab1, b1["attemptId"]).status_code == 200)
    ds_chu = cho(lambda: [a for a in requests.get(G + f"/annotations/projects/{P}?status=submitted", headers=biz["h"]).json()["items"]
                          if a["sampleId"] == t1["sampleId"]], 20)
    kiem("chu du an tai anh cua nhan = file goc", bool(ds_chu) and sha(tai(ds_chu[0]["fileUrl"]).content) == sha(ANH[ten1]))
    kiem("labeler khac khong xem duoc nhan cua du an → 403 / 404",
         requests.get(G + f"/annotations/projects/{P}", headers=lab2["h"]).status_code in (403, 404))

    # =================================================================================
    print("\n[8] Ma nguoi xem (C24): moi tai khoan mot ma co dinh; admin tra nguoc ma → tai khoan")
    hs1 = requests.get(G + "/me/profile", headers=lab1["h"]).json()
    hs2 = requests.get(G + "/me/profile", headers=lab2["h"]).json()
    ma1, ma2 = hs1.get("viewerCode"), hs2.get("viewerCode")
    kiem("GET /me/profile co viewerCode 8 ky tu (A-Z, 2-9, khong O / I / 0 / 1)", bool(ma1) and bool(MA_NGUOI_XEM.match(ma1 or "")), ma1)
    kiem("hai tai khoan → hai ma khac nhau", ma1 != ma2 and bool(ma2), (ma1, ma2))
    kiem("ma co dinh: goi lai profile van ra cung ma", requests.get(G + "/me/profile", headers=lab1["h"]).json().get("viewerCode") == ma1)
    kiem("ma khong lo user id", lab1["id"].replace("-", "").upper()[:8] != ma1)
    r = requests.get(G + f"/users/admin/viewer-code/{ma1}", headers=admin)
    kiem("admin tra ma → dung tai khoan labeler 1 (userId, email, vai tro)",
         r.status_code == 200 and r.json().get("userId") == lab1["id"] and r.json().get("email") == lab1["email"] and "labeler" in r.json().get("roles", []), r.text[:300])
    r = requests.get(G + f"/users/admin/viewer-code/{ma1[:4].lower()}-{ma1[4:].lower()}", headers=admin)
    kiem("nhap chu thuong + dau gach (vd k7qm-2xpd) van tra ra cung tai khoan", r.status_code == 200 and r.json().get("userId") == lab1["id"], r.text[:200])
    r = requests.get(G + "/users/admin/viewer-code/ABC", headers=admin)
    kiem("ma sai dinh dang → 400 ma_khong_hop_le", r.status_code == 400 and code(r) == "ma_khong_hop_le", r.text[:300])
    r = requests.get(G + "/users/admin/viewer-code/OOOO0000", headers=admin)
    kiem("ma co ky tu khong thuoc bang (O, 0) → 400 ma_khong_hop_le", r.status_code == 400 and code(r) == "ma_khong_hop_le", r.text[:300])
    r = requests.get(G + "/users/admin/viewer-code/22222222", headers=admin)
    kiem("ma hop le nhung khong tai khoan nao mang → 404", r.status_code == 404, (r.status_code, r.text[:200]))
    kiem("labeler tra ma → 403", requests.get(G + f"/users/admin/viewer-code/{ma2}", headers=lab1["h"]).status_code == 403)
    kiem("nguoi thue tra ma → 403", requests.get(G + f"/users/admin/viewer-code/{ma2}", headers=biz["h"]).status_code == 403)
    kiem("khong dang nhap → 401", requests.get(G + f"/users/admin/viewer-code/{ma2}").status_code == 401)
    ma_biz = requests.get(G + "/me/profile", headers=biz["h"]).json().get("viewerCode")
    kiem("nguoi thue cung co ma nguoi xem rieng", bool(MA_NGUOI_XEM.match(ma_biz or "")) and ma_biz not in (ma1, ma2), ma_biz)

finally:
    for key, v in GOC.items():
        requests.put(G + f"/admin/settings/{key}", headers=admin, json={"value": v, "reason": "e2e bao ve du lieu: tra lai"})
    print(f"\nKET QUA: {KQ['pass']} pass, {KQ['fail']} fail")
    for x in KQ["loi"]:
        print("   - FAIL:", x)
sys.exit(1 if KQ["fail"] else 0)
