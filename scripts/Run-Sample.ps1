<#
.SYNOPSIS
    End-to-end check of AspireWorkspace: two independent AppHosts, one gateway, dynamic ports, stable names.

.DESCRIPTION
    Starts the gateway on a non-privileged port with a temporary directory and certificate store, starts the Identity and
    Consumer sample AppHosts, and verifies: stable HTTPS names, a JWT issued by one AppHost and validated by the other through
    the stable issuer URL, survival of an Identity restart on new ports, the Direct-mode timeout failure, and the
    "gateway not running" warning. The CA is trusted only by curl --cacert and by the sample's own HttpClient; no system
    trust store, hosts file or firewall is touched. Everything it starts is stopped again (only the processes it started).

.PARAMETER Configuration
    Build configuration. Default Debug.

.PARAMETER GatewayPort
    Gateway port. Default 8443 (no admin rights needed).

.PARAMETER CrlPort
    Loopback port of the CRL listener. Default 18444.

.PARAMETER SkipBuild
    Do not build first.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Debug',
    [int]$GatewayPort = 8443,
    [int]$CrlPort = 18444,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = Join-Path $repo ".tmp/sample-run/$stamp"
New-Item -ItemType Directory -Force -Path $run | Out-Null
$domain = 'dev.localhost'
$stable = { param($n) "https://$n.$domain`:$GatewayPort" }

$env:ASPIRE_WORKSPACE_DIR = Join-Path $run 'workspace/endpoints'
$env:ASPIRE_WORKSPACE_PORT = "$GatewayPort"
$env:ASPIRE_WORKSPACE_CRL_PORT = "$CrlPort"
$env:ASPIRE_WORKSPACE_DOMAIN = $domain
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$certs = Join-Path $run 'workspace/certs'
$ca = Join-Path $certs 'ca.pem'

$started = New-Object System.Collections.Generic.List[int]
$results = New-Object System.Collections.Generic.List[object]

function Show-Result([string]$Name, [bool]$Ok, [string]$Detail = '') {
    $results.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
    $tag = if ($Ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("[{0}] {1}{2}" -f $tag, $Name, $(if ($Detail) { " - $Detail" } else { '' }))
}

function Start-Logged([string]$Name, [string[]]$Arguments, [hashtable]$Environment = @{}) {
    foreach ($key in $Environment.Keys) { Set-Item -Path "Env:$key" -Value $Environment[$key] }
    try {
        $proc = Start-Process -FilePath 'dotnet' -ArgumentList $Arguments -PassThru -WindowStyle Hidden `
            -RedirectStandardOutput (Join-Path $run "$Name.out.log") -RedirectStandardError (Join-Path $run "$Name.err.log")
    }
    finally {
        foreach ($key in $Environment.Keys) { Remove-Item -Path "Env:$key" -ErrorAction SilentlyContinue }
    }
    $started.Add($proc.Id)
    return $proc
}

function Stop-Tree([System.Diagnostics.Process]$Process) {
    if ($Process -and -not $Process.HasExited) { & taskkill.exe /T /F /PID $Process.Id | Out-Null }
    $Process.WaitForExit(15000) | Out-Null
}

function Wait-Until([scriptblock]$Condition, [int]$Seconds = 90) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Get-Entries([string]$Name) {
    $dir = Join-Path $env:ASPIRE_WORKSPACE_DIR $Name
    if (-not (Test-Path $dir)) { return @() }
    Get-ChildItem $dir -Filter *.json | ForEach-Object { Get-Content $_.FullName -Raw | ConvertFrom-Json }
}

function Invoke-Curl([string[]]$CurlArguments) {
    $output = & curl.exe -sS --max-time 20 --cacert $ca -w "`n%{http_code}" @CurlArguments 2>&1
    $lines = @($output)
    $code = $lines[-1]
    $body = ($lines | Select-Object -SkipLast 1) -join "`n"
    [pscustomobject]@{ Code = "$code"; Body = $body }
}

$gateway = $null; $identity = $null; $identity2 = $null; $consumer = $null; $direct = $null
try {
    Write-Host "Run folder: $run"
    if (-not $SkipBuild) {
        Write-Host 'Building...'
        & dotnet build (Join-Path $repo 'AspireWorkspace.slnx') -c $Configuration -nodeReuse:false -p:UseSharedCompilation=false | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'build failed' }
    }
    $tool = Join-Path $repo "src/AspireWorkspace.Tool/bin/$Configuration/net11.0/AspireWorkspace.Tool.dll"
    # The AppHosts run as plain processes (not through `dotnet run`, which hands over to the Aspire CLI: it enforces a single
    # instance per AppHost and manages dev certificates). The environment mirrors Properties/launchSettings.json, all ports dynamic.
    $apphostEnvironment = @{
        ASPNETCORE_ENVIRONMENT = 'Development'
        ASPNETCORE_URLS = 'http://127.0.0.1:0'
        ASPIRE_ALLOW_UNSECURED_TRANSPORT = 'true'
        ASPIRE_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS = 'true'
        ASPIRE_DASHBOARD_OTLP_HTTP_ENDPOINT_URL = 'http://127.0.0.1:0'
        ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL = 'http://127.0.0.1:0'
    }
    function Start-AppHost([string]$Log, [string]$Project, [hashtable]$Extra = @{}) {
        $dll = Join-Path $repo "samples/$Project/bin/$Configuration/net11.0/$Project.dll"
        Start-Logged $Log @($dll) ($apphostEnvironment + $Extra)
    }

    & dotnet $tool init | Out-Host
    Show-Result 'init creates CA and leaf' ((Test-Path $ca) -and (Test-Path (Join-Path $certs 'leaf.pem')))

    # 1. AppHost without gateway: must warn, not fail.
    $identity = Start-AppHost 'identity-apphost' 'Identity.AppHost'
    $ok = Wait-Until { @(Get-Entries 'identity').Count -ge 1 }
    Show-Result 'Identity AppHost publishes its entry without a gateway' $ok
    $warned = Wait-Until { (Get-Content (Join-Path $run 'identity-apphost.out.log') -Raw -ErrorAction SilentlyContinue) -match 'gateway is not reachable' } 20
    Show-Result 'AppHost warns when the gateway is not running (and keeps running)' ($warned -and -not $identity.HasExited)

    # 2. Gateway.
    $gateway = Start-Logged 'gateway' @($tool, 'start')
    $ok = Wait-Until { try { (Invoke-Curl @("$(& $stable 'x')/__workspace/health")).Code -eq '200' } catch { $false } } 30
    Show-Result 'gateway is healthy (HTTPS, CA via --cacert, revocation check ON)' $ok
    $crl = Invoke-Curl @("http://127.0.0.1:$CrlPort/ca.crl", '-o', 'NUL')
    Show-Result 'gateway serves the CRL on the loopback http port' ($crl.Code -eq '200') $crl.Code

    $ok = Wait-Until { (Invoke-Curl @("$(& $stable 'identity')/health")).Code -eq '200' } 60
    Show-Result 'identity reachable at its stable name (entry written before the gateway started)' $ok

    # 3. Consumer AppHost.
    $consumer = Start-AppHost 'consumer-apphost' 'Consumer.AppHost'
    $ok = Wait-Until { (Invoke-Curl @("$(& $stable 'consumer')/health")).Code -eq '200' } 90
    Show-Result 'consumer reachable at its stable name' $ok

    $cfg = Invoke-Curl @("$(& $stable 'consumer')/config")
    Show-Result 'consumer received the stable identity URL (no port pinned anywhere)' ($cfg.Body -match [regex]::Escape((& $stable 'identity'))) $cfg.Body

    $oidc = Invoke-Curl @("$(& $stable 'identity')/.well-known/openid-configuration")
    Show-Result 'issuer equals the stable URL' ($oidc.Body -match ('"issuer":"' + [regex]::Escape((& $stable 'identity')) + '"')) 

    function Get-Token { ((Invoke-Curl @('-X', 'POST', "$(& $stable 'identity')/token")).Body | ConvertFrom-Json).access_token }
    $token = Get-Token
    $who = Invoke-Curl @('-H', "Authorization: Bearer $token", "$(& $stable 'consumer')/whoami")
    Show-Result 'JWT from Identity validates in Consumer (cross-AppHost, stable issuer)' ($who.Code -eq '200' -and $who.Body -match 'sample-user') "$($who.Code) $($who.Body)"
    $unauth = Invoke-Curl @("$(& $stable 'consumer')/whoami")
    Show-Result 'no token -> 401' ($unauth.Code -eq '401')
    $call = Invoke-Curl @("$(& $stable 'consumer')/call-identity")
    Show-Result 'Consumer HttpClient calls Identity through the stable URL' ($call.Code -eq '200' -and $call.Body -match '^200') $call.Body

    # 4. Restart Identity on new ports.
    $oldPids = @(Get-Entries 'identity' | ForEach-Object { $_.appHostPid })
    $before = @(Get-Entries 'identity' | ForEach-Object { $_.endpoints | Where-Object scheme -eq 'https' | ForEach-Object url })
    Stop-Tree $identity
    $gone = Wait-Until { (Invoke-Curl @("$(& $stable 'identity')/health")).Code -eq '404' } 30
    Show-Result 'killed AppHost: gateway drops the route (404, dead pid ignored)' $gone
    $identity2 = Start-AppHost 'identity-apphost-2' 'Identity.AppHost'
    $back = Wait-Until { (Invoke-Curl @("$(& $stable 'identity')/health")).Code -eq '200' } 90
    Show-Result 'restarted Identity is reachable under the same stable name' $back
    $after = @(Get-Entries 'identity' | Where-Object { $oldPids -notcontains $_.appHostPid } | ForEach-Object { $_.endpoints | Where-Object scheme -eq 'https' | ForEach-Object url })
    Show-Result 'Aspire picked different dynamic ports' ($before.Count -gt 0 -and $after.Count -gt 0 -and ($before -join ',') -ne ($after -join ',')) "before=$($before -join ',') after=$($after -join ',')"
    # The restarted Identity has a new signing key. JwtBearer notices the unknown key id on the first request (which fails),
    # refreshes the metadata through the stable URL, and accepts the following ones: that is standard key rotation, not a gateway effect.
    $token2 = Get-Token
    $firstCode = (Invoke-Curl @('-H', "Authorization: Bearer $token2", "$(& $stable 'consumer')/whoami")).Code
    $who2 = $null
    $ok = Wait-Until { $script:who2 = Invoke-Curl @('-H', "Authorization: Bearer $token2", "$(& $stable 'consumer')/whoami"); $script:who2.Code -eq '200' } 20
    Show-Result 'new JWT validates in Consumer after the Identity restart (Consumer not restarted)' $ok "first request: $firstCode, then: $($who2.Code) $($who2.Body)"

    # 5. Direct mode, target missing: descriptive failure.
    $direct = Start-AppHost 'consumer-direct-apphost' 'Consumer.AppHost' @{
        SAMPLE_CONSUMER_NAME = 'consumer-direct'; SAMPLE_MODE = 'Direct'; SAMPLE_REFERENCE = 'missing-service'; SAMPLE_DIRECT_TIMEOUT_SECONDS = '4' }
    $failed = Wait-Until {
        $text = (Get-Content (Join-Path $run 'consumer-direct-apphost.out.log') -Raw -ErrorAction SilentlyContinue) + (Get-Content (Join-Path $run 'consumer-direct-apphost.err.log') -Raw -ErrorAction SilentlyContinue)
        $text -match "references workspace service 'missing-service' in Direct mode"
    } 90
    Show-Result 'Direct mode with a missing service fails with a descriptive message' $failed
}
catch {
    Show-Result 'script error' $false $_.Exception.Message
}
finally {
    foreach ($p in @($direct, $consumer, $identity2, $identity, $gateway)) { if ($p) { try { Stop-Tree $p } catch { Write-Verbose "Could not stop a process: $($_.Exception.Message)" } } }
    $leftover = @(Get-ChildItem $env:ASPIRE_WORKSPACE_DIR -Recurse -Filter *.json -ErrorAction SilentlyContinue).Count
    Write-Host "Directory entries left after shutdown (killed processes cannot clean up; readers ignore them): $leftover"
}

Write-Host ''
$failedCount = @($results | Where-Object { -not $_.Ok }).Count
Write-Host ("RESULT: {0} checks, {1} passed, {2} failed. Logs: {3}" -f $results.Count, ($results.Count - $failedCount), $failedCount, $run)
if ($failedCount -eq 0) { Write-Host 'PASS'; exit 0 } else { Write-Host 'FAIL'; exit 1 }
