"""Exercise the actual macOS defaults binary only on ephemeral hosted Macs."""

import os
import sys
import tempfile
import unittest
import uuid
from dataclasses import replace
from pathlib import Path
from unittest.mock import patch

from backend import settings


@unittest.skipUnless(
    sys.platform == "darwin" and os.environ.get("GITHUB_ACTIONS") == "true"
    and os.environ.get("RUNNER_ENVIRONMENT") == "github-hosted",
    "Requires an ephemeral GitHub-hosted macOS runner",
)
class HostedPreferenceTests(unittest.TestCase):
    def test_isolated_default_values_apply_read_and_undo(self):
        # Never pass a system preference domain to a mutating command. The
        # fixture uses the same keys and value types in its own unique domain.
        domain = "dev.clicknwin.tests." + uuid.uuid4().hex
        choices = {k: replace(v, domain=domain) for k, v in settings._choices.items()}
        options = {k: replace(v, domain=domain) for k, v in settings._options.items()}
        run = settings.run

        def isolated(argv, **kwargs):
            self.assertEqual(argv[0], "/usr/bin/defaults")
            self.assertIn(argv[1], ("read", "write", "delete", "export"))
            self.assertEqual(argv[2], domain)
            return run(argv, **kwargs)

        with tempfile.TemporaryDirectory() as work, patch.object(settings, "run", isolated), \
                patch.object(settings, "_options", options), patch.object(settings, "_choices", choices), \
                patch.object(settings, "_global", domain), \
                patch.object(settings, "_undo_file", Path(work) / "before.json"):
            # The first seed keeps this domain present even when all other
            # overrides are removed. A failed assertion still runs cleanup.
            isolated([settings._defaults, "write", domain, "tilesize", "-int", "58"])
            try:
                isolated([settings._defaults, "write", domain, "AppleShowAllFiles", "-string", "NO"])
                isolated([settings._defaults, "write", domain, "orientation", "-string", "right"])
                isolated([settings._defaults, "write", domain, "AppleAccentColor", "-int", "0"])
                initial = settings._domain(domain)
                self.assertEqual(initial["tilesize"], 58)
                self.assertNotIn("AppleShowAllExtensions", initial)
                before = settings.handle("options", {})
                self.assertFalse(before["values"]["hidden"])
                self.assertEqual(before["choices"]["accent"]["value"], "red")
                flags = {"extensions": True, "taskbar-small": True, "hidden": True}
                selected = {"dock-position": "left", "finder-view": "columns",
                            "accent": "default", "highlight": "purple"}
                change = settings.handle("apply", {"values": flags, "choices": selected})
                self.assertCountEqual(change["changed"], [*flags, *selected])
                state = settings.handle("options", {})
                self.assertEqual({k: state["values"][k] for k in flags}, flags)
                self.assertEqual({k: state["choices"][k]["value"] for k in selected}, selected)
                actual = settings._domain(domain)
                self.assertEqual(actual["tilesize"], 32)
                self.assertIs(actual["AppleShowAllExtensions"], True)
                self.assertEqual(actual["FXPreferredViewStyle"], "clmv")
                self.assertNotIn("AppleAccentColor", actual)
                restored = settings.handle("undo", {"expected": state["undo"]})
                self.assertCountEqual(restored["changed"], change["changed"])
                self.assertEqual(settings._domain(domain), initial)
                self.assertEqual(settings.handle("options", {}), before)
            finally:
                isolated([settings._defaults, "delete", domain])
