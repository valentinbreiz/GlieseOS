#!/usr/bin/env bash
# Publishes the apps' packages to the online repository the Store reads: each package of
# packages/ (a folder scripts/build-apps.sh wrote, for an app the phone does not come with)
# zipped to packages/<Name>.pkg, and repository.json, which lists them from their manifests.
# The format is the one of Aura's repository, with two values more for each package: the size
# of its download, and the interfaces of the system it asks for.
#
#   scripts/publish-apps.sh <destination> [base-url]
#
# destination: a directory or an rsync target (user@host:/path), the folder base-url serves.
#              It must exist.
# base-url:    https://aura.valentin.bzh/pegasi by default: where the links of repository.json
#              point.
#
# A package holds what its folder holds, and what must travel with it: the notices of the
# runtime its module carries (packages/NOTICES.txt) and the license files of its sources
# (apps/<Name>/LICENSE*). Its files are stored in the archive as they are, not compressed: the
# phone has nothing to inflate them with, and refuses an archive that needs it.
#
# Only packages/ and repository.json are replaced. A destination whose repository.json links
# to another address is refused: it is another repository's, and its packages would be deleted.
set -euo pipefail

if [ $# -lt 1 ]; then
    echo "usage: $0 <destination> [base-url]" >&2
    exit 1
fi

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PACKAGES="$ROOT/packages"
SOURCES="$ROOT/apps"

destination="${1%/}"
base_url="${2:-https://aura.valentin.bzh/pegasi}"
base_url="${base_url%/}"
build="$(mktemp -d)"
trap 'rm -rf "$build"' EXIT

mkdir -p "$build/packages"

# The archives and the list. An archive depends on its files alone, not on their dates or on
# the order the folder gives them in: a package that did not change is the same file again,
# which rsync then leaves alone.
python3 -I - "$PACKAGES" "$SOURCES" "$base_url" "$build" <<'EOF'
import json, pathlib, re, sys, zipfile
import xml.etree.ElementTree as ET

packages, sources, base_url, build = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]), sys.argv[3], pathlib.Path(sys.argv[4])
notices = packages / "NOTICES.txt"
entries = []

for manifest in sorted(packages.glob("*/package.xml")):
    folder = manifest.parent
    package = ET.parse(manifest).getroot()
    name = package.get("name")

    # The repository finds a package by its name, which is its folder's: letters and digits,
    # as the phone asks of a name.
    if name != folder.name:
        sys.exit(f"{manifest}: the package is named {name!r}, its folder {folder.name!r}.")
    if not re.fullmatch(r"[A-Za-z0-9]{1,64}", name):
        sys.exit(f"{manifest}: {name!r} is not a package's name: letters and digits, 64 at most.")

    files = {path.name: path for path in folder.iterdir() if path.is_file()}
    extras = [notices] if notices.is_file() else []
    extras += sorted((sources / name).glob("LICENSE*"))

    for extra in extras:
        if extra.name in files:
            sys.exit(f"{folder}: {extra.name} is the name of a file the package is given.")
        files[extra.name] = extra

    archive_path = build / "packages" / f"{name}.pkg"
    with zipfile.ZipFile(archive_path, "w") as archive:
        for file in sorted(files):
            info = zipfile.ZipInfo(file, date_time=(1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_STORED
            info.external_attr = 0o644 << 16
            archive.writestr(info, files[file].read_bytes())

    size = archive_path.stat().st_size
    print(f"packages/{name}.pkg: {size} bytes, {' '.join(sorted(files))}")

    # Every value is a string, as in Aura's list.
    entries.append({
        "name": name,
        "display-name": package.get("displayName") or name,
        "description": package.get("description") or "",
        "author": package.get("author") or "",
        "version": package.get("version") or "",
        "link": f"{base_url}/packages/{name}.pkg",
        "size": str(size),
        "uses": " ".join(uses.get("interface") or "" for uses in package.findall("Uses")),
    })

if not entries:
    sys.exit(f"{packages}: no package. scripts/build-apps.sh builds them.")

with open(build / "repository.json", "w", encoding="utf-8") as output:
    json.dump(entries, output, indent=2, ensure_ascii=False)
    output.write("\n")

print(f"repository.json: {len(entries)} packages")
EOF

# What the destination lists now, when it lists anything.
if rsync -a "$destination/repository.json" "$build/published.json" 2> /dev/null; then
    python3 -I - "$build/published.json" "$base_url" "$destination" <<'EOF'
import json, sys

published, base_url, destination = sys.argv[1], sys.argv[2], sys.argv[3]

try:
    with open(published, encoding="utf-8") as file:
        links = [entry["link"] for entry in json.load(file)]
except (ValueError, KeyError, TypeError):
    sys.exit(f"{destination}/repository.json is not a package list: nothing was published.")

for link in links:
    if not link.startswith(f"{base_url}/packages/"):
        sys.exit(f"{destination} holds another repository ({link}): nothing was published.")
EOF
fi

# Readable by the server's web user.
chmod 755 "$build/packages"
chmod 644 "$build/packages/"*.pkg "$build/repository.json"

# The packages first: the list never names one that is not there yet.
rsync -a --delete "$build/packages/" "$destination/packages/"
rsync -a "$build/repository.json" "$destination/repository.json"
echo "Published to $destination ($base_url)"
