"""Only local callers may use this service. Compiles it into a temporary folder; nothing live is touched.
    python tests/test_local_only.py
"""
import http.client
import socket
import subprocess
import tempfile
import time
import unittest
from pathlib import Path

CSC = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
FOREIGN = ["https://evil.example", "http://localhost.evil.example", "http://127.0.0.1.evil.example", "null"]
LOCAL = ["http://127.0.0.1:5173", "http://localhost:3000", "http://tauri.localhost", "tauri://localhost"]


SOURCE = Path(__file__).parents[1] / "builtin-router" / "CloudRouterProxy.cs"
POST_PATH = "/v1/chat/completions"


def arguments(root, port):
    (root / "cloud_tiers.json").write_text('{"tiers": []}')
    return ["--port", str(port), "--config", str(root / "cloud_tiers.json"), "--log", str(root / "r.log"),
            "--metrics", str(root / "m.json")]


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


class LocalOnly(unittest.TestCase):
    """A page on the internet must not be able to use this service from the owner's browser."""

    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        root = Path(cls.tmp.name)
        exe = root / "service.exe"
        subprocess.run([CSC, "/nologo", "/target:exe", f"/out:{exe}", "/r:System.Web.Extensions.dll", str(SOURCE)],
                       check=True, capture_output=True)
        cls.port = free_port()
        cls.process = subprocess.Popen([str(exe), *arguments(root, cls.port)], stdout=subprocess.DEVNULL,
                                       stderr=subprocess.DEVNULL)
        for _ in range(100):
            try:
                if cls.ask("GET", "/health")[0] == 200:
                    return
            except OSError:
                time.sleep(0.1)
        raise RuntimeError("the service did not start")

    @classmethod
    def tearDownClass(cls):
        cls.process.kill()
        cls.process.wait()
        cls.tmp.cleanup()

    @classmethod
    def ask(cls, method, path, **headers):
        connection = http.client.HTTPConnection("127.0.0.1", cls.port, timeout=10)
        try:
            body = b"{}" if method == "POST" else None
            if body:
                headers.setdefault("Content-Type", "text/plain")  # what a page can send without a preflight
            connection.request(method, path, body=body, headers=headers)
            reply = connection.getresponse()
            reply.read()
            return reply.status, {k.lower(): v for k, v in reply.getheaders()}
        finally:
            connection.close()

    def test_foreign_pages_are_refused_before_anything_runs(self):
        for origin in FOREIGN:
            for method, path in [("GET", "/health"), ("POST", POST_PATH), ("OPTIONS", POST_PATH)]:
                status, headers = self.ask(method, path, Origin=origin)
                self.assertEqual(status, 403, f"{method} {path} from {origin}")
                self.assertNotIn("access-control-allow-origin", headers)

    def test_local_callers_still_work_and_no_wildcard_is_sent(self):
        for origin in [None, *LOCAL]:
            status, headers = self.ask("GET", "/health", **({"Origin": origin} if origin else {}))
            self.assertEqual(status, 200, origin)
            self.assertNotEqual(headers.get("access-control-allow-origin"), "*")

    def test_a_rebound_hostname_is_refused(self):
        self.assertNotEqual(self.ask("GET", "/health", Host="evil.example")[0], 200)


if __name__ == "__main__":
    unittest.main()
