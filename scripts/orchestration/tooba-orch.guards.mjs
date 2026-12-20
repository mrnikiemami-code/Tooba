// Fail-closed admission for shell commands issued by Paperclip-run agents.
// A worker may run read-only inspection freely; anything that can mutate the
// worktree, Git, the lease registry, this script's own deployment or the
// provider/gateway configuration is denied. Writes must go through the Write/Edit
// tools (which are path-checked against the lease) or through an explicitly
// fenced runner (`tooba-orch integrate|test|accept`), which enforces its own
// lease/token/gate checks. Patterns are a defensive classifier, not an OS sandbox.
import path from "node:path";
import { REPO_ROOT } from "./tooba-orch.mjs";

// Read-only executables. Anything not listed is unknown and denied.
const READ_ONLY = new Set([
  "git", "rg", "grep", "ls", "dir", "cat", "type", "head", "tail", "wc", "find", "where", "which",
  "echo", "pwd", "cd", "pushd", "popd", "sort", "uniq", "cut", "tr", "diff", "cmp", "test", "true",
  "false", "node", "npm", "npx", "pnpm", "yarn", "dotnet", "python", "python3", "py", "graphify",
  "timeout", "set", "ver", "whoami", "hostname", "date", "stat", "file", "basename", "dirname",
  "awk", "sed", "jq", "tee_read", "measure-object", "select-object", "select-string", "get-content",
  "get-childitem", "get-item", "resolve-path", "out-string", "format-table", "convertfrom-json",
  "convertto-json", "write-output", "write-host", "start-sleep", "foreach-object", "where-object",
]);

// Executables allowed only for a fenced runner invocation (the runner re-checks leases/gates itself).
const FENCED = new Set(["resolve-path", "cd", "echo", "pwd"]);

// A bare `python`/`py`/`python3` that is handed a script, module or stdin can execute arbitrary
// code and write anywhere, so only an interpreter with no code-bearing argument stays read-only
// (e.g. `python --version`). Any `.py` token, `-m`, a script path or shell redirection is denied.
const INTERPRETER = /^(python|python3|py|pyw|node|nodejs)(\.exe)?$/i;
const INTERPRETER_SAFE_FLAGS = /^-{1,2}(version|help|-v|-h|h|v)$/i;
function interpreterIsReadOnly(segment) {
  const words = segment.trim().split(/\s+/);
  if (!INTERPRETER.test(path.basename(words[0]))) return null; // not an interpreter
  const rest = words.slice(1);
  if (rest.some((w) => /\.py[wo]?$/i.test(w) || w === "-m" || w === "--module" || w === "-" || w === "-c" || w === "--eval" || w === "--print")) return false;
  if (rest.every((w) => INTERPRETER_SAFE_FLAGS.test(w))) return true;
  // An interpreter with any other positional argument is executing a script or module.
  return rest.length === 0 ? true : false;
}

// Any of these tokens in a command means it can mutate something: deny.
const MUTATION = [
  // shell/redirect/system mutators (redirects are checked per segment on the raw text)
  /\b(rm|rmdir|del|erase|rd|mv|move|copy|cp|ren|rename|mkdir|ln|mklink|chmod|chown|attrib|icacls|takeown|cacls)\b/i,
  /(^|[\s;|&])(md|touch)(\s|$)/i,
  /\b(set-content|add-content|set-item|new-item|remove-item|copy-item|move-item|rename-item|out-file|new-itemproperty|set-itemproperty|remove-itemproperty|clear-content|invoke-webrequest|invoke-restmethod|curl|wget|iwr|irm)\b/i,
  /\b(echo|printf|print)\b[^|]*?(>|\|)/i,
  /\b(tee|tee-object)\b/i,
  // interpreters / dynamic execution (the fenced runner is allowed through the allowlist below)
  /\b(eval|exec|source|-EncodedCommand)\b/i,
  // interpreters that can execute or write code (bare `node file.js` / `node --version` stay read-only)
  /\b(bash|zsh|powershell|pwsh|wsl|start-process|invoke-expression|iex)\b/i,
  /\b(node|python|python3|py|deno|bun)(\.exe)?\s+(-\S*[ecp]\S*\s|-[ecp]\s)/i,
  /(^|[\s"'`;&|])(sh|cmd|cmd\.exe|start|call)(\.exe)?(\s|$)/i,
  // the EM dash in this repo's policy filenames must not read as --eval/--print
  /(^|\s)--(eval|print)\b/i,
  /\s(-e|-p)\s+['"`](.*)['"`]/i, /\s--(eval|print)=/i,
  // package managers, builds and dependency installs that write
  /\b(npm|pnpm|yarn|npx)\s+(install|i|add|ci|update|up|link|pack|publish|exec|dlx|create|init|set|config|run-build|test|test:?[a-z0-9:-]*|run|run-script)\b/i,
  /\b(dotnet|msbuild|nuget)\s+(build|test|restore|publish|run|new|add|pack|push|migrate|format)\b/i,
  /\b(node|python|python3|py)\b[^|]*\s+(-e|--eval|--print)\b/i,
  /\b(graphify\s+(extract|update|build|regen|clean|index))\b/i,
  // git mutators (the fenced lane owns the index and the history)
  /\bgit\b[^|]*\b(add|commit|push|pull|fetch|merge|rebase|reset|restore|checkout|switch|stash|clean|rm|mv|apply|cherry-pick|revert|am|tag|update-index|update-ref|worktree|branch|gc|prune|filter-branch|notes)\b/i,
  /\bgit\b[^|]*\b(-c|-C)\b/i,
];

// Untouchable locations even for read-only commands: secrets and provider config,
// the lease registry/evidence, Paperclip instance data and credentials.
const PROTECTED_PATHS = [
  /claude-metis-3p/i, /provider-keys/i, /local-gateway/i, /\.claude[\\/](settings|settings\.local)?\.?json/i,
  /\.hermes[\\/](config\.yaml|\.env|auth\.json)/i, /\.config[\\/]opencode[\\/](opencode\.jsonc|auth\.json)/i,
  /\.paperclip/i, /\.ssh/i, /id_rsa/i, /\.env(\.|$)/i, /\.tooba-orch[\\/](state\.json|events\.jsonl)/i,
  /authorized_keys/i, /\.git[\\/](config|hooks|cron)/i,
];

// Split a shell line into simple commands on separators that also start a new process.
export function splitCommands(line) {
  return String(line ?? "")
    .split(/\|\||&&|[;|\n]|`/)
    .map((s) => s.trim())
    .filter(Boolean);
}

// Pure redirection is checked on the raw line; word rules run per segment so file
// extensions and flags of a read-only command are not read as mutators.
const REDIRECT = /(^|[\s"'`])(>|>>|>\||2>|&>)/;

function firstWord(segment) {
  const m = segment.match(/^(?:@|\.\/|\$\{?[A-Za-z_][\w]*\}?\/)?([\w.\-/\\]+)/);
  return m ? path.basename(m[1]).toLowerCase().replace(/\.(exe|cmd|bat|ps1)$/, "") : "";
}

// Command substitution and pipes into a writer still execute the substituted command.
function hasSubstitution(segment) {
  return /`[^`]+`|\$\([^)]*\)/.test(segment);
}

export function classifyShell({ command, strict = false }) {
  const text = String(command ?? "");
  if (!text.trim()) return { allowed: true, reason: "empty" };
  const compact = text.replace(/\s+/g, " ");
  // The only sanctioned mutate path: the fenced runner, invoked directly. Its own lease/gate/token
  // checks decide, and its `-- <cmd>` tail runs under the gate's leased paths only. A chained,
  // substituted or heredoc tail is never a direct invocation.
  const fenced = compact.match(/^node (?:\.\/)?scripts\/orchestration\/tooba-orch\.mjs (integrate|test|accept|lease acquire|lease release|lease renew|job add|dispatch|reconcile|status|whoami|lane|cost)(?:\s|$)/);
  if (fenced && !strict) {
    const tail = compact.slice(fenced[0].length);
    // Only the `-- <cmd>` tail is ever executed; it is leased-scoped and receipt-bound. Reject
    // redirects on the runner call itself (evidence is the gate's own log) and any tail that is
    // chained, substituted, heredoc'd or multi-line (i.e. not a single direct invocation).
    if (!/(>|&&|\|\||;|`|\$\(|<<|\r|\n)/.test(tail)) return { allowed: true, reason: "fenced_runner", runner: fenced[1] };
  }
  for (const rule of PROTECTED_PATHS) {
    if (rule.test(text) && /(cat|type|get-content|copy|scp|cp|rg|grep|find|ls|dir|head|tail)/i.test(text)) {
      return { allowed: false, reason: "protected_path", detail: "protected credential/provider location" };
    }
  }
  if (/`[^`]+`/.test(text)) return { allowed: false, reason: "command_substitution" };
  const segments = splitCommands(text);
  for (const segment of segments) {
    if (hasSubstitution(segment)) return { allowed: false, reason: "command_substitution" };
    if (REDIRECT.test(segment)) return { allowed: false, reason: "mutating_command", detail: "redirection" };
    for (const rule of MUTATION) {
      const m = segment.match(rule);
      if (m) return { allowed: false, reason: "mutating_command", detail: m[0].slice(0, 60) };
    }
  }
  for (const segment of segments) {
    const w = firstWord(segment);
    if (!w) return { allowed: false, reason: "unclassified", detail: segment.slice(0, 40) };
    // A runner reached through a chain is not a fenced invocation; this must be classified before
    // the interpreter rule so `cd x && node tooba-orch ...` keeps its specific reason.
    if (w === "node" && /tooba-orch\.mjs/.test(segment)) return { allowed: false, reason: "fenced_runner_compound", detail: segment.slice(0, 60) };
    const interp = interpreterIsReadOnly(segment);
    if (interp === false) return { allowed: false, reason: "mutating_command", detail: `interpreter_executes_code: ${segment.slice(0, 50)}` };
    if (w === "node" && /tooba-orch\.mjs/.test(segment)) return { allowed: false, reason: "fenced_runner_compound", detail: segment.slice(0, 60) };
    if (!READ_ONLY.has(w) && !FENCED.has(w)) return { allowed: false, reason: "unclassified_command", detail: w };
  }
  return { allowed: true, reason: "read_only" };
}

export { PROTECTED_PATHS, READ_ONLY };
