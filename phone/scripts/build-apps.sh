#!/usr/bin/env bash
# Builds the apps' packages: each folder of apps/ with a package.xml becomes a folder with its
# manifest, its layout, its code compiled to WebAssembly, and the cartridges it comes with (the
# *.wasm files of its folder, which a Wasm4 of its layout names).
#
# The apps the phone comes with go to src/PegasiOS/Resources/Apps/<Name>/, which the kernel
# embeds: they are the ones src/PegasiOS/Packages/BuiltInPackages.cs names. The others go to
# packages/<Name>/, which scripts/publish-apps.sh publishes to the online repository the Store
# installs them from. Run it after a change under apps/, and commit what it wrote with the
# change: the kernel's own build does not run it, so it needs none of this.
#
#   scripts/build-apps.sh                      the apps of apps/, each where it belongs
#   scripts/build-apps.sh <folder> <output>    the apps of another folder, all into another one
#
# An app's code is C# with .NET's own types, compiled by NetWasm (github.com/zion-sati/netwasm)
# into one module that carries what it uses of them: a core library, a runtime and a garbage
# collector. In two steps:
#   1. dotnet publish: NetWasm writes the C# of the system's interfaces from
#      apps/sdk/wit/pegasi.wit, compiles the app with apps/sdk and links the module.
#   2. src/PegasiOS.WasmValidator: the kernel's engine validates the module, and the app's
#      cartridges. The kernel's build does it again for every module it embeds, and the kernel
#      does not when it loads one: a module that is not valid stops here, not on the phone.
#
# Needs the .NET SDK 10.0.303 or later, which NetWasm asks for (the kernel builds with the
# one global.json names). NetWasm and its tools are NuGet packages, at the version global.json
# pins: 1.2 GB the first time. Its compiler is not open source: read its license
# (LICENSE.txt in the NetWasm.Sdk package) before building an app with it.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SDK="$ROOT/apps/sdk"
VALIDATOR="$ROOT/src/PegasiOS.WasmValidator"
APPS="${1:-$ROOT/apps}"
OUTPUT="${2:-}"

# The apps the phone comes with: the packages of the kernel's image, as the kernel lists them
# ("Apps/About", "Apps/Store"). One list for the two: a package the kernel names is in its
# image.
BUILT_IN_SOURCE="$ROOT/src/PegasiOS/Packages/BuiltInPackages.cs"
BUILT_IN=" $(sed -n 's/.*s_folders = \[\(.*\)\];.*/\1/p' "$BUILT_IN_SOURCE" | tr -d '",' | sed 's|Apps/||g') "
if [ -z "${BUILT_IN// /}" ]; then
    echo "$BUILT_IN_SOURCE: no list of the image's packages (s_folders)." >&2
    exit 1
fi
IMAGE="$ROOT/src/PegasiOS/Resources/Apps"
REPOSITORY="$ROOT/packages"

NETWASM="$(sed -n 's/.*"NetWasm\.Sdk"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$ROOT/global.json")"
notices=""

for manifest in "$APPS"/*/package.xml; do
    source="$(dirname "$manifest")"
    name="$(basename "$source")"
    work="$source/obj/wasm"

    # Where the package goes, and where it must not stay when it changed sides.
    stale=""
    if [ -n "$OUTPUT" ]; then
        target="$OUTPUT/$name"
    elif [[ "$BUILT_IN" == *" $name "* ]]; then
        target="$IMAGE/$name"
        stale="$REPOSITORY/$name"
    else
        target="$REPOSITORY/$name"
        stale="$IMAGE/$name"
    fi
    outputs="${outputs:-}$(dirname "$target")"$'\n'

    rm -rf "$work"
    mkdir -p "$work"

    # 1. The module. PegasiSdk is for an app outside this repository: where the SDK is.
    if ! dotnet publish "$source/$name.csproj" -c Release -o "$work" -p:PegasiSdk="$SDK/" \
        --nologo --verbosity quiet > "$work/build.log" 2>&1; then
        cat "$work/build.log" >&2
        exit 1
    fi

    # The cartridges the app comes with. Its own module takes the name main.wasm.
    cartridges=()
    for cartridge in "$source"/*.wasm; do
        [ -e "$cartridge" ] || continue
        if [ "$(basename "$cartridge")" = "main.wasm" ]; then
            echo "$name: main.wasm is the name of the app's own module, not a cartridge's." >&2
            exit 1
        fi
        cartridges+=("$cartridge")
    done

    # 2. Valid, for the engine that will run them. The validator says so, or why not, and a
    # module that is not valid does not get into the package.
    dotnet run --project "$VALIDATOR" --configuration Release -- "$work/$name.wasm" "${cartridges[@]}"

    # The package is replaced once its module is built and valid: a build that fails leaves
    # the one that was there.
    rm -rf "$target"
    [ -z "$stale" ] || rm -rf "$stale"
    mkdir -p "$target"
    install -m 644 "$work/$name.wasm" "$target/main.wasm"
    cp "$source"/*.xml "$target/"
    for cartridge in "${cartridges[@]}"; do
        install -m 644 "$cartridge" "$target/"
    done
    echo "${target#"$ROOT/"}: main.wasm $(stat -c %s "$target/main.wasm") bytes, $(ls "$target" | tr '\n' ' ')"

    if [ -z "$notices" ]; then
        packages="$(dotnet msbuild "$source/$name.csproj" -p:PegasiSdk="$SDK/" -getProperty:NuGetPackageRoot)"
        notices="${packages%/}/netwasm.runtime.pack/$NETWASM/LICENSE.txt"
    fi
done

# What every module carries of NetWasm's runtime, and of the libraries that runtime is built
# on, comes with notices: they go where the modules go, into the kernel's image and beside the
# packages that are published.
if [ -n "$notices" ]; then
    while IFS= read -r output; do
        [ -n "$output" ] || continue
        install -m 644 "$notices" "$output/NOTICES.txt"
        echo "${output#"$ROOT/"}/NOTICES.txt: the notices of NetWasm's runtime $NETWASM, $(wc -l < "$output/NOTICES.txt") lines"
    done <<< "$(printf '%s' "${outputs:-}" | sort -u)"
fi
