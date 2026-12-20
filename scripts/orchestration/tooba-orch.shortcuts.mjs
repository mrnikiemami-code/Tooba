// Creates/updates the owner's desktop shortcuts for Tooba Paperclip. Idempotent: running it
// again repoints the same two targets instead of duplicating icons. Shortcuts are local only
// (outside Git) and contain a path, never a secret.
// Usage: node tooba-orch.shortcuts.mjs [--dry-run]
import path from "node:path";
import fs from "node:fs";
import os from "node:os";
import { fileURLToPath } from "node:url";
import { spawnSync } from "node:child_process";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const desktop = path.join(os.homedir(), "Desktop");
const dry = process.argv.includes("--dry-run");

export const LAUNCHERS = [
  { name: "Start Paperclip Tooba", cmd: "Start Paperclip Tooba.cmd", icon: "shell32.dll,137" },
  { name: "Stop Paperclip Tooba", cmd: "Stop Paperclip Tooba.cmd", icon: "shell32.dll,131" },
];

function make(launchers) {
  const results = [];
  for (const l of launchers) {
    const target = path.join(HERE, l.cmd);
    const lnk = path.join(desktop, `${l.name}.lnk`);
    results.push({ name: l.name, target, lnk, exists: fs.existsSync(target), dry });
    if (dry || process.platform !== "win32") continue;
    const ps = [
      "$ErrorActionPreference='Stop'",
      "$w=New-Object -ComObject WScript.Shell",
      `$s=$w.CreateShortcut('${lnk.replace(/'/g, "''")}')`,
      `$s.TargetPath='${target.replace(/'/g, "''")}'`,
      `$s.WorkingDirectory='${HERE.replace(/'/g, "''")}'`,
      `$s.IconLocation='${l.icon}'`,
      `$s.Description='${l.name} (Tooba Paperclip one-click)'`,
      "$s.Save()",
    ].join("; ");
    const r = spawnSync("powershell", ["-NoProfile", "-NonInteractive", "-Command", ps], { encoding: "utf8" });
    if (r.status !== 0 || !fs.existsSync(lnk)) throw new Error(`shortcut failed for ${l.name}: ${r.stderr || r.stdout}`);
  }
  return results;
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(fileURLToPath(import.meta.url))) {
  if (process.platform !== "win32") {
    console.log(JSON.stringify({ platform: process.platform, launchers: LAUNCHERS }, null, 2));
  } else {
    const res = make(LAUNCHERS);
    console.log(JSON.stringify({ desktop, results: res }, null, 2));
  }
}
