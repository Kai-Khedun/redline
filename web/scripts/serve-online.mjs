// Serves the online copy (dist-online) the way GitHub Pages does: files as they are, "/planner" from planner.html, and
// 404.html for an address that doesn't exist.   node scripts/serve-online.mjs [port]
import { createReadStream } from "node:fs";
import { readFile, stat } from "node:fs/promises";
import { createServer } from "node:http";
import { dirname, extname, join, normalize, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "..", "dist-online");
const port = Number(process.argv[2] ?? 4173);
const folder = /content="https?:\/\/[^/]+(\/[^"]*)"/.exec(await readFile(join(root, "index.html"), "utf8"))?.[1] ?? "/";
const TYPES = { ".html": "text/html", ".js": "text/javascript", ".css": "text/css", ".json": "application/json", ".svg": "image/svg+xml", ".wasm": "application/wasm",
  ".jpg": "image/jpeg", ".png": "image/png", ".webmanifest": "application/manifest+json", ".gpx": "application/gpx+xml", ".woff2": "font/woff2" };

const isFile = (path) => stat(path).then((s) => s.isFile(), () => false);

createServer(async (req, res) => {
  const path = decodeURIComponent(new URL(req.url, "http://localhost").pathname);
  const asked = path.startsWith(folder) ? normalize(join(root, path.slice(folder.length) || "index.html")) : "";
  const inside = asked === root || asked.startsWith(root + sep);
  const found = !inside ? null : (await isFile(asked)) ? asked : (await isFile(`${asked}.html`)) ? `${asked}.html` : null;
  const file = found ?? join(root, "404.html");
  res.writeHead(found ? 200 : 404, { "Content-Type": TYPES[extname(file)] ?? "application/octet-stream" });
  createReadStream(file).pipe(res);
}).listen(port, () => console.log(`The online copy: http://localhost:${port}${folder}`));
