"""Check the WinGet catalog against public microsoft/winget-pkgs metadata.

Run python -B tools/check_winget.py with an authenticated GitHub CLI (gh).
The JSON report checks one sample manifest per package at a fixed commit.
It does not check installers, the latest release, or local WinGet availability.
Exit 0 means every sample was found, 1 means missing directories or samples,
and 2 means the check could not complete.
"""
import json
import re
import subprocess
import sys
from pathlib import Path


CATALOG = Path(__file__).resolve().parents[1] / "Source/Libraries/WinUtilApps.tsv"
BATCH = 36


def catalog(path=CATALOG):
    packages, excluded, seen = [], 0, set()
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        identifier = line.split("\t")[0]
        if re.fullmatch(r"msstore:[A-Za-z0-9]{12}", identifier):
            excluded += 1
            continue
        if not re.fullmatch(r"[a-zA-Z0-9_+-]+(?:\.[a-zA-Z0-9_+-]+)+", identifier):
            raise ValueError("Unexpected package identifier")
        if identifier.lower() in seen:
            raise ValueError("Duplicate package identifier")
        packages.append(identifier)
        seen.add(identifier.lower())
    if not packages:
        raise ValueError("No WinGet IDs in the catalog")
    return packages, excluded


def github(fields):
    query = 'query { repository(owner:"microsoft",name:"winget-pkgs") {' + fields + '} }'
    result = subprocess.run(
        ["gh", "api", "graphql", "--hostname", "github.com", "--input", "-"],
        input=json.dumps({"query": query}).encode("ascii"),
        capture_output=True, timeout=40,
    )
    if result.returncode:
        err = result.stderr.lower()
        reason = "rate limit" if b"rate limit" in err else "access or query failure"
        raise RuntimeError("GitHub CLI " + reason)
    data = json.loads(result.stdout)
    if not isinstance(data, dict) or data.get("errors") or not (data.get("data") or {}).get("repository"):
        raise RuntimeError("GitHub GraphQL returned incomplete metadata")
    return data["data"]["repository"]


def objects(request, sha, paths, fields):
    rows = list(paths.items())
    for start in range(0, len(rows), BATCH):
        batch = rows[start:start + BATCH]
        query = " ".join(
            "p%d:object(expression:%s){ __typename %s }" % (i, json.dumps(sha + ":" + path), fields)
            for i, (_, path) in enumerate(batch)
        )
        response = request(query)
        for i, (identifier, _) in enumerate(batch):
            yield identifier, response["p%d" % i]


def sample_key(name):
    # OpenJS.NodeJS/8 is a subpackage. Prefer dotted versions over bare
    # numbers and other sibling packages such as LTS or Firefox/ESR.
    match = re.match(r"^v?(\d+(?:\.\d+)*)", name, re.I)
    parts = tuple(map(int, match.group(1).split("."))) if match else ()
    return len(parts) > 1, parts, name


def check(request=github):
    # One snapshot and two rounds of batched lookups. No recursive
    # tree walk, no YAML contents, release assets or installer downloads.
    packages, excluded = catalog()
    head = request("defaultBranchRef { name target { oid } }")["defaultBranchRef"]
    sha = head["target"]["oid"]
    if not re.fullmatch("[a-f0-9]{40}", sha):
        raise ValueError("Unexpected snapshot")
    paths = {pkg: "manifests/" + pkg[0].lower() + "/" + pkg.replace(".", "/") for pkg in packages}
    missing, no_version, probes, not_blob = [], [], {}, []
    for pkg, obj in objects(request, sha, paths, "... on Tree { entries { name type } }"):
        if not obj or obj["__typename"] != "Tree":
            missing.append(pkg)
            continue
        versions = [e["name"] for e in obj["entries"] if e["type"] == "tree"]
        if not versions:
            no_version.append(pkg)
            continue
        version = max(versions, key=sample_key)
        probes[pkg] = paths[pkg] + "/" + version + "/" + pkg + ".yaml"
    for pkg, obj in objects(request, sha, probes, ""):
        if not obj or obj["__typename"] != "Blob":
            not_blob.append({"id": pkg, "sample_path": probes[pkg]})
    return {
        "source": "microsoft/winget-pkgs",
        "branch": head["name"], "sha": sha,
        "catalog_ids": len(packages), "msstore_excluded": excluded,
        "package_directories_found": len(paths) - len(missing),
        "sample_manifest_files_found": len(probes) - len(not_blob),
        "package_directory_not_found": missing,
        "directory_without_child_folder": no_version,
        "sample_manifest_file_not_found": not_blob,
    }


def main():
    try:
        report = check()
    except (OSError, ValueError, RuntimeError, TypeError, KeyError, AttributeError, subprocess.TimeoutExpired) as exc:
        print("Incomplete check:", str(exc) if isinstance(exc, (ValueError, RuntimeError)) else type(exc).__name__,
              file=sys.stderr)
        return 2
    print(json.dumps(report, indent=2))
    return 0 if report["sample_manifest_files_found"] == report["catalog_ids"] else 1


if __name__ == "__main__":
    sys.exit(main())
