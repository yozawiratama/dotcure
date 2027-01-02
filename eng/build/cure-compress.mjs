// Part of DotCure. Writes a Brotli copy next to every text file of web/dist, after 'npm run build'.
// The program embeds both and sends the copy to a browser that accepts it, so nothing is compressed
// while it runs. Copies the front end wrote itself are replaced, and .gz copies are left out.
import { readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { brotliCompressSync, constants } from 'node:zlib';

const dist = process.argv[2];
const text = /\.(html|js|mjs|css|json|map|svg|txt|xml|webmanifest|wasm|ttf|ico)$/i;
const files = readdirSync(dist, { recursive: true, withFileTypes: true })
  .filter((entry) => entry.isFile())
  .map((entry) => join(entry.parentPath ?? entry.path, entry.name));
const names = new Set(files);

for (const file of files) {
  const original = file.replace(/\.(br|gz)$/, '');
  if (original !== file && names.has(original)) rmSync(file);
}
for (const file of files) {
  if (!text.test(file)) continue;
  const bytes = readFileSync(file);
  const small = brotliCompressSync(bytes, { params: { [constants.BROTLI_PARAM_SIZE_HINT]: bytes.length } });
  // A copy that saves next to nothing only makes the program larger.
  if (bytes.length >= 1024 && small.length < bytes.length * 0.9) writeFileSync(file + '.br', small);
}
