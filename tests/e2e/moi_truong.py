"""Cau hinh chung cho cac bo E2E — doc tu bien moi truong, mac dinh = moi truong DEV.

Dev (service chay tren may + docker-compose.infra.yml):   khong can dat gi.
Stack demo / CI (docker-compose.demo.yml):                 E2E_PROFILE=demo
Tung gia tri van ghi de duoc rieng: E2E_GATEWAY, E2E_LINK_URL,
E2E_GATE_URL, E2E_RABBIT_MGMT, E2E_MAILPIT, E2E_CONTAINER_PREFIX.
"""

import hashlib
import os
import uuid

GOC_REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))

_PROFILE = os.environ.get("E2E_PROFILE", "dev").lower()
# Profile k8s: 13 service app chay trong cum kind (deploy/k8s), kho du lieu van la container cua docker-compose.demo.yml.
# Cac bo E2E chi biet "demo" (container ten datn-demo-*, doc .env) nen k8s duoc chuan hoa thanh demo + E2E_NEN=k8s; tien trinh con
# (chay_hoi_quy.py goi tung bo) ke thua E2E_NEN nen van biet dang o cum. Lenh `docker stop/start/logs/exec` toi container APP duoc
# dich sang kubectl o ap_k8s.py.
if _PROFILE == "k8s":
    os.environ["E2E_NEN"] = "k8s"
    os.environ["E2E_PROFILE"] = "demo"
    _PROFILE = "demo"
K8S = os.environ.get("E2E_NEN", "").lower() == "k8s"
if K8S:
    import ap_k8s  # noqa: E402  (cung thu muc)
    ap_k8s.cai_dat()
# Stack demo lech cong +10000 va dat ten container "datn-demo-*" (xem docker-compose.demo.yml).
_LECH = 10000 if _PROFILE == "demo" else 0
_TIEN_TO = "datn-demo-" if _PROFILE == "demo" else "datn-"
# Gateway / link / gate trong cum ra may o 28080 / 28107 / 28108 (deploy/k8s/README.md), con lai (RabbitMQ, ES, Mailpit...) la cua compose.
_LECH_APP = 20000 if K8S else _LECH
_HOST = "127.0.0.1" if K8S else "localhost"


def _url(bien: str, cong: int, lech: int | None = None) -> str:
    return os.environ.get(bien, f"http://{_HOST}:{cong + (_LECH if lech is None else lech)}")


G = _url("E2E_GATEWAY", 8080, _LECH_APP)
URL_LINK = _url("E2E_LINK_URL", 8107, _LECH_APP)
URL_GATE = _url("E2E_GATE_URL", 8108, _LECH_APP)
RABBIT_MGMT = _url("E2E_RABBIT_MGMT", 15672)
# Elasticsearch / Kibana (log tap trung, docker-compose.demo.yml): dev tra log o day thay cho man hinh DLQ.
URL_ES = _url("E2E_ES_URL", 9200)
URL_KIBANA = _url("E2E_KIBANA_URL", 5601)
MAILPIT = _url("E2E_MAILPIT", 8025)   # xem email thong bao (API /api/v1/search)
TIEN_TO_CONTAINER = os.environ.get("E2E_CONTAINER_PREFIX", _TIEN_TO)

# Mat khau chung cua moi tai khoan seed va tai khoan E2E tu tao.
PW = "Matkhau@123"


def seed_id(ten: str) -> str:
    """ID tat dinh cua du lieu seed — CUNG cong thuc shared/seeding/SeedIds.cs (vd seed_id("project:p5")).

    Du an seed mang ten tieng Viet that (khong con tien to "[Seed]"), nen E2E tim du an seed theo ID nay.
    SHA-256("crowd-seed-v1:" + ten) lay 16 byte dau, dat bit version 5 + variant RFC 4122; .NET doc mang byte
    theo thu tu little-endian cho 3 truong dau (Guid(byte[])) nen dung uuid.UUID(bytes_le=...).
    """
    g = bytearray(hashlib.sha256(("crowd-seed-v1:" + ten).encode("utf-8")).digest()[:16])
    g[7] = (g[7] & 0x0F) | 0x50
    g[8] = (g[8] & 0x3F) | 0x80
    return str(uuid.UUID(bytes_le=bytes(g)))


def _doc_env(ten: str) -> str | None:
    """Doc mot bien trong .env o goc repo (stack demo, S-08: mat khau khong nam trong repo)."""
    duong = os.path.join(GOC_REPO, ".env")
    if not os.path.exists(duong):
        return None
    with open(duong, encoding="utf-8") as f:
        for dong in f:
            if dong.startswith(ten + "="):
                return dong.strip().split("=", 1)[1]
    return None


# Tai khoan quan tri RabbitMQ (kiem DLQ). Dev: gia tri dev; stack demo: lay tu .env.
RABBIT_USER = "datn"
RABBIT_PASSWORD = os.environ.get("E2E_RABBIT_PASSWORD") or (
    (_doc_env("RABBIT_PASSWORD") if _PROFILE == "demo" else None) or "dev_rabbit_pw")


# Khoa noi bo (X-Internal-Key) — vd GET /internal/catalog cua gate. Dev: gia tri dev; stack demo: lay tu .env.
INTERNAL_KEY = os.environ.get("E2E_INTERNAL_KEY") or (
    (_doc_env("INTERNAL_API_KEY") if _PROFILE == "demo" else None) or "dev_internal_key")


def cho_moi_noi_doc_lai_setting(gateway: str, headers: dict) -> None:
    """Kien truc 3.32: khong con ban sao setting o tung service — moi service doc lai view v_settings cua admin_db
    moi settings.reload_interval. Doi setting xong thi cho qua mot chu ky (+ du) la moi noi da dung gia tri moi."""
    import time

    import requests

    giay = requests.get(gateway + "/admin/settings/settings.reload_interval", headers=headers).json()["value"]
    time.sleep(float(giay) + 1.5)


def dat_cau_hoi_cong_cu(headers: dict, pid: str, cau: str = "Chon dap an dung cho mau nay.") -> None:
    """Dat cau hoi cho moi cong cu CHUA co (labelSchema.tools[].question) — bat buoc truoc khi publish (kien truc
    3.35). Doc tap nhan hien tai roi gui lai kem cau hoi (chi sua cau hoi: du an co cau vang van sua duoc)."""
    import requests

    tn = requests.get(G + f"/projects/{pid}", headers=headers).json()["labelSchema"]
    for t in tn["tools"]:
        t.setdefault("question", cau)
    requests.patch(G + f"/projects/{pid}", headers=headers, json={"labelSchema": tn}).raise_for_status()


# Nhieu ban cung phuc vu mot Service: bo nho catalog (gate, reco) cua tung ban tuoi doi nhau toi da mot chu ky lam tuoi. De "da len cong"
# dung cho MOI ban, doi lien tiep nhieu lan do deu dat (kube-proxy chon ban ngau nhien). Compose (1 ban): 1 lan nhu cu.
LIEN_TIEP = 12 if K8S else 1


def ok_lien_tiep(f) -> bool:
    return all(f() for _ in range(LIEN_TIEP))


def sql_container(db: str) -> str:
    """Ten container Postgres cua service `db` (identity, project, ...)."""
    return f"{TIEN_TO_CONTAINER}db-{db}"


def rabbit_container() -> str:
    return f"{TIEN_TO_CONTAINER}rabbitmq"
