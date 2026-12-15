#!/usr/bin/env bash
# Bat bo giam sat (Prometheus, Grafana, Alertmanager, Tempo, OTel Collector, exporter). Chay lai an toan.
#   bash deploy/giam-sat/bat.sh [--khong-cum]      # --khong-cum: khong dong vao cum kind (kube-state-metrics, Filebeat, token)
# Dieu kien: stack demo (docker-compose.demo.yml) dang chay — bo giam sat noi vao mang cua no (datn-demo_default).
# Mat khau / token sinh vao deploy/giam-sat/secrets (nam trong .gitignore, KHONG commit, khong in ra man hinh).
set -euo pipefail
export MSYS_NO_PATHCONV=1
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
S=deploy/giam-sat/secrets
MANG=datn-demo_default
mkdir -p "$S" deploy/k8s/secrets

if ! docker network inspect "$MANG" >/dev/null 2>&1; then
  echo "Chua co mang $MANG — chay stack demo truoc: docker compose -f docker-compose.demo.yml up -d" >&2
  exit 1
fi

sinh_mat_khau() { openssl rand -hex 16 | tr -d "\r\n"; }

# ---- 1. Mat khau admin cua Grafana (dang nhap an danh chi xem; sua bang dieu khien can admin) ----
if [ ! -s "$S/grafana.env" ]; then
  printf 'GF_SECURITY_ADMIN_PASSWORD=%s\n' "$(sinh_mat_khau)" > "$S/grafana.env"
  echo "Da sinh mat khau admin Grafana → $S/grafana.env"
fi

# ---- 2. Role chi doc giam_sat (nhom pg_monitor) tren 12 DB + cau hinh postgres-exporter ----
if [ ! -s "$S/postgres.pw" ]; then sinh_mat_khau | tr -d '\n' > "$S/postgres.pw"; fi
PW="$(cat "$S/postgres.pw")"
for ten in identity project ledger payment link gate quality ml reco admin notification assistant; do
  c="datn-demo-db-$ten"
  if ! docker ps --format '{{.Names}}' | grep -qx "$c"; then echo "  (bo qua $c: khong chay)"; continue; fi
  # pg_monitor: doc pg_stat_* / pg_settings, KHONG doc du lieu bang. Mat khau di qua stdin, khong nam tren dong lenh.
  docker exec -i "$c" psql -q -v ON_ERROR_STOP=1 -U "${ten}_user" -d "${ten}_db" >/dev/null <<SQL
DO \$\$ BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'giam_sat') THEN CREATE ROLE giam_sat LOGIN; END IF;
END \$\$;
ALTER ROLE giam_sat WITH LOGIN PASSWORD '$PW';
GRANT pg_monitor TO giam_sat;
SQL
done
cat > "$S/postgres_exporter.yml" <<YML
auth_modules:
  giam_sat:
    type: userpass
    userpass:
      username: giam_sat
      password: $PW
    options:
      sslmode: disable
YML

# ---- 3. Token Prometheus doc so lieu MinIO (mc admin prometheus generate; tu thong tin root trong chinh container MinIO) ----
if [ ! -s "$S/minio.token" ] && docker ps --format '{{.Names}}' | grep -qx datn-demo-minio; then
  docker exec datn-demo-minio sh -c 'mc alias set gs http://localhost:9000 "$MINIO_ROOT_USER" "$MINIO_ROOT_PASSWORD" >/dev/null 2>&1 && mc admin prometheus generate gs cluster' \
    | sed -n 's/^ *bearer_token: *//p' | tr -d '\r\n' > "$S/minio.token" || true
  [ -s "$S/minio.token" ] || echo "  (khong sinh duoc token MinIO — job minio se DOWN)"
fi
[ -e "$S/minio.token" ] || : > "$S/minio.token"

# ---- 4. Phan trong cum kind (token, kube-state-metrics, Filebeat) ----
if [ "${1:-}" != "--khong-cum" ]; then
  bash deploy/giam-sat/cai-vao-cum.sh || echo "  (phan trong cum loi — bo giam sat van chay, cac job cum se DOWN)"
fi
[ -e deploy/k8s/secrets/prometheus.token ] || : > deploy/k8s/secrets/prometheus.token

# ---- 5. Bo giam sat ----
docker compose -f docker-compose.giam-sat.yml up -d

# GF_SECURITY_ADMIN_PASSWORD chi duoc Grafana doc o LAN KHOI TAO DAU (volume grafana-data trong); sau do mat khau nam trong DB cua
# Grafana va co the lech voi $S/grafana.env (vd file sinh lai, volume tu lan chay truoc) → dang nhap admin bi 401. Dong bo lai moi lan bat.
for i in $(seq 1 30); do
  if docker exec datn-gs-grafana wget -q --spider http://127.0.0.1:3000/api/health 2>/dev/null; then break; fi
  sleep 2
done
docker exec datn-gs-grafana grafana cli admin reset-admin-password "$(sed -n 's/^GF_SECURITY_ADMIN_PASSWORD=//p' "$S/grafana.env" | tr -d '\r\n')" >/dev/null 2>&1 \
  || echo "Canh bao: khong dong bo duoc mat khau admin Grafana (xem $S/grafana.env)" >&2
echo
echo "Prometheus   http://127.0.0.1:19090"
echo "Grafana      http://127.0.0.1:13000   (xem an danh; sua: admin, mat khau trong $S/grafana.env)"
echo "Alertmanager http://127.0.0.1:19093   (email canh bao vao Mailpit http://127.0.0.1:18025)"
echo "OTLP         127.0.0.1:14317 (gRPC) / 14318 (HTTP);  trong mang compose: otel-collector:4317 / :4318"
