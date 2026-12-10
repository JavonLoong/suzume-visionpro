import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import zipfile
from collections import Counter
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[1]
WORK = REPOSITORY / "work"
ARCHIVE = REPOSITORY / "archive"
REMOTE = "JavonLoong/suzume-visionpro"
TAG = "pico-12.12-archive-2026-12-10"
SKIP_NAMES = {".git", "library", "temp", "obj", "node_modules", ".venv", "venv", "__pycache__", ".pytest_cache", ".mypy_cache", ".gradle", "gradle-home", "gradle-cache", "gradle-caches", "构建缓存", "打包缓存", "python-deps", "site-packages"}
SECRET_NAMES = {".env", ".env.local", ".env.production", "hosts.yml", "credentials.json", "id_rsa", "id_ed25519", ".npmrc", ".pypirc"}
SECRET_EXTENSIONS = {".keystore", ".jks", ".p12", ".pfx"}
TEXT_EXTENSIONS = {".py", ".cs", ".java", ".js", ".ts", ".json", ".jsonl", ".md", ".txt", ".log", ".yaml", ".yml", ".xml", ".properties", ".gradle", ".ps1", ".sh", ".bat", ".cmd", ".html", ".pem", ".key", ".asset"}
SECRET_PATTERN = re.compile(rb"(?:gh[pousr]_[A-Za-z0-9_]{30,}|github_pat_[A-Za-z0-9_]{40,}|AKIA[0-9A-Z]{16}|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|sk-(?:proj-)?[A-Za-z0-9_-]{40,})")


def emit(data):
    print(json.dumps(data, ensure_ascii=False), flush=True)


def digest_file(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(4 * 1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def save_json(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def excluded_name(path):
    return path.name.lower() in SECRET_NAMES or path.suffix.lower() in SECRET_EXTENSIONS


def inventory():
    WORK.mkdir(parents=True, exist_ok=True)
    ARCHIVE.mkdir(parents=True, exist_ok=True)
    source_roots = [("Unity工程12.12", Path("D:/suzume-picounity-1212")), ("交付资料12.12", Path("D:/Codex输出/铃芽之旅/12.12"))]
    records = []
    objects = {}
    excluded = []
    counts = Counter()
    last_report = time.monotonic()
    for root_name, root_path in source_roots:
        if "gradle" in root_path.name.lower():
            excluded.append({"root": root_name, "path": ".", "reason": "Gradle build cache root"})
            continue
        for current, directories, filenames in os.walk(root_path):
            current_path = Path(current)
            kept_directories = []
            for name in sorted(directories):
                child = current_path / name
                relative = child.relative_to(root_path).as_posix()
                reason = None
                if name.lower() in SKIP_NAMES:
                    reason = "rebuildable cache or installed dependency"
                elif name == "清华沙盘模型" or "PICO应用安装" in child.parts:
                    reason = "unrelated project or third-party application installer"
                elif child.is_symlink() or getattr(child.lstat(), "st_file_attributes", 0) & 1024:
                    reason = "link or junction; target not followed"
                if reason:
                    excluded.append({"root": root_name, "path": relative, "reason": reason})
                else:
                    kept_directories.append(name)
            directories[:] = kept_directories
            for name in sorted(filenames):
                source = current_path / name
                relative = source.relative_to(root_path).as_posix()
                if excluded_name(source) or source.is_symlink():
                    excluded.append({"root": root_name, "path": relative, "reason": "credential/signing material or symbolic link"})
                    continue
                before = source.stat()
                if source.suffix.lower() in TEXT_EXTENSIONS and before.st_size <= 16 * 1024 * 1024:
                    if SECRET_PATTERN.search(source.read_bytes()):
                        excluded.append({"root": root_name, "path": relative, "reason": "credential pattern detected; content not uploaded"})
                        continue
                digest = digest_file(source)
                after = source.stat()
                if (before.st_size, before.st_mtime_ns) != (after.st_size, after.st_mtime_ns):
                    raise RuntimeError(f"File changed during capture: {source}")
                record = {"root": root_name, "path": relative, "size": before.st_size, "sha256": digest, "mtime_ns": before.st_mtime_ns}
                records.append(record)
                counts[root_name] += 1
                objects.setdefault(digest, {"source": str(source), "size": before.st_size, "mtime_ns": before.st_mtime_ns})
                copy_target = None
                if root_name == "Unity工程12.12" and relative.split("/")[0] in {"Assets", "Packages", "ProjectSettings", "Native~"}:
                    copy_target = REPOSITORY / "unity" / relative
                elif root_name == "交付资料12.12" and source.suffix.lower() not in {".apk", ".idsig"}:
                    copy_target = REPOSITORY / "reports/12.12" / relative
                elif root_name == "Unity工程12.12" and relative.startswith("Logs/"):
                    copy_target = REPOSITORY / "reports/current-project" / relative
                if copy_target:
                    copy_target.parent.mkdir(parents=True, exist_ok=True)
                    if not copy_target.exists() or digest_file(copy_target) != digest:
                        shutil.copy2(source, copy_target)
                    if digest_file(copy_target) != digest:
                        raise RuntimeError(f"Snapshot copy mismatch: {source}")
                    objects[digest]["source"] = str(copy_target)
                if time.monotonic() - last_report > 12:
                    emit({"phase": "inventory", "files": len(records), "unique": len(objects), "root": root_name})
                    last_report = time.monotonic()
    partitions = []
    partition = []
    partition_bytes = 0
    for digest, info in sorted(objects.items()):
        if info["size"] > 1850 * 1024 * 1024:
            raise RuntimeError("Content object exceeds release part budget: " + info["source"])
        if partition and partition_bytes + info["size"] > 448 * 1024 * 1024:
            partitions.append(partition)
            partition = []
            partition_bytes = 0
        partition.append(digest)
        partition_bytes += info["size"]
    if partition:
        partitions.append(partition)
    for index, partition in enumerate(partitions, start=1):
        asset = f"suzume-archive-{index:03d}.zip"
        for digest in partition:
            objects[digest]["asset"] = asset
    with (ARCHIVE / "files.jsonl").open("w", encoding="utf-8", newline="\n") as output:
        for record in records:
            record["asset"] = objects[record["sha256"]]["asset"]
            output.write(json.dumps(record, ensure_ascii=False, separators=(",", ":")) + "\n")
    with (ARCHIVE / "exclusions.jsonl").open("w", encoding="utf-8", newline="\n") as output:
        for record in excluded:
            output.write(json.dumps(record, ensure_ascii=False, separators=(",", ":")) + "\n")
    summary = {"date": "2026-12-10", "timezone": "Asia/Taipei", "files": len(records), "original_bytes": sum(record["size"] for record in records), "unique_objects": len(objects), "unique_bytes": sum(info["size"] for info in objects.values()), "parts": len(partitions), "roots": dict(counts), "excluded_entries": len(excluded), "scope": "Only the active PICO 12.12 Unity project and its matching 12.12 deliverables; prior projects and other video/print/training archives are not part of this stopped task."}
    save_json(ARCHIVE / "summary.json", summary)
    save_json(WORK / "capture.json", {"objects": objects, "partitions": partitions})
    save_json(ARCHIVE / "roots.json", [{"root": name, "original": str(path)} for name, path in source_roots])
    emit({"phase": "inventory_complete", **summary})


def gh(arguments, timeout=1800):
    attempts = 4 if arguments[0] == "api" else 1
    for attempt in range(attempts):
        result = subprocess.run(["gh", *arguments], text=True, encoding="utf-8", stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=timeout, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        if result.returncode == 0:
            return result.stdout
        if attempt + 1 < attempts:
            emit({"phase": "retry_read", "attempt": attempt + 1})
            time.sleep(2 * (attempt + 1))
    raise RuntimeError(result.stderr[-3000:])


def remote_assets():
    release_id = getattr(remote_assets, "release_id", None)
    page_number = 1
    while release_id is None:
        releases = json.loads(gh(["api", f"repos/{REMOTE}/releases?per_page=1&page={page_number}"]))
        if not releases:
            raise RuntimeError("Release not found: " + TAG)
        if releases[0]["tag_name"] == TAG:
            release_id = releases[0]["id"]
            remote_assets.release_id = release_id
        page_number += 1
    pages = json.loads(gh(["api", "--paginate", "--slurp", f"repos/{REMOTE}/releases/{release_id}/assets?per_page=100"]))
    assets = [asset for page in pages for asset in page]
    return {asset["name"]: asset for asset in assets}


def pack_and_upload():
    capture = json.loads((WORK / "capture.json").read_text(encoding="utf-8"))
    catalog_path = ARCHIVE / "catalog.json"
    catalog = json.loads(catalog_path.read_text(encoding="utf-8")) if catalog_path.exists() else {"repository": REMOTE, "tag": TAG, "assets": []}
    completed = {entry["name"]: entry for entry in catalog["assets"]}
    online = remote_assets()
    for index, partition in enumerate(capture["partitions"], start=1):
        name = f"suzume-archive-{index:03d}.zip"
        if name in completed:
            actual = online.get(name)
            expected = completed[name]
            if actual and actual["size"] == expected["size"] and actual.get("digest") == "sha256:" + expected["sha256"]:
                continue
            raise RuntimeError("Previously uploaded asset no longer matches: " + name)
        package = WORK / name
        emit({"phase": "packing", "part": index, "total": len(capture["partitions"]), "objects": len(partition)})
        with zipfile.ZipFile(package, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=1, allowZip64=True) as bundle:
            for digest in partition:
                info = capture["objects"][digest]
                source = Path(info["source"])
                actual = hashlib.sha256()
                length = 0
                with source.open("rb") as incoming, bundle.open("objects/" + digest, "w", force_zip64=True) as outgoing:
                    for block in iter(lambda: incoming.read(4 * 1024 * 1024), b""):
                        actual.update(block)
                        length += len(block)
                        outgoing.write(block)
                if actual.hexdigest() != digest or length != info["size"]:
                    raise RuntimeError("Source changed after inventory: " + str(source))
        with zipfile.ZipFile(package) as bundle:
            bad_entry = bundle.testzip()
            if bad_entry:
                raise RuntimeError("Archive CRC verification failed: " + bad_entry)
        expected = {"name": name, "size": package.stat().st_size, "sha256": digest_file(package), "objects": len(partition)}
        emit({"phase": "uploading", "part": index, "size": expected["size"]})
        for attempt in range(1, 4):
            online = remote_assets()
            actual = online.get(name)
            if actual:
                break
            try:
                gh(["release", "upload", TAG, str(package), "--repo", REMOTE])
            except (RuntimeError, subprocess.TimeoutExpired) as error:
                emit({"phase": "upload_retry_check", "part": index, "attempt": attempt, "error": str(error)[:200]})
            online = remote_assets()
            actual = online.get(name)
            if actual:
                break
        if not actual or actual["state"] != "uploaded" or actual["size"] != expected["size"] or actual.get("digest") != "sha256:" + expected["sha256"]:
            raise RuntimeError("GitHub asset digest verification failed: " + name)
        expected["url"] = actual["browser_download_url"]
        expected["asset_id"] = actual["id"]
        expected["remote_sha256_verified"] = True
        catalog["assets"].append(expected)
        save_json(catalog_path, catalog)
        emit({"phase": "verified", "part": index, "total": len(capture["partitions"]), "size": expected["size"]})
        if package.resolve().parent != WORK.resolve():
            raise RuntimeError("Refusing to remove an unexpected staging path")
        package.unlink()
    catalog["complete"] = len(catalog["assets"]) == len(capture["partitions"])
    save_json(catalog_path, catalog)
    emit({"phase": "upload_complete", "parts": len(catalog["assets"]), "bytes": sum(asset["size"] for asset in catalog["assets"])})


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    arguments = argparse.ArgumentParser()
    arguments.add_argument("phase", choices=["inventory", "upload"])
    phase = arguments.parse_args().phase
    if phase == "inventory":
        inventory()
    else:
        pack_and_upload()
