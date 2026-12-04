# E2E CHAM + UY TIN (kien truc 3.18, 3.42, 3.43) + KHONG BAN SAO (kien truc 3.22):
#   du an nhieu loai cong cu (phan loai, so, khung, mat na) cham mot lan khi dong thu bai, uy tin ap dung ngay
#   sau khi cham — khong con buoc Dawid-Skene / chi so do tin cay (3.42); uy tin la trung binh truot theo
#   tung bai, he so theo so cau cua bai (3.43);
#   quality-svc khong giu ban sao de bai / bai nop / nhan — doc qua gRPC tu project-svc; project-svc tat dung
#   luc quality nhan "dong thu bai" → yeu cau cham nam cho, project-svc chay lai thi worker cham (khong DLQ).
# Chay: python e2e_cham_va_uy_tin.py   (stack demo: E2E_PROFILE=demo)
import os, subprocess, sys, time
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tro_giup import *  # noqa: E402,F401,F403
from moi_truong import TIEN_TO_CONTAINER  # noqa: E402
import e2e_cong_cu_helpers as h  # noqa: E402

DEMO = os.environ.get("E2E_PROFILE", "dev").lower() == "demo"


def docker(*lenh):
    subprocess.run(["docker", *lenh], check=True, capture_output=True)


def lam_tat_ca(u, pid, payload_cua):
    """Lam ca bai; payload_cua(sampleId) → nhan. Nop ca bai, tra so cau da tra loi."""
    b = bat_dau(u, pid, 20)
    for q in b["questions"]:
        luu(u, b["attemptId"], q["sampleId"], payload_cua(q["sampleId"])).raise_for_status()
    r = nop_bai(u, b["attemptId"])
    assert r.status_code == 200, r.text
    return r.json()["answeredCount"]


try:
    biz = dang_ky(["business"], "chiso")
    h.nap(biz, 3000000)
    L = [dang_ky(["labeler"], f"chiso-l{i}") for i in range(3)]

    # =================================================================================
    print("\n[1] Cham du an nhieu loai cong cu roi tinh uy tin ngay")
    anh = [h.anh_mau(f"chiso-{m}.png", m, 40, 20) for m in ("navy", "olive", "maroon", "silver")]
    tap_nhan = {"modality": "image", "tools": [
        {"name": "lop", "kind": "classification", "classes": ["a", "b"]},
        {"name": "so", "kind": "number", "min": 0, "max": 1000},
        {"name": "khung", "kind": "bbox", "classes": ["xe"]},
        {"name": "vung", "kind": "mask", "classes": ["duong"]},
    ]}
    P, _, mau = h.du_an(biz, "Chi so", "image", tap_nhan, files=anh, red=3, tran=3)
    publish_va_duyet(biz, P)
    thu_tu = {m["id"]: i for i, m in enumerate(sorted(mau.values(), key=lambda m: m["id"]))}

    def payload(nguoi_kem):
        def f(sid):
            i = thu_tu[sid]
            return {
                "lop": {"labelIds": ["a" if i % 2 else "b"]},
                "so": {"value": 100 * i + (37 if nguoi_kem and i % 2 == 0 else 0)},
                "khung": [{"labelId": "xe", "x": 2 + 3 * i, "y": 2, "w": 10, "h": 8}],
                # 40x20, theo cot: nguoi tot to pixel 100..299, nguoi kem chi to nua sau (200..299).
                "vung": [{"labelId": "duong", "rle": {"size": [20, 40], "counts": [200, 100, 500] if nguoi_kem else [100, 200, 500]}}],
            }
        return f

    for k, u in enumerate(L):
        tham_gia(u, P)
        kiem(f"labeler {k} lam du 4 mau", lam_tat_ca(u, P, payload(k == 2)) == 4)

    if requests.get(G + f"/projects/{P}", headers=biz["h"]).json()["status"] == "running":
        ket_thuc_som(biz, P)
    kiem("cham xong roi tinh uy tin ngay (reputation_at >= graded_at, khong cho buoc nao khac)",
         cho(lambda: sql("quality", f"select reputation_at >= graded_at from project_gradings "
                                    f"where project_id='{P}'") == "t", 90),
         sql("quality", f"select graded_at, reputation_at from project_gradings where project_id='{P}'"))

    tq = requests.get(G + f"/quality/projects/{P}/summary", headers=biz["h"]).json()
    kiem("bao cao: 4 cau duoc so, 3 bai da cham, khong con chi so alpha / kappa",
         tq.get("samplesEvaluated") == 4 and tq.get("attemptsGraded") == 3 and "tools" not in tq, tq)
    lb = requests.get(G + f"/quality/projects/{P}/labelers", headers=biz["h"]).json()
    kiem("bao cao labeler: ca 3 nguoi co uy tin, khong con Dawid-Skene / STAPLE",
         len(lb) == 3 and all(d.get("reputation") is not None and "dawidSkeneSkill" not in d and "stapleMask" not in d
                              for d in lb), lb)
    bang = sql("quality", "select string_agg(table_name, ',' order by table_name) from information_schema.tables "
                          "where table_schema = 'public' and table_name in ('ds_skills', 'project_metrics', 'staple_skills', "
                          "'reputation_dirty')")
    kiem("quality khong con bang ds_skills / project_metrics / staple_skills / reputation_dirty", bang == "", bang)

    # 3.43: uy tin = (1 - alpha) x diem cu + alpha x diem bai; tai khoan moi → diem cu = 70 (quality.reputation_prior).
    # alpha theo so cau duoc tinh (cau vang + cau so duoc): < 10 → 0.1, < 50 → 0.2, con lai 0.3 (mac dinh).
    def mong_doi(gt, gd, kt, kd):
        vang = gd / gt if gt else None
        dt = kd / kt if kt else None
        if vang is not None and dt is not None:
            d = 100 * (0.6 * vang + 0.4 * dt)
        else:
            d = 100 * (vang if vang is not None else dt)
        n = gt + kt
        a = 0.3 if n >= 50 else 0.2 if n >= 10 else 0.1
        return (1 - a) * 70 + a * d

    ids = "','".join(u["id"] for u in L)
    bai = sql("project", "select string_agg(labeler_id||':'||gold_total||':'||gold_correct||':'||comparable_count||':'||"
                         f"matched_count, ',' order by labeler_id) from attempts where project_id='{P}'")
    mong = {}
    for x in bai.split(","):
        lid, gt, gd, kt, kd = x.split(":")
        mong[lid] = mong_doi(int(gt), int(gd), int(kt), int(kd))
    co = sql("quality", "select string_agg(labeler_id||':'||score||':'||reputation, ',' order by labeler_id) "
                        f"from reputations where labeler_id in ('{ids}')")
    thuc = {x.split(":")[0]: (float(x.split(":")[1]), int(x.split(":")[2])) for x in co.split(",")} if co else {}
    kiem("uy tin moi = trung binh truot tu diem khoi dau 70 (alpha theo so cau cua bai)",
         len(thuc) == 3 and all(abs(thuc[k][0] - v) < 1e-6 and thuc[k][1] == round(v) for k, v in mong.items()),
         (bai, co))
    kiem("nguoi lam kem co uy tin thap hon nguoi lam tot",
         len(thuc) == 3 and thuc[L[2]["id"]][0] < min(thuc[L[0]["id"]][0], thuc[L[1]["id"]][0]), co)

    # =================================================================================
    print("\n[2] Khong ban sao: cham doc bai nop qua gRPC; project-svc tat luc dong thu bai → cham lai sau")
    bang = sql("quality", "select string_agg(table_name, ',' order by table_name) from information_schema.tables "
                          "where table_schema = 'public' and table_name in ('projects', 'attempts', 'labels', "
                          "'project_collections', 'fraud_submissions', 'reputation_baseline')")
    kiem("quality khong con bang ban sao (projects / attempts / labels / fraud_submissions ...)", bang == "", bang)
    Q, _ = tao_du_an(biz, "cham qua grpc", {f"c{i}": f"cau so {i} {TAG}" for i in range(3)}, 2, 2, 1000)
    publish_va_duyet(biz, Q)
    for u in L[:2]:
        tham_gia(u, Q)
        lam_het(u, Q, lambda _t: "a")
    # Dang thu bai (2/3 bai): chua cham.
    time.sleep(3)
    tq = requests.get(G + f"/quality/projects/{Q}/summary", headers=biz["h"]).json()
    kiem("dang thu bai → chua co dong cham",
         tq.get("gradedAt") is None
         and sql("quality", f"select count(*) from project_gradings where project_id='{Q}'") == "0", tq)
    tham_gia(L[2], Q)
    if DEMO:
        QUALITY, PROJECT = f"{TIEN_TO_CONTAINER}quality", f"{TIEN_TO_CONTAINER}project"
        docker("stop", QUALITY)  # bai cuoi + "dong thu bai" nam cho trong queue cua quality
        try:
            lam_het(L[2], Q, lambda _t: "a")
            # Outbox cua project phai GUI XONG "dong thu bai" truoc khi tat — khong thi event chi di sau khi
            # project chay lai, quality cham ngay (khong bao gio thay trang thai cho).
            kiem("project-svc da phat project.collection_finished",
                 cho(lambda: sql("project", "select count(*) from outbox where event_type = 'project.collection_finished' "
                                            f"and envelope_json->'payload'->>'projectId' = '{Q}' and published_at is not null") == "1", 30))
            docker("stop", PROJECT)
            docker("start", QUALITY)
            kiem("project-svc tat: quality ghi yeu cau cham, CHUA cham (gRPC khong goi duoc), khong vao DLQ",
                 cho(lambda: sql("quality", f"select count(*) from project_gradings where project_id='{Q}' and graded_at is null") == "1", 60),
                 sql("quality", f"select graded_at from project_gradings where project_id='{Q}'"))
        finally:
            docker("start", PROJECT)
            docker("start", QUALITY)
    else:
        lam_het(L[2], Q, lambda _t: "a")
    kiem("worker cham xong khi project-svc tra loi",
         cho(lambda: sql("quality", f"select count(*) from project_gradings where project_id='{Q}' and graded_at is not null") == "1", 120),
         sql("quality", f"select * from project_gradings where project_id='{Q}'"))
    tq = cho(lambda: (lambda r: r.json() if r.status_code == 200 and r.json().get("attemptsGraded", 0) == 3 else None)(
        requests.get(G + f"/quality/projects/{Q}/summary", headers=biz["h"])), 90)
    kiem("du suat → cham du 3 bai, 3 cau co da so, ket qua cuoi lay tu project-svc", tq is not None and tq["agreed"] == 3 and tq["attemptsPassed"] == 3, tq)
    kiem("bai vua nop van duoc xet gian lan sau khi project-svc chay lai (hang cho rong)",
         cho(lambda: sql("quality", f"select count(*) from pending_attempts where project_id='{Q}'") == "0", 60),
         sql("quality", f"select * from pending_attempts where project_id='{Q}'"))
finally:
    print(f"\n== KET QUA: {KQ['pass']} PASS, {KQ['fail']} FAIL")
    for l in KQ["loi"]:
        print("   FAIL:", l)
