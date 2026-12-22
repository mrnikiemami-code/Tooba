#!/usr/bin/env node
// Skill coverage enforcement for the Tooba team.
//
// Two failures this fixes, both real:
//  1. The worker config declared 14 skills of which 12 did not exist. A job referencing
//     `tooba-form-design` told a worker to load nothing, silently. Declared skills are now checked
//     against the repository registry, and a phantom name fails the check.
//  2. Topic coverage was accidental. A worker editing a form was not guaranteed the skill that says
//     how forms are built in this repo. Each required topic now maps to a skill that must exist
//     and must be assigned to the workers who can touch that area.
//
// The registry is docs/ai/AGENT-SKILLS.md: skills live under .cursor/skills/<name>/SKILL.md and are
// versioned in git, so this check works offline and without a model call.
//
// Usage:
//   node scripts/orchestration/tooba-skills.mjs check
//   node scripts/orchestration/tooba-skills.mjs coverage
//   node scripts/orchestration/tooba-skills.mjs check --json
import fs from "node:fs";
import path from "node:path";
import crypto from "node:crypto";
import { spawnSync } from "node:child_process";

const ROOT = path.join(import.meta.dirname, "..", "..");
const SKILLS_DIR = path.join(ROOT, ".cursor", "skills");
const CONFIG_PATH = path.join(import.meta.dirname, "tooba-orch.six-worker.config.json");
const argv = process.argv.slice(2);
const command = argv.find((a) => !a.startsWith("--")) ?? "check";
const asJson = argv.includes("--json");

// Skills that Claude harnesses must reach through .claude/skills. Each one is a directory junction
// to its .cursor/skills counterpart, so exactly one copy exists on disk. git cannot store a
// junction (it records the dereferenced files, mode 100644), so a fresh clone lands as two plain
// directories that can silently drift. `link` is the repair step: it makes .claude/skills/<name> a
// junction to the canonical .cursor copy again. It is idempotent and touches only the named skills.
const LINKED_SKILLS = ["graphify"];
const CLAUDE_SKILLS_DIR = path.join(ROOT, ".claude", "skills");

// A topic is satisfied only by a skill file that actually discusses it. The counts are a heuristic
// signal, not proof of quality, but they catch the case that matters: a skill claimed for a topic
// that never mentions it.
export const TOPICS = {
  "form-design": /\b(form|field|input|validation message)\b/i,
  rtl: /\b(rtl|right-to-left|dir="rtl"|logical propert)/i,
  multilingual: /\b(i18n|locale|multilingual|translation|resx)\b/i,
  cqrs: /\b(cqrs|command handler|query handler|read model)\b/i,
  componentReuse: /\b(reuse|reusab|shared component|design system)\b/i,
  architectureGates: /\b(AQ-0[1-8]|architecture gate|architecture review)\b/i,
};

// Which topics each worker slot is accountable for. Backend workers cannot be asked to satisfy
// form/RTL coverage; the check is scoped so it reports real gaps rather than noise.
const ACCOUNTABILITY = {
  "worker-a": ["cqrs", "architectureGates", "componentReuse"],
  "worker-b": ["cqrs", "architectureGates", "componentReuse"],
  "worker-c": ["form-design", "rtl", "multilingual", "componentReuse"],
  "worker-d": ["cqrs", "architectureGates"],
  "worker-e": ["form-design", "rtl", "multilingual"],
  "worker-f": ["architectureGates", "componentReuse"],
  architect: ["architectureGates", "cqrs"],
};

function installed() {
  if (!fs.existsSync(SKILLS_DIR)) return new Map();
  return new Map(
    fs
      .readdirSync(SKILLS_DIR, { withFileTypes: true })
      .filter((d) => d.isDirectory())
      .map((d) => {
        const file = path.join(SKILLS_DIR, d.name, "SKILL.md");
        return [d.name, fs.existsSync(file) ? fs.readFileSync(file, "utf8") : null];
      }),
  );
}

function coverage() {
  const skills = installed();
  const out = {};
  for (const [topic, re] of Object.entries(TOPICS)) {
    const hits = [];
    for (const [name, body] of skills) {
      if (!body) continue;
      const count = (body.match(new RegExp(re.source, re.flags.includes("g") ? re.flags : re.flags + "g")) ?? []).length;
      if (count > 0) hits.push({ skill: name, count });
    }
    hits.sort((a, b) => b.count - a.count);
    out[topic] = hits;
  }
  return out;
}

function check() {
  const cfg = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8"));
  const skills = installed();
  const cov = coverage();
  const problems = [];

  // 1. every declared skill must exist
  const declared = new Set();
  const slots = [...(cfg.workers ?? []).map((w) => ({ key: w.key, skills: w.skills ?? [] })), { key: "architect", skills: cfg.architect?.skills ?? [] }];
  for (const s of slots) {
    for (const name of s.skills) {
      declared.add(name);
      if (!skills.has(name)) problems.push({ kind: "phantom_skill", slot: s.key, skill: name });
    }
  }

  // 2. every accountable topic must be covered by a skill that exists, and the workers accountable
  //    for it must load *a* skill covering it. Demanding the heaviest covering skill would force
  //    every worker to load a 47KB migration skill and defeat selective loading.
  for (const [slot, topics] of Object.entries(ACCOUNTABILITY)) {
    const slotSkills = slot === "architect" ? (cfg.architect?.skills ?? []) : (cfg.workers ?? []).find((w) => w.key === slot)?.skills ?? [];
    for (const t of topics) {
      const covering = (cov[t] ?? []).filter((h) => skills.get(h.skill));
      if (!covering.length) {
        problems.push({ kind: "topic_uncovered", slot, topic: t });
        continue;
      }
      const coveringNames = new Set(covering.map((h) => h.skill));
      const loaded = slotSkills.filter((s) => coveringNames.has(s));
      if (!loaded.length) {
        problems.push({ kind: "topic_not_assigned", slot, topic: t, wouldNeedOneOf: covering.slice(0, 3).map((h) => h.skill) });
      }
    }
  }

  return {
    ok: problems.length === 0,
    skillsInstalled: [...skills.keys()].sort(),
    declared: [...declared].sort(),
    problems,
    coverage: Object.fromEntries(Object.entries(cov).map(([k, v]) => [k, v.slice(0, 3).map((h) => `${h.skill}(${h.count})`)])),
  };
}

function isJunction(entry) {
  // A junction is a directory reparse point. lstat reports it without following the target.
  try {
    const st = fs.lstatSync(entry);
    return st.isSymbolicLink() || (st.isDirectory() && st.isDirectory() && isReparse(entry));
  } catch {
    return false;
  }
}

function isReparse(entry) {
  // Node exposes no direct reparse flag; readlinkSync on a junction returns its target on Windows,
  // and a plain directory throws EINVAL. That is the discriminator we rely on.
  try {
    const target = fs.readlinkSync(entry);
    return typeof target === "string" && target.length > 0;
  } catch {
    return false;
  }
}

function linkReport(name) {
  const canonical = path.join(SKILLS_DIR, name);
  const alias = path.join(CLAUDE_SKILLS_DIR, name);
  const canonicalFile = path.join(canonical, "SKILL.md");
  if (!fs.existsSync(canonicalFile)) {
    return { name, ok: false, reason: "canonical_missing", canonical };
  }
  if (!fs.existsSync(alias)) {
    return { name, ok: false, reason: "alias_missing", canonical, alias };
  }
  if (isReparse(alias)) {
    const canonicalMd5 = hashFile(canonicalFile);
    const aliasMd5 = hashFile(path.join(alias, "SKILL.md"));
    return { name, ok: canonicalMd5 === aliasMd5, reason: canonicalMd5 === aliasMd5 ? "linked" : "linked_but_diverged", canonical, alias, md5: aliasMd5 };
  }
  // A real directory: this is the post-clone state. It must be replaced by a junction.
  return { name, ok: false, reason: "plain_directory", canonical, alias };
}

function hashFile(file) {
  return crypto.createHash("md5").update(fs.readFileSync(file)).digest("hex");
}

function link() {
  const results = [];
  fs.mkdirSync(CLAUDE_SKILLS_DIR, { recursive: true });
  for (const name of LINKED_SKILLS) {
    const canonical = path.join(SKILLS_DIR, name);
    const alias = path.join(CLAUDE_SKILLS_DIR, name);
    if (!fs.existsSync(path.join(canonical, "SKILL.md"))) {
      results.push({ name, ok: false, reason: "canonical_missing", canonical });
      continue;
    }
    const before = linkReport(name);
    if (before.ok && before.reason === "linked") {
      results.push({ ...before, action: "already_linked" });
      continue;
    }
    // Remove whatever sits there (a plain directory after a clone) and repoint it.
    if (fs.existsSync(alias)) fs.rmSync(alias, { recursive: true, force: true });
    const made = fs.lstatSync(alias, { throwIfNoEntry: false })
      ? null
      : spawnSync("cmd", ["/c", "mklink", "/J", alias, canonical], { encoding: "utf8" });
    if (made && made.status !== 0) {
      results.push({ name, ok: false, reason: "mklink_failed", stderr: (made.stderr || "").trim(), alias, canonical });
      continue;
    }
    const after = linkReport(name);
    results.push({ ...after, action: before.reason === "plain_directory" ? "relinked" : "linked" });
  }
  return { ok: results.every((r) => r.ok), results };
}

if (command === "link") {
  const r = link();
  if (asJson) console.log(JSON.stringify(r, null, 2));
  else {
    for (const s of r.results) {
      console.log(`${s.ok ? "OK" : "FAIL"}  ${s.name}  ${s.action ?? s.reason}${s.md5 ? `  md5=${s.md5.slice(0, 12)}` : ""}`);
      if (!s.ok && s.reason) console.log(`      reason: ${s.reason}${s.stderr ? ` (${s.stderr})` : ""}`);
    }
    console.log(r.ok ? "links: OK" : "links: PROBLEMS");
  }
  if (!r.ok) process.exitCode = 1;
} else if (command === "coverage") {
  const cov = coverage();
  for (const [topic, hits] of Object.entries(cov)) {
    console.log(`${topic}:`);
    if (!hits.length) console.log("  (no skill covers this)");
    else for (const h of hits.slice(0, 4)) console.log(`  ${h.skill} (${h.count} mentions)`);
  }
} else if (command === "check") {
  const r = check();
  if (asJson) console.log(JSON.stringify(r, null, 2));
  else {
    console.log(`installed skills: ${r.skillsInstalled.length}`);
    console.log(`declared skills : ${r.declared.length}`);
    if (r.ok) console.log("coverage: OK");
    else {
      console.log("coverage: PROBLEMS");
      for (const p of r.problems) {
        if (p.kind === "phantom_skill") console.log(`  [phantom] ${p.slot} declares '${p.skill}' which does not exist in the repo registry`);
        else if (p.kind === "topic_uncovered") console.log(`  [uncovered] ${p.slot} owns topic '${p.topic}' but no skill covers it`);
        else console.log(`  [unassigned] ${p.slot} owns '${p.topic}' but does not load '${p.strongestSkill}'`);
      }
    }
  }
  if (!r.ok) process.exitCode = 1;
} else {
  console.error(`unknown command: ${command}`);
  process.exitCode = 2;
}
