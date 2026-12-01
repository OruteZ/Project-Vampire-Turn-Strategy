# Serves tools/vfx to the browser pane and saves baked flipbooks the page POSTs (docs/dev/vfx.md).
import argparse, http.server, os, urllib.parse

ap = argparse.ArgumentParser()
ap.add_argument("--port", type=int, default=8765)
ap.add_argument("--out", required=True)
args = ap.parse_args()
root = os.path.dirname(os.path.abspath(__file__))
out = os.path.abspath(args.out)


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *a, **k):
        super().__init__(*a, directory=root, **k)

    def do_POST(self):
        name = os.path.basename(urllib.parse.parse_qs(urllib.parse.urlparse(self.path).query).get("name", [""])[0])
        if not name.endswith(".png"):
            self.send_error(400, "name must be a .png file name")
            return
        os.makedirs(out, exist_ok=True)
        with open(os.path.join(out, name), "wb") as f:
            f.write(self.rfile.read(int(self.headers["Content-Length"])))
        self.send_response(200)
        self.end_headers()
        self.wfile.write(os.path.join(out, name).encode())


http.server.ThreadingHTTPServer(("127.0.0.1", args.port), Handler).serve_forever()
