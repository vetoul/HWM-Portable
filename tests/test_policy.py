import importlib.util
import tempfile
import unittest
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

    def run_policy(self, mode, seconds=0):
        config = {"CpuPercent": 150, "TargetMiB": 2048}
        return policy.apply(self.folder, self.folder / "state.json", mode, config, seconds)

    def test_sign_in_restricts_the_whole_slice(self):
        self.assertEqual(self.run_policy("desktop"), ("150000 100000", str(2**31)))
        self.assertEqual(self.run_policy("server"), ("max 100000", "max"))
        self.assertEqual(self.run_policy("desktop"), ("150000 100000", str(2**31)))

    def test_expired_server_lease_restores_windows_priority(self):
        self.run_policy("server")
        self.assertEqual(self.run_policy("expire", 60)[1], "max")
        self.assertEqual(self.run_policy("expire", 100)[1], str(2**31))

    def test_tighter_admin_limits_are_preserved(self):
        self.assertEqual(policy.limits("8000 50000", "4096", 2048, 150), ("8000 50000", "4096"))

    def test_drift_does_not_get_overwritten(self):
        self.run_policy("desktop")
        (self.folder / "memory.high").write_text("8192")
        with self.assertRaises(RuntimeError):
            self.run_policy("server")
        self.assertEqual(policy.read_limits(self.folder)[1], "8192")


if __name__ == "__main__":
    unittest.main()
