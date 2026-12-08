$ErrorActionPreference = 'Stop'
$root = 'D:\Users\User\source\repos\SarvNewVer-opencode-iso-002'
$e = Join-Path $root 'docs\opencode\tasks\TOOBA-S08-2-3-INTEGRATED-VERIFICATION\closure-runs\58d28116f5ba90dae9417b8f789f664c72c45287'
$dll = Join-Path $root 'src\backend\Host\Tooba.MigrationRunner\bin\Debug\net8.0\Tooba.MigrationRunner.dll'
$common = @{ ASPNETCORE_ENVIRONMENT='Development'; TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP='1'; TOOBA_DUAL_EDITION_SWITCH='0'; TOOBA_CUSTOMER_PROVIDER_OPT_IN=''; TOOBA_S08_HTTP_OPT_IN='' }
$dev = (Get-Content (Join-Path $root 'src\backend\Host\Tooba.Host\appsettings.Development.json') -Raw | ConvertFrom-Json).Tooba
$tenant = $dev.SingleStore.Tenants | Where-Object { $_.TenantId -eq 'store-alpha' }
$raw = $dev.PostgreSQL.ConnectionReferences.($tenant.ConnectionReference)
$envMap = @{}
foreach ($k in $common.Keys) { $envMap[$k] = $common[$k] }
$envMap['Tooba__Edition'] = 'SingleStore'
$envMap['TOOBA_DUAL_EDITION_SWITCH'] = '1'
$envMap['TOOBA_DUAL_EDITION_PG_SYSTEM_ID'] = '7644592530349551654'
$envMap['Tooba__PostgreSQL__ConnectionReferences__' + $tenant.ConnectionReference] = $raw
function Step([string]$name, [string[]]$cmdArgs) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $psi = New-Object Diagnostics.ProcessStartInfo
  $psi.FileName = 'dotnet'; $psi.WorkingDirectory = $root
  $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.UseShellExecute = $false
  $psi.Arguments = ($cmdArgs | ForEach-Object { if ($_ -match '[\s"]') { '"' + $_ + '"' } else { $_ } }) -join ' '
  foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
  $p = [Diagnostics.Process]::Start($psi)
  $so = $p.StandardOutput.ReadToEndAsync(); $se = $p.StandardError.ReadToEndAsync()
  $p.WaitForExit()
  $sw.Stop()
  Set-Content -Path (Join-Path $e ($name + '.log')) -Value ($so.Result + $se.Result) -Encoding utf8
  $row = [ordered]@{ name=$name; exit=$p.ExitCode; ms=$sw.ElapsedMilliseconds; ok=($p.ExitCode -eq 0) }
  $row | ConvertTo-Json -Compress | Add-Content -Path (Join-Path $e 'preflight\status-plan-results.jsonl') -Encoding utf8
  Write-Output ($name + ': exit=' + $p.ExitCode + ' ms=' + $sw.ElapsedMilliseconds)
}
Remove-Item -Path (Join-Path $e 'preflight\status-plan-results.jsonl') -ErrorAction SilentlyContinue
Step 'status-tooba_alpha' @($dll,'status','--tenant','store-alpha')
Step 'plan-tooba_alpha' @($dll,'plan','--tenant','store-alpha')
