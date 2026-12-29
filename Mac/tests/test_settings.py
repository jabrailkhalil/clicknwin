import json
import os
import plistlib
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

from backend import settings as s


@unittest.skipUnless(sys.platform == "darwin" and os.environ.get("GITHUB_ACTIONS") == "true",
                     "Read-only integration check for GitHub's macOS runners")
class MacSettingsIntegrationTest(unittest.TestCase):
    def test_real_preferences(self):
        state = s.handle("options", {})
        self.assertEqual(set(state["values"]), set(s.labels()))
        self.assertEqual(set(state["groups"]), set(s.labels()))
        self.assertTrue(all(type(v) is bool for v in state["values"].values()))
        self.assertIsInstance(state["manual"], bool)
        self.assertEqual(s._domain("dev.clicknwin.tests.never-written"), {})

    def test_real_memory_report(self):
        report = s.handle("report", {"id": "memory"})
        self.assertIn("Mach Virtual Memory Statistics", report)
        self.assertRegex(report, r"Pages free:\s*\d+")


class SettingsTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        for key in ("_undo_file", "_dns_file", "_disabled_file"):
            p = patch.object(s, key, self.root / key)
            p.start()
            self.addCleanup(p.stop)
        self.defaults = {s._finder: {}, s._global: {}, s._dock: {"tilesize": 58}}
        self.dns = []
        self.items = []
        p = patch.object(s, "run", side_effect=self.execute)
        self.command = p.start()
        self.addCleanup(p.stop)

    def execute(self, args, **kwargs):
        if args[0] == s._defaults:
            domain = self.defaults[args[2]]
            if args[1] == "export":
                return plistlib.dumps(domain).decode()
            if args[1] == "delete":
                del domain[args[3]]
            else:
                self.assertEqual(args[1], "write")
                kind = {"-int": int, "-string": str, "-bool": lambda value: value == "true"}[args[4]]
                domain[args[3]] = kind(args[5])
            return ""
        if args[0] == s._networksetup:
            if args[1] == "-listallnetworkservices":
                return "Disabled services have stars\nWi-Fi\n*Offline\nUSB 10/100 LAN"
            if args[1] == "-getdnsservers":
                return "\n".join(self.dns) or "There aren't any DNS Servers set on Wi-Fi."
            if args[1] == "-setdnsservers":
                self.dns = [] if args[3] == "Empty" else args[3:]
                return ""
        if args[0] == "/usr/bin/osascript":
            if s._list_logins in args:
                return json.dumps(self.items)
            if s._set_login in args:
                if args[4] == "add":
                    self.items.append({"name": "Demo", "path": args[3], "hidden": args[5] == "hide"})
                else:
                    self.items.clear()
                return ""
            if "dark mode" in args[2]:
                if args[2].endswith("true"):
                    self.defaults[s._global]["AppleInterfaceStyle"] = "Dark"
                else:
                    self.defaults[s._global].pop("AppleInterfaceStyle", None)
                return ""
        self.fail(f"Unexpected command: {args}")

    def test_exact_restore(self):
        self.defaults[s._finder]["AppleShowAllFiles"] = "NO"
        initial = s.handle("options", {})
        self.assertEqual(set(initial["values"]), set(s.labels()))
        self.assertFalse(initial["values"]["hidden"])
        self.assertTrue(initial["values"]["desktop-icons"])
        chosen = {"extensions": True, "hidden": True, "taskbar-small": True, "app-theme": True}
        s.apply(chosen)
        self.assertEqual(self.defaults[s._dock]["tilesize"], 32)
        self.assertTrue(all(s.snapshot()[k] for k in chosen))
        undo = s.handle("options", {})["undo"]
        s.handle("undo", {"expected": undo})
        self.assertEqual(self.defaults[s._dock]["tilesize"], 58)
        self.assertEqual(self.defaults[s._finder]["AppleShowAllFiles"], "NO")
        self.assertEqual(self.defaults[s._global], {})
        self.assertFalse(s.handle("options", {})["undo"])

    def test_fresh_user_has_no_overrides(self):
        def absent(argv):
            self.assertEqual(argv[:2], [s._defaults, "export"])
            raise RuntimeError(f"defaults[108:32]\nDomain {argv[2]} does not exist")
        self.command.side_effect = absent
        state = s.handle("options", {})
        self.assertEqual(state["values"], {k: option.default for k, option in s._options.items()})
        self.assertTrue(state["manual"])

    def test_empty_export_requires_confirmation(self):
        self.command.side_effect = ["", RuntimeError("Domain com.apple.finder does not exist")]
        self.assertEqual(s._domain(s._finder), {})
        self.command.side_effect = ["", RuntimeError("Permission denied")]
        with self.assertRaisesRegex(RuntimeError, "Permission denied"):
            s._domain(s._finder)
        self.command.side_effect = [RuntimeError("Permission denied")]
        with self.assertRaisesRegex(RuntimeError, "Permission denied"):
            s._domain(s._global)

    def test_global_domain_alias(self):
        self.command.side_effect = [RuntimeError("Domain NSGlobalDomain does not exist"),
                                    plistlib.dumps({"AppleShowAllExtensions": True}).decode()]
        self.assertEqual(s._read(["extensions"]), {"extensions": True})
        self.command.assert_called_with([s._defaults, "export", "-g", "-"])

    def test_choice_roundtrip_keeps_custom_values_and_other_backups(self):
        self.defaults[s._global]["AppleHighlightColor"] = "0.181 0.2 0.100"
        self.defaults[s._global]["AppleAccentColor"] = 0
        initial = s.handle("options", {})["choices"]
        self.assertIsNone(initial["highlight"]["value"])
        self.assertEqual(initial["accent"]["value"], "red")
        self.assertEqual(initial["finder-view"]["value"], "default")
        chosen = {"highlight": "pink", "accent": "default", "finder-view": "columns", "dock-position": "left"}
        s.apply({"extensions": True})
        backup = self.root / "profile.json"
        result = s.apply({"finder-quit": True}, choices=chosen, backup=backup)
        change = s.handle("options", {})
        self.assertEqual(change["undo"], ["extensions"])
        self.assertEqual({k: opt["value"] for k, opt in change["choices"].items()}, chosen)
        self.assertNotIn("AppleAccentColor", self.defaults[s._global])
        self.assertEqual(self.defaults[s._dock]["orientation"], "left")
        s.undo_backup(backup, result["changed"])
        self.assertEqual(s.handle("options", {})["choices"], initial)
        self.assertEqual(self.defaults[s._global]["AppleHighlightColor"], "0.181 0.2 0.100")
        self.assertIs(type(self.defaults[s._global]["AppleAccentColor"]), int)
        self.assertTrue(s.snapshot()["extensions"])

    def test_reject_unsafe_choice_and_preserve_external_type_change(self):
        for choices in ([True], {"dock-position": "abc"}, {"accent": True}, {"hidden": "default"}):
            with self.assertRaises(ValueError):
                s.handle("apply", {"values": {}, "choices": choices})
        self.command.assert_not_called()
        s.apply({}, choices={"accent": "red"})
        self.defaults[s._global]["AppleAccentColor"] = False
        with self.assertRaisesRegex(ValueError, "outside"):
            s.handle("undo", {"expected": ["accent"]})
        self.assertIs(self.defaults[s._global]["AppleAccentColor"], False)

    def test_external_change_blocks_restore(self):
        s.apply({"taskbar-small": True})
        self.defaults[s._dock]["tilesize"] = 64
        with self.assertRaises(ValueError):
            s.handle("undo", {"expected": ["taskbar-small"]})
        self.assertEqual(self.defaults[s._dock]["tilesize"], 64)

    def test_rollback_on_failure(self):
        s.apply({"extensions": True})
        def commands(args):
            if args[1] == "write" and args[3] == "tilesize":
                raise RuntimeError("managed")
            return self.execute(args)
        self.command.side_effect = commands
        with self.assertRaisesRegex(RuntimeError, "managed"):
            s.apply({"hidden": True, "taskbar-small": True})
        self.assertNotIn("AppleShowAllFiles", self.defaults[s._finder])
        self.assertEqual(s._undo(True)["changed"], ["extensions"])
        s.handle("undo", {"expected": ["extensions"]})
        self.assertFalse(s.snapshot()["extensions"])

    def test_time_machine_requires_a_new_snapshot(self):
        first = "com.apple.TimeMachine.2026-12-30-010203.local"
        second = "com.apple.TimeMachine.2026-12-30-010304.local"
        self.command.side_effect = [first, "created", first + "\n" + second]
        self.assertEqual(s.handle("time_machine_snapshot", {}), [second])
        self.command.side_effect = [first, "created", first, first, first]
        with patch.object(s.time, "sleep"), self.assertRaises(RuntimeError):
            s.handle("time_machine_snapshot", {})

    def test_theme_automatic(self):
        self.defaults[s._global]["AppleInterfaceStyleSwitchesAutomatically"] = True
        with self.assertRaises(ValueError):
            s.apply({"app-theme": True})

    def test_no_arbitrary_actions(self):
        for action,args in [("apply", {"values":{"unknown":True}}), ("apply",{"values":{"hidden":1}}),
                            ("open", {"id":"file:///tmp"}), ("report",{"id":"echo"}), ("bogus",{})]:
            with self.assertRaises(ValueError):
                s.handle(action,args)
        self.command.assert_not_called()

    def test_dns_change_requires_valid_addresses_and_exact_snapshot(self):
        self.assertEqual(s._services(), ["Wi-Fi","USB 10/100 LAN"])
        self.assertEqual(s._change_dns("Wi-Fi", [], ["1.1.1.1","::1"])["undo"], [])
        for service, previous, current in [("Wi-Fi", [], []), ("Wi-Fi",self.dns,["Empty"]),
                                           ("Wi-Fi",self.dns,["--foo"]), ("Offline",self.dns,[])]:
            with self.assertRaises(ValueError):
                s._change_dns(service, previous, current)
        self.assertEqual(self.dns, ["1.1.1.1","::1"])
        self.assertFalse(s._change_dns("Wi-Fi", self.dns, [])["current"])

    def app(self, name):
        app = self.root / name
        (app / "Contents/MacOS").mkdir(parents=True)
        (app / "Contents/MacOS/Demo").touch()
        (app / "Contents/Info.plist").write_bytes(plistlib.dumps({
            "CFBundlePackageType":"APPL", "CFBundleIdentifier":"org.demo.App", "CFBundleExecutable":"Demo"}))
        return str(app)

    def test_login_item_roundtrip(self):
        path = self.app("Demo &'s.app")
        profile = self.root / "startup.xml"
        s.handle("startup_add", {"path":path})
        self.items[0]["hidden"] = True
        self.assertEqual(s._save_login_profile(profile)["saved"], 1)
        self.assertNotIn(path, profile.read_text())
        s._login_toggle(path, "org.demo.App", False)
        self.assertEqual(self.items, [])
        self.assertFalse(s._login_rows()[0]["enabled"])
        row, = s._login_preview(profile)["changes"]
        s._login_toggle(row["path"], row["id"], row["enabled"])
        self.assertTrue(self.items[0]["hidden"])
        self.assertFalse(s._login_preview(profile)["changes"])
        with self.assertRaises(ValueError):
            s._login_toggle(path, "different.id", False)

    def test_windows_profile_aliases_ignore_machine_specific_entries(self):
        profile = self.root / "startup.xml"
        profile.write_text('<clicknwin version="1"><app id="beam" enabled="1"/>'
                           '<app id="translate" enabled="0"/><app id="ear" enabled="1"/></clicknwin>')
        self.assertEqual(s._read_login_profile(profile), {
            "dev.clickn.softbeam": True, "io.github.jabrailkhalil.clickntranslate": False, "ear": True})
        profile.write_text('<clicknwin version="1"><app id="beam" enabled="1"/>'
                           '<app id="dev.clickn.softbeam" enabled="0"/></clicknwin>')
        with self.assertRaises(ValueError):
            s._read_login_profile(profile)
        profile.write_text('<startup version="1"><entry name="Demo"/></startup>')
        with self.assertRaisesRegex(ValueError, "machine-specific"):
            s._read_login_profile(profile)
        self.command.assert_not_called()

    def test_jobs_do_not_expose_secrets_or_treat_daemons_as_session_jobs(self):
        self.command.side_effect = ["PID\tStatus\tLabel\n123\t0\ttest.agent\n-\t0\ttest.idle"]
        agent = self.root / "test.plist"
        agent.write_bytes(plistlib.dumps({"Label": "test.agent", "ProgramArguments": ["demo", "secret"],
                                          "StartCalendarInterval": {"Hour": 8}}))
        (self.root / "broken.plist").write_bytes(b"<plist><")
        (self.root / "idle.plist").write_bytes(plistlib.dumps({"Label": "test.idle"}))
        with patch.object(s, "_job_dirs", ((self.root, "user"), (self.root, "daemon"))):
            jobs = s.handle("jobs", {})
        self.assertEqual(len(jobs), 4)
        self.assertNotIn("secret", json.dumps(jobs))
        self.assertEqual([j["state"] for j in jobs], ["running", None, "loaded", None])
        self.assertTrue(jobs[0]["scheduled"])
        self.command.assert_called_once_with(["/bin/launchctl", "list"])

    def test_crash_report_is_bounded_and_contains_no_file_contents(self):
        (self.root / "ignored.txt").touch()
        for i in range(110):
            (self.root / f"demo{i}.ips").write_text("secret")
        with patch.object(s, "_log_dirs", (self.root,)):
            report = s.handle("report", {"id": "crashes"})
        self.assertEqual(len(report.splitlines()), 100)
        self.assertNotIn("ignored", report)
        self.assertNotIn("secret", report)
        self.command.assert_not_called()

    def test_overview_allows_unavailable_hardware_fields(self):
        self.command.side_effect = ["{ sec = 100, usec = 2000 }", "1073741824",
                                    RuntimeError("unavailable"), "Chip", "4", "23A"]
        with patch.object(s.time, "time", return_value=125):
            data = s.handle("overview", {})
        self.assertEqual(data["uptime"], 25)
        self.assertEqual(data["model"], "")
        self.assertEqual(data["memory"], 1073741824)
        self.assertEqual(data["cpu"], "Chip")

    def test_pkg_review_confirmation_and_no_silent_install(self):
        pkg = self.root.resolve() / "App ' &.pkg"
        pkg.write_bytes(b"fixture")
        self.command.side_effect = ["Publisher", "", ""]
        preview = s.handle("pkg_review", {"path": str(pkg)})
        self.assertEqual(preview["signature"], "Publisher")
        token = preview["token"]
        with self.assertRaises(ValueError):
            s.handle("pkg_open", {"token": token, "confirmed": 1})
        s.handle("pkg_open", {"token": token, "confirmed": True})
        with self.assertRaises(ValueError):
            s.handle("pkg_open", {"token": token, "confirmed": True})
        self.assertEqual([call.args[0] for call in self.command.call_args_list], [
            ["/usr/sbin/pkgutil", "--check-signature", str(pkg)],
            ["/usr/sbin/spctl", "--assess", "--type", "install", str(pkg)],
            ["/usr/bin/open", "-a", "/System/Library/CoreServices/Installer.app", str(pkg)]])

    def test_pkg_block_untrusted_changed_or_expired(self):
        pkg = self.root.resolve() / "Test.pkg"
        pkg.write_bytes(b"fixture")
        self.command.side_effect = ["publisher", RuntimeError("refused"), "publisher", "", "publisher", ""]
        with self.assertRaises(RuntimeError):
            s._review_pkg(pkg)
        token = s._review_pkg(pkg)["token"]
        pkg.write_bytes(b"swapped file")
        with self.assertRaises(ValueError):
            s._open_pkg(token, True)
        token = s._review_pkg(pkg)["token"]
        with patch.object(s.time, "monotonic", return_value=s.time.monotonic() + 301), \
                self.assertRaises(ValueError):
            s._open_pkg(token, True)
        self.assertEqual(self.command.call_count, 6)

    def test_profile_only_matches_unique_installed_bundles(self):
        profile = self.root / "startup.xml"
        profile.write_text('<clicknwin version="1"><app id="org.demo.App" enabled="1"/></clicknwin>')
        with patch.object(s, "_app_folders", (self.root,)):
            self.assertEqual(s._login_preview(profile)["skipped"], ["org.demo.App"])
            path = self.app("Demo.app")
            self.assertEqual(s._login_preview(profile)["changes"][0]["path"], path)
            self.app("Double.app")
            self.assertEqual(s._login_preview(profile)["changes"], [])
        self.assertFalse(self.items)

    def test_untrusted_login_xml(self):
        profile = self.root / "startup.xml"
        item = '<app id="demo" enabled="1"/>'
        for bad in ["<!DOCTYPE app>", item + item, '<app id="/tmp/a" enabled="1"/>',
                    '<app id="demo" enabled="true"/>', '<app id="demo" path="/a" enabled="1"/>', "x"*32768]:
            profile.write_text('<clicknwin version="1">' + bad + '</clicknwin>')
            with self.assertRaises(ValueError):
                s._read_login_profile(profile)
        self.command.assert_not_called()
