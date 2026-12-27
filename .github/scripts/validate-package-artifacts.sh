#!/usr/bin/env bash

set -euo pipefail

validation_failed_message="Artifact validation failed."

artifact_dir="${1:-}"
expected_stem="${2:-}"

if [[ -z "$artifact_dir" || -z "$expected_stem" ]]; then
    echo "$validation_failed_message"
    echo "Expected arguments: <artifact-dir> <expected-package-stem>."
    echo "Example: bash ./.github/scripts/validate-package-artifacts.sh ./nupkg AioTieba4DotNet.2.0.0"
    exit 1
fi

if [[ ! -d "$artifact_dir" ]]; then
    echo "$validation_failed_message"
    echo "Expected artifact directory: '$artifact_dir'"
    echo "Found: directory does not exist."
    exit 1
fi

shopt -s nullglob nocaseglob dotglob

main_packages=("$artifact_dir"/*.nupkg)
symbol_packages=("$artifact_dir"/*.snupkg)

expected_main="${expected_stem}.nupkg"
expected_symbol="${expected_stem}.snupkg"

print_found_list() {
    local label="$1"
    shift

    if (( $# == 0 )); then
        printf '  %s: (none)\n' "$label"
        return
    fi

    printf '  %s:\n' "$label"
    local item
    for item in "$@"; do
        printf '    - %s\n' "$(basename "$item")"
    done
}

if (( ${#main_packages[@]} != 1 || ${#symbol_packages[@]} != 1 )); then
    echo "$validation_failed_message"
    echo "Expected exactly one main package '$expected_main' and one symbol package '$expected_symbol' in '$artifact_dir'."
    echo "Found counts: main=${#main_packages[@]}, symbols=${#symbol_packages[@]}"
    print_found_list "main packages" "${main_packages[@]}"
    print_found_list "symbol packages" "${symbol_packages[@]}"
    exit 1
fi

actual_main="$(basename "${main_packages[0]}")"
actual_symbol="$(basename "${symbol_packages[0]}")"

if [[ "$actual_main" != "$expected_main" || "$actual_symbol" != "$expected_symbol" ]]; then
    echo "$validation_failed_message"
    echo "Expected main package:   $expected_main"
    echo "Expected symbol package: $expected_symbol"
    echo "Found main package:      $actual_main"
    echo "Found symbol package:    $actual_symbol"
    exit 1
fi

python3 - "${BASH_SOURCE[0]}" "${main_packages[0]}" "${symbol_packages[0]}" "$expected_stem" <<'PY'
import hashlib
import json
import re
import struct
import sys
import xml.etree.ElementTree as ET
import zipfile
import zlib
from collections import Counter
from pathlib import Path

script, main, symbols, stem = sys.argv[1:]
package_id = "AioTieba4DotNet"
targets = ("net10.0", "net11.0")
nuspec = package_id + ".nuspec"
ns = "{http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd}"
lock = Path(script).resolve().parents[2] / package_id / "packages.lock.json"


def fail(asset, reason):
    sys.exit(f"Artifact validation failed. {asset}: {reason}")


def read_package(path, assets):
    # Both deterministic SDK packages contain the same NuGet container metadata.
    required = {nuspec, "_rels/.rels", "[Content_Types].xml",
                "package/services/metadata/core-properties/nuget.psmdcp"} | assets
    location = Path(path).name
    try:
        with zipfile.ZipFile(path) as archive:
            names = Counter(archive.namelist())
            missing = required - names.keys()
            if missing:
                fail(location, "missing " + ", ".join(sorted(missing)))
            extra = names - Counter(required)
            if extra:
                fail(location, "unexpected or duplicate " + ", ".join(sorted(extra)))
            data = {}
            for name in names:
                location = f"{Path(path).name}/{name}"
                data[name] = archive.read(name)
                if not data[name].strip():
                    fail(location, "empty file")
                if name not in assets and name != nuspec:
                    parse_xml(location, data[name])
            return data
    except (OSError, EOFError, RuntimeError, ValueError, zipfile.BadZipFile, zlib.error) as exc:
        fail(location, exc)


def parse_xml(asset, content):
    try:
        return ET.fromstring(content)
    except (ET.ParseError, LookupError, ValueError) as exc:
        fail(asset, f"invalid XML ({exc})")


def packaged_dependencies(tfm, locked):
    # Recheck packagesToPrune when upgrading the SDK or framework dependencies.
    provided_by_net11 = {"Microsoft.Extensions.Logging.Abstractions", "Microsoft.Extensions.Options"}
    result = Counter()
    for name, dep in locked[tfm].items():
        if dep["type"] != "Direct":
            continue
        version = dep["resolved"]
        if tfm == "net11.0" and name in provided_by_net11:
            stable = re.fullmatch(r"11\.0\.([0-9]+)", version)
            if stable and int(stable[1]) <= 32767:
                continue
        result[name, version] += 1
    return result


def check_nuspec(path, content, dependencies):
    asset = f"{Path(path).name}/{nuspec}"
    root = parse_xml(asset, content)
    if root.tag != ns + "package" or len(root.findall(ns + "metadata")) != 1:
        fail(asset, "expected one package metadata element")
    metadata = root.find(ns + "metadata")
    fields = {"id": package_id, "version": stem.removeprefix(package_id + ".")}
    if path == main:
        fields.update(readme="README.md", icon="icon.png")
    elif metadata.find(f"{ns}packageTypes/{ns}packageType[@name='SymbolsPackage']") is None:
        fail(asset, "expected SymbolsPackage")
    for field, expected in fields.items():
        if [item.text for item in metadata.findall(ns + field)] != [expected]:
            fail(asset, f"expected {field} = {expected}")

    groups = metadata.find(ns + "dependencies")
    if (len(metadata.findall(ns + "dependencies")) != 1
            or any(group.tag != ns + "group" for group in groups)
            or Counter(group.get("targetFramework") for group in groups) != Counter(targets)):
        fail(asset, f"expected one dependency group per target {targets}")
    for group in groups:
        tfm = group.get("targetFramework")
        expected = dependencies[tfm]
        actual = Counter((dep.get("id"), dep.get("version")) for dep in group)
        if any(dep.tag != ns + "dependency" for dep in group) or actual != expected:
            fail(asset, f"{tfm} dependencies differ from {lock.name}, "
                        f"missing {list(expected - actual)}, unexpected {list(actual - expected)}")


def debug_records(dll):
    # PE data directory 6 points to IMAGE_DEBUG_DIRECTORY entries by RVA.
    pe, = struct.unpack_from("<I", dll, 0x3C)
    if not dll.startswith(b"MZ") or dll[pe:pe+4] != b"PE\0\0":
        raise ValueError("invalid PE signature")
    sections, optional_size = struct.unpack_from("<H12xH", dll, pe + 6)
    optional = pe + 24
    magic, = struct.unpack_from("<H", dll, optional)
    directories = optional + {0x10B: 96, 0x20B: 112}[magic]
    rva, size = struct.unpack_from("<II", dll, directories + 6 * 8)
    for i in range(sections):
        section = optional + optional_size + i * 40
        address, length, offset = struct.unpack_from("<III", dll, section + 12)
        if address <= rva and rva + size <= address + length:
            start = offset + rva - address
            entries = struct.iter_unpack("<4x4s4xII4xI", dll[start:start+size])
            return {kind: (stamp, dll[pos:pos+n]) for stamp, kind, n, pos in entries}
    raise ValueError("missing PE debug directory")


def check_symbols(base, tfm, dll, pdb):
    # Match the serialized TargetFrameworkAttribute even if a DLL and PDB moved together.
    framework = f".NETCoreApp,Version=v{tfm[3:]}".encode()
    if b"\x01\x00" + bytes([len(framework)]) + framework not in dll:
        fail(base + ".dll", f"expected target {tfm}")
    try:
        records = debug_records(dll)
        stamp, codeview = records[2]
        _, checksum = records[19]
    except (KeyError, ValueError, struct.error) as exc:
        fail(base + ".dll", f"invalid PE debug records ({exc})")
    if not codeview.startswith(b"RSDS") or not codeview.endswith(package_id.encode() + b".pdb\0"):
        fail(base + ".dll", "invalid CodeView record")

    # Roslyn puts #Pdb first. Its 20-byte ID is the CodeView GUID plus the PE stamp.
    try:
        version_size, = struct.unpack_from("<I", pdb, 12)
        offset, size, name = struct.unpack_from("<II5s", pdb, 20 + version_size)
    except struct.error as exc:
        fail(base + ".pdb", f"invalid Portable PDB header ({exc})")
    if not pdb.startswith(b"BSJB") or name != b"#Pdb\0" or size < 20 or offset + size > len(pdb):
        fail(base + ".pdb", "invalid Portable PDB stream")
    if pdb[offset:offset+20] != codeview[4:20] + stamp:
        fail(base + ".pdb", f"ID does not match {base}.dll")
    # Deterministic builds hash the PDB with the ID field set to zero.
    digest = hashlib.sha256(pdb[:offset] + bytes(20) + pdb[offset+20:]).digest()
    if checksum != b"SHA256\0" + digest:
        fail(base + ".pdb", f"checksum does not match {base}.dll")


if not stem.startswith(package_id + ".") or stem == package_id + ".":
    fail(stem, f"expected {package_id}.<version>")
try:
    locked = json.loads(lock.read_text(encoding="utf-8-sig"))["dependencies"]
    direct = {tfm: packaged_dependencies(tfm, locked) for tfm in targets}
except (OSError, ValueError, KeyError, TypeError, AttributeError) as exc:
    fail(lock, exc)
if not all(direct.values()):
    fail(lock, "expected direct dependencies for both targets")

bases = {tfm: f"lib/{tfm}/{package_id}" for tfm in targets}
library = read_package(main, {"README.md", "icon.png"} |
                       {base + ext for base in bases.values() for ext in (".dll", ".xml")})
debug = read_package(symbols, {base + ".pdb" for base in bases.values()})
check_nuspec(main, library[nuspec], direct)
check_nuspec(symbols, debug[nuspec], direct)
if not library["icon.png"].startswith(b"\x89PNG\r\n\x1a\n"):
    fail("icon.png", "invalid PNG signature")
for tfm, base in bases.items():
    doc = parse_xml(base + ".xml", library[base + ".xml"])
    if (doc.tag != "doc" or doc.findtext("assembly/name") != package_id
            or doc.find("members/member[@name]") is None):
        fail(base + ".xml", f"expected XML documentation for {package_id}")
    check_symbols(base, tfm, library[base + ".dll"], debug[base + ".pdb"])
PY

echo "Artifact validation passed."
echo "Validated main package:   $actual_main"
echo "Validated symbol package: $actual_symbol"
