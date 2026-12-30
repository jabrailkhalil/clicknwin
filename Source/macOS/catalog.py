"""Compile the shared Homebrew allowlist into Swift. No runtime scripting or network."""
import json
from pathlib import Path
import re
import sys

groups = dict(Browsers="web", Communication="chat", Media="media", Files="files",
              Security="security", Utilities="tools", Documents="docs", Design="pro",
              Games="games", Development="dev", Terminal="dev", Servers="server",
              Diagnostics="diagnostics")


def quoted(value):
    if not value.isprintable() or "\\" in value:
        raise ValueError("Invalid catalog string")
    return json.dumps(value, ensure_ascii=False)


def generate(items, pins):
    seen = set()
    products, limits = [], []
    for row in items:
        if row["kind"] == "github":
            continue
        token, kind = row["id"], row["kind"]
        if (kind not in ("cask", "formula") or token in seen or ".." in token
                or not re.fullmatch(r"[a-z0-9][a-z0-9+@._-]{0,127}", token)):
            raise ValueError("Invalid or duplicate Homebrew ID: " + token)
        seen.add(token)
        formula = kind == "formula"
        bundle = row.get("app", row.get("pkg_app", ""))
        options = [f'.{groups[row["group"]]}', quoted(row["name"]), quoted(token)]
        if formula:
            options.append("formula: true")
        elif "pkg_app" in row or not bundle:
            options.append("installer: true")
        options.append("bundle: " + quoted(bundle))
        products.append("        Product(" + ", ".join(options) + "),")
        rules = []
        if "minMac" in row:
            major, minor = map(int, row["minMac"].split("."))
            rules.extend([f"major: {major}", f"minor: {minor}"])
        if "macVersions" in row:
            rules.append("versions: " + str([int(v) for v in row["macVersions"]]))
        if "armFrom" in row:
            rules.append("armFrom: " + str(int(row["armFrom"])))
        if row.get("rosetta"):
            rules.append("rosettaThrough: .max")
        elif "rosettaThrough" in row:
            rules.append("rosettaThrough: " + str(int(row["rosettaThrough"])))
        if rules:
            limits.append(f'        "{kind}:{token}": .init(' + ", ".join(rules) + "),")
    installers = []
    for key in ("modern", "compat"):
        version, size, digest = pins[key]
        if (not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version) or
                not re.fullmatch(r"[a-f0-9]{64}", digest) or not 0 < int(size) < 512 * 1024**2):
            raise ValueError("Invalid Homebrew package pin")
        installers.append(f'    static let {key} = BrewInstaller(version: "{version}", bytes: {int(size)}, digest: "{digest}")')
    return "\n".join(["enum ClassicCatalog {", *installers, "    static let products: [Product] = [",
                      *products, "    ]", "    static let limits: [String: MacRequirement] = [",
                      *limits, "    ]", "}", ""])


if __name__ == "__main__":
    source = Path(__file__).resolve().parents[2] / "Mac" / "backend" / "catalog.json"
    pins = json.loads(source.with_name("brew_packages.json").read_text(encoding="utf-8"))
    Path(sys.argv[1]).write_text(generate(json.loads(source.read_text(encoding="utf-8")), pins), encoding="utf-8")
