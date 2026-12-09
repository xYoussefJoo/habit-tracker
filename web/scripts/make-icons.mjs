// Generates the PWA icons (no image dependencies): a green tile with a white check mark.
// Run once: `node scripts/make-icons.mjs` → public/icons/*.png (committed).
import { mkdir, writeFile } from "node:fs/promises";
import { deflateSync } from "node:zlib";

const BG = [0x2f, 0x7a, 0x5f];
const FG = [0xff, 0xff, 0xff];

function crc32(buf) {
  let c, crc = 0xffffffff;
  for (let n = 0; n < buf.length; n++) {
    c = (crc ^ buf[n]) & 0xff;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    crc = (crc >>> 8) ^ c;
  }
  return (crc ^ 0xffffffff) >>> 0;
}

function chunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body));
  return Buffer.concat([len, body, crc]);
}

function png(size, pixel) {
  const raw = Buffer.alloc(size * (size * 4 + 1));
  for (let y = 0; y < size; y++) {
    raw[y * (size * 4 + 1)] = 0; // filter: none
    for (let x = 0; x < size; x++) {
      const [r, g, b, a] = pixel(x + 0.5, y + 0.5);
      const i = y * (size * 4 + 1) + 1 + x * 4;
      raw[i] = r; raw[i + 1] = g; raw[i + 2] = b; raw[i + 3] = a;
    }
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0);
  ihdr.writeUInt32BE(size, 4);
  ihdr[8] = 8; ihdr[9] = 6; // 8-bit RGBA
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", ihdr),
    chunk("IDAT", deflateSync(raw, { level: 9 })),
    chunk("IEND", Buffer.alloc(0)),
  ]);
}

const clamp = (v) => Math.max(0, Math.min(1, v));

function distToSegment(px, py, ax, ay, bx, by) {
  const dx = bx - ax, dy = by - ay;
  const t = clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy));
  return Math.hypot(px - (ax + t * dx), py - (ay + t * dy));
}

/** Signed distance to a rounded square of half-size h and corner radius r, centered at c. */
function roundedBox(px, py, c, h, r) {
  const qx = Math.abs(px - c) - (h - r), qy = Math.abs(py - c) - (h - r);
  return Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) + Math.min(Math.max(qx, qy), 0) - r;
}

/**
 * @param size   output pixels
 * @param inset  0 = full-bleed background (maskable / apple); >0 = rounded tile with transparent margin
 * @param scale  check-mark size relative to the canvas (maskable keeps it inside the safe zone)
 */
function icon(size, { inset, scale }) {
  const c = size / 2;
  const w = size * 0.085 * scale; // stroke half-width
  const p = (x, y) => [c + (x - 0.5) * size * scale, c + (y - 0.5) * size * scale];
  const [ax, ay] = p(0.2, 0.52), [bx, by] = p(0.42, 0.72), [cx, cy] = p(0.8, 0.3);

  return png(size, (x, y) => {
    let bgA = 1;
    if (inset > 0) bgA = clamp(0.5 - roundedBox(x, y, c, size / 2 - inset, size * 0.22));
    const d = Math.min(distToSegment(x, y, ax, ay, bx, by), distToSegment(x, y, bx, by, cx, cy)) - w;
    const fg = clamp(0.5 - d) * bgA;
    const mix = (i) => Math.round(BG[i] * (1 - fg) + FG[i] * fg);
    return [mix(0), mix(1), mix(2), Math.round(bgA * 255)];
  });
}

await mkdir("public/icons", { recursive: true });
await writeFile("public/icons/icon-192.png", icon(192, { inset: 8, scale: 0.78 }));
await writeFile("public/icons/icon-512.png", icon(512, { inset: 20, scale: 0.78 }));
await writeFile("public/icons/maskable-512.png", icon(512, { inset: 0, scale: 0.6 })); // safe zone: inner 80%
await writeFile("public/icons/apple-touch-icon.png", icon(180, { inset: 0, scale: 0.72 }));
await writeFile("public/icons/badge-96.png", icon(96, { inset: 0, scale: 0.9 }));
console.log("icons written to public/icons");
