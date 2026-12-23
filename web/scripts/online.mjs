// Builds the online copy: Redline as plain files, for a host with no server (docs/ONLINE.md).
//
//   node scripts/online.mjs <answers folder>      answers = what "Redline.Api --record <folder>" wrote
//
// SITE_URL is where it will live; the last part of that address is the folder the app expects to be in.
import { spawn } from "node:child_process";
import { cp, mkdir, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const web = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const out = join(web, "dist-online");
const engine = join(web, "..", "artifacts", "engine");
const answers = resolve(process.argv[2] ?? join(web, "..", "artifacts", "answers"));
const siteUrl = process.env.SITE_URL ?? "https://kai-khedun.github.io/redline/";

const run = (command, args, env = {}) => new Promise((done, fail) => {
  const child = spawn(command, args, { cwd: web, stdio: "inherit", env: { ...process.env, ...env } });
  child.on("error", fail);
  child.on("exit", (code) => (code === 0 ? done() : fail(new Error(`${command} ${args[0]} stopped with code ${code}`))));
});

const { roles, athletes } = JSON.parse(await readFile(join(answers, "open.json"), "utf8"))["/api/auth/options"].body;
const replays = (await readdir(answers)).map((f) => /^replay-(\d+)\.bin$/.exec(f)?.[1]).filter(Boolean);

await rm(engine, { recursive: true, force: true }); // file names change with their contents: don't keep old ones
await Promise.all([
  run("dotnet", ["publish", "../src/Redline.Browser", "-c", "Release", "-o", engine, "-v", "quiet", "--nologo"]),
  run(process.execPath, ["node_modules/vite/bin/vite.js", "build", "--outDir", out, "--emptyOutDir"], {
    VITE_ONLINE: "1", VITE_BASE: new URL(siteUrl).pathname, VITE_SITE_URL: siteUrl,
  }),
]);

// The host compresses files itself, so the engine's ready-compressed copies stay behind.
await cp(join(engine, "wwwroot", "_framework"), join(out, "engine", "_framework"), { recursive: true, filter: (f) => !/\.(br|gz)$/.test(f) });
await cp(answers, join(out, "data"), { recursive: true });

// Every page gets a file of its own, so opening or reloading its address works without a server to send the app back.
// An address that doesn't exist gets 404.html: also the app, which then says so.
const pages = ["login", "run", "live", "me", "me/privacy", "planner", "rtp", "pulse", "data-trust", "reports/weekly", "setup",
  ...athletes.map((a) => `players/${a.id}`), ...replays.map((id) => `pulse/${id}`), "404"];
const app = await readFile(join(out, "index.html"), "utf8");
for (const page of pages) {
  await mkdir(dirname(join(out, page)), { recursive: true });
  await writeFile(join(out, `${page}.html`), app);
}
await writeFile(join(out, ".nojekyll"), ""); // GitHub Pages would leave out folders that start with an underscore
console.log(`The online copy is in ${out}: ${roles.length} roles, ${athletes.length} players, ${replays.length} replay(s), ${pages.length} pages.`);
