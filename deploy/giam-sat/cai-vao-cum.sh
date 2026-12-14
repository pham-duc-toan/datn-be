#!/usr/bin/env bash
# Cai phan giam sat VAO cum kind (neu cum dang chay): quyen doc + token cho Prometheus, kube-state-metrics, Filebeat DaemonSet.
# Chay lai an toan (kubectl apply). Khong dung toi 13 service ung dung va khong cai app vao cum.
#   bash deploy/giam-sat/cai-vao-cum.sh            # cai
#   bash deploy/giam-sat/cai-vao-cum.sh --go       # go kube-state-metrics + Filebeat (giu RBAC / token)
source "$(dirname "${BASH_SOURCE[0]}")/../k8s/scripts/lib.sh"

KSM="$K8S_WIN/ha-tang/kube-state-metrics.yaml"
FB="$K8S_WIN/ha-tang/filebeat-cum.yaml"

if ! docker ps --format '{{.Names}}' | grep -qx "${CUM}-control-plane"; then
  echo "Cum kind '${CUM}' khong chay — bo qua phan trong cum."
  exit 0
fi

if [ "${1:-}" = "--go" ]; then
  K delete -f "$FB" --ignore-not-found >/dev/null
  K -n giam-sat delete configmap filebeat-ilm --ignore-not-found >/dev/null
  K delete -f "$KSM" --ignore-not-found >/dev/null
  echo "Da go kube-state-metrics + Filebeat khoi cum."
  exit 0
fi

thong_bao "Quyen doc + token cho Prometheus"
bash "$K8S_DIR/scripts/tao-token-prometheus.sh"

thong_bao "kube-state-metrics"
K apply -f "$KSM"

thong_bao "Filebeat DaemonSet (log pod namespace $NAMESPACE → Elasticsearch cua compose)"
K -n giam-sat create configmap filebeat-ilm --from-file=ilm-policy.json="$(WP "$REPO_DIR")/deploy/elk/ilm-policy.json" --dry-run=client -o yaml | K apply -f - >/dev/null
K apply -f "$FB"

K -n giam-sat rollout status deploy/kube-state-metrics --timeout=180s
K -n giam-sat rollout status ds/filebeat --timeout=240s
