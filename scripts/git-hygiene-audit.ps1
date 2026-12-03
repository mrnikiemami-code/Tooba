$ErrorActionPreference = "Stop"
$root = git rev-parse --show-toplevel
Set-Location $root
$patterns = @(
  '(^|/)(graphify-out|iso-runs|prompts-local|test-results|\.next|node_modules|out)/',
  '\.tsbuildinfo$', '\.dmp$', '\.sqlite3?$', '\.bak$', '\.zip$', '\.log$'
)
$bad = git ls-files | Where-Object { $path = $_; $patterns | Where-Object { $path -match $_ } }
if ($bad) {
  Write-Output "Generated artifacts are tracked:"
  $bad | ForEach-Object { Write-Output "  $_" }
  exit 1
}
Write-Output "Git hygiene PASS: no generated artifacts tracked."
