$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$apiProject = Join-Path $root 'backend/src/CGMS.API'
$frontend = Join-Path $root 'frontend'
$vite = Join-Path $frontend 'node_modules/vite/bin/vite.js'
if (!(Test-Path $vite)) { throw 'Run npm install in frontend before starting the demo.' }
if (Get-NetTCPConnection -State Listen -LocalPort 15040,5176 -ErrorAction SilentlyContinue) {
    throw 'The demo is already running or port 15040 or 5176 is occupied.'
}

$secret = dotnet user-secrets list --project $apiProject | Where-Object { $_ -match '^ConnectionStrings:Cgms = ' }
if ($LASTEXITCODE -or !$secret) { throw 'Configure ConnectionStrings:Cgms in the API user secrets first.' }
$connection = [System.Data.Common.DbConnectionStringBuilder]::new()
$connection.set_ConnectionString(($secret -split ' = ', 2)[1])
if ($connection['Host'] -notin @('127.0.0.1','localhost')) { throw 'The demo requires local PostgreSQL.' }
$connection['Database'] = 'cgms_college_demo'

dotnet build $apiProject --configuration Demo
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$logFolder = Join-Path $root 'backend/artifacts/college-demo'
New-Item -ItemType Directory -Path $logFolder -Force | Out-Null
$env:ConnectionStrings__Cgms = $connection.ConnectionString
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DemoWorkspace__Enabled = 'true'
$env:CGMS_START_LOCAL_SERVICES = 'false'
$env:CGMS_API_URL = 'http://127.0.0.1:15040'
$env:StaffInvitations__Enabled = 'true'
$env:StaffInvitations__Host = '127.0.0.1'
$env:StaffInvitations__Port = '1025'
$env:StaffInvitations__StartTls = 'false'
$env:StaffInvitations__Sender = 'cgms-demo@gm.test'
$env:StaffInvitations__PublicOrigin = 'http://localhost:5176'
$env:DeadlineEmail__Enabled = 'false'
$env:UniversitySso__Enabled = 'false'

$processes = @()
try {
    if (!(Get-NetTCPConnection -State Listen -LocalPort 8025 -ErrorAction SilentlyContinue)) {
        $mailpit = Join-Path $env:LOCALAPPDATA 'CGMS/Mailpit/mailpit.exe'
        if (!(Test-Path $mailpit)) { $mailpit = (Get-Command mailpit -ErrorAction Stop).Source }
        $processes += Start-Process $mailpit -ArgumentList @('--listen','127.0.0.1:8025','--smtp','127.0.0.1:1025') -WindowStyle Hidden -PassThru
    }
    if (!(Get-NetTCPConnection -State Listen -LocalPort 1025 -ErrorAction SilentlyContinue)) {
        for ($attempt = 0; $attempt -lt 10; $attempt++) {
            Start-Sleep -Milliseconds 300
            if (Get-NetTCPConnection -State Listen -LocalPort 1025 -ErrorAction SilentlyContinue) { break }
        }
        if (!(Get-NetTCPConnection -State Listen -LocalPort 1025 -ErrorAction SilentlyContinue)) { throw 'Mailpit SMTP must be listening on port 1025.' }
    }

    $dll = Join-Path $apiProject 'bin/Demo/net10.0/CGMS.API.dll'
    $processes += Start-Process dotnet -ArgumentList ('"' + $dll + '"') -WorkingDirectory $apiProject -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logFolder/api.log" -RedirectStandardError "$logFolder/api-error.log"
    $processes += Start-Process node -ArgumentList @('node_modules/vite/bin/vite.js','--host','localhost','--port','5176','--strictPort','--bypass-lock') -WorkingDirectory $frontend -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logFolder/web.log" -RedirectStandardError "$logFolder/web-error.log"
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        if ($processes.Where({ $_.HasExited }).Count) { break }
        try {
            $catalog = Invoke-RestMethod 'http://localhost:5176/api/demo/accounts' -TimeoutSec 2
            if ($catalog.accounts.Count) {
                Write-Output 'CGMS sample demo is running at http://localhost:5176/. Mailpit is at http://127.0.0.1:8025/.'
                return
            }
        } catch { Start-Sleep -Milliseconds 350 }
    }
    throw "The demo did not start. See logs in $logFolder."
} catch {
    foreach ($process in $processes) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id }
    }
    throw
}
