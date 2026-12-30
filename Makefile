# GlieseOS: build the kernel and boot it in a virtual machine, as a phone or as a watch.
#
#   make build              build output-arm64/GlieseOS.iso
#   make run                build, then boot it as a phone in a QEMU window
#   make run-watch          build, then boot it as a watch
#   make shot               build, boot headless and save the screen to out/home.png
#   make skin               draw the shell's skin again, after a change to scripts/make-skin.py
#   make apps               build the apps' packages again, after a change under apps/
#   make clean              remove build outputs
#
# CONFIG=Release builds the release configuration.

CONFIG ?= Debug

.PHONY: build run run-watch shot skin apps clean

build:
	scripts/build.sh $(CONFIG)

run: build
	scripts/run-pinephone.sh

run-watch: build
	scripts/run-watch.sh

shot: build
	python3 -I scripts/vm-drive.py --out out sleep=1 shot=home

skin:
	python3 -I scripts/make-skin.py

apps:
	scripts/build-apps.sh

clean:
	rm -rf output-arm64 out bin obj src/*/bin src/*/obj apps/*/bin apps/*/obj
