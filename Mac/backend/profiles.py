"""cliknwin v1/2/3 and WinUtil profiles. Only local identifiers are actionable."""
import json
import re
import threading
from pathlib import Path
from urllib.parse import unquote, quote, urlsplit

from backend import settings, store
from backend.common import DATA, atomic_json, run

ROLLBACK = DATA / "profile-rollback.json"
MINE = DATA / "my-setup.json"
LIMIT = 262144
_CHANGE = threading.Lock()
IDENT = re.compile(r"[A-Za-z0-9][A-Za-z0-9_.+@-]{0,189}")


def github_path(url):
    u = urlsplit(url.strip())
    if u.scheme != "https" or u.query or u.fragment or u.netloc not in ("github.com", "raw.githubusercontent.com"):
        raise ValueError("Choose a public GitHub JSON file")
    parts = [unquote(x, errors="strict") for x in u.path[1:].split("/")]
    if u.netloc == "github.com":
        if len(parts) < 5 or parts[2] != "blob":
            raise ValueError("Expected a GitHub file URL")
        del parts[2]
    if (len(parts) < 4 or not parts[-1].lower().endswith(".json")
            or any(not re.fullmatch(r"[\w .-]+", x) or x.strip(". ") == "" for x in parts)):
        raise ValueError("Invalid GitHub path")
    owner, repo, ref, *path = [quote(x, safe="") for x in parts]
    return f"repos/{owner}/{repo}/contents/{'/'.join(path)}?ref={ref}"


def gh_api(endpoint, raw=False):
    cli = next((p for p in ("/opt/homebrew/bin/gh", "/usr/local/bin/gh") if Path(p).is_file()), None)
    if not cli:
        raise RuntimeError("GitHub CLI (gh) is required. Install it in Store and run gh auth login.")
    return run([cli, "api", "--hostname", "github.com", "-H",
                "Accept: application/vnd.github.raw+json" if raw else "Accept: application/vnd.github+json",
                endpoint], timeout=25)


def read_file(path):
    p = Path(path)
    if p.suffix.lower() != ".json" or not p.is_absolute() or p.is_symlink() or not p.is_file():
        raise ValueError("Choose a local .json file")
    with p.open("rb") as f:
        return parse(f.read(LIMIT + 1))


def unique_items(items):
    result = {}
    for key, value in items:
        if key in result:
            raise ValueError("Duplicate JSON field")
        result[key] = value
    return result


def _strings(items):
    if (not isinstance(items, list) or len(items) > 1000 or
            not all(isinstance(x, str) and 0 < len(x) <= 190 for x in items)):
        raise ValueError("Invalid profile list")
    return items


def parse(payload):
    if not 0 < len(payload) <= LIMIT:
        raise ValueError("Profile must fit in 256 KiB")
    obj = json.loads(payload.decode("utf-8-sig"), object_pairs_hook=unique_items)
    if isinstance(obj, (list, str)):
        obj = {"WPFInstall": [obj] if isinstance(obj, str) else obj}
    if not isinstance(obj, dict):
        raise ValueError("Unknown format")
    version = obj.get("clicknwin", 0)
    if type(version) is not int:
        raise ValueError("Invalid profile version")
    if version == 3 and set(obj) == {"clicknwin", "choices"}:
        choices = _strings(obj["choices"])
    elif version in (1, 2) and set(obj) == ({"clicknwin", "programs"} | ({"settings"} if version == 2 else set())):
        choices = ["on:" + x for x in _strings(obj.get("settings", []))]
        choices += [x if x.startswith("catalog:") else "app:" + x for x in _strings(obj["programs"])]
    elif version == 0 and set(obj) == {"WPFInstall"}:
        choices = ["winutil:" + x for x in _strings(obj["WPFInstall"])]
    else:
        raise ValueError("Expected cliknwin v1–3 or WinUtil JSON")
    if not choices or len(choices) > 1000 or len(set(choices)) != len(choices):
        raise ValueError("Empty profile or repeated choices")
    labels = settings.labels()
    codes = settings.choice_codes()
    result = {"values": {}, "ids": [], "skipped": []}
    seen = set()
    for token in choices:
        kind, _, key = token.partition(":")
        if not IDENT.fullmatch(key) or not IDENT.fullmatch(kind):
            raise ValueError("Invalid identifier")
        if kind in ("on", "off"):
            if key in seen:
                raise ValueError("Conflicting choices")
            seen.add(key)
            key = "app-theme" if key == "shell-theme" else key
            if key in labels:
                value = kind == "on"
                if key in result["values"] and result["values"][key] != value:
                    raise ValueError("macOS uses a single appearance")
                result["values"][key] = value
                continue
        elif kind == "mac":
            setting, _, variant = key.partition(".")
            if variant in codes.get(setting, ()):
                if setting in result["values"]:
                    raise ValueError("Conflicting choices")
                result["values"][setting] = variant
                continue
        elif kind in ("app", "package", "catalog", "msstore", "brew", "winutil"):
            match = store.resolve(key if kind == "winutil" else token)
            if match in store.CATALOG and store.CATALOG[match]["kind"] != "bundled":
                if match not in result["ids"]:
                    result["ids"].append(match)
                continue
        # Never pass unknown tokens, removal requests or executable paths to a backend.
        result["skipped"].append(token)
    return result


def document(values, ids):
    labels = settings.labels()
    codes = settings.choice_codes()
    if (not isinstance(values, dict) or not all(
            (k in labels and type(v) is bool) or (k in codes and isinstance(v, str) and v in codes[k])
            for k, v in values.items())
            or not all(i in store.CATALOG and store.CATALOG[i]["kind"] != "bundled" for i in _strings(ids))
            or len(set(ids)) != len(ids)):
        raise ValueError("Unsupported choice")
    choices = [f"mac:{k}.{v}" if k in codes else ("on:" if v else "off:") + k
               for k, v in values.items()]
    choices += [("app:" if i in ("translate", "beam") else "brew:") + i for i in ids]
    if not 1 <= len(choices) <= 1000:
        raise ValueError("Select 1–1000 items")
    return {"clicknwin": 3, "choices": choices}


def apply_profile(values, ids):
    document(values, ids)
    with _CHANGE:
        result = {}
        if values:
            # Preserve exact preferences (including absent keys and custom sizes).
            # This transaction is independent of the Appearance page's Undo.
            flags = {k: v for k, v in values.items() if type(v) is bool}
            choices = {k: v for k, v in values.items() if isinstance(v, str)}
            result["settings"] = settings.apply(flags, backup=ROLLBACK, choices=choices)
        if ids:
            try:
                result["apps"] = store.handle("install", {"ids": ids})
            except (OSError, ValueError, RuntimeError) as error:
                result["appError"] = str(error)
        return result


def handle(action, args):
    if action == "options":
        meta = settings.handle("options", {})
        choices = meta["choices"]
        return {"labels": {**meta["labels"], **{k: o["title"] for k, o in choices.items()}},
                "values": {**meta["values"], **{k: o["value"] for k, o in choices.items()}},
                "groups": {**meta["groups"], **{k: o["group"] for k, o in choices.items()}},
                "codes": settings.choice_codes(),
                "manual": meta["manual"],
                "apps": {k: v["name"] for k, v in store.CATALOG.items()},
                "storeOnly": [k for k, v in store.CATALOG.items() if v["kind"] == "bundled"],
                "mine": MINE.exists(), "undo": settings.undo_backup(ROLLBACK)}
    if action == "undo":
        with _CHANGE:
            return settings.undo_backup(ROLLBACK, args["expected"])
    if action == "read":
        if args.get("url"):
            return parse(gh_api(github_path(args["url"]), raw=True).encode("utf-8"))
        if args.get("preset") in ("basic", "work", "night", "author"):
            preset = args["preset"] + ".json"
            resources = Path(__file__).resolve().parents[1]
            presets = resources / "Presets"
            if not presets.exists():
                presets = resources.parent / "Source/Presets"
            return read_file(presets / preset)
        return read_file(MINE if args.get("preset") == "mine" else args.get("path", ""))
    if action == "save":
        file = MINE if args.get("mine") else Path(args["path"])
        if file.suffix.lower() != ".json":
            raise ValueError("Save as .json")
        atomic_json(file, document(args["values"], args["ids"]))
        return str(file)
    if action == "apply":
        return apply_profile(args["values"], args["ids"])
    raise ValueError("Unknown profile action")
