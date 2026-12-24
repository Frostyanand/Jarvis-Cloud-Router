"""STOP.bat must end this module's router even with no PID file. Its port belongs to Windows (HTTP.sys, PID 4),
so it cannot be found by port. Runs a copy of stop.ps1 in a temporary folder; nothing live is touched.
    python tests/test_stop_script.py
"""
import shutil
import subprocess
import tempfile
import time
import unittest
from pathlib import Path

STOP = Path(__file__).parents[1] / "scripts" / "stop.ps1"
STAND_IN = r"C:\Windows\System32\PING.EXE"  # any program that stays running; the script only sees its name and path


def module_copy(root):
    for folder in ("scripts", "bin", "logs"):
        (root / folder).mkdir()
    shutil.copy(STOP, root / "scripts" / "stop.ps1")
    # point the script's other check (the FreeLLMAPI gateway, port 3001 by default) at a port nothing uses
    (root / "logs" / "freellmapi.port").write_text("1")
    shutil.copy(STAND_IN, root / "bin" / "cloud-router.exe")
    return root


def run_router(root):
    return subprocess.Popen([str(root / "bin" / "cloud-router.exe"), "-n", "120", "127.0.0.1"], stdout=subprocess.DEVNULL)


def stop(root):
    subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(root / "scripts" / "stop.ps1")],
                   check=True, capture_output=True, timeout=90)
    time.sleep(0.5)


class StopScript(unittest.TestCase):
    def test_it_stops_its_own_router_without_a_pid_file_and_leaves_other_copies(self):
        with tempfile.TemporaryDirectory() as mine, tempfile.TemporaryDirectory() as theirs:
            mine, theirs = module_copy(Path(mine)), module_copy(Path(theirs))
            own, other = run_router(mine), run_router(theirs)
            try:
                time.sleep(0.5)
                stop(mine)
                self.assertIsNotNone(own.poll(), "this module's router is still running")
                self.assertIsNone(other.poll(), "a router from another folder was stopped")
            finally:
                for p in (own, other):
                    p.kill()
                    p.wait()


if __name__ == "__main__":
    unittest.main()
