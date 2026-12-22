// Copies the already-built Debug Host output into the dual-edition runtime folder and
// refreshes only the prepared host hash, without running any migration command.
import { createHash } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, statSync, writeFileSync } from "node:fs";
import { join, relative } from "node:path";

const root = process.cwd();
const src = join(root, "src", "backend", "Host", "Tooba.Host", "bin", "Debug", "net8.0");
const dst = join(root, ".tmp-dev-dual-edition", "host");
const manifestPath = join(root, ".tmp-dev-dual-edition", "prepared.json");

function walk(dir, acc = []) {
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    const stat = statSync(full);
    if (stat.isDirectory()) {
      if (entry === "App_Data" || entry === "logs") continue;
      walk(full, acc);
    } else acc.push(full);
  }
  return acc;
}

let copied = 0;
for (const file of walk(src)) {
  const target = join(dst, relative(src, file));
  const dir = join(target, "..");
  if (!existsSync(dir)) mkdirSync(dir, { recursive: true });
  copyFileSync(file, target);
  copied++;
}
const dll = join(dst, "Tooba.Host.dll");
const hash = createHash("sha256").update(readFileSync(dll)).digest("hex").toUpperCase();
const manifestText = readFileSync(manifestPath, "utf8").replace(/^﻿/, "");
const manifest = JSON.parse(manifestText);
const previous = manifest.hostSha;
manifest.hostSha = hash;
manifest.hostRefreshedAt = new Date().toISOString();
writeFileSync(manifestPath, JSON.stringify(manifest, null, 2));
console.log(JSON.stringify({ copiedFiles: copied, previousHostSha: previous, hostSha: hash }, null, 2));
