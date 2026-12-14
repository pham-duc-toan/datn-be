#!/usr/bin/env bash
# Cap quyen doc cho Prometheus ngoai cum va ghi token (1 nam) ra file — KHONG in token ra man hinh.
#   bash deploy/k8s/scripts/tao-token-prometheus.sh [duong-dan-file]    # mac dinh deploy/k8s/secrets/prometheus.token
# (thu muc secrets/ nam trong .gitignore). Phan 1b gan file nay vao container Prometheus:
#   authorization.credentials_file / tls_config.insecure_skip_verify, API server https://datn-control-plane:6443
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
dich="${1:-$K8S_DIR/secrets/prometheus.token}"
K apply -f "$K8S_WIN/ha-tang/prometheus-rbac.yaml" >/dev/null
mkdir -p "$(dirname "$dich")"
K -n giam-sat create token prometheus --duration=8760h > "$dich"
echo "Da ghi token vao $dich ($(wc -c < "$dich") byte)."
