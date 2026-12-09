// Computes SHA-256 hashes of every inline <script> in the static export and writes them,
// one per line, to out/csp-hashes.txt. The API reads that file to build its CSP header,
// so the app runs without 'unsafe-inline' for scripts (docs/decisions.md #1).
import { createHash } from "node:crypto";
import { readdir, readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";

const outDir = process.argv[2] ?? "out";

async function* htmlFiles(dir) {
  for (const entry of await readdir(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) yield* htmlFiles(full);
    else if (entry.name.endsWith(".html")) yield full;
  }
}

// Inline scripts only: a <script> tag without a src attribute.
const INLINE_SCRIPT = /<script(?![^>]*\ssrc=)[^>]*>([\s\S]*?)<\/script>/gi;

const hashes = new Set();
let files = 0;
for await (const file of htmlFiles(outDir)) {
  files++;
  const html = await readFile(file, "utf8");
  for (const match of html.matchAll(INLINE_SCRIPT)) {
    const body = match[1];
    if (!body) continue;
    hashes.add("sha256-" + createHash("sha256").update(body, "utf8").digest("base64"));
  }
}

await writeFile(join(outDir, "csp-hashes.txt"), [...hashes].sort().join("\n") + "\n");
console.log(`csp-hashes: ${hashes.size} inline script hashes from ${files} HTML files`);
