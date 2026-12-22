"""The Gemini dialect must pass images and the reply schema through. No real provider or key is used.

Compiles the router into a temporary folder, points one tier at a local stand-in, and reads what arrives.
    python tests/test_gemini_payload.py
"""
import json
import socket
import subprocess
import tempfile
import threading
import time
import unittest
import urllib.error
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

CSC = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
SOURCE = Path(__file__).parents[1] / "builtin-router" / "CloudRouterProxy.cs"
PNG = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII="
ARRIVED = []


class Upstream(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        ARRIVED.append(json.loads(self.rfile.read(int(self.headers["content-length"]))))
        body = json.dumps({"candidates": [{"content": {"parts": [{"text": "{}"}]}, "finishReason": "STOP"}]}).encode()
        self.send_response(200)
        self.send_header("content-type", "application/json")
        self.send_header("content-length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


class GeminiPayload(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        root = Path(cls.tmp.name)
        exe = root / "router.exe"
        subprocess.run([CSC, "/nologo", "/target:exe", f"/out:{exe}", "/r:System.Web.Extensions.dll", str(SOURCE)],
                       check=True, capture_output=True)
        cls.upstream = ThreadingHTTPServer(("127.0.0.1", 0), Upstream)
        threading.Thread(target=cls.upstream.serve_forever, daemon=True).start()
        config = root / "cloud_tiers.json"
        config.write_text(json.dumps({"tiers": [{
            "id": "g", "name": "g", "provider": "gemini", "dialect": "gemini", "model": "gemini-test",
            "api_key": "not-a-real-key", "base_url": f"http://127.0.0.1:{cls.upstream.server_port}"}]}))
        cls.port = free_port()
        cls.router = subprocess.Popen([str(exe), "--port", str(cls.port), "--config", str(config),
                                       "--log", str(root / "router.log")],
                                      stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(100):
            try:
                urllib.request.urlopen(f"http://127.0.0.1:{cls.port}/health", timeout=1)
                return
            except OSError:
                time.sleep(0.1)
        raise RuntimeError("router did not start")

    @classmethod
    def tearDownClass(cls):
        cls.router.kill()
        cls.router.wait()
        cls.upstream.shutdown()
        cls.tmp.cleanup()

    def ask(self, content, **extra):
        ARRIVED.clear()
        body = {"model": "gemini-test", "messages": [{"role": "user", "content": content}], **extra}
        request = urllib.request.Request(f"http://127.0.0.1:{self.port}/v1/chat/completions",
                                         json.dumps(body).encode(), {"content-type": "application/json",
                                                                     "X-Router-Compress": "off"})
        try:
            with urllib.request.urlopen(request, timeout=30) as reply:
                return reply.status
        except urllib.error.HTTPError as error:
            return error.code

    def parts(self):
        return ARRIVED[-1]["contents"][-1]["parts"]

    def test_text_only_is_unchanged(self):
        self.assertEqual(self.ask("hello one"), 200)
        self.assertEqual(self.parts(), [{"text": "hello one"}])
        self.assertNotIn("responseMimeType", ARRIVED[-1]["generationConfig"])

    def test_an_inline_image_arrives(self):
        self.assertEqual(self.ask([{"type": "text", "text": "what is this"},
                                   {"type": "image_url", "image_url": {"url": "data:image/png;base64," + PNG}}]), 200)
        self.assertIn({"inline_data": {"mime_type": "image/png", "data": PNG}}, self.parts())
        self.assertIn({"text": "what is this"}, self.parts())

    def test_a_remote_image_is_refused_not_dropped(self):
        status = self.ask([{"type": "image_url", "image_url": {"url": "https://example.com/a.png"}}])
        self.assertGreaterEqual(status, 400)
        self.assertEqual(ARRIVED, [])

    def test_the_reply_schema_arrives(self):
        schema = {"type": "object", "additionalProperties": False, "required": ["a"],
                  "properties": {"a": {"type": "string", "enum": ["x"]}}}
        self.assertEqual(self.ask("schema two", response_format={
            "type": "json_schema", "json_schema": {"name": "turn", "schema": schema}}), 200)
        config = ARRIVED[-1]["generationConfig"]
        self.assertEqual(config["responseMimeType"], "application/json")
        self.assertEqual(config["responseSchema"], {"type": "object", "required": ["a"],
                                                    "properties": {"a": {"type": "string", "enum": ["x"]}}})

    def test_plain_json_mode_sets_the_mime_type(self):
        self.assertEqual(self.ask("json three", response_format={"type": "json_object"}), 200)
        self.assertEqual(ARRIVED[-1]["generationConfig"]["responseMimeType"], "application/json")


if __name__ == "__main__":
    unittest.main()
