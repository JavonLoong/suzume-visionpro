import argparse
import hashlib
import json
import shutil
import tempfile
import zipfile
from collections import defaultdict
from pathlib import Path


def file_digest(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(4 * 1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def main():
    parser = argparse.ArgumentParser(description="核验并恢复铃芽之旅资料归档")
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--destination", type=Path, required=True)
    parser.add_argument("--root", action="append", default=[])
    arguments = parser.parse_args()
    repository = Path(__file__).resolve().parents[1]
    catalog = json.loads((repository / "archive/catalog.json").read_text(encoding="utf-8"))
    destination = arguments.destination.resolve()
    grouped = defaultdict(lambda: defaultdict(list))
    with (repository / "archive/files.jsonl").open(encoding="utf-8") as manifest:
        for line in manifest:
            record = json.loads(line)
            if arguments.root and record["root"] not in arguments.root:
                continue
            target = (destination / record["root"] / record["path"]).resolve()
            if not target.is_relative_to(destination):
                raise ValueError("归档含越界路径")
            grouped[record["asset"]][record["sha256"]].append((target, record["size"]))
    destination.mkdir(parents=True, exist_ok=True)
    restored = 0
    for asset in catalog["assets"]:
        desired = grouped.get(asset["name"])
        if not desired:
            continue
        package = arguments.assets / asset["name"]
        if file_digest(package) != asset["sha256"]:
            raise ValueError(f"资料包校验失败：{package.name}")
        with zipfile.ZipFile(package) as bundle:
            for digest, targets in desired.items():
                with tempfile.TemporaryFile(dir=destination) as temporary:
                    actual = hashlib.sha256()
                    length = 0
                    with bundle.open("objects/" + digest) as source:
                        for block in iter(lambda: source.read(4 * 1024 * 1024), b""):
                            temporary.write(block)
                            actual.update(block)
                            length += len(block)
                    if actual.hexdigest() != digest:
                        raise ValueError("归档内容对象校验失败")
                    for target, expected_size in targets:
                        if length != expected_size:
                            raise ValueError("归档文件大小不符")
                        if target.exists():
                            if file_digest(target) != digest:
                                raise FileExistsError(f"不覆盖已有的不同文件：{target}")
                        else:
                            target.parent.mkdir(parents=True, exist_ok=True)
                            temporary.seek(0)
                            with target.open("xb") as output:
                                shutil.copyfileobj(temporary, output, 4 * 1024 * 1024)
                        restored += 1
        print(f"已核验恢复 {asset['name']}，累计 {restored} 个文件", flush=True)
    print(f"完成，恢复目录：{destination}", flush=True)


if __name__ == "__main__":
    main()
