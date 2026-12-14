#!/usr/bin/env bash
# Dung chung cho cac script trong deploy/k8s/scripts (source file nay, khong chay truc tiep).
# Chay duoc trong Git Bash tren Windows: tu them kind / helm (cai bang winget) vao PATH neu bash chua thay.

set -euo pipefail
# Git Bash doi "/k/signing-key.pem" thanh duong dan Windows trong doi so docker — tat; thay vao do duong dan file
# truyen cho kind / helm / kubectl (chuong trinh Windows) di qua WP().
export MSYS_NO_PATHCONV=1
WP() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else echo "$1"; fi; }

K8S_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
K8S_WIN="$(WP "$K8S_DIR")"
REPO_DIR="$(cd "$K8S_DIR/../.." && pwd)"

CUM="datn"                                   # ten cum kind
NGU_CANH="kind-${CUM}"                       # context kubectl / helm
NAMESPACE="datn"
MANG_COMPOSE="datn-demo_default"             # mang docker cua docker-compose.demo.yml (project datn-demo)
COMPOSE_FILE="$(WP "$REPO_DIR")/docker-compose.demo.yml"
NODES=("${CUM}-control-plane" "${CUM}-worker" "${CUM}-worker2")
WORKERS=("${CUM}-worker" "${CUM}-worker2")
DICH_VU=(admin identity notification project ledger payment link gate reco quality ml media gateway)

them_vao_path() {
  local ten="$1" mau="$2" tim
  if command -v "$ten" >/dev/null 2>&1; then return 0; fi
  local goc="${LOCALAPPDATA:-}"
  if [ -n "$goc" ] && command -v cygpath >/dev/null 2>&1; then goc="$(cygpath -u "$goc")"; fi
  for tim in "$goc"/Microsoft/WinGet/Links "$goc"/Microsoft/WinGet/Packages/$mau; do
    if [ -e "$tim/$ten.exe" ]; then PATH="$PATH:$tim"; export PATH; return 0; fi
  done
  echo "Khong thay '$ten' trong PATH. Cai: winget install $3" >&2
  return 1
}
them_vao_path kind "Kubernetes.kind_*" Kubernetes.kind
them_vao_path helm "Helm.Helm_*/windows-amd64" Helm.Helm
them_vao_path kubectl "" Docker.DockerDesktop

K() { kubectl --context "$NGU_CANH" "$@"; }
H() { helm --kube-context "$NGU_CANH" "$@"; }
thong_bao() { printf '\n== %s\n' "$*"; }

# curl.exe cua Windows khong ghi duoc vao /dev/null (ma thoat 23) — dung NUL.
case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) NULO=NUL ;; *) NULO=/dev/null ;; esac
