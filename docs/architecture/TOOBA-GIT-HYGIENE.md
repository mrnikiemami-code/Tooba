# TOOBA Git hygiene and generated-artifact prevention

## Root cause

Local agent runs, Graphify indexes, browser harnesses and command logs were written inside the
tracked tree without matching ignore rules. Some `.log` files and task-local browser outputs were
then added to the index. Large local artifacts (Graphify output, iso-runs, prompts-local) also made
`git pull`/Visual Studio `Git Changes` noisy.

## Permanent rules

- Generated runtime material never enters Git: `*.log` and task-local command logs, `graphify-out/`,
  `iso-runs/`, `prompts-local/`, browser `test-results/`, temporary JSONL, screenshots produced by a
  probe, generated build output, caches, dumps and archives.
- `.graphifyignore` is configuration and stays versioned; `.graphifyignore` content must not be
  treated as generated output.
- Task source, durable architecture decisions and intentionally curated evidence stay versioned.
  Logs/screenshots may be kept on disk but are not source.
- Before staging, inspect `git status --short` and run `scripts/git-hygiene-audit.ps1`.
- Do not use `git reset --hard`, `git clean -fd`, force-push, or commit unexamined files to clean
  a dirty tree. Preserve local source/concurrency corrections.
- If a generated file was already tracked, remove it from the index only (`git rm --cached`) and
  keep it on disk; do not delete owner/evidence data.

## Enforcement

`scripts/git-hygiene-audit.ps1` fails when a generated path is tracked. CI/reviewers should run it
before handoff. `.gitignore` carries the matching prevention patterns.
