# Local preview server for the portfolio folder. It answers the Unity WebGL
# build correctly by adding the gzip content-encoding header to .gz files.
# Usage: python3 serve_gz.py   then open http://127.0.0.1:8766/
# (Note: no colon after the word gzip in line 2 above - Python reads "coding:" in
# the first two lines as a source-encoding declaration and refuses to run.)
import http.server, os, sys
ROOT=os.path.dirname(os.path.abspath(__file__))
class H(http.server.SimpleHTTPRequestHandler):
    def __init__(self,*a,**k):
        super().__init__(*a, directory=ROOT, **k)
    def guess_type(self, path):
        if path.endswith(".gz"):
            return "application/octet-stream"
        return super().guess_type(path)
    def end_headers(self):
        p = self.path.split("?")[0].lower()
        if p.endswith(".gz"):
            self.send_header("Content-Encoding", "gzip")
        self.send_header("Cache-Control", "no-store")
        super().end_headers()
    def log_message(self,*a): pass
http.server.ThreadingHTTPServer(("127.0.0.1",8766),H).serve_forever()
