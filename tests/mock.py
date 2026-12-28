from http.server import BaseHTTPRequestHandler, HTTPServer
import json


class Ollama(BaseHTTPRequestHandler):
    def do_GET(self):
        assert self.path == "/api/tags"
        self.send_response(200)
        self.end_headers()
        self.wfile.write(b'{"models":[{"name":"test:1b"},{"name":"test:cloud"}]}')

    def do_POST(self):
        assert self.path == "/api/chat"
        data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        assert data["model"] == "test:1b"
        assert data["messages"][-1] == {"role": "user", "content": "Hello"}
        self.send_response(200)
        self.end_headers()
        self.wfile.write(b'{"message":{"content":"Hi"},"done":false}\n')
        self.wfile.write(b'{"message":{"content":"!"},"done":true}\n')


HTTPServer(("127.0.0.1", 11434), Ollama).serve_forever()
