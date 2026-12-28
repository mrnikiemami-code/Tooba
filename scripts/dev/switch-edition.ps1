# TB-297: one Host, two permanent local DEV databases.
[CmdletBinding()]
param(
    [ValidateSet('SingleStore','Marketplace')][string]$Edition='SingleStore',
    [ValidateSet('Switch','Prepare','Status','Stop','Serve')][string]$Action='Switch',
    [switch]$AdoptLegacy,
    [string]$AdoptMarketplaceOid,
    [string]$ExpectedMarketplaceSystemId,
    [switch]$ProvisionMarketplaceMerchandising,
    [string]$MerchandisingExpectedOid,
    [string]$MerchandisingExpectedSystemId,
    [switch]$NoBrowser,
    [string]$SystemId,
    [string]$RunId
)
$ErrorActionPreference='Stop'
if($Action -ne 'Prepare' -and ($AdoptMarketplaceOid -or $ExpectedMarketplaceSystemId)){throw 'Marketplace adoption is Prepare-only.'}
if($ProvisionMarketplaceMerchandising){
    if($Action -ne 'Prepare' -or $MerchandisingExpectedOid -notmatch '^\d+$' -or $MerchandisingExpectedSystemId -notmatch '^\d+$'){throw 'Marketplace merchandising provisioning requires Prepare and explicit DEV PostgreSQL identity.'}
}elseif($MerchandisingExpectedOid -or $MerchandisingExpectedSystemId){throw 'Marketplace merchandising identity parameters require explicit provisioning.'}
Set-StrictMode -Version Latest
$Root=(Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Content=Join-Path $Root 'src\backend\Host\Tooba.Host'
$Work=Join-Path $Root '.tmp-dev-dual-edition'
$HostOut=Join-Path $Work 'host'
$RunnerOut=Join-Path $Work 'runner'
$Exe=Join-Path $HostOut 'Tooba.Host.exe'
$Dll=Join-Path $HostOut 'Tooba.Host.dll'
$Runner=Join-Path $RunnerOut 'Tooba.MigrationRunner.dll'
$Manifest=Join-Path $Work 'prepared.json'
$MarketplaceStoreManifest=Join-Path $Work 'marketplace-merchandising.json'
$ExplicitMarketplaceStoreId=[Environment]::GetEnvironmentVariable('Tooba__StoreCommerce__MerchandisingStoreId','Process')
$State=Join-Path $Work 'active.json'
$Container='postgres-db'
$Base='http://127.0.0.1:5088'
$ScriptFile=$PSCommandPath
$PSExe=(Get-Process -Id $PID).Path
$Profiles=@{
    SingleStore=@{Database='tooba_alpha'; Reference='tenant-alpha'; Deployment='dev-singlestore'; Tenant='store-alpha'; Browser='http://127.0.0.1:3000/fa'}
    Marketplace=@{Database='tooba_marketplace'; Reference='marketplace'; Deployment='dev-marketplace'; Tenant=''; Browser='http://localhost:3000/fa'}
}
New-Item -ItemType Directory -Path $Work -Force | Out-Null
function Read-Json([string]$Path){ Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json }
function Write-Json([string]$Path,$Value){
    $Value | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$Path.tmp" -Encoding UTF8
    Move-Item -LiteralPath "$Path.tmp" -Destination $Path -Force
}
function Invoke-Docker([string[]]$Arguments){
    $result=& docker @Arguments
    if($LASTEXITCODE -ne 0){throw 'Local DEV Docker command failed.'}
    return $result
}
function Sql([string]$Db,[string]$Query){
    if($Db -notin @('postgres','tooba_alpha','tooba_marketplace','tooba_messaging')){throw 'Unapproved DB.'}
    $a=@('exec',$Container,'psql','-X','-U','admin','-d',$Db,'-At','-v','ON_ERROR_STOP=1','-c',$Query)
    return ((Invoke-Docker $a) -join [Environment]::NewLine).Trim()
}
function Get-SystemId {
    $id=Sql 'postgres' 'SELECT system_identifier::text FROM pg_control_system()'
    if($id -notmatch '^\d+$' -or (Sql 'tooba_alpha' 'SELECT current_database()') -ne 'tooba_alpha'){throw 'Existing PostgreSQL identity not verified.'}
    return $id
}
function Port-Owners { Get-NetTCPConnection -State Listen -LocalPort 5088 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique }
function Process-Record([int]$ProcessId){ Get-CimInstance Win32_Process -Filter "ProcessId = $ProcessId" -ErrorAction SilentlyContinue }
function Provenance { try{Invoke-RestMethod "$Base/__platform-commerce" -TimeoutSec 5}catch{$null} }
function Property-Value($Object,[string]$Name){
    if($null -eq $Object){return $null}
    $property=$Object.PSObject.Properties[$Name]
    if($null -eq $property){return $null}
    return $property.Value
}
function Assert-Provenance($Actual,[string]$Name){
    $p=$Profiles[$Name]
    if($null -eq $Actual -or (Property-Value $Actual 'edition') -ne $Name -or (Property-Value $Actual 'deploymentId') -ne $p.Deployment -or [string](Property-Value $Actual 'tenantId') -ne [string]$p.Tenant -or (Property-Value $Actual 'connectionReference') -ne $p.Reference){throw "Provenance mismatch: $Name."}
}
function File-Hash([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash}
function Connection-Part([string]$ConnectionString,[string]$Key){
    foreach($part in $ConnectionString.Split(';')){
        $index=$part.IndexOf('=')
        if($index -gt 0 -and $part.Substring(0,$index).Trim() -ieq $Key){return $part.Substring($index+1).Trim()}
    }
    return ''
}
function Get-Connections {
    $cfg=Read-Json (Join-Path $Content 'appsettings.Development.json')
    $refs=@{}
    foreach($name in @('tenant-alpha','marketplace','messaging')){
        $property=$cfg.Tooba.PostgreSQL.ConnectionReferences.PSObject.Properties[$name]
        if($null -ne $property){$refs[$name]=[string]$property.Value}
    }
    $local=Join-Path $Work 'local-connections.json'
    if(Test-Path -LiteralPath $local){
        foreach($property in (Read-Json $local).PSObject.Properties){
            if($property.Name -notin @('tenant-alpha','marketplace','messaging')){throw 'Unexpected private connection reference.'}
            $refs[$property.Name]=[string]$property.Value
        }
    }
    foreach($name in @('tenant-alpha','marketplace','messaging')){
        if(-not $refs.ContainsKey($name) -or [string]::IsNullOrWhiteSpace($refs[$name])){throw "Missing local reference: $name"}
        $hostPart=Connection-Part $refs[$name] 'Host'
        $dbPart=Connection-Part $refs[$name] 'Database'
        if($hostPart -notin @('127.0.0.1','localhost','::1')){throw "Non-loopback reference: $name"}
        $allowed=switch($name){'tenant-alpha'{'tooba_alpha'} 'marketplace'{'tooba_marketplace'} 'messaging'{'tooba_messaging';'tooba_alpha'}}
        if($dbPart -notin @($allowed)){throw "DB name mismatch: $name"}
    }
    return $refs
}
# This is DEV control-plane provisioning, never a fallback in the product or a shared store identity.
function Read-MarketplaceMerchandisingStore([string]$PgId){
    if(-not(Test-Path -LiteralPath $MarketplaceStoreManifest)){return $null}
    $identity=Read-Json $MarketplaceStoreManifest
    $value=[Guid]::Empty
    if($identity.systemId -ne $PgId -or $identity.database -ne 'tooba_marketplace' -or
        $identity.databaseOid -ne (Marketplace-Oid) -or $identity.deploymentId -ne $Profiles.Marketplace.Deployment -or
        -not [Guid]::TryParse([string]$identity.storeId,[ref]$value) -or $value -eq [Guid]::Empty){
        throw 'Marketplace merchandising provisioning identity mismatch.'
    }
    return $value.ToString('D')
}
function Assert-MarketplaceMerchandisingConfiguration([string]$StoreId){
    $configured=@($ExplicitMarketplaceStoreId)
    foreach($name in @('appsettings.json','appsettings.Development.json')){
        $cfg=Read-Json (Join-Path $Content $name)
        $configured+=Property-Value (Property-Value (Property-Value $cfg 'Tooba') 'StoreCommerce') 'MerchandisingStoreId'
    }
    foreach($candidate in $configured){
        if([string]::IsNullOrWhiteSpace([string]$candidate)){continue}
        $parsed=[Guid]::Empty
        if(-not [Guid]::TryParse([string]$candidate,[ref]$parsed) -or $parsed -eq [Guid]::Empty -or
            [string]::IsNullOrEmpty($StoreId) -or $parsed.ToString('D') -ne $StoreId){
            throw 'Existing Marketplace merchandising configuration must be reconciled by its owner; no overwrite.'
        }
    }
}
function Provision-MarketplaceMerchandisingStore([string]$PgId,[string]$Oid){
    $existing=Read-MarketplaceMerchandisingStore $PgId
    Assert-MarketplaceMerchandisingConfiguration $existing
    if($existing){return}
    # New identity only for approved empty merchandising scope after migration and verified backup.
    if((Sql 'tooba_marketplace' 'SELECT EXISTS (SELECT 1 FROM promotion.merchandising_campaigns)') -ne 'f'){
        throw 'Marketplace merchandising data already exists without a provisioned StoreId; refusing another identity.'
    }
    if((Marketplace-Oid) -ne $Oid){throw 'Marketplace DB identity changed during StoreId provisioning.'}
    $storeId=[Guid]::NewGuid().ToString('D')
    Write-Json $MarketplaceStoreManifest @{systemId=$PgId;database='tooba_marketplace';databaseOid=$Oid;deploymentId=$Profiles.Marketplace.Deployment;storeId=$storeId;createdAt=(Get-Date).ToString('o')}
    Write-Host 'Marketplace DEV merchandising StoreId provisioned; persistent local control-plane identity.'
}
function Set-Profile([string]$Name,[string]$PgId,[string]$LaunchId=''){
    $refs=Get-Connections
    Get-ChildItem Env: | Where-Object {
        $_.Name -like 'Tooba__PostgreSQL__ConnectionReferences__*' -or $_.Name -like 'Tooba__SingleStore__Tenants__*' -or
        $_.Name -like 'Tooba__Marketplace__*' -or $_.Name -like 'Tooba__Development__Marketplace*'
    } | ForEach-Object{[Environment]::SetEnvironmentVariable($_.Name,$null,'Process')}
    $env:ASPNETCORE_ENVIRONMENT='Development'
    $env:DOTNET_ENVIRONMENT='Development'
    $env:ASPNETCORE_URLS=$Base
    $env:TOOBA_DUAL_EDITION_SWITCH='1'
    $env:TOOBA_DUAL_EDITION_PG_SYSTEM_ID=$PgId
    $env:TOOBA_DUAL_EDITION_STOP_EVENT="Global\ToobaDevSwitch-$LaunchId"
    $env:TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP='0'
    $env:Tooba__Edition=$Name
    $env:Tooba__DeploymentId=$Profiles[$Name].Deployment
    $env:Tooba__Marketplace__ConnectionReference='marketplace'
    $env:Tooba__Authorization__Mode='InMemory'
    $env:Payment__Mode='Sandbox'
    $env:Tooba__CatalogDemo__RunLegacyBootstraps='false'
    $env:Tooba__CatalogDemo__AllowResetAndSeed='false'
    $env:Tooba__ShippingOneLevelCatalog__Enabled='true'
    # Per-edition explicit nonsecret DEV shipping flags. No connection, identity, external provider
    # or payment override is accepted. Defaults remain those of the committed Development config.
    $flagFile=Join-Path $Work 'local-shipping-flags.json'
    foreach($key in @('Tooba__ShippingOwnedRateAuthority__Enabled','Tooba__ShippingOperationalShadow__Enabled','Tooba__ShippingOneLevelCatalog__Enabled')){
        if($key -ne 'Tooba__ShippingOneLevelCatalog__Enabled'){[Environment]::SetEnvironmentVariable($key,$null,'Process')}
    }
    if(Test-Path -LiteralPath $flagFile){
        $flags=(Read-Json $flagFile).PSObject.Properties[$Name]
        if($null -ne $flags){
            foreach($flag in $flags.Value.PSObject.Properties){
                if($flag.Name -notin @('Tooba__ShippingOwnedRateAuthority__Enabled','Tooba__ShippingOperationalShadow__Enabled','Tooba__ShippingOneLevelCatalog__Enabled') -or $flag.Value -isnot [bool]){throw 'Unapproved local shipping flag.'}
                [Environment]::SetEnvironmentVariable($flag.Name,([string]$flag.Value).ToLowerInvariant(),'Process')
            }
        }
    }
    $env:Tooba__Messaging__Enabled='true'
    $env:Tooba__Messaging__Transport='PostgreSql'
    $env:Tooba__Messaging__Schema='transport'
    $env:Tooba__Messaging__UseInProcessTestDouble='false'
    $env:Tooba__Outbox__Enabled='true'
    foreach($k in $refs.Keys){[Environment]::SetEnvironmentVariable("Tooba__PostgreSQL__ConnectionReferences__$k",$refs[$k],'Process')}
    if($Name -eq 'Marketplace'){
        $env:Tooba__Messaging__ConnectionReference='marketplace'
        $env:Tooba__StoreCommerce__Market='IR'
        $env:Tooba__StoreCommerce__DefaultCurrency='IRR'
        $env:Tooba__StoreCommerce__SalesChannel='Marketplace'
        $provisionedStoreId=Read-MarketplaceMerchandisingStore $PgId
        if($provisionedStoreId){
            Assert-MarketplaceMerchandisingConfiguration $provisionedStoreId
            $env:Tooba__StoreCommerce__MerchandisingStoreId=$provisionedStoreId
        }elseif($ExplicitMarketplaceStoreId){
            $env:Tooba__StoreCommerce__MerchandisingStoreId=$ExplicitMarketplaceStoreId
        }
        $env:Tooba__Media__LocalRoot=(Join-Path $Content 'App_Data\marketplace\media')
        $env:Tooba__Development__MarketplaceReferenceData__Enabled='true'
        $env:Tooba__Development__MarketplaceSellableSeed__Enabled='true'
        $env:Tooba__Development__MarketplaceSellerAccess__Enabled='true'
        $env:Tooba__Development__MarketplaceAdmin__Enabled='true'
        $env:Tooba__Development__MarketplaceAdmin__Identifier='admin-actor@tooba.local'
    }else{
        [Environment]::SetEnvironmentVariable('Tooba__StoreCommerce__MerchandisingStoreId',$null,'Process')
        $env:Tooba__Messaging__ConnectionReference='messaging'
        $env:Tooba__Media__LocalRoot=(Join-Path $Content 'App_Data\media')
    }
}
function Migrations([string]$Name,[string]$Command,[string]$PgId){
    Set-Profile $Name $PgId
    $a=@($Runner,$Command)
    if($Name -eq 'SingleStore'){$a+=@('--tenant','store-alpha')}
    & dotnet @a
    if($LASTEXITCODE -ne 0){throw "MigrationRunner $Command failed for $Name."}
}
function Backup([string]$Db){
    $id=[Guid]::NewGuid().ToString('N')
    $remote="/tmp/tooba-tb297-$Db-$id.dump"
    $local=Join-Path $Work "$Db-$id.dump"
    try{
        Invoke-Docker @('exec',$Container,'pg_dump','-U','admin','-d',$Db,'-Fc','-f',$remote) | Out-Null
        Invoke-Docker @('exec',$Container,'pg_restore','--list',$remote) | Out-Null
        Invoke-Docker @('cp',($Container+':'+$remote),$local) | Out-Null
        if((Get-Item -LiteralPath $local).Length -lt 1){throw 'Backup empty.'}
        @{database=$Db;file=$local;sha256=(File-Hash $local)}
    }finally{Invoke-Docker @('exec',$Container,'rm','-f',$remote)|Out-Null}
}
function Marketplace-Oid {
    return (Sql 'postgres' "SELECT oid::text FROM pg_database WHERE datname='tooba_marketplace'")
}
function Assert-Prepared([string]$PgId){
    if(-not(Test-Path -LiteralPath $Manifest)){throw 'Run Prepare once; Switch never builds.'}
    $m=Read-Json $Manifest
    if($m.systemId -ne $PgId -or $m.hostSha -ne (File-Hash $Dll) -or $m.runnerSha -ne (File-Hash $Runner)){throw 'Prepared binary or PostgreSQL identity changed.'}
    if((Sql 'tooba_marketplace' 'SELECT current_database()') -ne 'tooba_marketplace' -or $m.marketplaceOid -ne (Marketplace-Oid)){throw 'Marketplace DB identity changed.'}
    return $m
}
function Prepare([string]$PgId){
    Get-Connections | Out-Null
    if($ProvisionMarketplaceMerchandising){
        $marker=Join-Path $Work 'marketplace-provisioning.json'
        if($MerchandisingExpectedSystemId -ne $PgId -or $MerchandisingExpectedOid -ne (Marketplace-Oid) -or
            -not(Test-Path -LiteralPath $marker)){
            throw 'Marketplace merchandising provisioning requires the previously verified DEV database.'
        }
        $provisioning=Read-Json $marker
        if($provisioning.systemId -ne $PgId -or $provisioning.database -ne 'tooba_marketplace' -or
            $provisioning.databaseOid -ne $MerchandisingExpectedOid){throw 'Marketplace ownership marker mismatch.'}
        Assert-MarketplaceMerchandisingConfiguration (Read-MarketplaceMerchandisingStore $PgId)
    }
    $old=if(Test-Path -LiteralPath $Manifest){Read-Json $Manifest}else{$null}
    if($null -ne $old -and $old.systemId -ne $PgId){throw 'Existing preparation belongs to another server.'}
    foreach($owner in @(Port-Owners)){
        $info=Process-Record $owner
        if($null -ne $info -and [string]$info.ExecutablePath -eq $Exe){throw 'Stop managed Host before rebuilding.'}
    }
    $alpha=Backup 'tooba_alpha'
    & dotnet build (Join-Path $Content 'Tooba.Host.csproj') -c Debug -o $HostOut --nologo -v minimal
    if($LASTEXITCODE -ne 0){throw 'Host build failed.'}
    & dotnet build (Join-Path $Root 'src\backend\Host\Tooba.MigrationRunner\Tooba.MigrationRunner.csproj') -c Debug -o $RunnerOut --nologo -v minimal
    if($LASTEXITCODE -ne 0){throw 'MigrationRunner build failed.'}
    # Before creating Marketplace, prove the configured real alpha connection and server through Npgsql.
    if (@(Port-Owners).Count -eq 0) { Migrations 'SingleStore' 'apply' $PgId }
    Migrations 'SingleStore' 'status' $PgId
    $oid=Marketplace-Oid
    $marker=Join-Path $Work 'marketplace-provisioning.json'
    $hasMarker=Test-Path -LiteralPath $marker
    $adoptRequested=(-not [string]::IsNullOrWhiteSpace($AdoptMarketplaceOid)) -or (-not [string]::IsNullOrWhiteSpace($ExpectedMarketplaceSystemId))
    if($adoptRequested -and ($AdoptMarketplaceOid -notmatch '^\d+$' -or $ExpectedMarketplaceSystemId -ne $PgId -or $AdoptMarketplaceOid -ne $oid -or $hasMarker -or $null -ne $old)){
        throw 'Explicit Marketplace adoption requires matching existing DB OID and PostgreSQL system ID, without prior ownership.'
    }
    if($hasMarker){
        $prior=Read-Json $marker
        if($prior.systemId -ne $PgId -or $prior.database -ne 'tooba_marketplace' -or $prior.databaseOid -ne $oid -or $oid -notmatch '^\d+$'){throw 'Provisioning marker mismatch.'}
    }
    if([string]::IsNullOrWhiteSpace($oid)){
        if($null -ne $old -or $hasMarker){throw 'Previously prepared Marketplace DB disappeared; refusing recreation.'}
        Invoke-Docker @('exec',$Container,'createdb','-U','admin','tooba_marketplace')|Out-Null
        $oid=Marketplace-Oid
    }elseif($oid -match '^\d+$'){
        $relations=Sql 'tooba_marketplace' "SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')"
        if($relations -ne '0' -and -not $hasMarker -and -not $adoptRequested){throw 'Nonempty Marketplace DB is not owned by this workflow; verified explicit adoption required.'}
    }else{throw 'Unexpected DB catalog result.'}
    if($oid -notmatch '^\d+$'){throw 'Marketplace DB OID not verified.'}
    # Explicit adoption is for independently verified DEV only; it never substitutes for provenance review.
    if((Sql 'postgres' "SELECT count(*) FROM pg_stat_activity WHERE datname='tooba_marketplace'") -ne '0'){throw 'Marketplace database has active sessions; refusing commissioning.'}
    $mp=Backup 'tooba_marketplace'
    if((Marketplace-Oid) -ne $oid -or (File-Hash $mp.file) -ne $mp.sha256){throw 'Marketplace identity or backup changed.'}
    if(-not $hasMarker){Write-Json $marker @{systemId=$PgId;database='tooba_marketplace';databaseOid=$oid;adopted=$adoptRequested;initialBackup=$mp;createdAt=(Get-Date).ToString('o')}}
    Migrations 'Marketplace' 'apply' $PgId
    Migrations 'Marketplace' 'status' $PgId
    if((Marketplace-Oid) -ne $oid){throw 'Marketplace identity changed during commissioning.'}
    if($ProvisionMarketplaceMerchandising){Provision-MarketplaceMerchandisingStore $PgId $oid}
    Write-Json $Manifest @{systemId=$PgId;marketplaceOid=$oid;hostSha=(File-Hash $Dll);runnerSha=(File-Hash $Runner);alphaBackup=$alpha;marketplaceBackup=$mp;preparedAt=(Get-Date).ToString('o')}
    Write-Host 'PREPARED: build/database only; runtime acceptance still required.'
}
function Assert-Managed($Record,[int]$Listener){
    if($null -eq $Record -or [int]$Record.pid -ne $Listener){throw 'Unmanaged or stale Host state.'}
    $info=Process-Record $Listener
    if($null -eq $info -or [string]$info.ExecutablePath -ne $Exe -or (Get-Process -Id $Listener).StartTime.ToUniversalTime().Ticks.ToString() -ne [string]$Record.startTicks){throw 'Host PID identity changed.'}
    Assert-Provenance (Provenance) ([string]$Record.edition)
}
function Wait-Exit([int]$ProcessId,[int]$Seconds){
    $end=(Get-Date).AddSeconds($Seconds)
    while((Get-Date) -lt $end){
        if($null -eq (Process-Record $ProcessId) -and @(Port-Owners).Count -eq 0){return}
        Start-Sleep -Milliseconds 400
    }
    throw "Host did not stop safely (pid $ProcessId); no forced termination."
}
function Stop-Managed($Record){
    $owners=@(Port-Owners)
    if($owners.Count -ne 1){throw 'Expected exactly one managed listener.'}
    Assert-Managed $Record $owners[0]
    $event=[System.Threading.EventWaitHandle]::OpenExisting("Global\ToobaDevSwitch-$($Record.runId)")
    try{[void]$event.Set()}finally{$event.Dispose()}
    Wait-Exit ([int]$Record.pid) 60
    Remove-Item -LiteralPath $State -Force -ErrorAction SilentlyContinue
}
function Stop-Legacy([int]$Listener){
    if(-not $AdoptLegacy -or $Edition -ne 'SingleStore'){throw 'First adoption requires SingleStore -AdoptLegacy and recorded original launch/backup.'}
    Assert-Provenance (Provenance) 'SingleStore'
    $info=Process-Record $Listener
    $prefix=$Root.TrimEnd('\')+'\'
    if($null -eq $info -or $info.Name -ne 'Tooba.Host.exe' -or -not ([string]$info.ExecutablePath).StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Legacy process ownership not proven; use existing DEV lifecycle procedure.'}
    Write-Host "One-time legacy takeover of verified PID $Listener."
    Stop-Process -Id $Listener
    Wait-Exit $Listener 30
}
function Assert-Ready([string]$Name){
    Assert-Provenance (Provenance) $Name
    foreach($path in @('/health','/ready')){
        if((Invoke-WebRequest "$Base$path" -UseBasicParsing -TimeoutSec 8).StatusCode -ne 200){throw 'Host not ready.'}
    }
    $admin=Invoke-RestMethod "$Base/v1/admin/dev-context" -TimeoutSec 8
    if(-not $admin.actorUserId){throw 'Real Development admin missing.'}
    $headers=@{'X-Tooba-Dev-Actor-User-Id'=[string]$admin.actorUserId}
    foreach($path in @('/v1/admin/languages','/v1/admin/offers/creation-capabilities')){
        if((Invoke-WebRequest "$Base$path" -Headers $headers -UseBasicParsing -TimeoutSec 10).StatusCode -ne 200){throw 'Admin endpoint not ready.'}
    }
    $sellers=Invoke-RestMethod "$Base/v1/seller/dev-contexts" -TimeoutSec 10
    if(@($sellers.actors).Count -lt 1){throw 'Linked Development seller missing.'}
    if($Name -eq 'Marketplace'){
        $authorized=@()
        foreach($actor in $sellers.actors){
            $sh=@{'X-Tooba-Dev-Actor-User-Id'=[string]$actor.actorUserId;'X-Tooba-Seller-Party-Id'=[string]$actor.sellerPartyId}
            $cap=Invoke-RestMethod "$Base/v1/seller/access-control/me/capabilities" -Headers $sh -TimeoutSec 10
            $edit=@($cap.permissions|Where-Object{$_.permissionId -eq 'product.edit' -and -not $_.deniedByCeiling -and [string]$_.scopeKind -in @('1','GlobalWithinOwner')})
            if([string]$cap.userId -eq [string]$actor.actorUserId -and $edit.Count -gt 0){$authorized+=$actor.sellerPartyId}
        }
        if(@($authorized|Select-Object -Unique).Count -lt 2){throw 'Two real edit-authorized Marketplace sellers required.'}
        if((Sql 'tooba_marketplace' "SELECT count(*) FROM inventory.locations WHERE owner_kind='Marketplace' AND seller_party_id IS NULL AND status='Active'") -eq '0'){throw 'Marketplace active warehouse missing.'}
    }
    if((Invoke-WebRequest ($Profiles[$Name].Browser) -UseBasicParsing -TimeoutSec 20).StatusCode -ne 200){throw 'Next not ready.'}
}
function Wrapper-Alive([int]$ProcessId){
    return ($null -ne (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue))
}
function Launch-Receipt([string]$Name,[string]$Id){
    return (Join-Path $Work "$Name-$Id.launch.json")
}
function Start-Managed([string]$Name,[string]$PgId){
    if(@(Port-Owners).Count -ne 0){throw 'Host port occupied.'}
    $id=[Guid]::NewGuid().ToString('N')
    $command='"'+$PSExe+'" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$ScriptFile+'" -Action Serve -Edition '+$Name+' -SystemId '+$PgId+' -RunId '+$id
    $created=Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{CommandLine=$command;CurrentDirectory=$Root}
    if($null -eq $created -or $created.ReturnValue -ne 0){throw 'Detached launcher failed.'}
    $wrapper=[int]$created.ProcessId
    $receipt=Launch-Receipt $Name $id
    Write-Host "START: $Name | run=$id | wrapper=$wrapper"
    $deadline=(Get-Date).AddSeconds(180)
    try{
        while((Get-Date) -lt $deadline){
            $owners=@(Port-Owners)
            if($owners.Count -gt 1){throw 'Multiple listeners.'}
            if($owners.Count -eq 1){
                $info=Process-Record $owners[0]
                if($null -eq $info -or [string]$info.ExecutablePath -ne $Exe -or [int]$info.ParentProcessId -ne $wrapper){throw 'Unrelated listener appeared.'}
                $ctx=Provenance
                if($null -ne $ctx){
                    Assert-Provenance $ctx $Name
                    $record=@{edition=$Name;pid=[int]$owners[0];wrapperPid=$wrapper;runId=$id;startTicks=(Get-Process -Id $owners[0]).StartTime.ToUniversalTime().Ticks.ToString();systemId=$PgId;hostSha=(File-Hash $Dll)}
                    Write-Json $State $record
                    # The listener may precede hosted-service readiness; allow only a bounded readiness wait.
                    $readyDeadline=(Get-Date).AddSeconds(30)
                    $ready=$false
                    while((Get-Date) -lt $readyDeadline){
                        try{ $ready=(Invoke-WebRequest "$Base/ready" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 }catch{}
                        if($ready){break}
                        Start-Sleep -Milliseconds 500
                    }
                    if(-not $ready){throw 'Hosted services did not become ready.'}
                    Assert-Ready $Name
                    return
                }
            }
            if(-not (Wrapper-Alive $wrapper)){
                $detail='no launch receipt'
                if(Test-Path -LiteralPath $receipt){
                    $last=Read-Json $receipt
                    $detail="stage=$($last.stage); exitCode=$($last.exitCode); errorType=$($last.errorType)"
                }
                throw "Host exited before readiness ($Name, run=$id, $detail); inspect private launch/stdout/stderr logs."
            }
            Start-Sleep -Seconds 1
        }
        throw 'Bounded Host startup timeout.'
    }catch{
        # A slow child can create its stop event after the first failed startup probe.
        # Signal only this run's lease; never kill an unverified process or an unrelated listener.
        $end=(Get-Date).AddSeconds(60)
        $signaled=$false
        while((Get-Date) -lt $end -and (Wrapper-Alive $wrapper)){
            if(-not $signaled){
                try{
                    $event=[System.Threading.EventWaitHandle]::OpenExisting("Global\ToobaDevSwitch-$id")
                    try{[void]$event.Set();$signaled=$true}finally{$event.Dispose()}
                }catch{}
            }
            Start-Sleep -Milliseconds 400
        }
        if(-not (Wrapper-Alive $wrapper) -and @(Port-Owners).Count -eq 0){
            Remove-Item -LiteralPath $State -Force -ErrorAction SilentlyContinue
        }else{
            # Leave a marker even if the listener never appeared: rollback must not start a competing Host.
            if(-not(Test-Path -LiteralPath $State)){
                Write-Json $State @{edition=$Name;pid=0;wrapperPid=$wrapper;runId=$id;startTicks='';systemId=$PgId;hostSha=(File-Hash $Dll)}
            }
            Write-Warning "Startup cleanup incomplete for run=$id; rollback refused until verified stopped."
        }
        throw
    }
}
if($Action -eq 'Serve'){
    if($RunId -notmatch '^[0-9a-f]{32}$' -or $SystemId -notmatch '^\d+$'){throw 'Serve is internal.'}
    $out=Join-Path $Work "$Edition-$RunId.stdout.log"
    $err=Join-Path $Work "$Edition-$RunId.stderr.log"
    $receipt=Launch-Receipt $Edition $RunId
    $entry=@{edition=$Edition;runId=$RunId;wrapperPid=$PID;hostPid=$null;stage='profile';exitCode=$null;errorType=$null}
    Write-Json $receipt $entry
    $child=$null
    $code=1
    try{
        Set-Profile $Edition $SystemId $RunId
        $entry.stage='native-start'
        Write-Json $receipt $entry
        # Windows PowerShell native stderr can become ErrorRecord under ErrorActionPreference=Stop.
        # Start-Process uses native stream redirection instead of the PowerShell error pipeline.
        # The wrapper stays alive as the verified parent until the actual Host exits.
        $child=Start-Process -FilePath $Exe -ArgumentList @('--contentRoot',('"' + $Content + '"')) -WorkingDirectory $Root -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
        $entry.hostPid=$child.Id
        $entry.stage='native-running'
        Write-Json $receipt $entry
        $child.WaitForExit()
        $code=$child.ExitCode
        $entry.stage='native-exited'
        $entry.exitCode=$code
    }catch{
        $entry.stage='wrapper-error'
        $entry.errorType=$_.Exception.GetType().FullName
        # Do not dump exception messages or environment (connection strings may be present).
        # If a child was created, keep the wrapper alive until it exits so ownership remains provable.
        if($null -ne $child){
            try{$child.WaitForExit();$entry.exitCode=$child.ExitCode}catch{}
        }
    }finally{
        if($null -ne $child){$child.Dispose()}
        Write-Json $receipt $entry
    }
    exit $code
}
$lock=[System.IO.File]::Open((Join-Path $Work 'switch.lock'),[System.IO.FileMode]::OpenOrCreate,[System.IO.FileAccess]::ReadWrite,[System.IO.FileShare]::None)
try{
    if($Action -eq 'Stop'){
        $owners=@(Port-Owners)
        if($owners.Count -eq 1 -and (Test-Path $State)){Stop-Managed (Read-Json $State)}
        elseif($owners.Count -ne 0){throw 'Unmanaged Host; refusing stop.'}
        return
    }
    $pg=Get-SystemId
    if($Action -eq 'Status'){
        [pscustomobject]@{systemId=$pg;active=(Provenance);listeners=@(Port-Owners);prepared=(Test-Path $Manifest)}|ConvertTo-Json -Depth 5
        return
    }
    if($Action -eq 'Prepare'){Prepare $pg;return}
    $owners=@(Port-Owners)
    if($owners.Count -gt 1){throw 'Multiple listeners.'}
    $prepared=Assert-Prepared $pg
    Get-Connections|Out-Null
    $previous=$null
    if($owners.Count -eq 1){
        $record=if(Test-Path -LiteralPath $State){Read-Json $State}else{$null}
        if($null -ne $record){
            Assert-Managed $record $owners[0]
            if($record.systemId -ne $pg -or $record.hostSha -ne $prepared.hostSha){throw 'Managed preparation changed.'}
            if($record.edition -eq $Edition){Assert-Ready $Edition}
            else{$previous=[string]$record.edition;Stop-Managed $record}
        }else{Stop-Legacy $owners[0]}
    }
    if(@(Port-Owners).Count -eq 0){
        if(Test-Path -LiteralPath $State){
            $stale=Read-Json $State
            if((Wrapper-Alive ([int]$stale.wrapperPid)) -or ([int]$stale.pid -gt 0 -and (Wrapper-Alive ([int]$stale.pid)))){throw 'Prior managed process still exists; refusing competing startup.'}
            Remove-Item -LiteralPath $State -Force
        }
        try{Start-Managed $Edition $pg}catch{
            if($previous -and @(Port-Owners).Count -eq 0 -and -not(Test-Path -LiteralPath $State)){
                Write-Host "Requested profile failed; one rollback to $previous."
                Start-Managed $previous $pg
            }
            throw
        }
    }
    Write-Host "ACTIVE: $Edition | $($Profiles[$Edition].Database) | Host :5088 | Next :3000"
    Write-Host 'Close previous edition tabs; use distinct browser origin.'
    if(-not $NoBrowser){Start-Process ($Profiles[$Edition].Browser)}
}finally{$lock.Dispose()}
