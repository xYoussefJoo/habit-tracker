// Next.js 16 static export writes segment-prefetch payloads as nested folders, e.g.
//   out/manage/__next.manage/__PAGE__.txt
// but the client router requests the flat name:
//   /manage/__next.manage.__PAGE__.txt
// A plain static host returns 404 for those prefetches. This writes a flat copy of every
// nested segment file next to its folder so both names resolve (docs/decisions.md #36).
import { copyFile, readdir } from "node:fs/promises";
import { join } from "node:path";

const outDir = process.argv[2] ?? "out";
let copies = 0;

async function walk(dir) {
  for (const entry of await readdir(dir, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    const full = join(dir, entry.name);
    if (entry.name === "_next") continue; // build assets, not segments
    if (entry.name.startsWith("__next.")) await flatten(full, dir, entry.name);
    else await walk(full);
  }
}

// Copies <parent>/<prefix>/a/b.txt to <parent>/<prefix>.a.b.txt (recursively).
async function flatten(segmentDir, parent, prefix) {
  for (const entry of await readdir(segmentDir, { withFileTypes: true })) {
    const full = join(segmentDir, entry.name);
    const flatName = `${prefix}.${entry.name}`;
    if (entry.isDirectory()) await flatten(full, parent, flatName);
    else {
      await copyFile(full, join(parent, flatName));
      copies++;
    }
  }
}

await walk(outDir);
console.log(`flatten-segments: wrote ${copies} flat segment files`);
