#!/usr/bin/env bash
# DUNG (khong xoa) 13 container ung dung cua compose de khong co hai bo consumer cung doc mot hang doi khi app chay
# trong cum. Giu nguyen kho du lieu. KHONG down, KHONG xoa volume.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
docker compose -f "$COMPOSE_FILE" stop "${DICH_VU[@]}"
