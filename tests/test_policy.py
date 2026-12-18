import importlib.util
import tempfile
import unittest
from unittest.mock import patch
from pathlib import Path

spec = importlib.util.spec_from_file_location("policy", Path(__file__).parents[1] / "guest/policy.py")
policy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(policy)


class BudgetTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        (self.folder / "cpu.max").write_text("max 100000")
        (self.folder / "memory.high").write_text("max")
        self.drop_in = self.folder / "budget.conf"
        self.reloads = 0

    def reload_units(self, *_):
        self.reloads += 1
        text = self.drop_in.read_text() if self.drop_in.exists() else ""
        controls = dict(line.split("=", 1) for line in text.splitlines() if "=" in line)
        quota = "max" if "CPUQuota" not in controls else int(controls["CPUQuota"].strip("%")) * 1000
        (self.folder / "cpu.max").write_text(f"{quota} 100000")
        (self.folder / "memory.high").write_text(controls.get("MemoryHigh", "max"))

    def run_policy(self, mode, seconds=0):
        config = {"CpuPercent": 150, "TargetMiB": 2048}
        return policy.apply(self.folder, self.folder / "state.json", mode, config, seconds,
                            self.drop_in, self.reload_units)

    def test_sign_in_restricts_the_whole_slice(self):
        self.assertEqual(self.run_policy("desktop"), ("150000 100000", str(2**31)))
        self.assertEqual(self.run_policy("server"), ("max 100000", "max"))
        self.assertEqual(self.run_policy("desktop"), ("150000 100000", str(2**31)))

    def test_expired_server_lease_restores_windows_priority(self):
        self.run_policy("server")
        self.assertEqual(self.run_policy("expire", 60)[1], "max")
        self.assertEqual(self.run_policy("expire", 100)[1], str(2**31))

    def test_new_unit_reload_preserves_limits_and_renewals_skip_reload(self):
        budget = self.run_policy("desktop")
        self.reload_units()
        self.assertEqual(self.run_policy("desktop"), budget)
        self.assertEqual(self.reloads, 2)
        self.run_policy("restore")
        self.assertFalse(self.drop_in.exists())
        self.assertEqual(policy.read_limits(self.folder), ("max 100000", "max"))

    def test_mismatched_readback_reverts_the_runtime_file(self):
        with self.assertRaisesRegex(RuntimeError, "readback"):
            policy.apply(self.folder, self.folder / "state.json", "desktop",
                         {"TargetMiB": 1024, "CpuPercent": 100}, 0, self.drop_in, lambda *_: None)
        self.assertFalse(self.drop_in.exists())

    @patch.object(policy.subprocess, "run")
    def test_updates_a_running_slice_without_overwriting_concurrent_changes(self, reload):
        before = policy.read_limits(self.folder)
        target = ("100000 100000", "1073741824")
        policy.reload_units(self.folder, before, target)
        self.assertEqual(policy.read_limits(self.folder), target)
        (self.folder / "memory.high").write_text("8192")
        policy.reload_units(self.folder, target, before)
        self.assertEqual(policy.read_limits(self.folder), ("max 100000", "8192"))
        self.assertEqual(reload.call_count, 2)

    def test_does_not_adopt_an_existing_drop_in(self):
        self.drop_in.write_text("owned by administrator")
        with self.assertRaises(RuntimeError):
            self.run_policy("desktop")
        self.assertEqual(self.drop_in.read_text(), "owned by administrator")

    def test_tighter_admin_limits_are_preserved(self):
        self.assertEqual(policy.limits("8000 50000", "4096", 2048, 150), ("8000 50000", "4096"))
        self.assertIsNone(policy.render(("8000 50000", "4096"), ("8000 50000", "4096"), 150))

    def test_drift_does_not_get_overwritten(self):
        self.run_policy("desktop")
        (self.folder / "memory.high").write_text("8192")
        with self.assertRaises(RuntimeError):
            self.run_policy("server")
        self.assertEqual(policy.read_limits(self.folder)[1], "8192")


if __name__ == "__main__":
    unittest.main()
