# FeiTou emergency recovery. Also provides shared guards to deploy/remove.
# Windows PowerShell 5.1 x64. Never requests elevation or forces a rebind.
[CmdletBinding()]
param(
    [string]$Target = (Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'FeiTou'),
    [switch]$CheckOnly, [switch]$SelfTest, [switch]$Library, [switch]$ProbeOnly
)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = "$PSHOME\Modules;$env:ProgramFiles\WindowsPowerShell\Modules"
$ftRoot = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'FeiTou'
$ftData = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'nekodrop'
$ftInfDir = Join-Path $env:SystemRoot 'INF'
$ftService = 'NekoDropService'
$ftImage = Join-Path $ftRoot 'nekodrop-service-rs.exe'
$ftReceipt = Join-Path $ftRoot 'FeiTou.install.json'
$ftInfHash = 'A9E77D1B703EE829B68DC102923C75FB89531B4A20FEB2AA943338113D95E47C'
$ftAdapter = '^PCI\\VEN_([A-F0-9]{4})&DEV_([A-F0-9]{4})&SUBSYS_([A-F0-9]{8})&REV_([A-F0-9]{2})\\[a-z0-9_&.-]+$'
# Active PCI profiles shared with the radio catalog. No USB or manual overrides.
$ftPci = @{
    '8086' = '43F0 A0F0 02F0 06F0 34F0 3DF0 4DF0 2723 2725 7A70 7AF0 51F0 51F1 54F0 7F70 7740 A840 7E40 E440 272B'.Split(' ')
    '10EC' = 'C852 C822 B852 B85B 8922'.Split(' ')
    '14C3' = '7902 0616 7922 7961 0608 7925 0717 7927 6639 0738'.Split(' ')
}
$ftOem = '^oem[0-9]+\.inf$'
$ftGroup = 'FeiTou AirDrop'
$ftRules = 'FeiTou-83D2-AirDrop-TCP','FeiTou-83D2-AirDrop-mDNS'
$ftStores = 'TrustedPublisher','Root'

function Get-FtHash([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Test-FtAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    ([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Assert-FtProtected([string]$Path) {
    $entry = Get-Item -Force -LiteralPath $Path
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $Path" }
    $acl = Get-Acl -LiteralPath $Path
    $trusted = @('S-1-5-18','S-1-5-32-544','S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464')
    $sid = [Security.Principal.SecurityIdentifier]
    if ($acl.GetOwner($sid).Value -notin $trusted) { throw "Untrusted owner: $Path" }
    $rules = $acl.GetAccessRules($true,$true,$sid)
    if (-not $rules.Count) { throw "Missing access rules: $Path" }
    foreach ($rule in $rules) {
        if ($rule.AccessControlType -ne 'Allow' -or -not ($rule.FileSystemRights -band 0xD0156)) { continue }
        if ($rule.IdentityReference.Value -in $trusted) { continue }
        if ($rule.IdentityReference.Value -eq 'S-1-3-0' -and ($rule.PropagationFlags -band 2)) { continue }
        throw "Non-administrator write permission: $Path"
    }
}

function Assert-FtTarget([string]$Path, [bool]$ReadOnly) {
    if (-not [Environment]::Is64BitProcess -or [IO.Path]::GetFullPath($Path).TrimEnd('\') -ne $ftRoot) {
        throw "Use 64-bit Windows PowerShell and install at $ftRoot."
    }
    if (-not $ReadOnly -and (-not (Test-FtAdmin) -or $PSVersionTable.PSEdition -ne 'Desktop')) {
        throw 'Run setup with administrator permission under Windows PowerShell 5.1.'
    }
    if (Test-Path -LiteralPath $ftRoot) { Assert-FtProtected $ftRoot }
}

function Assert-FtData {
    if (-not (Test-Path -LiteralPath $ftData)) { return }
    Assert-FtProtected $ftData
    $pending = New-Object 'System.Collections.Generic.Stack[string]'
    $pending.Push($ftData)
    while ($pending.Count) {
        $dir = $pending.Pop()
        foreach ($entry in Get-ChildItem -LiteralPath $dir -Force) {
            Assert-FtProtected $entry.FullName
            if ($entry.PSIsContainer) { $pending.Push($entry.FullName) }
        }
    }
    $plugins = Join-Path $ftData 'radios'
    if ((Test-Path -LiteralPath $plugins) -and (Get-ChildItem -LiteralPath $plugins -Force)) {
        throw 'An existing radio plugin folder is in use.'
    }
    $config = Join-Path $ftData 'service.json'
    if (Test-Path -LiteralPath $config) {
        $cfg = [IO.File]::ReadAllText($config) | ConvertFrom-Json
        if (-not $cfg -or $cfg.allowUnsignedLocalRadioPlugins -or $cfg.stationTapId -or $cfg.cardOffBus) {
            throw 'Incompatible legacy service configuration. Existing data has been preserved.'
        }
    }
}

function Get-FtProfile([string]$Instance) {
    if ($Instance -notmatch $ftAdapter) { return }
    $vendor=$Matches[1]; $device=$Matches[2]; $subsys=$Matches[3]
    if ($device -notin $ftPci[$vendor]) { return }
    if ($vendor -eq '8086' -and $device -eq 'E440' -and $subsys -ne '00948086') { return }
    if ($vendor -eq '8086') { $exe='nekodrop-radio.exe'; $provider='Intel|Killer|Rivet Networks' }
    elseif ($vendor -eq '10EC') {
        $exe=if ($device -eq '8922') {'nekodrop-radio-rtw89.exe'} else {'nekodrop-radio-rtl.exe'}
        $provider=if ($device -eq 'C822') {'Realtek|Microsoft'} else {'Realtek'}
    } else {
        $exe=if ($device -in '0616','7922','7961','0608') {'nekodrop-radio-mtk.exe'} else {'nekodrop-radio-mt.exe'}
        $provider=if ($device -in '7902','7925','7927','6639') {'MediaTek'} else {'MediaTek|AMD'}
    }
    [pscustomobject]@{ Id="$vendor/$device"; Radio=$exe; Provider=$provider }
}

function Select-FtAdapter([object[]]$Devices) {
    $cards = @($Devices | Where-Object {
        $_.InstanceId -match '^PCI\\VEN_([A-F0-9]{4})&DEV_([A-F0-9]{4})(?:&|\\)' -and $Matches[2] -in $ftPci[$Matches[1]]
    })
    if ($cards.Count -eq 0) { throw '[FT01] No compatible PCI Wi-Fi adapter found.' }
    if ($cards.Count -gt 1) { throw '[FT02] More than one matching PCI Wi-Fi adapter.' }
    if (-not (Get-FtProfile $cards[0].InstanceId)) { throw '[FT03] Unsupported adapter revision or subsystem.' }
    $cards[0]
}

function Get-FtCard([string]$InfPath) {
    if ($InfPath -and (Get-FtHash $InfPath) -ne $ftInfHash) { throw 'Unknown register proxy INF.' }
    Select-FtAdapter @(Get-PnpDevice -PresentOnly -ErrorAction Stop)
}

function Get-FtBinding([string]$Instance) {
    $profile=Get-FtProfile $Instance
    if (-not $profile) { throw '[FT03] Unexpected Wi-Fi adapter.' }
    $device = Get-PnpDevice -InstanceId $Instance -PresentOnly
    $inf = (Get-PnpDeviceProperty -InstanceId $Instance -KeyName DEVPKEY_Device_DriverInfPath).Data
    $provider = (Get-PnpDeviceProperty -InstanceId $Instance -KeyName DEVPKEY_Device_DriverProvider).Data
    $ready = $device.Class -eq 'Net' -and $device.Status -eq 'OK' -and $provider -match $profile.Provider -and $inf -match $ftOem
    [pscustomobject]@{ Ready = $ready; Inf = $inf; Radio = $profile.Radio; Id=$profile.Id }
}

function Get-FtService {
    $svc = Get-CimInstance -ClassName Win32_Service -Filter "Name='$ftService'"
    if ($svc -and ($svc.PathName -ne ('"' + $ftImage + '"') -or $svc.StartName -ne 'LocalSystem' -or $svc.DisplayName -ne $ftGroup)) {
        throw "Another product owns $ftService."
    }
    $svc
}

function Read-FtReceipt {
    Assert-FtProtected $ftReceipt
    $r = [IO.File]::ReadAllText($ftReceipt) | ConvertFrom-Json
    $profile=Get-FtProfile $r.instance
    if ($r.format -ne 'FeiTou-Auto-v2' -or $r.target -ne $ftRoot -or -not $profile -or $profile.Radio -ne $r.radio -or
        $r.proxyInf -notmatch $ftOem -or $r.vendorInf -notmatch $ftOem -or $r.proxyInf -eq $r.vendorInf -or
        $r.thumbprint -notmatch '^[0-9a-f]{40}$' -or $r.subject -notmatch '^CN=FeiTou Auto [0-9a-f]{32}$') {
        throw 'Unrecognized FeiTou installation record.'
    }
    Assert-FtProtected $ftImage
    Assert-FtProtected (Join-Path $ftRoot 'driver')
    if ((Get-FtHash $ftImage) -ne $r.serviceHash) { throw 'Service image has changed.' }
    $r
}

function Restore-FtCard($Receipt, [bool]$ReadOnly) {
    $svc = Get-FtService
    if ($ReadOnly) { return }
    if ($svc) {
        $control = Get-Service -Name $ftService
        try {
            if ($control.DependentServices.Count) { throw 'Another service depends on FeiTou. Stop and review dependencies.' }
            Set-Service -Name $ftService -StartupType Disabled
            if ($control.Status -ne 'Stopped') {
                if ($control.Status -ne 'StopPending') { $control.Stop() }
                $control.WaitForStatus('Stopped',[TimeSpan]::FromSeconds(100))
            }
        } finally { $control.Dispose() }
    }
    # Card re-enumeration after the service stops can be asynchronous.
    for ($i=0; $i -lt 15; $i++) {
        try { $binding = Get-FtBinding $Receipt.instance; break }
        catch { if ($i -eq 14) { throw }; Start-Sleep -Seconds 1 }
    }
    if ($binding.Ready) { return }
    if ($binding.Inf -ne $Receipt.proxyInf) { throw 'Radio has an unknown driver. Repair assets retained.' }
    $card = Get-FtCard (Join-Path $ftRoot 'driver\winawdl_regproxy.inf')
    if ($card.InstanceId -ne $Receipt.instance -or (Get-FtHash (Join-Path $ftInfDir $Receipt.proxyInf)) -ne $ftInfHash) {
        throw 'Unexpected radio or driver package. Repair assets retained.'
    }
    Assert-FtData
    & $ftImage --give-back
    if ($LASTEXITCODE -ne 0) { throw "Driver recovery failed ($LASTEXITCODE). Repair assets retained." }
    for ($i=0; $i -lt 15; $i++) {
        try { if ((Get-FtBinding $Receipt.instance).Ready) { return } }
        catch { if ($i -eq 14) { throw } }
        Start-Sleep -Seconds 1
    }
    throw 'Vendor Wi-Fi is not ready. Repair assets retained.'
}

function Test-FtGuards {
    $good = 'PCI\VEN_8086&DEV_7E40&SUBSYS_02748086&REV_20\3&ABCD&0&A3'
    if (-not (Get-FtProfile $good) -or (Get-FtProfile $good.Replace('7E40','FFFF')) -or
        (Get-FtProfile $good.Replace('7E40','E440')) -or (Get-FtProfile $good.Replace('REV_20','REV_2')) -or
        'oem119.inf' -notmatch $ftOem -or '..\oem1.inf' -match $ftOem) { throw 'Guard self-test failed.' }
    $count=0
    foreach ($vendor in $ftPci.Keys) {
        foreach ($device in $ftPci[$vendor]) {
            $sim=[pscustomobject]@{InstanceId="PCI\VEN_$vendor&DEV_$device&SUBSYS_00948086&REV_01\4&TEST"}
            $pick=Select-FtAdapter @($sim,[pscustomobject]@{InstanceId='ROOT\NET\0001'})
            if ($pick.InstanceId -ne $sim.InstanceId -or -not (Get-FtProfile $pick.InstanceId)) { throw 'Card selection failed.' }
            $count++
        }
    }
    if ($count -ne 35) { throw 'Missing PCI profiles.' }
    try { Select-FtAdapter @($sim,$sim); throw 'Ambiguous cards accepted.' } catch { if ($_.Exception.Message -notlike '*FT02*') {throw} }
    try { Select-FtAdapter @(); throw 'Missing card accepted.' } catch { if ($_.Exception.Message -notlike '*FT01*') {throw} }
}

if ($Library) { return }
if ($ProbeOnly) {
    try {
        if (-not [Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') { exit 15 }
        $card=Get-FtCard
        if (-not (Get-FtBinding $card.InstanceId).Ready) { exit 14 }
        if (Get-FtService) { exit 16 }
        exit 0
    } catch {
        if ($_.Exception.Message -match '\[FT0([1-3])\]') { exit (10+[int]$Matches[1]) }
        exit 17
    }
}
try {
    if ($SelfTest) { Test-FtGuards; 'PASS restore guards'; exit 0 }
    Assert-FtTarget $Target $CheckOnly.IsPresent
    if ($CheckOnly -and -not (Test-Path -LiteralPath $ftReceipt)) { 'FeiTou is not installed.'; exit 0 }
    $receipt = Read-FtReceipt
    Restore-FtCard $receipt $CheckOnly.IsPresent
    if ($CheckOnly) { 'PASS restore preflight' }
    else { 'Vendor Wi-Fi is ready. FeiTou service disabled. To resume AirDrop, set NekoDropService to Automatic and start it.' }
    exit 0
} catch {
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
    exit 1
}
