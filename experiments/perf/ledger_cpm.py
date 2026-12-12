"""NC-B-06 / VD-M-08 — chi tien luot vuot link: tung luot (perClick) vs gop lo (batched).

GIA THUYET
  H1: perClick bao hoa som — moi luot mot transaction duoi KHOA SO CAI toan cuc (+ chuoi bam
      but toan), nen thong luong bi chan o 1 / (thoi gian mot transaction) bat ke tai.
  H2: batched day duoc diem bao hoa len nhieu lan: duong nong chi con INSERT mot dong, but
      toan viet mot lan cho ca lo. Doi lai, do tre tien vao vi tang them ~ chu ky gop.

LUONG EVENT (kien truc 3.75, G4): click.validated KHONG con qua RabbitMQ — gate gui thang Kafka (topic gate.click-validated,
  khoa phan vung = sharerId, 6 phan vung), ledger doc bang consumer group "ledger-svc.click-validated" (ghi DB xong moi commit
  offset). Script nay phat click.validated THANG vao Kafka (confluent-kafka producer, key = sharerId) — dung duong that cua gate;
  chi chuoi khoi tao (deposit / publish) van di RabbitMQ vhost "bench". So instance ledger toi da 6 (= so phan vung).

MOI TRUONG CO LAP (khong dung du lieu dev):
  vhost RabbitMQ "bench", database "ledger_bench", MOT (hoac nhieu) instance ledger-svc rieng (cong 8195...).
  Setting: bang bench_settings + view v_settings trong chinh ledger_bench (SettingsRead tro vao do) — khong con settings_replica (3.32).
  Kafka: cum infra (docker-compose.infra.yml, localhost:9092). Moi lan chay XOA va TAO LAI topic gate.click-validated + xoa nhom
  doc ledger-svc.click-validated (nen PHAI tat ledger dev dang chay, va KHONG chay tren stack demo).
  Chuoi khoi tao di DUNG duong event that: deposit.confirmed → project.publish_requested (v2) →
  project.published (v2) — ledger tu ghi so, khong chen tay vao bang nao (tru setting).

DO
  - do tre moi luot: luc tien vao vi (earnings.earned_at / gate_clicks.settled_at) − luc gate xac nhan;
  - thong luong: so luot chi xong / giay trong khoang tai;
  - do lag consumer group ledger-svc.click-validated tren Kafka (log-end − offset da commit, cong 6 phan vung) moi 0.5 giay
    (thay cho do sau hang doi RabbitMQ; truong ket qua van ten "hang_doi_*" de khop file ket qua cu);
  - so phien Postgres dang cho KHOA (pg_stat_activity.wait_event_type = 'Lock').

Chay:  ../.venv/Scripts/python ledger_cpm.py --mode perClick --mode batched
Can them thu vien:  ../.venv/Scripts/python -m pip install confluent-kafka
"""

import argparse
import asyncio
import json
import os
import random
import statistics
import subprocess
import sys
import time
import uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path

import aio_pika
import httpx
import psycopg

try:
    from confluent_kafka import Consumer, Producer, TopicPartition
except ImportError:  # pragma: no cover
    sys.exit("Thieu thu vien: ../.venv/Scripts/python -m pip install confluent-kafka")

GOC = Path(__file__).resolve().parents[2]
KET_QUA = Path(__file__).resolve().parent / "ket-qua"
VHOST = "bench"
DB = "ledger_bench"
CONG = 8195
PG = f"host=localhost port=5405 dbname={DB} user=ledger_user password=dev_ledger_pw"
RABBIT = f"amqp://datn:dev_rabbit_pw@localhost:5672/{VHOST}"
MGMT = "http://localhost:15672/api"
AUTH = ("datn", "dev_rabbit_pw")
KAFKA = "localhost:9092"                      # cum infra (nguoi dung may)
KAFKA_CONTAINER = "datn-kafka"                # container infra: tao / xoa topic (listener trong: kafka:29092)
KAFKA_BIN = "/opt/kafka/bin/"
TOPIC_CLICK = "gate.click-validated"
NHOM_LEDGER = "ledger-svc.click-validated"
PHAN_VUNG = 6


def uuid7() -> uuid.UUID:
    ms = int(time.time() * 1000)
    r = int.from_bytes(os.urandom(10), "big")
    v = (ms & ((1 << 48) - 1)) << 80 | 0x7 << 76 | ((r >> 62) & 0xFFF) << 64 | 0b10 << 62 | (r & ((1 << 62) - 1))
    return uuid.UUID(int=v)


def bay_gio() -> str:
    return datetime.now(timezone.utc).isoformat()


def phong_bi(event_type: str, payload: dict, version: int = 1) -> bytes:
    return json.dumps({
        "eventId": str(uuid7()), "eventType": event_type, "version": version, "occurredAt": bay_gio(),
        "producer": "bench", "correlationId": str(uuid7()), "causationId": None, "actor": None, "payload": payload,
    }).encode()


def sh(cmd: list[str]) -> str:
    return subprocess.run(cmd, capture_output=True, text=True).stdout.strip()


def chuan_bi_moi_truong() -> None:
    sh(["docker", "exec", "datn-rabbitmq", "rabbitmqctl", "add_vhost", VHOST])
    sh(["docker", "exec", "datn-rabbitmq", "rabbitmqctl", "set_permissions", "-p", VHOST, "datn", ".*", ".*", ".*"])
    sh(["docker", "exec", "datn-db-ledger", "psql", "-U", "ledger_user", "-d", "ledger_db", "-c", f"DROP DATABASE IF EXISTS {DB} WITH (FORCE)"])
    sh(["docker", "exec", "datn-db-ledger", "psql", "-U", "ledger_user", "-d", "ledger_db", "-c", f"CREATE DATABASE {DB}"])
    # Xoa queue cu cua vhost bench (tin con sot tu lan chay truoc).
    for q in httpx.get(f"{MGMT}/queues/{VHOST}", auth=AUTH).json():
        httpx.delete(f"{MGMT}/queues/{VHOST}/{q['name']}", auth=AUTH)
    # Setting cua instance bench: ledger doc view v_settings (3.32); o day la view tren bang bench_settings cua chinh ledger_bench.
    with psycopg.connect(PG, autocommit=True) as c:
        c.execute("CREATE TABLE IF NOT EXISTS bench_settings (key text PRIMARY KEY, value jsonb NOT NULL, version bigint NOT NULL)")
        c.execute("CREATE OR REPLACE VIEW v_settings AS SELECT key, value, version FROM bench_settings")
    # Kafka: xoa nhom doc + topic cu (con ban ghi / offset tu lan truoc), tao lai 6 phan vung giong kafka-init.
    kb = ["docker", "exec", KAFKA_CONTAINER]
    sh(kb + [KAFKA_BIN + "kafka-consumer-groups.sh", "--bootstrap-server", "kafka:29092", "--delete", "--group", NHOM_LEDGER])
    sh(kb + [KAFKA_BIN + "kafka-topics.sh", "--bootstrap-server", "kafka:29092", "--delete", "--topic", TOPIC_CLICK])
    time.sleep(3)
    sh(kb + [KAFKA_BIN + "kafka-topics.sh", "--bootstrap-server", "kafka:29092", "--create", "--if-not-exists", "--topic", TOPIC_CLICK,
             "--partitions", str(PHAN_VUNG), "--replication-factor", "1"])


def bat_ledger(log: Path, cong: int = CONG) -> subprocess.Popen:
    env = dict(os.environ)
    env.update({
        "ASPNETCORE_ENVIRONMENT": "Development",
        "ConnectionStrings__LedgerDb": f"Host=localhost;Port=5405;Database={DB};Username=ledger_user;Password=dev_ledger_pw;Maximum Pool Size=10",
        "RabbitMq__VirtualHost": VHOST,
        "ConnectionStrings__SettingsRead": f"Host=localhost;Port=5405;Database={DB};Username=ledger_user;Password=dev_ledger_pw;Maximum Pool Size=3",
        "KafkaEvents__Bootstrap": KAFKA,
        "Seed__Enabled": "false",
        "Logging__LogLevel__Default": "Warning",
    })
    return subprocess.Popen(
        ["dotnet", "run", "--no-build", "--project", str(GOC / "services/ledger/Crowd.Ledger.Api"), "--urls", f"http://localhost:{cong}"],
        stdout=open(log, "w"), stderr=subprocess.STDOUT, env=env)


def dat_setting(conn, key: str, value, version: int) -> None:
    conn.execute(
        "INSERT INTO bench_settings (key, value, version) VALUES (%s, %s::jsonb, %s) "
        "ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, version = EXCLUDED.version",
        (key, json.dumps(value), version))


def lag_kafka(consumer: Consumer) -> int:
    """Tong lag cua nhom ledger tren topic click.validated: log-end − offset da commit (chua commit → tinh tu dau topic).
    Consumer chi doc offset, KHONG subscribe nen khong gay can bang lai nhom."""
    tong = 0
    for p in range(PHAN_VUNG):
        tp = TopicPartition(TOPIC_CLICK, p)
        thap, cao = consumer.get_watermark_offsets(tp, timeout=3)
        da_commit = consumer.committed([tp], timeout=3)[0].offset
        tong += max(0, cao - (thap if da_commit < 0 else da_commit))
    return tong


async def cho(f, giay: float, buoc: float = 0.5):
    het = time.time() + giay
    while time.time() < het:
        v = f()
        if v:
            return v
        await asyncio.sleep(buoc)
    return None


def mot(conn, sql: str, *ts):
    r = conn.execute(sql, ts).fetchone()
    return None if r is None else r[0]


async def chay_che_do(mode: str, toc_do: list[int], giay_moi_muc: int, chu_ky_lo: int, so_instance: int = 1) -> dict:
    chuan_bi_moi_truong()
    procs = [bat_ledger(KET_QUA / f"ledger-{mode}-{i}.log", CONG + i) for i in range(1)]
    try:
        ok = await cho(lambda: _co_bang(), 90, 1)
        if not ok:
            raise RuntimeError("ledger bench khong khoi dong (xem log)")
        conn = psycopg.connect(PG, autocommit=True)
        # Instance thu 2.. bat SAU khi instance dau da migrate xong (tranh hai ben cung migrate).
        for i in range(1, so_instance):
            procs.append(bat_ledger(KET_QUA / f"ledger-{mode}-{i}.log", CONG + i))
        if so_instance > 1:
            await asyncio.sleep(25)
        dat_setting(conn, "ledger.gate_payout_mode", mode, 100)
        dat_setting(conn, "ledger.gate_batch_interval", chu_ky_lo, 100)
        await asyncio.sleep(7)   # settings.reload_interval = 5s

        ket_noi = await aio_pika.connect_robust(RABBIT)
        kenh = await ket_noi.channel(publisher_confirms=False)
        ex = await kenh.declare_exchange("datn.events", aio_pika.ExchangeType.TOPIC, durable=True)

        async def phat(event_type: str, payload: dict, version: int = 1) -> None:
            await ex.publish(aio_pika.Message(phong_bi(event_type, payload, version), content_type="application/json",
                                              delivery_mode=aio_pika.DeliveryMode.PERSISTENT), routing_key=event_type)

        # click.validated: THANG vao Kafka (kien truc 3.75) — producer idempotent + acks=all giong gate; khoa phan vung = sharerId.
        producer = Producer({"bootstrap.servers": KAFKA, "enable.idempotence": True, "acks": "all", "linger.ms": 5,
                             "compression.type": "lz4", "client.id": "ledger-cpm-bench"})
        thuoc_lag = Consumer({"bootstrap.servers": KAFKA, "group.id": NHOM_LEDGER, "enable.auto.commit": False})

        # ---- Khoi tao qua DUNG duong event: nap tien → ky quy → publish ----
        biz, du_an = uuid7(), uuid7()
        ngan_sach = 10 ** 13
        await cho(lambda: mot(conn, "SELECT count(*) FROM pg_tables WHERE tablename='processed_events'") == 1, 30)
        await asyncio.sleep(3)   # consumer khai bao xong queue
        await phat("deposit.confirmed", {"intentId": str(uuid7()), "businessId": str(biz), "amountVnd": ngan_sach,
                                         "provider": "bench", "providerTxnId": "bench-" + uuid7().hex})
        await cho(lambda: mot(conn, "SELECT balance FROM accounts WHERE code=%s", f"business:{biz}:available") == ngan_sach, 30)
        await phat("project.publish_requested", {"projectId": str(du_an), "submissionRound": 1, "ownerId": str(biz),
                                                  "escrowAmountVnd": ngan_sach}, version=2)
        await cho(lambda: mot(conn, "SELECT count(*) FROM project_escrows WHERE project_id=%s", du_an) == 1, 30)
        await phat("project.published", {
            "projectId": str(du_an), "ownerId": str(biz), "modality": "text",
            "labelSchema": {"modality": "text", "tools": [{"name": "loai", "kind": "classification", "classes": ["a", "b"]}]},
            "rewardVnd": 10000, "platformFeeVnd": 1500, "slots": 3, "passThresholdPercent": 60, "questionCount": 3,
            "deadline": (datetime.now(timezone.utc) + timedelta(days=30)).isoformat(), "allowProfessional": True,
            "allowLinkGateway": True, "allowCollaborative": False, "gateUnitPriceVnd": 1000, "gatePlatformFeeVnd": 300,
            "gateBudgetVnd": ngan_sach // 2, "isPrivate": False, "minLevel": None, "minReputation": None,
            "requireEntranceTest": False, "sampleCount": 3, "fillSlotsMinPercent": None, "sensitiveContent": None}, version=2)
        await cho(lambda: mot(conn, "SELECT allow_link_gateway FROM project_escrows WHERE project_id=%s", du_an) is True, 30)

        sharer = [uuid7() for _ in range(2000)]
        link = {s: uuid7() for s in sharer}
        muc = []
        for r in toc_do:
            muc.append(await chay_muc(conn, producer, thuoc_lag, du_an, sharer, link, r, giay_moi_muc, mode))
            print(f"  {mode} x{so_instance} {r}/s: {muc[-1]['tom_tat']}", flush=True)
        await ket_noi.close()
        producer.flush(10)
        thuoc_lag.close()
        conn.close()
        return {"mode": mode, "chu_ky_lo": chu_ky_lo, "so_instance": so_instance, "muc": muc}
    finally:
        for proc in procs:
            subprocess.run(["taskkill", "/F", "/T", "/PID", str(proc.pid)], capture_output=True)


def _co_bang() -> bool:
    try:
        with psycopg.connect(PG, autocommit=True, connect_timeout=2) as c:
            return mot(c, "SELECT count(*) FROM pg_tables WHERE tablename IN ('gate_clicks','earnings','processed_events')") == 3
    except psycopg.Error:
        return False


async def chay_muc(conn, producer, thuoc_lag, du_an, sharer, link, toc_do: int, giay: int, mode: str) -> dict:
    """Tai mo (open-loop): phat dung toc_do luot/giay trong `giay` giay, do toi khi chi het."""
    ids: list[str] = []
    mau_hang_doi: list[tuple[float, int]] = []
    mau_khoa: list[int] = []
    dung = asyncio.Event()

    async def lay_mau() -> None:
        while not dung.is_set():
            try:
                # Lag consumer group tren Kafka (thay cho do sau queue RabbitMQ): chay tren luong rieng vi goi mang dong bo.
                mau_hang_doi.append((time.time(), await asyncio.to_thread(lag_kafka, thuoc_lag)))
            except Exception:  # noqa: BLE001
                pass
            mau_khoa.append(mot(conn, "SELECT count(*) FROM pg_stat_activity WHERE datname=%s AND wait_event_type='Lock'", DB))
            await asyncio.sleep(0.5)

    task_mau = asyncio.create_task(lay_mau())
    t0 = time.time()
    tong = toc_do * giay
    for i in range(tong):
        muc_tieu = t0 + i / toc_do
        cham = muc_tieu - time.time()
        if cham > 0:
            await asyncio.sleep(cham)
        s = random.choice(sharer)
        cid = str(uuid7())
        ids.append(cid)
        producer.produce(TOPIC_CLICK, key=str(s), value=phong_bi("click.validated", {
            "clickId": cid, "linkId": str(link[s]), "sharerId": str(s), "projectId": str(du_an), "labelCount": 2,
            "sharerAmountVnd": 1400, "platformAmountVnd": 1200, "validatedAt": bay_gio()}))
        producer.poll(0)
    producer.flush(30)
    t_phat = time.time() - t0

    bang = "earnings" if mode == "perClick" else "gate_clicks"
    cot_id = "source_id" if mode == "perClick" else "click_id"
    cot_luc = "earned_at" if mode == "perClick" else "settled_at"
    dieu_kien = "kind='GateClick'" if mode == "perClick" else "state='Paid'"
    def da_chi() -> int:
        return mot(conn, f"SELECT count(*) FROM {bang} WHERE {dieu_kien} AND {cot_id} = ANY(%s::uuid[])", ids)

    # Doi chi het (tran 240 giay — qua tran la "khong tieu thu kip", ghi nhan backlog).
    xong = await cho(lambda: da_chi() >= tong, 240, 1)
    t_xong = time.time() - t0
    dung.set()
    await task_mau

    rows = conn.execute(
        f"SELECT EXTRACT(EPOCH FROM ({cot_luc} - validated_at)) FROM {bang} b "
        f"JOIN (SELECT unnest(%s::uuid[]) AS id) x ON x.id = b.{cot_id}" if mode == "batched" else
        "SELECT 0", (ids,) if mode == "batched" else ()).fetchall()
    if mode == "perClick":
        # earnings khong luu validated_at: lay tu thoi diem phat (eventId = uuid7 theo thoi gian ≈ validatedAt).
        rows = conn.execute(
            "SELECT EXTRACT(EPOCH FROM (h.earned_at - to_timestamp(((('x' || substr(replace(h.source_id::text,'-',''),1,12))::bit(48)::bigint) / 1000.0)))) "
            "FROM earnings h JOIN (SELECT unnest(%s::uuid[]) AS id) x ON x.id = h.source_id", (ids,)).fetchall()
    tre = sorted(float(r[0]) for r in rows if r[0] is not None)

    def pct(p: float) -> float | None:
        return None if not tre else tre[min(len(tre) - 1, int(p / 100 * len(tre)))]

    so_chi = len(tre)
    kq = {
        "toc_do_phat": toc_do, "so_luot": tong, "giay_phat": round(t_phat, 2), "da_chi": so_chi,
        "xong": bool(xong), "giay_toi_khi_chi_het": round(t_xong, 1) if xong else None,
        "thong_luong": round(so_chi / t_xong, 1),
        "tre_p50": pct(50), "tre_p95": pct(95), "tre_p99": pct(99), "tre_max": tre[-1] if tre else None,
        "hang_doi_max": max((m for _, m in mau_hang_doi), default=0),
        "cho_khoa_tb": round(statistics.mean(mau_khoa), 2) if mau_khoa else 0,
        "cho_khoa_max": max(mau_khoa, default=0),
        "hang_doi": [(round(t - t0, 1), m) for t, m in mau_hang_doi],
    }
    kq["tom_tat"] = (f"chi {so_chi}/{tong}, thong luong {kq['thong_luong']}/s, tre p50 {fmt(kq['tre_p50'])} "
                     f"p99 {fmt(kq['tre_p99'])}, hang doi max {kq['hang_doi_max']}, cho khoa tb {kq['cho_khoa_tb']}")
    return kq


def fmt(x):
    return "-" if x is None else f"{x:.2f}s"


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mode", action="append", default=[])
    ap.add_argument("--toc-do", default="50,100,200,400,800")
    ap.add_argument("--giay", type=int, default=20)
    ap.add_argument("--chu-ky-lo", type=int, default=5)
    ap.add_argument("--so-instance", type=int, default=1)
    a = ap.parse_args()
    KET_QUA.mkdir(exist_ok=True)
    toc = [int(x) for x in a.toc_do.split(",")]
    tat_ca = []
    for m in a.mode or ["perClick", "batched"]:
        tat_ca.append(asyncio.run(chay_che_do(m, toc, a.giay, a.chu_ky_lo, a.so_instance)))
    dich = KET_QUA / "ledger-cpm.json"
    cu = json.loads(dich.read_text(encoding="utf-8")) if dich.exists() else {}
    for x in tat_ca:
        cu[f"{x['mode']}-x{x['so_instance']}"] = x
    dich.write_text(json.dumps(cu, indent=1), encoding="utf-8")
    print("xong")


if __name__ == "__main__":
    sys.exit(main())
