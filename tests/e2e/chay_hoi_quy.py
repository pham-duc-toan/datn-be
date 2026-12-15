# Chay lan luot moi bo E2E, tom tat PASS/FAIL tung bo. e2e_p2 chay hai lan: perClick va batched.
import os, re, subprocess, sys, time
from datetime import datetime, timezone
import requests

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from moi_truong import G, GOC_REPO, K8S, RABBIT_MGMT, RABBIT_PASSWORD, RABBIT_USER, URL_GATE, URL_LINK, cho_moi_noi_doc_lai_setting, rabbit_container, sql_container  # noqa: E402,F401
from tai_khoan_e2e import mo_rong_gioi_han, tra_gioi_han  # noqa: E402

S = os.path.dirname(os.path.abspath(__file__))
KET_QUA = os.path.join(S, "ket-qua")
os.makedirs(KET_QUA, exist_ok=True)
PY = sys.executable


def admin():
    t = requests.post(G + "/auth/login", json={"email": "admin@crowd.local", "password": "Matkhau@123"}).json()["accessToken"]
    return {"Authorization": "Bearer " + t}


def dat(key, value):
    r = requests.put(G + f"/admin/settings/{key}", headers=admin(), json={"value": value, "reason": "hoi quy"})
    assert r.status_code == 200, r.text


def chay(ten, file):
    t0 = time.time()
    p = subprocess.run([PY, file], cwd=S, capture_output=True, text=True, encoding="utf-8", errors="replace",
                       env=dict(os.environ, PYTHONIOENCODING="utf-8"))
    out = p.stdout + p.stderr
    open(os.path.join(KET_QUA, f"{ten}.txt"), "w", encoding="utf-8").write(out)
    so_pass = len(re.findall(r"^\s*PASS", out, re.M))
    loi = [l.strip() for l in out.splitlines() if re.match(r"^\s*FAIL", l)]
    skip = [l.strip() for l in out.splitlines() if "SKIP" in l]
    tb = "Traceback" in out
    print(f"{ten:28s} pass={so_pass:3d} fail={len(loi):2d} {'TRACEBACK ' if tb else ''}({time.time() - t0:.0f}s)", flush=True)
    for l in loi + skip:
        print("    ", l[:260], flush=True)
    return len(loi) == 0 and not tb


# Gateway gioi han tan suat; E2E dang ky / dang nhap hang tram lan tu MOT IP → nang han muc, xong tra lai.
HAN_MUC_CU = mo_rong_gioi_han(admin())
# Nguong dat chung (project.pass_threshold_percent, 3.70): nhieu bo doi theo tung du an roi tra lai — ghi muc luc dau de dat lai o cuoi.
NGUONG_CU = requests.get(G + "/admin/settings/project.pass_threshold_percent", headers=admin()).json()["value"]

ok = True
# Du an lam trung tam (kien truc 3.18): luong chinh lam bai → cham → thuong → chot ngay (khong con khieu nai, 3.63).
ok &= chay("du_an_trung_tam", "e2e_du_an_trung_tam.py")
ok &= chay("suat_thuong", "e2e_suat_thuong.py")
# Cau tra loi mo cham theo nghia (3.19): ml-svc nhung cau; dung ml-svc → so chu sau han.
ok &= chay("cau_tra_loi_mo", "e2e_cau_tra_loi_mo.py")
ok &= chay("tong_the", "e2e_tong_the.py")
ok &= chay("settings", "e2e_settings.py")
ok &= chay("p2_cong_link_perClick", "e2e_p2.py")
ok &= chay("cong_bo_cau_loai", "e2e_cong_bo_cau_loai.py")
ok &= chay("modality", "e2e_modality.py")
ok &= chay("ep_race_quality", "ep_race_quality.py")
ok &= chay("ep_race_uy_tin", "ep_race_uy_tin.py")
ok &= chay("dong_cho_chi", "e2e_dong_cho_chi.py")
ok &= chay("xac_minh_thong_bao", "e2e_xac_minh_thong_bao.py")
ok &= chay("hoan_thien", "e2e_hoan_thien.py")
# Bao ve du lieu (3.73): file goc co Range, link het han 410, ma nguoi xem, khong con watermark o server.
ok &= chay("bao_ve_du_lieu", "e2e_bao_ve_du_lieu.py")
ok &= chay("luu_tru", "e2e_luu_tru.py")
ok &= chay("cong_cu", "e2e_cong_cu.py")
ok &= chay("thanh_vien", "e2e_thanh_vien.py")
# Dot hoan thien 10/2026
ok &= chay("bao_mat_tai_khoan", "e2e_bao_mat_tai_khoan.py")
ok &= chay("cong_thanh_toan", "e2e_cong_thanh_toan.py")
# Thong ke chi tieu cua nguoi thue + xuat ban ke PDF (3.72; thay trang Hoa don).
ok &= chay("hoa_don", "e2e_hoa_don.py")
ok &= chay("bao_ve_du_an", "e2e_bao_ve_du_an.py")
ok &= chay("nhap_nguon_ngoai", "e2e_nhap_nguon_ngoai.py")
ok &= chay("du_an_quan_tri", "e2e_du_an_quan_tri.py")
ok &= chay("log_elasticsearch", "e2e_log_elasticsearch.py")
# Ba loai ket qua xu ly event (3.29, 3.74): bo qua / ca ky thuat (log Error + email doi ky thuat, khong con viec tay) / loi ky thuat vao DLQ.
ok &= chay("ba_loai_loi", "e2e_ba_loai_loi.py")
ok &= chay("xuat_mo_rong", "e2e_xuat_mo_rong.py")
# Viec nang khong nam trong request (3.41): ZIP anh upload thang + giai nen nen; tao file ket qua qua outbox + RabbitMQ.
ok &= chay("viec_nen", "e2e_viec_nen.py")
ok &= chay("cham_va_uy_tin", "e2e_cham_va_uy_tin.py")
ok &= chay("hang_doi_duyet", "e2e_hang_doi_duyet.py")
ok &= chay("thong_bao_realtime", "e2e_thong_bao_realtime.py")
# Doc chu du lieu qua gRPC thay ban sao (3.24): mo bai hoi identity, quality gop ket qua, cap do qua project.
ok &= chay("grpc_phu_thuoc", "e2e_grpc_phu_thuoc.py")
# Cho du an chi hien du an labeler lam duoc ngay (dieu kien, cho, han chot, da nop).
ok &= chay("cho_du_an", "e2e_cho_du_an.py")
# Cau hoi cua mau thay huong dan (11/2026): cau hoi chung bat buoc, cau rieng tung mau, chong trung (noi dung, cau hoi).
ok &= chay("cau_hoi", "e2e_cau_hoi.py")
# Bao loi gop theo cau, chi nguoi thue loai cau, cau loai khong vao ket qua / file xuat, file trung bo han (3.65).
ok &= chay("bao_loi_theo_cau", "e2e_bao_loi_theo_cau.py")
# Goi y du an (3.39): feed reco-svc, du an moi chen trang ke, khong quan tam, mau xem truoc, bai xem thu, mo hinh hoc may.
ok &= chay("goi_y", "e2e_goi_y.py")
# Gop the chu de (Q12): mot cau UPDATE trong CSDL; chen 200.000 labeler gia, do thoi gian + bo nho identity.
ok &= chay("gop_the", "e2e_gop_the.py")
ok &= chay("ho_so_song_song", "e2e_ho_so_song_song.py")
ok &= chay("tim_kiem", "e2e_tim_kiem.py")
# Chan labeler (C25/C26 + chan qua danh sach, 3.68/3.74), gui duyet lai (C15/C16, 3.71), man chi rut + han link media (3.66/3.73),
# cong link qua Kafka (G4, 3.75: khoa phan vung, .dlt, chong trung, khoi tao lai bo dem). chan_labeler tat quality mot luc (dang cham).
ok &= chay("chan_labeler", "e2e_chan_labeler.py")
ok &= chay("gui_duyet_lai", "e2e_gui_duyet_lai.py")
ok &= chay("chi_rut_va_han_link", "e2e_chi_rut_va_han_link.py")
ok &= chay("kafka_cong_link", "e2e_kafka_cong_link.py")
# Giam sat (docs/giam-sat-va-k8s.md): health live/ready 13 service, gateway khong lo /metrics, so lieu nghiep vu, trace khong dut qua outbox,
# canh bao DichVuNgung → email. Dung db-link / link it phut (tra lai trong finally) → dat truoc cac bo pha hoai; can bo giam sat dang chay (khong co thi SKIP).
if K8S:
    # Bo nay goi /health/* cua container compose (docker exec curl http://datn-demo-<svc>) va dung container link + db-link: khong ap dung khi app
    # chay trong cum. Giam sat cum duoc kiem rieng (Prometheus job dich-vu-cum, bang "Cum Kubernetes", log / trace cua pod) va probe that o e2e_k8s.
    print("giam_sat                     SKIP (profile k8s: bo nay kiem container compose; probe / giam sat cum nam o bo k8s)", flush=True)
else:
    ok &= chay("giam_sat", "e2e_giam_sat.py")
# So cai dang lan chuyen (transfers) + doi soat bang job (3.48): ban sao ClickHouse, khep ngay, doi soat voi cong, tien treo.
# doi_soat sua thang so du / tat payment-svc trong luc chay — dat cuoi, khong bo nao chay song song.
ok &= chay("so_cai_chuyen_khoan", "e2e_so_cai_chuyen_khoan.py")
ok &= chay("doi_soat", "e2e_doi_soat.py")
# Lich su request + tong quan admin (3.56): tat / bat ClickHouse, Kafka, quality va khoi dong lai admin trong luc chay.
ok &= chay("lich_su_request", "e2e_lich_su_request.py")
# Tro ly tro chuyen (assistant-svc, ke hoach chatbot muc 7): cuoc / chong gui trung / 409, cau co model (can Ollama), don lich su (doi retention_days + cleanup_interval, tra lai o finally).
ok &= chay("tro_ly", "e2e_tro_ly.py")

dat("ledger.gate_batch_interval", 2)
dat("ledger.gate_payout_mode", "batched")
cho_moi_noi_doc_lai_setting(G, admin())  # 3.32: ledger doc lai view v_settings moi chu ky
try:
    ok &= chay("p2_cong_link_batched", "e2e_p2.py")
finally:
    dat("ledger.gate_payout_mode", "perClick")
    dat("ledger.gate_batch_interval", 60)
# Bo pha hoai (G4): tat / bat db-ledger, db-project, kafka giua luc khach vuot link — dat CUOI, khong bo nao chay song song.
ok &= chay("kafka_pha_hoai", "e2e_kafka_pha_hoai.py")
# Chi tren cum (E2E_PROFILE=k8s): xoa pod giua luc nop bai, rollout restart, HPA, IP that qua ingress, thu hoi phien, gRPC, pool Postgres, admin 2 ban.
if K8S:
    ok &= chay("k8s", "e2e_k8s.py")
print("\n== Kiem tra tong sau hoi quy")
time.sleep(10)
q = requests.get(f"{RABBIT_MGMT}/api/queues/%2F", auth=(RABBIT_USER, RABBIT_PASSWORD)).json()
dlq = [(x["name"], x.get("messages", 0)) for x in q if x["name"].endswith(".dlq") and x.get("messages", 0) > 0]
print(f"  DLQ co tin: {dlq if dlq else 'khong (0 / ' + str(sum(1 for x in q if x['name'].endswith('.dlq'))) + ' hang DLQ)'}")
ok &= not dlq
ton = {}
for db in ("identity", "project", "ledger", "payment", "link", "gate", "quality", "admin", "notification", "reco"):
    r = subprocess.run(["docker", "exec", sql_container(db), "psql", "-U", f"{db}_user", "-d", f"{db}_db", "-tAc",
                        "select count(*) from outbox where published_at is null"], capture_output=True, text=True)
    ton[db] = (r.stdout.strip() or r.stderr.strip()[:60])
print("  outbox chua gui:", ton)
ok &= all(v == "0" for v in ton.values())
r = subprocess.run(["docker", "exec", sql_container("notification"), "psql", "-U", "notification_user", "-d", "notification_db",
                    "-tAc", "select count(*) from notifications where email_state = 'Failed'"], capture_output=True, text=True)
print("  email thong bao gui hong (Failed):", r.stdout.strip() or r.stderr.strip()[:60])
ok &= r.stdout.strip() == "0"
# 3.48: ket qua doi soat chi phu cac ngay da khep — chay doi chieu toan bo (so du hien tai ↔ lich su) de phu ca hom nay.
luc = datetime.now(timezone.utc)
requests.post(G + "/ledger/admin/reconciliation/run?full=true", headers=admin())
for _ in range(90):
    rec = requests.get(G + "/ledger/admin/reconciliation", headers=admin()).json()
    full = rec.get("lastFullCheck") or {}
    if full.get("checkedAt") and datetime.fromisoformat(full["checkedAt"]) > luc:
        break
    time.sleep(1)
print("  doi soat so cai:", "LANH" if rec.get("healthy") and full.get("status") == "khop" else rec)
ok &= rec.get("healthy") is True and full.get("status") == "khop"
tra_gioi_han(admin(), HAN_MUC_CU)
dat("project.pass_threshold_percent", NGUONG_CU)
print("TAT CA DAT" if ok else "CO LOI")
