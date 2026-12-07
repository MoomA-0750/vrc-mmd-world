#!/usr/bin/env python3
"""土台のパッケージ（unity/Packages/io.github.mooma-0750.mmd-world）から、配るものを作る。

  build.py check
      版がそろっているかだけを確かめる（package.json の version・MmdWorldVersion.Version・CHANGELOG.md の先頭の版）
  build.py build [--out out/vpm] [--merge 前の index.json] [--zip-url URL]
      次の3つを --out に作る
      - <name>-<version>.zip: VPM のパッケージ（VCC が Packages/<name> に展開する。中身はパッケージのフォルダそのもの）
      - <name>-<version>.unitypackage: VCC を使わない人向け（Import すると Packages/<name> に入る。土台のファイルの一覧つき）
      - index.json: VPM のリポジトリの一覧（listing）。--merge に前の index.json を渡すと、前の版を残して今の版を足す

Unity が無くても作れる（GitHub Actions で動かすため）。入れるのは git で管理しているファイルだけ（手元の生成物を混ぜない）。
公開（GitHub Release・GitHub Pages に置く）はこの道具ではしない。.github/workflows/release-vpm.yml を手で動かす。
"""
import argparse
import gzip
import hashlib
import io
import json
import re
import subprocess
import sys
import tarfile
import zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
PACKAGE_NAME = "io.github.mooma-0750.mmd-world"
PACKAGE_DIR = REPO / "unity" / "Packages" / PACKAGE_NAME
VERSION_CS = PACKAGE_DIR / "Editor" / "MmdWorldVersion.cs"
CHANGELOG = REPO / "CHANGELOG.md"
SOURCE = Path(__file__).resolve().parent / "source.json"

# MmdWorldVersion.ManifestGuid と同じ（版をまたいで同じ GUID にする）
MANIFEST_GUID = "6d6d64776f726c646d616e6966657374"
MANIFEST_NAME = "FrameworkManifest.txt"


def fail(msg):
    print("エラー: " + msg, file=sys.stderr)
    sys.exit(1)


def package_json():
    return json.loads((PACKAGE_DIR / "package.json").read_text(encoding="utf-8"))


def check_versions():
    pkg = package_json()
    if pkg.get("name") != PACKAGE_NAME:
        fail(f"package.json の name が {PACKAGE_NAME} でない: {pkg.get('name')}")
    version = pkg["version"]
    m = re.search(r'public const string Version = "([^"]+)"', VERSION_CS.read_text(encoding="utf-8"))
    if not m:
        fail("MmdWorldVersion.Version が見つからない")
    m2 = re.search(r'public const string PackageName = "([^"]+)"', VERSION_CS.read_text(encoding="utf-8"))
    if not m2 or m2.group(1) != PACKAGE_NAME:
        fail("MmdWorldVersion.PackageName が package.json の name と違う")
    h = re.search(r"^## (.*)$", CHANGELOG.read_text(encoding="utf-8"), re.M)
    h = re.match(r"(\d+\.\d+\.\d+)", h.group(1)) if h else None
    if not h:
        fail("CHANGELOG.md の最初の見出し（## ）が版で始まっていない")
    found = {"package.json": version, "MmdWorldVersion.Version": m.group(1), "CHANGELOG.md の先頭": h.group(1)}
    if len(set(found.values())) != 1:
        fail("版がそろっていない: " + "、".join(f"{k} {v}" for k, v in found.items()))
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        fail(f"版が major.minor.patch の形でない: {version}")
    return version


def check_texts():
    """画面の文言（Localization の ja.json・en.json）が、二つの言語とコードでそろっているかを確かめる。"""
    def load(lang):
        def pairs(items):
            keys = [k for k, _ in items]
            if len(keys) != len(set(keys)):
                fail(f"{lang}.json のキーが重なっている: {sorted(k for k in set(keys) if keys.count(k) > 1)}")
            return dict(items)
        return json.loads((PACKAGE_DIR / "Localization" / f"{lang}.json").read_text(encoding="utf-8"), object_pairs_hook=pairs)
    ja, en = load("ja"), load("en")
    if set(ja) != set(en):
        fail(f"ja.json と en.json のキーが違う: {sorted(set(ja) ^ set(en))}")
    for key in ja:
        if set(re.findall(r"\{(\d+)", ja[key])) != set(re.findall(r"\{(\d+)", en[key])):
            fail(f"{key} の値を入れる場所（{{0}} など）が ja と en で違う")
        if re.search(r"[ぁ-んァ-ヶ一-龠]", en[key]):
            fail(f"en.json の {key} に日本語が残っている")
    code = "\n".join(p.read_text(encoding="utf-8-sig") for p in sorted(PACKAGE_DIR.rglob("*")) if p.name.endswith((".cs", ".cs.txt")))
    # キーはそのまま書く（組み立てて作るのは、複数形の .one/.other・説明の .tooltip・Inspector の field.*・ワールドの T_ の番号だけ）
    prefixes = {k.split(".")[0] for k in ja} - {"field", "world"}
    literals = set(re.findall(r'"((?:%s)\.[A-Za-z0-9_.]+)"' % "|".join(sorted(prefixes)), code))
    world = {"world." + name for name in re.findall(r"public const int T_(\w+) =", code)}
    used = set(world)
    for key in literals:
        if key.endswith((".log", ".json", ".txt", ".asset")):  # ファイル名
            continue
        found = [k for k in (key, key + ".one", key + ".other", key + ".tooltip") if k in ja]
        if not found:
            fail(f"コードのキーが辞書に無い: {key}")
        used.update(found)
    missing = world - set(ja)
    if missing:
        fail(f"ワールドの文言のキーが辞書に無い: {sorted(missing)}")
    unused = sorted(k for k in set(ja) - used if not k.startswith("field."))
    if unused:
        fail(f"使われていないキー: {unused}")
    ids = [int(i) for i in re.findall(r"public const int T_\w+ = (\d+);", code)]
    if sorted(ids) != list(range(len(ids))):
        fail("DanceSystem の T_ の番号が 0 からの連番になっていない")


def tracked_files():
    """パッケージのフォルダの、git で管理しているファイル（パッケージのフォルダからの相対パス）。"""
    out = subprocess.run(["git", "-C", str(REPO), "ls-files", "-z", "--", str(PACKAGE_DIR.relative_to(REPO))],
                         check=True, capture_output=True).stdout.decode("utf-8")
    files = [Path(p).relative_to(PACKAGE_DIR.relative_to(REPO)).as_posix() for p in out.split("\0") if p]
    if not files:
        fail("パッケージのファイルが git に無い")
    return sorted(files)


def is_hidden(rel):
    """Unity がアセットとして扱わないもの（. で始まる・~ で終わる名前を含む）。"""
    return any(part.startswith(".") or part.endswith("~") for part in rel.split("/"))


def guid_of(meta_text):
    m = re.search(r"^guid: ([0-9a-f]{32})", meta_text, re.M)
    return m.group(1) if m else None


def build_zip(files, path):
    # 中身の順と時刻を決めておく（同じ中身なら同じ zip・同じ SHA256 になる）
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        for rel in files:
            info = zipfile.ZipInfo(rel, date_time=(2020, 1, 1, 0, 0, 0))
            info.external_attr = 0o644 << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            z.writestr(info, (PACKAGE_DIR / rel).read_bytes())


def build_unitypackage(files, version, path):
    """Unity の .unitypackage（<guid>/asset・asset.meta・pathname を入れた tar.gz）を作る。Import すると Packages/<name> に入る。"""
    base = f"Packages/{PACKAGE_NAME}"
    entries = {}  # guid -> (pathname, asset bytes or None, meta bytes)
    asset_files = []
    metas = {rel[:-5] for rel in files if rel.endswith(".meta")}
    # フォルダ（.meta だけがあるもの）とファイル
    for rel in sorted(metas):
        if is_hidden(rel):
            continue
        meta = (PACKAGE_DIR / (rel + ".meta")).read_bytes()
        guid = guid_of(meta.decode("utf-8"))
        if not guid:
            fail(f"{rel}.meta に guid が無い")
        is_folder = (PACKAGE_DIR / rel).is_dir()
        if guid in entries:
            fail(f"GUID が重なっている: {rel} と {entries[guid][0]}")
        entries[guid] = (f"{base}/{rel}", None if is_folder else (PACKAGE_DIR / rel).read_bytes(), meta)
        if not is_folder:
            asset_files.append(f"{base}/{rel}")
    # .meta の無いファイルは Unity が取り込むときに GUID を付けてしまい、版ごとに変わるので許さない
    for rel in files:
        if not rel.endswith(".meta") and not is_hidden(rel) and rel not in metas:
            fail(f"{rel} に .meta が無い")
    # この版の土台のファイルの一覧（MmdWorldVersion.WriteManifest と同じ形）。Import した側で前の版から残ったファイルを見分ける
    manifest = "\n".join([f"version {version}"] + sorted(asset_files)) + "\n"
    manifest_meta = ("fileFormatVersion: 2\nguid: %s\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n"
                     "  assetBundleName: \n  assetBundleVariant: \n") % MANIFEST_GUID
    entries[MANIFEST_GUID] = (f"{base}/{MANIFEST_NAME}", manifest.encode("utf-8"), manifest_meta.encode("utf-8"))

    raw = io.BytesIO()
    with tarfile.open(fileobj=raw, mode="w", format=tarfile.GNU_FORMAT) as tar:
        def add(name, data):
            info = tarfile.TarInfo(name)
            info.size = len(data)
            info.mtime = 1577836800
            info.mode = 0o644
            tar.addfile(info, io.BytesIO(data))
        for guid in sorted(entries):
            pathname, asset, meta = entries[guid]
            add(f"{guid}/pathname", pathname.encode("utf-8"))
            add(f"{guid}/asset.meta", meta)
            if asset is not None:
                add(f"{guid}/asset", asset)
    with open(path, "wb") as f, gzip.GzipFile(fileobj=f, mode="wb", mtime=0, filename="") as gz:
        gz.write(raw.getvalue())
    return len(entries)


def build_listing(pkg, zip_url, sha256, merge):
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    listing = {k: source[k] for k in ("name", "id", "url", "author")}
    listing["packages"] = {}
    if merge:
        old = json.loads(Path(merge).read_text(encoding="utf-8"))
        if old.get("id") != listing["id"]:
            fail(f"--merge の一覧の id が違う: {old.get('id')}")
        listing["packages"] = old.get("packages", {})
    versions = listing["packages"].setdefault(PACKAGE_NAME, {"versions": {}})["versions"]
    if pkg["version"] in versions and versions[pkg["version"]].get("zipSHA256") != sha256:
        fail(f"版 {pkg['version']} は前の一覧に別の中身で載っている（同じ版で中身を変えない。版を上げる）")
    entry = dict(pkg)
    entry["url"] = zip_url
    entry["zipSHA256"] = sha256
    versions[pkg["version"]] = entry
    return listing


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("check")
    b = sub.add_parser("build")
    b.add_argument("--out", default=str(REPO / "out" / "vpm"))
    b.add_argument("--merge", help="前の index.json（前の版を一覧に残す）")
    b.add_argument("--zip-url", help="zip を置く URL（省くと source.json の zipUrl から作る）")
    b.add_argument("--allow-dirty", action="store_true", help="パッケージに commit していない変更があっても作る（試しだけ。配るものには使わない）")
    a = ap.parse_args()

    version = check_versions()
    check_texts()
    if a.cmd == "check":
        print(f"版はそろっている: {version}")
        return
    # 中身は作業ツリーから読むので、commit していない変更（U# がプログラムのアセットを書き換えたものなど）が混ざると、
    # 同じ commit から作っても CI と中身が違ってしまう
    dirty = subprocess.run(["git", "-C", str(REPO), "status", "--porcelain", "--", str(PACKAGE_DIR.relative_to(REPO))],
                           check=True, capture_output=True, text=True).stdout.strip()
    if dirty and not a.allow_dirty:
        fail("パッケージに commit していない変更がある（--allow-dirty で試しには作れる）:\n" + dirty)
    pkg = package_json()
    files = tracked_files()
    for rel in files:
        if not (PACKAGE_DIR / rel).exists():
            fail(f"git にあるのに作業ツリーに無い: {rel}")
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    stem = f"{PACKAGE_NAME}-{version}"
    zip_path = out / f"{stem}.zip"
    build_zip(files, zip_path)
    sha256 = hashlib.sha256(zip_path.read_bytes()).hexdigest()
    up_path = out / f"{stem}.unitypackage"
    n = build_unitypackage(files, version, up_path)
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    zip_url = a.zip_url or source["zipUrl"].format(version=version, name=PACKAGE_NAME)
    listing = build_listing(pkg, zip_url, sha256, a.merge)
    (out / "index.json").write_text(json.dumps(listing, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{zip_path}（{len(files)} ファイル、SHA256 {sha256}）")
    print(f"{up_path}（{n} 個）")
    print(f"{out / 'index.json'}（{PACKAGE_NAME} の版: {', '.join(listing['packages'][PACKAGE_NAME]['versions'])}）")


if __name__ == "__main__":
    main()
