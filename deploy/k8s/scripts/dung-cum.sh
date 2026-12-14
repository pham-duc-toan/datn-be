#!/usr/bin/env bash
# Dung cum kind "datn" (1 control-plane + 2 worker), noi nut vao mang compose, cai metrics-server + ingress-nginx.
# Chay lai nhieu lan an toan (da co thi bo qua). Khong dung vao container cua compose.
#   bash deploy/k8s/scripts/dung-cum.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

if ! docker network inspect "$MANG_COMPOSE" >/dev/null 2>&1; then
  echo "Chua co mang $MANG_COMPOSE — chay kho du lieu truoc:" >&2
  echo "  docker compose -f docker-compose.demo.yml up -d" >&2
  exit 1
fi

thong_bao "1/4 Cum kind"
if kind get clusters 2>/dev/null | grep -qx "$CUM"; then
  echo "Cum $CUM da co — bo qua."
else
  kind create cluster --config "$K8S_WIN/kind/kind-config.yaml"
fi

thong_bao "2/4 Noi nut kind vao mang compose ($MANG_COMPOSE)"
bash "$K8S_DIR/scripts/ket-noi-mang.sh"

thong_bao "3/4 metrics-server (cho HPA va kubectl top)"
H repo add metrics-server https://kubernetes-sigs.github.io/metrics-server/ >/dev/null 2>&1 || true
H repo add ingress-nginx https://kubernetes.github.io/ingress-nginx >/dev/null 2>&1 || true
H repo update >/dev/null
# kind dung chung chi kubelet tu ky -> bo kiem tra TLS cua kubelet (chi cho demo cuc bo).
H upgrade --install metrics-server metrics-server/metrics-server -n kube-system \
  --set 'args={--kubelet-insecure-tls}' --wait --timeout 5m

thong_bao "4/4 ingress-nginx"
H upgrade --install ingress-nginx ingress-nginx/ingress-nginx -n ingress-nginx --create-namespace \
  -f "$K8S_WIN/ha-tang/ingress-nginx-values.yaml" --wait --timeout 5m

K get namespace "$NAMESPACE" >/dev/null 2>&1 || K create namespace "$NAMESPACE"
echo
echo "Xong. Tiep theo: tao-secret.sh -> nap-image.sh -> tam-dung-compose.sh -> cai-dich-vu.sh (xem deploy/k8s/README.md)."
