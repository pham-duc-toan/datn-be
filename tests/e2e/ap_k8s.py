"""Profile E2E_PROFILE=k8s: app chay trong cum kind, kho du lieu van la container cua compose.

Nhieu bo E2E dung / bat / khoi dong lai / doc log / exec vao CONTAINER APP bang `docker ...` (vd `docker stop datn-demo-quality`).
Tren cum khong con container do — module nay chen vao subprocess.run va dich dung cac lenh do sang kubectl:

    docker stop    datn-demo-<svc>          ->  kubectl scale deploy/<svc> --replicas=0   (nho so ban cu)
    docker start   datn-demo-<svc>          ->  kubectl scale deploy/<svc> --replicas=<so ban cu> + cho san sang
    docker restart datn-demo-<svc>          ->  kubectl rollout restart deploy/<svc> + cho xong
    docker logs [--since X] [--tail N] ...  ->  kubectl logs -l app.kubernetes.io/name=<svc> (moi ban)
    docker exec [-i] datn-demo-<svc> cmd    ->  kubectl exec deploy/<svc> -- cmd

Lenh docker toi container KHO DU LIEU (db-*, rabbitmq, kafka, ...) di thang docker nhu cu. Ngu nghia nghiep vu cua bo test khong doi:
"dung service" van la "khong con ban nao nhan tin"; "bat lai" van doi toi khi san sang.
"""

import json
import os
import re
import shutil
import subprocess
import time

NGU_CANH = os.environ.get("E2E_KUBE_CONTEXT", "kind-datn")
NAMESPACE = os.environ.get("E2E_KUBE_NAMESPACE", "datn")
DICH_VU = ("admin", "identity", "notification", "project", "ledger", "payment", "link", "gate", "reco", "quality", "ml", "media", "gateway")
TIEN_TO = "datn-demo-"
MAC_DINH_BAN = {"ml": 1}
_FILE_NHO = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ket-qua", ".k8s_so_ban.json")

_run_goc = subprocess.run
_KUBECTL = shutil.which("kubectl") or "kubectl"


def kubectl_cmd(*args):
    return [_KUBECTL, "--context", NGU_CANH, "-n", NAMESPACE, *args]


def kubectl(*args, **kw):
    kw.setdefault("capture_output", True)
    kw.setdefault("text", True)
    kw.setdefault("encoding", "utf-8")
    kw.setdefault("errors", "replace")
    return _run_goc(kubectl_cmd(*args), **kw)


def _dich_vu(ten_container):
    if isinstance(ten_container, str) and ten_container.startswith(TIEN_TO) and ten_container[len(TIEN_TO):] in DICH_VU:
        return ten_container[len(TIEN_TO):]
    return None


def _nho():
    try:
        with open(_FILE_NHO, encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return {}


def _ghi_nho(d):
    os.makedirs(os.path.dirname(_FILE_NHO), exist_ok=True)
    with open(_FILE_NHO, "w", encoding="utf-8") as f:
        json.dump(d, f)


def so_ban_hien_tai(svc):
    p = kubectl("get", f"deploy/{svc}", "-o", "jsonpath={.spec.replicas}")
    try:
        return int(p.stdout.strip())
    except ValueError:
        return 0


def _ket_qua(args, rc, out="", err=""):
    return subprocess.CompletedProcess(args, rc, out, err)


def cho_san_sang(svc, giay=420):
    return kubectl("rollout", "status", f"deploy/{svc}", f"--timeout={giay}s")


def _dung(svc, goc, kw):
    nho = _nho()
    n = so_ban_hien_tai(svc)
    if n > 0:
        nho[svc] = n
        _ghi_nho(nho)
    p = kubectl("scale", f"deploy/{svc}", "--replicas=0")
    if p.returncode != 0:
        return _ket_qua(goc, p.returncode, p.stdout, p.stderr)
    han = time.time() + 120
    while time.time() < han:
        q = kubectl("get", "pods", "-l", f"app.kubernetes.io/name={svc}", "-o", "name")
        if q.returncode == 0 and not q.stdout.strip():
            break
        time.sleep(1.5)
    return _ket_qua(goc, 0, f"{TIEN_TO}{svc}\n")


def _bat(svc, goc, kw):
    n = _nho().get(svc) or MAC_DINH_BAN.get(svc, 2)
    p = kubectl("scale", f"deploy/{svc}", f"--replicas={n}")
    if p.returncode != 0:
        return _ket_qua(goc, p.returncode, p.stdout, p.stderr)
    r = cho_san_sang(svc)
    return _ket_qua(goc, r.returncode, f"{TIEN_TO}{svc}\n", r.stderr)


def _khoi_dong_lai(svc, goc, kw):
    p = kubectl("rollout", "restart", f"deploy/{svc}")
    if p.returncode != 0:
        return _ket_qua(goc, p.returncode, p.stdout, p.stderr)
    r = cho_san_sang(svc)
    return _ket_qua(goc, r.returncode, f"{TIEN_TO}{svc}\n", r.stderr)


def _log(svc, tuy_chon):
    args = ["logs", "-l", f"app.kubernetes.io/name={svc}", "--all-containers", "--max-log-requests", "30", "--ignore-errors"]
    i = 0
    while i < len(tuy_chon):
        o = tuy_chon[i]
        if o in ("--since", "--tail") and i + 1 < len(tuy_chon):
            v = tuy_chon[i + 1]
            if o == "--since" and not re.fullmatch(r"\d+[smh]", v):
                args += ["--since-time", v]
            else:
                args += [f"{o}={v}"]
            i += 2
            continue
        if o in ("--timestamps", "-t"):
            args.append("--timestamps")
        i += 1
    if not any(a.startswith("--tail") for a in args):
        args.append("--tail=-1")
    return args


def _chen(args, kw):
    """Tra CompletedProcess neu lenh la lenh docker toi container app; None neu khong can dich."""
    if not (isinstance(args, (list, tuple)) and len(args) >= 3 and args[0] == "docker"):
        return None
    op = args[1]
    if op in ("stop", "start", "restart"):
        svc = _dich_vu(args[-1])
        if svc is None:
            return None
        return {"stop": _dung, "start": _bat, "restart": _khoi_dong_lai}[op](svc, list(args), kw)
    if op == "logs":
        svc = _dich_vu(args[-1])
        if svc is None:
            return None
        return _run_goc(kubectl_cmd(*_log(svc, list(args[2:-1]))), **kw)
    if op == "inspect":
        # docker inspect -f '{{.State.Running}}' datn-demo-<svc>  ->  "true" khi it nhat mot ban Ready; {{.State.Status}} -> running / exited
        svc = _dich_vu(args[-1])
        if svc is None:
            return None
        fmt = next((args[i + 1] for i, a in enumerate(args) if a in ("-f", "--format") and i + 1 < len(args)), "")
        p = kubectl("get", "pods", "-l", f"app.kubernetes.io/name={svc}", "-o", "jsonpath={range .items[*]}{.status.containerStatuses[0].ready}{\"\\n\"}{end}")
        chay = "true" in p.stdout.split()
        if "Running" in fmt:
            out = "true\n" if chay else "false\n"
        elif "Health" in fmt:
            out = "healthy\n" if chay else "unhealthy\n"
        elif "Status" in fmt:
            out = "running\n" if chay else "exited\n"
        else:
            out = "[]\n"
        return _ket_qua(list(args), 0, out)
    if op == "exec":
        # docker exec [-i] [-t] <container> cmd...
        j = 2
        co = []
        while j < len(args) and args[j].startswith("-"):
            if args[j] in ("-i", "-t", "-it", "-ti"):
                co.append("-i" if "i" in args[j] else None)
            j += 1
        if j >= len(args):
            return None
        svc = _dich_vu(args[j])
        if svc is None:
            return None
        return _run_goc(kubectl_cmd("exec", *[c for c in co if c], f"deploy/{svc}", "--", *args[j + 1:]), **kw)
    return None


def _run_moi(*args, **kw):
    cmd = args[0] if args else kw.get("args")
    kw2 = {k: v for k, v in kw.items() if k != "args"}
    kq = _chen(cmd, kw2)
    if kq is not None:
        if kw.get("check") and kq.returncode != 0:
            raise subprocess.CalledProcessError(kq.returncode, cmd, kq.stdout, kq.stderr)
        return kq
    return _run_goc(*args, **kw)


def cai_dat():
    if subprocess.run is not _run_moi:
        subprocess.run = _run_moi
