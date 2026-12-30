"""macOS preferences, diagnostics, DNS, and user login items.

Only symbolic names cross the settings/profile boundary. No command, defaults
domain, AppleScript source, or launch path is taken from a profile.
"""
import ipaddress
import json
import platform
import plistlib
import re
import secrets
import stat
import subprocess
import threading
import time
import xml.etree.ElementTree as ET
from collections import Counter
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path
from xml.parsers.expat import ExpatError

from .common import DATA, atomic_json, atomic_write, run


_lock = threading.RLock()
_undo_file = DATA / "settings-before.json"
_disabled_file = DATA / "disabled-login-items.json"
_dns_file = DATA / "dns-before.json"
_defaults = "/usr/bin/defaults"
_networksetup = "/usr/sbin/networksetup"
_global = "NSGlobalDomain"
_finder = "com.apple.finder"
_dock = "com.apple.dock"


@dataclass(frozen=True)
class Preference:
    title: str
    group: str
    domain: str
    key: str
    on: object = True
    off: object = False
    default: bool = False


# Fallbacks apply only when the domain has no explicit user override. Undo
# restores the actual value and type, including a completely absent override.
_options = {
    "extensions": Preference("Show filename extensions", "finder", _global, "AppleShowAllExtensions"),
    "hidden": Preference("Show hidden files", "finder", _finder, "AppleShowAllFiles"),
    "pc": Preference("New window opens Computer instead of Home", "finder", _finder, "NewWindowTarget", "PfCm", "PfHm"),
    "finder-path": Preference("Show path bar", "finder", _finder, "ShowPathbar"),
    "finder-status": Preference("Show status bar", "finder", _finder, "ShowStatusBar"),
    "finder-first": Preference("Keep folders on top when sorting by name", "finder", _finder, "_FXSortFoldersFirst"),
    "finder-local": Preference("Search the current folder instead of This Mac", "finder", _finder, "FXDefaultSearchScope", "SCcf", "SCev"),
    "finder-title": Preference("Show full path in window title", "finder", _finder, "_FXShowPosixPathInTitle"),
    "finder-tabs": Preference("Open folders in tabs instead of windows", "finder", _finder, "FinderSpawnTab", default=True),
    "finder-quit": Preference("Show Quit in the Finder menu", "finder", _finder, "QuitMenuItem"),
    "app-theme": Preference("Dark appearance", "desktop", _global, "AppleInterfaceStyle", "Dark", None),
    "desktop-icons": Preference("Show desktop icons", "desktop", _finder, "CreateDesktop", default=True),
    "desktop-hd": Preference("Hard disks on desktop", "desktop", _finder, "ShowHardDrivesOnDesktop"),
    "desktop-external": Preference("External disks on desktop", "desktop", _finder, "ShowExternalHardDrivesOnDesktop", default=True),
    "desktop-media": Preference("CDs, DVDs and iPods on desktop", "desktop", _finder, "ShowRemovableMediaOnDesktop", default=True),
    "desktop-shared": Preference("Connected servers on desktop", "desktop", _finder, "ShowMountedServersOnDesktop"),
    "desktop-first": Preference("Keep folders on top on desktop", "desktop", _finder, "_FXSortFoldersFirstOnDesktop"),
    "taskbar-small": Preference("Small Dock icons (32 / 48 pt)", "dock", _dock, "tilesize", 32, 48),
    "dock-hide": Preference("Automatically hide the Dock", "dock", _dock, "autohide"),
    "dock-magnify": Preference("Magnify icons on hover", "dock", _dock, "magnification"),
    "dock-recent": Preference("Show recent applications", "dock", _dock, "show-recents", default=True),
    "dock-lights": Preference("Indicators for open applications", "dock", _dock, "show-process-indicators", default=True),
    "dock-effects": Preference("Animate opening applications", "dock", _dock, "launchanim", default=True),
    "dock-minimize": Preference("Minimize windows into application icon", "dock", _dock, "minimize-to-application"),
    "dock-scale": Preference("Scale effect instead of Genie", "dock", _dock, "mineffect", "scale", "genie"),
    "dock-dim": Preference("Dim hidden applications", "dock", _dock, "showhidden"),
    "dock-active": Preference("Show only running applications", "dock", _dock, "static-only"),
    "spaces-order": Preference("Reorder Spaces by recent use", "dock", _dock, "mru-spaces", default=True),
    "spaces-group": Preference("Group windows by app in Mission Control", "dock", _dock, "expose-group-apps"),
    "natural-scroll": Preference("Natural scrolling", "pointer", _global, "com.apple.swipescrolldirection", default=True),
    "scroll-bars": Preference("Always show scroll bars instead of automatic", "pointer", _global, "AppleShowScrollBars", "Always", "Automatic"),
    "spelling": Preference("Correct spelling automatically", "typing", _global, "NSAutomaticSpellingCorrectionEnabled", default=True),
    "uppercase": Preference("Capitalize words automatically", "typing", _global, "NSAutomaticCapitalizationEnabled", default=True),
    "period": Preference("Add a period with double-space", "typing", _global, "NSAutomaticPeriodSubstitutionEnabled", default=True),
    "quotes": Preference("Use smart quotes", "typing", _global, "NSAutomaticQuoteSubstitutionEnabled", default=True),
    "dashes": Preference("Use smart dashes", "typing", _global, "NSAutomaticDashSubstitutionEnabled", default=True),
    "hold": Preference("Hold a key to select accents", "typing", _global, "ApplePressAndHoldEnabled", default=True),
    "save-cloud": Preference("Default to iCloud for new documents", "documents", _global, "NSDocumentSaveNewDocumentsToCloud", default=True),
    "save-expand": Preference("Expand Save dialogs", "documents", _global, "NSNavPanelExpandedStateForSaveMode"),
    "print-expand": Preference("Expand Print dialogs", "documents", _global, "PMPrintingExpandedStateForPrint"),
}


@dataclass(frozen=True)
class Choice:
    title: str
    group: str
    domain: str
    key: str
    variants: dict


# Profile codes are stable across languages. Values written to defaults come
# exclusively from this table. 'default' removes the user override.
_choices = {
    "finder-view": Choice("Preferred Finder view", "finder", _finder, "FXPreferredViewStyle",
                          {"default": None, "icons": "icnv", "list": "Nlsv", "columns": "clmv", "gallery": "Flwv"}),
    "dock-position": Choice("Dock position", "dock", _dock, "orientation",
                            {"default": None, "left": "left", "bottom": "bottom", "right": "right"}),
    "accent": Choice("Accent color", "desktop", _global, "AppleAccentColor",
                     {"default": None, "blue": 4, "purple": 5, "pink": 6, "red": 0, "orange": 1,
                      "yellow": 2, "green": 3, "graphite": -1}),
    "highlight": Choice("Selection color", "desktop", _global, "AppleHighlightColor",
                        {"default": None, "blue": "0.698039 0.843137 1.000000 Blue",
                         "purple": "0.968627 0.831373 1.000000 Purple", "pink": "1.000000 0.749020 0.823529 Pink",
                         "red": "1.000000 0.733333 0.721569 Red", "orange": "1.000000 0.874510 0.701961 Orange",
                         "yellow": "1.000000 0.937255 0.690196 Yellow", "green": "0.752941 0.964706 0.678431 Green",
                         "graphite": "0.847059 0.847059 0.862745 Graphite"}),
}


def _pref(key):
    return _choices[key] if key in _choices else _options[key]


def choice_codes():
    return {key: tuple(opt.variants) for key, opt in _choices.items()}


def _choice_values(raw):
    # An unrecognized value may be custom or introduced by a newer macOS.
    # Show it as custom, don't export it as a different choice.
    result = {}
    for key, opt in _choices.items():
        code = next((name for name, value in opt.variants.items()
                     if type(raw[key]) is type(value) and raw[key] == value), None)
        result[key] = {"title": opt.title, "group": opt.group, "codes": list(opt.variants), "value": code}
    return result


def labels():
    return {key: opt.title for key, opt in _options.items()}


def _domain(domain):
    # A fresh account or a headless Mac may not have started Dock or Finder
    # yet. An explicitly missing domain has no overrides. Never conflate an
    # access error or a malformed plist with that initial state.
    missing = re.compile(r"\bdomain\s+['\"]?\S+?['\"]?\s+does not exist\b", re.IGNORECASE)
    aliases = (domain, "-g") if domain == _global else (domain,)
    for alias in aliases:
        try:
            data = run([_defaults, "export", alias, "-"])
        except RuntimeError as error:
            if missing.search(str(error)):
                continue
            raise
        if not data:
            # Some versions of defaults give an empty export. Require the
            # read command to confirm absence before using built-in values.
            try:
                run([_defaults, "read", alias])
            except RuntimeError as error:
                if missing.search(str(error)):
                    continue
                raise
            raise ValueError("Empty preferences export: " + domain)
        values = plistlib.loads(data.encode("utf-8"))
        if not isinstance(values, dict):
            raise ValueError("Invalid preferences domain: " + domain)
        return values
    return {}


def _domains(ids):
    return {d: _domain(d) for d in dict.fromkeys(_pref(key).domain for key in ids)}


def _state(opt, raw):
    if raw is None:
        return opt.default
    if isinstance(opt.on, bool):
        value = str(raw).lower()
        if value in ("true", "1", "yes", "on"):
            return True
        if value in ("false", "0", "no", "off"):
            return False
        raise ValueError("Unsupported preference value: " + opt.title)
    return raw == opt.on


def _read(ids):
    domains = _domains(ids)
    return {key: domains[_pref(key).domain].get(_pref(key).key) for key in ids}


def snapshot():
    with _lock:
        raw = _read(_options)
        return {key: _state(_options[key], value) for key, value in raw.items()}


def _valid_value(value):
    return value is None or type(value) in (bool, int, float) or (
        isinstance(value, str) and len(value) < 256 and "\0" not in value)


def _same_value(a, b):
    # In Python 0 == False. macOS stores them as distinct plist types.
    return type(a) is type(b) and a == b


def _write(key, value):
    opt = _pref(key)
    if key == "app-theme":
        # Apple Events updates a live session. It may prompt for Automation
        # consent. Never overwrite a scheduled automatic theme from a profile.
        mode = "true" if value == "Dark" else "false"
        script = 'tell application "System Events" to tell appearance preferences to set dark mode to ' + mode
        run(["/usr/bin/osascript", "-e", script])
    elif value is None:
        run([_defaults, "delete", opt.domain, opt.key])
    else:
        kind = {bool: "-bool", int: "-int", float: "-float", str: "-string"}[type(value)]
        text = str(value).lower() if isinstance(value, bool) else str(value)
        run([_defaults, "write", opt.domain, opt.key, kind, text])


def _set_and_verify(before, after):
    touched = []
    try:
        for key, value in after.items():
            _write(key, value)
            touched.append(key)
        observed = _read(after)
        for key in after:
            if not _same_value(observed[key], after[key]):
                raise RuntimeError("macOS did not confirm: " + _pref(key).title)
    except Exception as error:
        failures = []
        for key in reversed(touched):
            try:
                if _same_value(_read([key])[key], after[key]):
                    _write(key, before[key])
                if not _same_value(_read([key])[key], before[key]):
                    failures.append(key)
            except Exception:
                failures.append(key)
        if failures:
            raise RuntimeError(f"{error} · Check preferences: {', '.join(failures)}") from error
        raise
    return {"changed": list(after),
            "restart": sorted({_pref(key).group for key in after if key != "app-theme"})}


def _manual_theme():
    values = _domains(["app-theme"])[_global]
    return not values.get("AppleInterfaceStyleSwitchesAutomatically", False)


def apply(values, *, backup=None, choices=None):
    with _lock:
        target = backup if backup is not None else _undo_file
        if not isinstance(values, dict) or any(
                k not in _options or type(v) is not bool for k, v in values.items()):
            raise ValueError("Invalid settings selection")
        if choices is None:
            choices = {}
        if not isinstance(choices, dict) or any(
                k not in _choices or not isinstance(v, str) or v not in _choices[k].variants
                for k, v in choices.items()):
            raise ValueError("Invalid appearance choice")
        raw = _read([*values, *choices])
        before, after = {}, {}
        for key, enabled in values.items():
            opt = _options[key]
            if _state(opt, raw[key]) == enabled:
                continue
            if not _valid_value(raw[key]):
                raise ValueError("Unsupported preference: " + opt.title)
            if key == "app-theme" and (not _manual_theme() or raw[key] not in ("Dark", None)):
                raise ValueError("Switch Appearance from Automatic to Light or Dark first.")
            before[key] = raw[key]
            after[key] = opt.on if enabled else opt.off
        for key, code in choices.items():
            wanted = _choices[key].variants[code]
            if _same_value(raw[key], wanted):
                continue
            if not _valid_value(raw[key]):
                raise ValueError("Unsupported preference: " + _choices[key].title)
            before[key] = raw[key]
            after[key] = wanted
        if not before:
            return {"changed": [], "restart": []}
        prior = target.read_bytes() if target.is_file() else None
        atomic_json(target, {"before": before, "after": after})
        try:
            return _set_and_verify(before, after)
        except Exception:
            # A fully rolled-back write must not erase the last successful
            # transaction. Keep the new backup if rollback was incomplete.
            if prior is not None:
                current = _read(before)
                if all(_same_value(current[k], before[k]) for k in before):
                    atomic_write(target, prior)
            raise


def _undo(preview, backup=None):
    with _lock:
        target = backup if backup is not None else _undo_file
        if not target.is_file():
            return {"changed": []}
        record = json.loads(target.read_text(encoding="utf-8"))
        before, after = record["before"], record["after"]
        if (not isinstance(before, dict) or not isinstance(after, dict)
                or before.keys() != after.keys() or not before.keys() <= (_options.keys() | _choices.keys())
                or not all(_valid_value(v) for v in before.values())
                or any(not any(_same_value(v, valid) for valid in
                               (_choices[k].variants.values() if k in _choices
                                else (_options[k].on, _options[k].off))) for k, v in after.items())):
            raise ValueError("Invalid settings backup")
        current = _read(before)
        keys = [k for k in before if not _same_value(current[k], before[k])]
        if preview:
            return {"changed": keys}
        if any(not _same_value(current[k], after[k]) for k in keys) or ("app-theme" in keys and not _manual_theme()):
            raise ValueError("Preferences were changed outside cliknwin. Undo refused.")
        result = (_set_and_verify({k: current[k] for k in keys}, {k: before[k] for k in keys})
                  if keys else {"changed": [], "restart": []})
        atomic_json(target, {"before": {}, "after": {}})
        return result


def undo_backup(path, expected=None):
    with _lock:
        preview = _undo(True, path)["changed"]
        if expected is None:
            return preview
        if expected != preview:
            raise ValueError("Settings changed. Refresh first.")
        return _undo(False, path)


def _wallpaper(path):
    image = Path(path)
    if (not image.is_absolute() or not image.is_file() or image.is_symlink()
            or image.suffix.lower() not in (".jpg", ".jpeg", ".png", ".heic", ".tif", ".tiff")):
        raise ValueError("Select a local JPEG, PNG, HEIC or TIFF image.")
    script = """on run argv
        set imageFile to POSIX file (item 1 of argv) as alias
        tell application "Finder" to set desktop picture to imageFile
    end run"""
    run(["/usr/bin/osascript", "-e", script, str(image)])
    return True


# Preference panes and diagnostics are fixed actions, never launch strings from
# the client. A pane may redirect to its parent on a newer macOS release.
_panes = {
    "appearance": "com.apple.Appearance-Settings.extension",
    "dock": "com.apple.Desktop-Settings.extension",
    "wallpaper": "com.apple.Wallpaper-Settings.extension",
    "display": "com.apple.Displays-Settings.extension",
    "lock": "com.apple.Lock-Screen-Settings.extension",
    "pointer": "com.apple.Accessibility-Settings.extension?Display",
    "mouse": "com.apple.Mouse-Settings.extension",
    "trackpad": "com.apple.Trackpad-Settings.extension",
    "keyboard": "com.apple.Keyboard-Settings.extension",
    "accessibility": "com.apple.Accessibility-Settings.extension",
    "power": "com.apple.Battery-Settings.extension",
    "storage": "com.apple.settings.Storage",
    "network": "com.apple.Network-Settings.extension",
    "wifi": "com.apple.wifi-settings-extension",
    "sharing": "com.apple.Sharing-Settings.extension",
    "bluetooth": "com.apple.BluetoothSettings",
    "privacy": "com.apple.settings.PrivacySecurity.extension",
    "files-folders": "com.apple.preference.security?Privacy_FilesAndFolders",
    "automation": "com.apple.preference.security?Privacy_Automation",
    "sound": "com.apple.Sound-Settings.extension",
    "accounts": "com.apple.Users-Groups-Settings.extension",
    "update": "com.apple.Software-Update-Settings.extension",
    "login": "com.apple.LoginItems-Settings.extension",
    "backup": "com.apple.Time-Machine-Settings.extension",
    "region": "com.apple.Localization-Settings.extension",
    "clock": "com.apple.Date-Time-Settings.extension",
    "notifications": "com.apple.Notifications-Settings.extension",
    "spotlight": "com.apple.Siri-Settings.extension",
    "printers": "com.apple.Print-Scan-Settings.extension",
    "control-center": "com.apple.ControlCenter-Settings.extension",
    "startup-disk": "com.apple.Startup-Disk-Settings.extension",
}
_utilities = {
    "monitor": "Activity Monitor",
    "console": "Console",
    "disk": "Disk Utility",
    "info": "System Information",
    "midi": "Audio MIDI Setup",
    "migration": "Migration Assistant",
}
_reports = {
    "sleep": ["/usr/bin/pmset", "-g", "custom"],
    "assertions": ["/usr/bin/pmset", "-g", "assertions"],
    "battery": ["/usr/bin/pmset", "-g", "batt"],
    "memory": ["/usr/bin/vm_stat"],
    "swap": ["/usr/sbin/sysctl", "vm.swapusage"],
    "dns": ["/usr/sbin/scutil", "--dns"],
    "interfaces": [_networksetup, "-listallhardwareports"],
    "routes": ["/usr/sbin/netstat", "-rn"],
    "hosts": ["/bin/cat", "/etc/hosts"],
    "history": ["/usr/sbin/softwareupdate", "--history"],
    "drivers": ["/usr/bin/systemextensionsctl", "list"],
    "kernel": ["/usr/bin/kmutil", "showloaded", "--list-only"],
    "volumes": ["/usr/sbin/diskutil", "list"],
    "root-disk": ["/usr/sbin/diskutil", "info", "/"],
    "snapshots": ["/usr/bin/tmutil", "listlocalsnapshots", "/"],
    "backups": ["/usr/bin/tmutil", "status"],
    "index": ["/usr/bin/mdutil", "-as"],
    "encryption": ["/usr/bin/fdesetup", "status"],
    "services": ["/bin/launchctl", "list"],
    "hardware": ["/usr/sbin/system_profiler", "SPHardwareDataType", "SPSoftwareDataType"],
    "graphics": ["/usr/sbin/system_profiler", "SPDisplaysDataType", "SPAudioDataType"],
    "usb": ["/usr/sbin/system_profiler", "SPUSBDataType", "SPThunderboltDataType"],
    "energy": ["/usr/sbin/system_profiler", "SPPowerDataType"],
    "storage": ["/usr/sbin/system_profiler", "SPStorageDataType"],
    "printers-report": ["/usr/sbin/system_profiler", "SPPrintersDataType"],
    "bluetooth-report": ["/usr/sbin/system_profiler", "SPBluetoothDataType"],
    "network-report": ["/usr/sbin/system_profiler", "SPNetworkDataType"],
    "receipts": ["/usr/sbin/pkgutil", "--pkgs"],
    "schedule": ["/usr/bin/pmset", "-g", "sched"],
    "thermal": ["/usr/bin/pmset", "-g", "therm"],
}


def _overview():
    def query(command, *args):
        try:
            return run([command, *args], timeout=3)
        except (OSError, RuntimeError, subprocess.SubprocessError):
            return ""

    def sysctl(key):
        return query("/usr/sbin/sysctl", "-n", key)

    boot = re.search(r"\bsec\s*=\s*(\d+)", sysctl("kern.boottime"))
    memory = sysctl("hw.memsize")
    return {"model": sysctl("hw.model"), "cpu": sysctl("machdep.cpu.brand_string") or platform.machine(),
            "cores": sysctl("hw.logicalcpu"), "memory": int(memory) if memory.isdecimal() else 0,
            "version": platform.mac_ver()[0], "build": query("/usr/bin/sw_vers", "-buildVersion"),
            "uptime": max(0, int(time.time()) - int(boot.group(1))) if boot else None}


_log_dirs = (Path.home() / "Library/Logs/DiagnosticReports", Path("/Library/Logs/DiagnosticReports"))


def _crashes():
    # Keep diagnostic data private. Collect dates and filenames only.
    logs = []
    for folder in _log_dirs:
        if folder.is_symlink() or not folder.is_dir():
            continue
        try:
            for entry in folder.iterdir():
                if entry.suffix.lower() not in (".ips", ".crash", ".hang", ".spin", ".panic"):
                    continue
                try:
                    info = entry.lstat()
                    if stat.S_ISREG(info.st_mode):
                        logs.append((info.st_mtime, str(entry)))
                except OSError:
                    continue
        except OSError:
            continue
    return "\n".join(f"{datetime.fromtimestamp(t):%Y-%m-%d %H:%M}  {path}"
                     for t, path in sorted(logs, reverse=True)[:100])


_pkg_tokens = {}


def _pkg_identity(path):
    if (not path.is_absolute() or path.suffix.lower() != ".pkg" or ".." in path.parts
            or any(item.is_symlink() for item in path.parents)):
        raise ValueError("Select a local .pkg file.")
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or not info.st_size:
        raise ValueError("Select a local .pkg file.")
    return info.st_dev, info.st_ino, info.st_ctime_ns, info.st_mtime_ns, info.st_size


def _review_pkg(path):
    file = Path(path)
    identity = _pkg_identity(file)
    signature = run(["/usr/sbin/pkgutil", "--check-signature", str(file)], timeout=90)
    if not signature:
        raise ValueError("Could not verify the package signature.")
    run(["/usr/sbin/spctl", "--assess", "--type", "install", str(file)], timeout=90)
    if _pkg_identity(file) != identity:
        raise ValueError("Package changed during verification.")
    token = secrets.token_urlsafe(24)
    with _lock:
        while len(_pkg_tokens) >= 12:
            _pkg_tokens.pop(next(iter(_pkg_tokens)))
        _pkg_tokens[token] = (file, identity, time.monotonic() + 300)
    return {"token": token, "path": str(file), "size": identity[-1], "signature": signature[:4000]}


def _open_pkg(token, confirmed):
    with _lock:
        preview = _pkg_tokens.pop(token, None) if confirmed is True and isinstance(token, str) else None
    if not preview or preview[2] <= time.monotonic() or _pkg_identity(preview[0]) != preview[1]:
        raise ValueError("Check the package again before opening.")
    # All installation, authorization and final confirmation stay in Apple's Installer.
    run(["/usr/bin/open", "-a", "/System/Library/CoreServices/Installer.app", str(preview[0])])
    return True


def _open(item):
    if item in _panes:
        run(["/usr/bin/open", "x-apple.systempreferences:" + _panes[item]])
    elif item in _utilities:
        run(["/usr/bin/open", "/System/Applications/Utilities/" + _utilities[item] + ".app"])
    else:
        raise ValueError("Unknown system tool")
    return True


def _report(item, destination=None):
    if item == "crashes":
        text = _crashes()
    elif item in _reports:
        text = run(_reports[item], timeout=90)
    else:
        raise ValueError("Unknown report")
    if destination:
        atomic_write(_output_path(destination, ".txt"), (text + "\n").encode("utf-8"))
    return text


def _time_machine_snapshot():
    def snapshots():
        return {s.strip() for s in _report("snapshots").splitlines()
                if s.strip().startswith("com.apple.TimeMachine.")}
    with _lock:
        before = snapshots()
        message = run(["/usr/bin/tmutil", "localsnapshot"], timeout=120)
        for delay in (0, 0.5, 1):
            if delay:
                time.sleep(delay)
            added = snapshots() - before
            if added:
                return sorted(added)
        raise RuntimeError("Cannot verify a new Time Machine snapshot. " + message)


def _output_path(path, suffix):
    file = Path(path)
    if not file.is_absolute() or file.suffix.lower() != suffix or file.is_symlink():
        raise ValueError("Choose a local " + suffix + " file.")
    return file


def _services():
    output = run([_networksetup, "-listallnetworkservices"])
    return [s for s in output.splitlines()[1:] if s and not s.startswith(("*", "-"))]


def _ips(addresses):
    if (not isinstance(addresses, list) or len(addresses) > 8
            or any(not isinstance(s, str) or "%" in s for s in addresses)):
        raise ValueError("Specify up to 8 IPv4 or IPv6 addresses.")
    return list(dict.fromkeys(str(ipaddress.ip_address(s)) for s in addresses))


def _dns(service):
    if service not in _services():
        raise ValueError("Unknown or disabled network service")
    text = run([_networksetup, "-getdnsservers", service])
    if text.startswith("There aren't any DNS Servers set on "):
        return []
    if not text:
        raise ValueError("No DNS information returned.")
    return _ips(text.splitlines())


def _dns_preview(service):
    with _lock:
        current = _dns(service)
        undo = None
        if _dns_file.is_file():
            last = json.loads(_dns_file.read_text(encoding="utf-8"))
            if last["service"] == service and last["after"] == current:
                undo = _ips(last["before"])
        return {"current": current, "undo": undo}


def _change_dns(service, previous, addresses):
    with _lock:
        before, after = _ips(previous), _ips(addresses)
        if _dns(service) != before:
            raise ValueError("DNS settings changed. Refresh first.")
        if before != after:
            atomic_json(_dns_file, {"service": service, "before": before, "after": after})
            run([_networksetup, "-setdnsservers", service, *(after or ["Empty"])])
            if _dns(service) != after:
                raise RuntimeError("macOS did not confirm the requested DNS settings.")
        return _dns_preview(service)


# System Events manages the user's "Open at Login" list. Background helpers
# owned by other apps (SMAppService) remain under System Settings control.
_list_logins = """
JSON.stringify(Application("System Events").loginItems().map(function(item) {
    var row = {path: "", name: "", hidden: false};
    try { row.name = item.name() || ""; } catch (e) {}
    try { row.path = item.path() || ""; } catch (e) {}
    try { row.hidden = item.hidden(); } catch (e) {}
    return row;
}))
"""
_set_login = """
on run argv
    set appPath to item 1 of argv
    set adding to (item 2 of argv is "add")
    set isHidden to (item 3 of argv is "hide")
    tell application "System Events"
        set existing to (every login item whose path is appPath)
        if adding and (count of existing) is 0 then
            make new login item at end of login items with properties {path:appPath, hidden:isHidden}
        else if not adding and (count of existing) is 1 then
            delete (item 1 of existing)
        else
            error "Login item changed"
        end if
    end tell
end run
"""
_bundle_pattern = re.compile(r"[a-zA-Z0-9][a-zA-Z0-9.-]{0,253}")
_app_folders = (Path("/Applications"), Path("/System/Applications"), Path.home() / "Applications")
_windows_ids = {"beam": "dev.clickn.softbeam", "translate": "io.github.jabrailkhalil.clickntranslate"}
_job_dirs = ((Path.home() / "Library/LaunchAgents", "user"), (Path("/Library/LaunchAgents"), "agent"),
             (Path("/Library/LaunchDaemons"), "daemon"))
_plist_errors = (OSError, ValueError, TypeError, AttributeError, plistlib.InvalidFileException,
                 ExpatError, OverflowError, RecursionError)


def _jobs():
    # launchctl list covers our login session only. A plist is not evidence
    # that a service is running. Never expose job arguments or environment.
    loaded = {}
    try:
        for line in run(["/bin/launchctl", "list"]).splitlines():
            row = line.split(None, 2)
            if len(row) == 3 and (row[0].isdecimal() or row[0] == "-"):
                loaded[row[2]] = "running" if row[0].isdecimal() else "loaded"
    except (OSError, RuntimeError, subprocess.SubprocessError):
        pass
    jobs = []
    for folder, source in _job_dirs:
        if folder.is_symlink() or not folder.is_dir():
            continue
        try:
            for path in folder.glob("*.plist"):
                try:
                    info = path.lstat()
                    if not stat.S_ISREG(info.st_mode) or info.st_size > 1024 * 1024:
                        continue
                    job = plistlib.loads(path.read_bytes())
                    name = job.get("Label")
                    if not isinstance(name, str) or not 1 <= len(name) <= 512:
                        continue
                    jobs.append({"name": name, "source": source, "path": str(path),
                                 "state": loaded.get(name) if source != "daemon" else None,
                                 "scheduled": "StartInterval" in job or "StartCalendarInterval" in job})
                except _plist_errors:
                    continue
        except OSError:
            continue
    return sorted(jobs, key=lambda row: row["name"].casefold())


def _bundle(path):
    p = Path(path)
    if not p.is_absolute() or p.suffix.lower() != ".app" or not p.is_dir() or p.is_symlink():
        return None
    try:
        info = p / "Contents" / "Info.plist"
        if info.is_symlink() or info.stat().st_size > 4 * 1024 * 1024:
            return None
        data = plistlib.loads(info.read_bytes())
        key = data.get("CFBundleIdentifier", "")
        exe = data.get("CFBundleExecutable", "")
        if (data.get("CFBundlePackageType") == "APPL" and _bundle_pattern.fullmatch(key)
                and exe and exe == Path(exe).name and (p / "Contents/MacOS" / exe).is_file()):
            return key
    except _plist_errors:
        pass
    return None


def _disabled():
    if not _disabled_file.exists():
        return {}
    return json.loads(_disabled_file.read_text(encoding="utf-8"))


def _login_rows():
    items = json.loads(run(["/usr/bin/osascript", "-l", "JavaScript", "-e", _list_logins]))
    counts = Counter(item["path"] for item in items)
    rows = []
    for entry in items:
        path = entry["path"]
        rows.append(dict(entry, id=_bundle(path) if counts[path] == 1 else None, enabled=True))
    for path, entry in _disabled().items():
        if path not in counts and entry["id"] == _bundle(path):
            rows.append(dict(entry, path=path, enabled=False))
    return sorted(rows, key=lambda row: row["name"].casefold())


def _read_login_profile(path):
    file = _output_path(path, ".xml")
    if not file.is_file():
        raise ValueError("Choose a login profile")
    with file.open("rb") as stream:
        raw = stream.read(32769)
    if len(raw) > 32768:
        raise ValueError("Login profiles must fit in 32 KiB")
    text = raw.decode("utf-8-sig")
    if "<!" in text or "\0" in text:
        raise ValueError("Unsupported XML declaration")
    try:
        doc = ET.fromstring(text)
    except ET.ParseError as exc:
        raise ValueError("Invalid login profile") from exc
    if doc.tag == "startup":
        raise ValueError("Windows startup entries are machine-specific. Choose a cliknwin app profile.")
    if (doc.tag != "clicknwin" or doc.attrib != {"version": "1"} or not len(doc)
            or any(t.strip() for t in doc.itertext())):
        raise ValueError("Invalid login profile")
    states = {}
    for item in doc:
        key = item.get("id", "")
        key = _windows_ids.get(key, key)
        if (item.tag != "app" or len(item) or set(item.attrib) != {"id", "enabled"}
                or not _bundle_pattern.fullmatch(key) or key in states or item.get("enabled") not in ("0", "1")):
            raise ValueError("Invalid or duplicate login item")
        states[key] = item.get("enabled") == "1"
    return states


def _save_login_profile(path):
    rows = _login_rows()
    counts = Counter(r["id"] for r in rows)
    doc = ET.Element("clicknwin", version="1")
    for row in rows:
        key = row["id"]
        if key and counts[key] == 1:
            ET.SubElement(doc, "app", id=key, enabled="1" if row["enabled"] else "0")
    data = ET.tostring(doc, encoding="utf-8", xml_declaration=True)
    if not len(doc):
        raise ValueError("No eligible login items.")
    if len(data) > 32768:
        raise ValueError("Login profiles must fit in 32 KiB.")
    atomic_write(_output_path(path, ".xml"), data)
    return {"saved": len(doc), "skipped": len(rows) - len(doc)}


def _login_preview(path):
    states = _read_login_profile(path)
    matches = {key: [] for key in states}
    for row in _login_rows():
        if row["id"] in matches:
            matches[row["id"]].append(row)
    missing = {key for key, rows in matches.items() if not rows and states[key]}
    if missing:
        for folder in _app_folders:
            for app in folder.glob("*.app"):
                key = _bundle(app)
                if key in missing:
                    matches[key].append({"id": key, "name": app.stem, "path": str(app), "enabled": False})
    changes, skipped = [], []
    for key, rows in matches.items():
        if len(rows) != 1:
            skipped.append(key)
        elif rows[0]["enabled"] != states[key]:
            changes.append(dict(rows[0], enabled=states[key]))
    return {"changes": changes, "skipped": skipped}


def _login_toggle(path, key, enabled):
    if type(enabled) is not bool or not key or _bundle(path) != key:
        raise ValueError("Select an installed .app with a valid bundle ID.")
    rows = [r for r in _login_rows() if r["path"] == path and r["enabled"]]
    if (enabled and rows) or (not enabled and (len(rows) != 1 or rows[0]["id"] != key)):
        raise ValueError("Login items changed. Refresh first.")
    saved = _disabled()
    if not enabled:
        saved[path] = {field: rows[0][field] for field in ("name", "hidden", "id")}
        atomic_json(_disabled_file, saved)
    hidden = saved.get(path, {}).get("hidden", False)
    run(["/usr/bin/osascript", "-e", _set_login, path, "add" if enabled else "remove",
         "hide" if hidden else "show"])
    if any(r["path"] == path and r["enabled"] for r in _login_rows()) != enabled:
        raise RuntimeError("System Events did not confirm the change.")
    if enabled and path in saved:
        del saved[path]
        atomic_json(_disabled_file, saved)
    return True


def handle(action, args):
    if action == "options":
        with _lock:
            raw = _read([*_options, *_choices])
            return {"values": {k: _state(v, raw[k]) for k, v in _options.items()},
                    "labels": labels(), "manual": _manual_theme(), "choices": _choice_values(raw),
                    "groups": {k: v.group for k, v in _options.items()},
                    "undo": _undo(True)["changed"]}
    if action == "apply":
        return apply(args["values"], choices=args.get("choices"))
    if action == "undo":
        with _lock:
            if _undo(True)["changed"] != args["expected"]:
                raise ValueError("Settings changed. Refresh first.")
            return _undo(False)
    if action == "wallpaper":
        return _wallpaper(args["path"])
    if action == "open":
        return _open(args["id"])
    if action == "report":
        return _report(args["id"], args.get("path"))
    if action == "overview":
        return _overview()
    if action == "jobs":
        return _jobs()
    if action == "pkg_review":
        return _review_pkg(args["path"])
    if action == "pkg_open":
        return _open_pkg(args["token"], args.get("confirmed"))
    if action == "time_machine_snapshot":
        return _time_machine_snapshot()
    if action == "services":
        return _services()
    if action == "dns":
        return _dns_preview(args["service"])
    if action == "set_dns":
        return _change_dns(args["service"], args["before"], args["after"])
    with _lock:
        if action == "list":
            return _login_rows()
        if action == "startup_save":
            return _save_login_profile(args["path"])
        if action == "startup_preview":
            return _login_preview(args["path"])
        if action == "startup_set":
            return _login_toggle(args["path"], args["id"], args["enabled"])
        if action == "startup_add":
            return _login_toggle(args["path"], _bundle(args["path"]), True)
    raise ValueError("Unknown settings action")
