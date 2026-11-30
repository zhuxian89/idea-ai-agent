"""Loopback fixture that behaves like a signed-in standalone backend for screenshots."""
import sys
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ATTACHMENT = "/p/test/api/file?raw=1&download=1&path=fixture.bin"

class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path.startswith("/?ide_token="):
            self.send_response(303)
            self.send_header("Set-Cookie", "fixture=yes; Path=/; HttpOnly")
            self.send_header("Location", "/")
            self.end_headers()
            return
        if self.path == ATTACHMENT and self.headers.get("Cookie") == "fixture=yes":
            self.send_response(200)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Content-Disposition", 'attachment; filename="fixture.bin"')
            self.send_header("Content-Length", str(256 * 16384))
            self.end_headers()
            try:
                for _ in range(256):
                    self.wfile.write(bytes(16384))
                    time.sleep(.05)
            except (BrokenPipeError, ConnectionResetError, ConnectionAbortedError):
                pass  # The screenshot scenario cancels this transfer.
            return
        body = (f"<html><body style='font:16px sans-serif;margin:40px'>Workbench fixture "
                f"<a download href='{ATTACHMENT}'>Download fixture</a></body></html>").encode()
        self.send_response(200 if self.headers.get("Cookie") == "fixture=yes" else 401)
        self.send_header("Content-Type", "text/html")
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass


ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1])), Handler).serve_forever()
