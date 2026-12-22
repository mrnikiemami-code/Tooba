import { readFileSync } from "node:fs";
const file = process.argv[2];
const needle = process.argv[3] || "InvalidOperationException";
const lines = readFileSync(file, "utf8").split(/\r?\n/);
let shown = 0;
for (let i = 0; i < lines.length && shown < 12; i++) {
  const line = lines[i];
  const at = line.indexOf(needle);
  if (at < 0) continue;
  shown++;
  const start = Math.max(0, at - 200);
  console.log("LINE " + (i + 1) + " len=" + line.length + " :: " + line.slice(start, start + 1400));
}
if (!shown) console.log("no match");
