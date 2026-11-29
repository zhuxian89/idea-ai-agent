"""Loopback fixture that behaves like a signed-in standalone backend for screenshots."""
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path.startswith("/?ide_token="):
            self.send_response(303)
            self.send_header("Set-Cookie", "fixture=yes; Path=/; HttpOnly")
            self.send_header("Location", "/")
            self.end_headers()
            return
        body = b"<html><body style='font:16px sans-serif;margin:40px'>Workbench fixture</body></html>"
        self.send_response(200 if self.headers.get("Cookie") == "fixture=yes" else 401)
        self.send_header("Content-Type", "text/html")
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass


ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1])), Handler).serve_forever()
