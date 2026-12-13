# FeiTou machine resources. Inno owns the explicit list of application files.
[CmdletBinding()]
param(
    [string]$Target = (Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'FeiTou'),
    [switch]$Inno, [switch]$CheckOnly, [switch]$SelfTest, [switch]$Library
)
$ErrorActionPreference = 'Stop'
$asLibrary = $Library.IsPresent
. (Join-Path $PSScriptRoot 'restore.ps1') -Library -Target $Target -CheckOnly:$CheckOnly -SelfTest:$SelfTest

function Get-FtRule([string]$Name) {
    if ($Name -notin $ftRules) { throw 'Unexpected firewall rule name.' }
    $found = @(Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object Name -EQ $Name)
    if ($found.Count -eq 0) { return }
    if ($found.Count -ne 1 -or $found[0].Group -ne $ftGroup) { throw "Firewall rule conflict: $Name" }
    $application = $found[0] | Get-NetFirewallApplicationFilter
    if ($application.Program -ne (Join-Path $ftRoot 'nekodrop-airdrop.exe')) { throw "Program mismatch: $Name" }
    $found[0]
}

function Assert-FtOwnership($Record, [string[]]$Rules) {
    [void](Get-FtService)
    if ($Record.proxyInf) {
        if ($Record.proxyInf -notmatch $ftOem) { throw 'Invalid driver publication name.' }
        $published = Join-Path $ftInfDir $Record.proxyInf
        if ((Test-Path -LiteralPath $published) -and (Get-FtHash $published) -ne $ftInfHash) {
            throw "Driver package ownership changed: $published"
        }
    }
    if ($Record.thumbprint) {
        if ($Record.thumbprint -notmatch '^[0-9a-f]{40}$') { throw 'Unexpected certificate thumbprint.' }
        foreach ($store in $ftStores) {
            $path = "Cert:\LocalMachine\$store\$($Record.thumbprint)"
            if ((Test-Path -LiteralPath $path) -and (Get-Item -LiteralPath $path).Subject -ne $Record.subject) {
                throw "Different certificate: $path"
            }
        }
    }
    foreach ($name in $Rules) { [void](Get-FtRule $name) }
}

function Remove-FtResources($Record, [string[]]$Rules, [bool]$ServiceCreated) {
    Assert-FtOwnership $Record $Rules
    if ($ServiceCreated) { Restore-FtCard $Record $false }
    if ($Record.proxyInf -and (Test-Path -LiteralPath (Join-Path $ftInfDir $Record.proxyInf))) {
        # Never use /force or /uninstall. An in-use package must be retained.
        & "$env:SystemRoot\System32\pnputil.exe" /delete-driver $Record.proxyInf
        if ($LASTEXITCODE -ne 0) { throw "Driver package retained ($LASTEXITCODE). Reboot and retry." }
    }
    foreach ($name in $Rules) {
        $rule = Get-FtRule $name
        if ($rule) { $rule | Remove-NetFirewallRule }
    }
    if ($Record.thumbprint) {
        foreach ($store in $ftStores) {
            $path = "Cert:\LocalMachine\$store\$($Record.thumbprint)"
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
        }
    }
    if ($ServiceCreated -and (Get-FtService)) {
        & "$env:SystemRoot\System32\sc.exe" delete $ftService
        if ($LASTEXITCODE -ne 0) { throw "Service deletion failed ($LASTEXITCODE)." }
    }
}

if ($asLibrary) { return }
try {
    if ($SelfTest) {
        Test-FtGuards
        if ($ftRules.Count -ne 2 -or $ftRules -notcontains 'FeiTou-83D2-AirDrop-mDNS' -or
            $ftRules -notcontains 'FeiTou-83D2-AirDrop-TCP') { throw 'Firewall self-test failed.' }
        'PASS removal guards'
        exit 0
    }
    Assert-FtTarget $Target $CheckOnly.IsPresent
    if ($CheckOnly -and -not (Test-Path -LiteralPath $ftReceipt)) { 'FeiTou is not installed.'; exit 0 }
    $record = Read-FtReceipt
    if ($CheckOnly) {
        Assert-FtOwnership $record $ftRules
        'PASS uninstall preflight'
        exit 0
    }
    if (-not $Inno) { throw 'Use the FeiTou uninstaller in Windows Settings.' }
    if (Get-Process -Name FeiTou -ErrorAction SilentlyContinue) { throw 'Exit FeiTou before uninstalling.' }
    Remove-FtResources $record $ftRules $true
    'FeiTou system resources removed. User files and wireless profile backups preserved.'
    exit 0
} catch {
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
    exit 1
}
