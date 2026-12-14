#!/usr/bin/env bash
# Tat bo giam sat. Khong dung toi stack demo / cum kind (tru khi --go-cum).
#   bash deploy/giam-sat/tat.sh                  # dung + go container, GIU du lieu Prometheus / Grafana / Tempo
#   bash deploy/giam-sat/tat.sh --xoa-du-lieu    # xoa luon volume cua bo giam sat (khong phai volume cua stack demo)
#   bash deploy/giam-sat/tat.sh --go-cum         # go them kube-state-metrics + Filebeat khoi cum kind
set -euo pipefail
export MSYS_NO_PATHCONV=1
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
xoa=""
for a in "$@"; do
  case "$a" in
    --xoa-du-lieu) xoa="-v" ;;
    --go-cum) bash deploy/giam-sat/cai-vao-cum.sh --go ;;
  esac
done
docker compose -f docker-compose.giam-sat.yml down $xoa
echo "Da tat bo giam sat."
