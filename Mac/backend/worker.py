"""Line-delimited JSON over private pipes. No listener, shell or eval."""
import sys
from pathlib import Path

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import json
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from threading import Lock
from backend import files, profiles, settings, storage, store, tools, updates
from backend.common import DATA, atomic_json

MODULES = {"files": files, "settings": settings, "store": store, "tools": tools,
           "storage": storage, "profile": profiles, "release": updates}
OUTPUT = Lock()
HISTORY = DATA / "journal.json"
JOURNAL = Lock()
QUIET = {"list", "status", "ready", "prepared", "prepare", "snapshot", "query", "results", "info", "search", "progress",
         "state", "poll", "player", "index_status", "summary", "options", "catalog", "read"}


def history():
    try:
        value = json.loads(HISTORY.read_text(encoding="utf-8"))
        return value[-500:] if isinstance(value, list) else []
    except (OSError, ValueError):
        return []


def succeeded(result):
    if isinstance(result, list):
        return all(succeeded(item) for item in result)
    if not isinstance(result, dict):
        return result is not False
    if result.get("status") in {"failed", "error", "cancelled"} or result.get("stopped") is True:
        return False
    return (not any(result.get(key) for key in ("errors", "error", "failed", "appError"))
            and all(succeeded(result[key]) for key in ("results", "apps", "settings") if key in result))


def dispatch(name, args):
    if not isinstance(args, dict) or not isinstance(name, str) or len(name) > 80:
        raise ValueError("Invalid request")
    if name == "journal.list":
        return history()[::-1]
    if name == "journal.clear":
        with JOURNAL:
            atomic_json(HISTORY, [])
        return True
    module, _, action = name.partition(".")
    if module not in MODULES or not action:
        raise ValueError("Unknown request")
    success = False
    try:
        result = MODULES[module].handle(action, args)
        success = succeeded(result) if module in {"store", "profile", "settings", "release"} else True
        return result
    finally:
        # Keep paths, imported data, clipboard contents and URLs out of the log.
        if action not in QUIET and name != "release.startup":
            with JOURNAL:
                entries = history()
                entries.append({"time": datetime.now().astimezone().isoformat(timespec="seconds"),
                                "name": name, "success": success})
                try:
                    atomic_json(HISTORY, entries[-500:])
                except OSError:
                    pass  # An action which succeeded must not be retried on log failure.


def respond(line):
    response = {}
    try:
        data = json.loads(line)
        response["id"] = data["id"]
        response["result"] = dispatch(data["name"], data.get("args", {}))
        encoded = json.dumps(response, allow_nan=False)
    except Exception as exc:
        encoded = json.dumps({"id": response.get("id"), "error": str(exc)[:3000] or type(exc).__name__})
    with OUTPUT:
        print(encoded, flush=True)


if __name__ == "__main__":
    with ThreadPoolExecutor(max_workers=6) as pool:
        for line in sys.stdin.buffer:
            pool.submit(respond, line)
    tools.stop()
