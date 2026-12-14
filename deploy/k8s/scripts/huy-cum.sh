#!/usr/bin/env bash
# Huy cum kind "datn". KHONG dung vao container / volume cua compose (kho du lieu giu nguyen).
# Nut kind tu roi khoi mang compose khi bi xoa.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
kind delete cluster --name "$CUM"
