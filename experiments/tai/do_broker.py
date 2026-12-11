"""Tran thong luong cua hai broker tren cung may demo (G3) — chay MOT MINH, sau bo k6.

RabbitMQ (rabbitmq-perf-test, hang doi quorum + tin ben vung — dung cau hinh he thong dang dung):
  a) 1 nguoi gui, cho xac nhan TUNG tin (-c 1)        ~ cach outbox hien tai gui: tung tin, doi broker xac nhan
  b) 4 nguoi gui, cua so xac nhan 500 tin              ~ tran neu gui theo lo
Kafka (kafka-producer-perf-test / consumer-perf-test, topic 3 phan vung):
  c) acks=all + idempotence, tin 1 KB                   ~ cau hinh se dung cho cong link (G4)
  d) doc lai toan bo topic
Ket qua: ket-qua/broker.md. Topic / queue do tam xoa sau khi do.
"""
import os
import re
import subprocess

GOC = os.path.dirname(os.path.abspath(__file__))
KQ = os.path.join(GOC, "ket-qua", "broker.md")
MANG = os.environ.get("TAI_MANG", "datn-demo_default")
MAT_KHAU = next(l.split("=", 1)[1].strip() for l in open(os.path.join(GOC, "..", "..", ".env"), encoding="utf-8") if l.startswith("RABBIT_PASSWORD="))
GIAY = 30


def chay(lenh):
    r = subprocess.run(lenh, capture_output=True, text=True, encoding="utf-8", env=dict(os.environ, MSYS_NO_PATHCONV="1"))
    return r.stdout + r.stderr


def rabbit(ten, *co):
    out = chay(["docker", "run", "--rm", "--network", MANG, "pivotalrabbitmq/perf-test:2.21.0", "--uri", f"amqp://datn:{MAT_KHAU}@rabbitmq:5672",
                "--quorum-queue", "--queue", "perf-g3", "-f", "persistent", "-s", "1000", "-z", str(GIAY), "--auto-delete", "false", *co])
    gui = re.search(r"sending rate avg: (\d+)", out)
    nhan = re.search(r"receiving rate avg: (\d+)", out)
    tre = re.search(r"consumer latency min/median/75th/95th/99th (\d+)/(\d+)/(\d+)/(\d+)/(\d+) (\S+)", out)
    chay(["docker", "exec", "datn-demo-rabbitmq", "rabbitmqctl", "delete_queue", "perf-g3"])
    return f"| {ten} | {gui.group(1) if gui else '?'} | {nhan.group(1) if nhan else '?'} | " \
           f"{(tre.group(2) + ' / ' + tre.group(5) + ' ' + tre.group(6)) if tre else '?'} |", out


def kafka():
    k = ["docker", "exec", "datn-demo-kafka"]
    b = "/opt/kafka/bin/"
    chay(k + [b + "kafka-topics.sh", "--bootstrap-server", "localhost:9092", "--create", "--topic", "perf-g3", "--partitions", "3", "--replication-factor", "1"])
    p = chay(k + [b + "kafka-producer-perf-test.sh", "--topic", "perf-g3", "--num-records", "3000000", "--record-size", "1000", "--throughput", "-1",
                  "--producer-props", "bootstrap.servers=localhost:9092", "acks=all", "enable.idempotence=true", "linger.ms=5", "batch.size=65536"])
    c = chay(k + [b + "kafka-consumer-perf-test.sh", "--bootstrap-server", "localhost:9092", "--topic", "perf-g3", "--messages", "3000000", "--timeout", "120000"])
    chay(k + [b + "kafka-topics.sh", "--bootstrap-server", "localhost:9092", "--delete", "--topic", "perf-g3"])
    return p, c


def main():
    dong = []
    tho = []
    for ten, co in [("a) 1 nguoi gui, xac nhan tung tin", ["-x", "1", "-y", "1", "-c", "1"]),
                    ("b) 4 nguoi gui, cua so xac nhan 500", ["-x", "4", "-y", "2", "-c", "500"])]:
        d, o = rabbit(ten, *co)
        print(d, flush=True)
        dong.append(d)
        tho.append(o[-1500:])
    p, c = kafka()
    cuoi = [l for l in p.splitlines() if "records sent" in l][-1:] or ["?"]
    print("kafka gui:", cuoi[0])
    print("kafka doc:", c.strip().splitlines()[-1:] if c.strip() else "?")
    with open(KQ, "w", encoding="utf-8") as f:
        f.write("# Tran broker tren may demo\n\n## RabbitMQ (quorum, persistent, tin 1 KB, %ds)\n\n| Cau hinh | Gui (tin/s) | Nhan (tin/s) | Tre trung vi / p99 |\n|---|---|---|---|\n" % GIAY)
        f.write("\n".join(dong) + "\n\n## Kafka (3 phan vung, acks=all, idempotence, tin 1 KB, 3 trieu tin)\n\n")
        f.write("Gui: `" + cuoi[0].strip() + "`\n\nDoc (header + ket qua):\n\n```\n" + "\n".join(c.strip().splitlines()[-2:]) + "\n```\n")
        f.write("\n<details><summary>Log tho perf-test</summary>\n\n```\n" + "\n----\n".join(tho) + "\n```\n</details>\n")
    print("ghi", KQ)


if __name__ == "__main__":
    main()
