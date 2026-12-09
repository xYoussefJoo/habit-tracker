// Writes a unique build ID into out/sw.js. Browsers only install a new service worker when the
// file's bytes change, so this is what makes "New version available — Reload" appear after a deploy.
import { readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";

const file = join(process.argv[2] ?? "out", "sw.js");
const id = new Date().toISOString().replace(/[-:.TZ]/g, "");
const src = await readFile(file, "utf8");
if (!src.includes("__BUILD_ID__")) throw new Error("sw.js has no __BUILD_ID__ placeholder");
await writeFile(file, src.replace("__BUILD_ID__", id));
console.log(`stamp-sw: build ${id}`);
