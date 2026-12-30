"""Offline release fixtures. Never invoke curl, open a page or touch user preferences."""
import json
import plistlib
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from backend import updates, worker


def release(tag, arch="arm64", **changes):
    return {"tag_name": tag, "prerelease": False, "draft": False, "assets": [{
        "state": "uploaded", "name": f"cliknwin-macOS-{arch}.zip", "size": 1234,
        "browser_download_url": "https://untrusted.invalid/file"}],
        "html_url": "https://untrusted.invalid/page", **changes}


def response(*rows):
    return json.dumps(rows) + "200"


class ReleaseFilter(unittest.TestCase):
    def test_numeric_order_and_shared_tag(self):
        rows = [release("macos-v0.1.0"), release("v0.23.0"), release("macos-v0.9.9"),
                release("v0.40.0", "x86_64")]
        self.assertEqual(updates.select_release(rows[:1], "arm64"), "macos-v0.1.0")
        self.assertEqual(updates.select_release(rows, "arm64"), "v0.23.0")
        self.assertEqual(updates.select_release(rows, "x86_64"), "v0.40.0")

    def test_stable_and_compatible_only(self):
        rows = [release("v1.0.0", prerelease=True), release("v2.0.0", draft=True),
                release("v3.0.0", "x86_64"), release("macos-v9.0.0", assets=[]),
                release("v1.3.0", assets=[dict(state="uploaded", name="cliknwin-setup.msi", size=7000)]),
                release("v1.3.1", assets=[dict(state="uploaded", name="cliknwin-portable.zip", size=7000)]),
                release("v1.3.2", assets=[dict(state="uploaded", name="Shifrus-macos-universal.zip", size=7)])]
        for bad in ({"state":"new"}, {"size":0}, {"size":True}, {"name":"cliknwin-macOS-arm64.zip.exe"}):
            row = release("v1.0.0")
            row["assets"][0].update(bad)
            rows.append(row)
        for tag in ("macos-v9.2.1/../file", "Windows-v1.2.3", "v1.0.0-rc.2", "v2.3.4+5", "v01.0.0",
                    "v9", "v1.2.3\n", "v1.2.3#extra", "v1.2.3?redirect", "v1.2.3%2F", None, ["v2.0.0"]):
            rows.append(release(tag))
        self.assertEqual(updates.select_release(rows, "arm64"), "")


class ReleaseWorkflow(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.prefs = self.root / "prefs.json"
        self.rows = [release("v0.24.0")]
        updates.installed.cache_clear()
        self.addCleanup(updates.installed.cache_clear)
        self.mock(updates, "_PREFS", self.prefs)
        self.mock(worker, "HISTORY", self.root / "journal.json")
        self.mock(updates, "architecture", return_value="arm64")
        self.now = self.mock(updates.time, "time", return_value=1800000000)
        self.run = self.mock(updates, "run", side_effect=lambda *a, **k: response(*self.rows))

    def mock(self, module, name, *args, **kwargs):
        p = patch.object(module, name, *args, **kwargs)
        self.addCleanup(p.stop)
        return p.start()

    def enable(self):
        return updates.handle("automatic", {"enabled": True})

    def check(self):
        return worker.dispatch("release.check", {"confirmed": True})

    def startup(self):
        return worker.dispatch("release.startup", {})

    def test_bundle_version_is_the_single_source_of_truth(self):
        state = updates.handle("status", {})
        self.assertEqual(state["current"], "0.23.0")
        for tag in ("macos-v0.1.0", "v0.23.0"):
            self.rows = [release(tag)]
            self.assertEqual(self.check()["status"], "current")
            with self.assertRaises(ValueError):
                updates.handle("open", {"tag":tag})
        # A new bundle can ship without updating any frontend or backend constant.
        info = self.root / "Info.plist"
        info.write_bytes(plistlib.dumps({"CFBundleShortVersionString":"0.22.9"}))
        self.mock(updates, "_INFO", info)
        updates.installed.cache_clear()
        self.assertEqual(self.check()["status"], "available")

    def test_default_and_corrupt_preferences_never_grant_consent(self):
        self.assertFalse(self.startup()["automatic"])
        self.assertFalse(self.prefs.exists())
        self.assertFalse(worker.HISTORY.exists())
        for data in ("{", "[]", '{"automatic":1}', '{"automatic":"true"}'):
            self.prefs.write_text(data, encoding="utf-8")
            self.assertFalse(self.startup()["automatic"])
        for args in ({}, {"confirmed":"true"}, {"confirmed":1}):
            with self.assertRaises(ValueError):
                updates.handle("check", args)
        with self.assertRaises(ValueError):
            updates.handle("automatic", {"enabled":1})
        self.run.assert_not_called()

    def test_one_off_check_has_no_automatic_side_effect(self):
        state = self.check()
        self.assertFalse(state["automatic"])
        self.assertFalse(state["notify"])
        self.assertEqual(state["status"], "available")
        self.assertEqual(state["tag"], "v0.24.0")
        self.startup()
        self.run.assert_called_once()
        cmd = self.run.call_args.args[0]
        self.assertEqual(cmd[:2], ["/usr/bin/curl", "--disable"])
        self.assertEqual(cmd[-1], "https://api.github.com/repos/jabrailkhalil/clicknwin/releases?per_page=100&page=1")
        self.assertFalse(set(cmd) & {"--location", "-L", "--insecure", "-k", "--user", "-u"})
        self.assertNotIn("untrusted", self.prefs.read_text(encoding="utf-8"))
        with self.assertRaises(ValueError):
            updates.handle("open", {"tag":"v0.25.0"})
        with self.assertRaises(ValueError):
            updates.handle("open", {"tag":"v0.24.0/../../other"})
        self.run.assert_called_once()
        self.assertTrue(updates.handle("open", {"tag":state["tag"]}))
        self.assertEqual(self.run.call_args.args[0], ["/usr/bin/open",
            "https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.24.0"])

    def test_snooze_skip_and_restore(self):
        self.enable()
        self.run.assert_not_called()
        state = self.startup()
        self.assertTrue(state["notify"])
        tag = {"tag":state["tag"]}
        self.now.return_value += 7200
        self.assertTrue(updates.handle("later", tag)["later"])
        self.now.return_value += 86399
        self.assertFalse(self.startup().get("notify"))
        self.run.assert_called_once()
        self.now.return_value += 1
        self.assertTrue(self.startup()["notify"])
        self.assertTrue(updates.handle("skip", tag)["skipped"])
        self.now.return_value += 86400
        self.assertFalse(self.startup()["notify"])
        self.assertTrue(self.check()["skipped"])
        self.assertFalse(updates.handle("restore", tag)["skipped"])
        updates.handle("skip", tag)
        self.rows = [release("macos-v0.24.0")]
        self.now.return_value += 86400
        self.assertFalse(self.startup()["notify"])
        self.rows = [release("v0.25.0")]
        self.now.return_value += 86400
        self.assertTrue(self.startup()["notify"])
        with self.assertRaises(ValueError):
            updates.handle("skip", tag)

    def test_offline_failure_is_rate_limited_but_manual_retry_is_allowed(self):
        self.enable()
        self.run.side_effect = subprocess.TimeoutExpired("private details", 3)
        state = self.startup()
        self.assertEqual(state["status"], "error")
        self.assertFalse(state["notify"])
        self.assertNotIn("private details", str(state))
        self.now.return_value += 86399
        self.startup()
        self.run.assert_called_once()
        self.run.side_effect = None
        self.run.return_value = response()
        self.assertEqual(self.check()["status"], "empty")
        self.assertEqual(self.run.call_count, 2)

    def test_can_revoke_consent_mid_check(self):
        def wait(*args, **kwargs):
            self.assertFalse(self.startup().get("notify"))
            updates.handle("automatic", {"enabled":False})
            return response(*self.rows)
        self.run.side_effect = wait
        self.enable()
        self.assertFalse(self.startup()["notify"])
        self.now.return_value += 86400
        self.assertFalse(self.startup()["automatic"])
        self.run.assert_called_once()

    def test_last_known_release_does_not_disguise_failed_checks(self):
        self.enable()
        known = self.startup()
        for _ in range(2):
            self.now.return_value += 86400
            self.run.side_effect = subprocess.TimeoutExpired("private details", 3)
            offline = self.startup()
            self.assertEqual(offline["status"], "error")
            self.assertFalse(offline["notify"])
            self.assertEqual(offline["cached"], known["last"])
            self.assertEqual(offline["tag"], known["tag"])
            self.assertNotIn("private", self.prefs.read_text())
        self.run.side_effect = None
        self.assertRaises(ValueError, updates.handle, "skip", {"tag":known["tag"]})
        self.assertRaises(ValueError, updates.handle, "open", {"tag":"v0.24.0?redirect"})
        self.assertTrue(updates.handle("open", {"tag":known["tag"]}))
        self.assertEqual(self.run.call_args.args[0], ["/usr/bin/open",
            "https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.24.0"])
        self.run.return_value = response()
        self.assertEqual(self.check()["cached"], 0)
        self.assertRaises(ValueError, updates.handle, "open", {"tag":known["tag"]})

    def test_old_or_corrupt_cache_never_offers_a_release(self):
        for changes in ({"arch":"x86_64"}, {"known":"v0.22.0"}, {"known":"v0.24.0/../"},
                        {"known":None}, {"verified":True}, {"verified":self.now.return_value + 30}):
            data = dict(last=self.now.return_value, verified=self.now.return_value - 86400, arch="arm64",
                        known="v0.24.0", tag=None)
            self.prefs.write_text(json.dumps({**data, **changes}))
            state = updates.handle("status", {})
            self.assertEqual((state["cached"], state["tag"]), (0, ""))
            self.assertRaises(ValueError, updates.handle, "open", {"tag":"v0.24.0"})
        self.run.assert_not_called()

    def test_pagination_and_http_errors(self):
        self.run.side_effect = [response(*([release("v5.0.0", assets=[])] * 100)),
                                response(release("macos-v0.30.0"))]
        self.assertEqual(self.check()["tag"], "macos-v0.30.0")
        self.assertTrue(self.run.call_args.args[0][-1].endswith("&page=2"))
        for payload in ("[]302", "[]403", "{}200", "[0]200", "bad200"):
            self.run.side_effect = [payload]
            self.assertEqual(self.check()["status"], "error")
