#!/usr/bin/env python3
"""Check the shipped macOS catalog without running Homebrew or any Ruby code.

Usage: python3 tools/catalog.py /path/to/homebrew-cask /path/to/homebrew-core
Pass local shallow git clones including the blobs (no checkout is required).
Initial checks: Homebrew/homebrew-cask 8143463 and Homebrew/homebrew-core 66aa1fb.
"""
import argparse
from datetime import date
import json
from pathlib import Path
import re
import subprocess
import sys


def git(repo, *args, data=b""):
    return subprocess.check_output(["git", "-C", str(repo), *args], input=data)


def records(repo, kind, ids):
    # Read git objects only. No package hooks, installers or remote catalog API.
    commit = git(repo, "rev-parse", "HEAD").decode("ascii").strip()
    folder = "Casks" if kind == "cask" else "Formula"
    tree = git(repo, "ls-tree", "-r", "--name-only", commit, "--", folder)
    paths = {Path(p).stem: p for p in tree.decode("utf-8").splitlines()
             if p.endswith(".rb") and Path(p).stem in ids}
    print(f"{kind} {commit[:12]} · {len(paths)}/{len(ids)}")
    if not paths:
        return
    queries = "".join(f"{commit}:{path}\n" for path in paths.values())
    result = git(repo, "cat-file", "--batch", data=queries.encode("utf-8"))
    offset = 0
    for key in paths:
        start = result.index(b"\n", offset) + 1
        size = int(result[offset:start].split()[2])
        yield key, result[start:start+size].decode("utf-8")
        offset = start + size + 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("casks", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    path = Path(__file__).resolve().parents[1] / "backend/catalog.json"
    catalog = json.loads(path.read_text(encoding="utf-8"))
    if len({item["id"] for item in catalog}) != len(catalog):
        raise ValueError("Duplicate catalog ID")
    if {r["id"] for r in catalog if r["kind"] not in ("cask", "formula")} != {"translate", "beam"}:
        raise ValueError("Unexpected non-Homebrew catalog source")
    errors = []
    for kind, repo in (("cask", args.casks), ("formula", args.core)):
        items = {x["id"]: x for x in catalog if x["kind"] == kind}
        for key, source in records(repo, kind, items):
            item = items.pop(key)
            disabled = re.findall(r'^\s*disable! date: "([\d-]+)"', source, re.M)
            if any(date.fromisoformat(d) <= date.today() for d in disabled):
                errors.append(f"{key} disabled upstream")
            if "pkg_app" in item and "/Applications/" + item["pkg_app"] not in source:
                errors.append(f"{key} verify package installer path")
            if "bundle" in item and (item["bundle"].casefold() not in source.casefold()
                                     or item["bundle"].casefold().startswith("com.apple.")):
                errors.append(f"{key} verify bundle ID")
            if "app" in item:
                version = re.search(r'^\s*version "(\d+)', source, re.M)
                if version:
                    source = source.replace("#{version.major}", version[1])
                artifacts = re.findall(r'^\s*app "([^"]+\.app)"(?:, target: "([^"]+\.app)")?', source, re.M)
                names = {Path(target or src).name for src, target in artifacts}
                if item["app"] not in names:
                    errors.append(f"{key} expected {item['app']}, found {sorted(names)}")
        errors.extend(f"{k} missing in {kind} repository" for k in sorted(items))
    for error in errors:
        print(error, file=sys.stderr)
    return int(bool(errors))


if __name__ == "__main__":
    raise SystemExit(main())
