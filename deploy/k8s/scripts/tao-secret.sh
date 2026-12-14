#!/usr/bin/env bash
# Tao hai Secret trong namespace datn — KHONG in gia tri ra man hinh, KHONG ghi file nao vao repo:
#   datn-secrets  : toan bo .env (mat khau DB / RabbitMQ / MinIO / khoa noi bo...). .env sinh bang
#                   `python deploy/tao_env.py`, nam trong .gitignore.
#   identity-keys : khoa RSA ky JWT, lay tu volume identity-keys CUA COMPOSE (de token dang luu hanh con hieu luc
#                   va stack compose quay lai van dung cung khoa).
# Chay lai khi .env doi; sau do `kubectl rollout restart deploy -n datn` de pod nhan gia tri moi.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

ENV_FILE="$REPO_DIR/.env"
[ -f "$ENV_FILE" ] || { echo "Chua co .env — chay: python deploy/tao_env.py" >&2; exit 1; }

# Moi bien $(TEN) trong values/*.yaml phai co trong .env (chi kiem TEN, khong doc gia tri).
thieu=0
for ten in $(grep -hv '^[[:space:]]*#' "$K8S_DIR"/values/*.yaml | grep -o '\$([A-Z0-9_]*)' | tr -d '$()' | sort -u); do
  if ! grep -q "^${ten}=." "$ENV_FILE"; then echo "Thieu bien $ten trong .env" >&2; thieu=1; fi
done
[ "$thieu" = 0 ] || { echo "Chay lai: python deploy/tao_env.py (bo sung bien con thieu)" >&2; exit 1; }

K get namespace "$NAMESPACE" >/dev/null 2>&1 || K create namespace "$NAMESPACE" >/dev/null

K -n "$NAMESPACE" create secret generic datn-secrets --from-env-file="$(WP "$ENV_FILE")" --dry-run=client -o yaml \
  | K -n "$NAMESPACE" apply -f - >/dev/null
echo "datn-secrets: da ap dung ($(grep -c '^[A-Z]' "$ENV_FILE") bien)."

KHOA_TAM="$(mktemp)"
trap 'rm -f "$KHOA_TAM"' EXIT
if ! docker run --rm -v datn-demo_identity-keys:/k:ro alpine cat /k/signing-key.pem > "$KHOA_TAM" 2>/dev/null || [ ! -s "$KHOA_TAM" ]; then
  echo "Volume datn-demo_identity-keys chua co signing-key.pem — chay identity bang compose it nhat mot lan:" >&2
  echo "  docker compose -f docker-compose.demo.yml up -d identity" >&2
  exit 1
fi
K -n "$NAMESPACE" create secret generic identity-keys --from-file=signing-key.pem="$(WP "$KHOA_TAM")" --dry-run=client -o yaml \
  | K -n "$NAMESPACE" apply -f - >/dev/null
echo "identity-keys: da ap dung."
