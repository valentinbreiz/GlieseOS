#!/usr/bin/env bash
# Boots the image as a watch, in a QEMU window: a screen of 800x600, in whose middle the kernel
# shows the watch's round panel. The mouse stands in for the finger. scripts/build.sh makes the
# image, and scripts/run-pinephone.sh boots the same one as a phone.
#
#   scripts/run-watch.sh [--offline]
#
# QEMU is the Cosmos tools' (cosmos install). highmem=off: Cosmos cannot map the PCI window
# QEMU has without it, and then finds no device.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ISO="$ROOT/output-arm64/GlieseOS.iso"
TOOLS="$HOME/.cosmos/tools/qemu"
QEMU="$TOOLS/qemu-system-aarch64.real"

NETWORK=(-netdev user,id=n0 -device virtio-net-device,netdev=n0)
case "${1:-}" in
    "") ;;
    --offline) NETWORK=(-net none) ;;
    *) echo "usage: $0 [--offline]" >&2; exit 1 ;;
esac

[ -f "$ISO" ] || { echo "error: no $ISO: run make build" >&2; exit 1; }
[ -x "$QEMU" ] || { echo "error: no QEMU at $QEMU: run cosmos install" >&2; exit 1; }

LD_LIBRARY_PATH="$TOOLS/lib" exec "$QEMU" -L "$TOOLS/share/qemu" \
    -M virt,highmem=off -cpu cortex-a72 -m 1G -bios "$TOOLS/share/qemu/edk2-aarch64-code.fd" \
    -drive "if=none,id=cd,format=raw,readonly=on,file=$ISO" \
    -device virtio-scsi-pci -device scsi-cd,drive=cd,bootindex=0 \
    -device virtio-keyboard-device -device virtio-mouse-device -device ramfb \
    "${NETWORK[@]}" -serial stdio -display sdl
