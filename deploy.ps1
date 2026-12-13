# FeiTou / Lenovo 83D2. Run from the installer's temporary, verified payload.
# This script never elevates itself. -SelfTest is offline. -CheckOnly is read-only.
[CmdletBinding()]
param(
    [string]$Target = (Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'FeiTou'),
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ManifestHash,
    [switch]$CheckOnly, [switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = "$PSHOME\Modules;$env:ProgramFiles\WindowsPowerShell\Modules"
$stage = $PSScriptRoot
$firmware = 'radio/firmware/iwlwifi-ma-b0-hr-b0-89.ucode'
$required = @(
    'deploy.ps1','remove.ps1','restore.ps1','FeiTou.exe','nekodrop-service-rs.exe','nekodrop-airdrop.exe',
    'radio/nekodrop-radio.exe',$firmware,'awdl/awdld.exe','awdl/wintun.dll',
    'driver/winawdl_regproxy.inf','driver/winawdl_regproxy.cat','driver/winawdl_regproxy.dll'
)
$sdk = @(
    'appxpackaging.dll','appxsip.dll','mssign32.dll','opcservices.dll','wintrust.dll','wintrust.dll.ini',
    'signtool.exe','signtool.exe.manifest','Microsoft.Windows.Build.Appx.AppxPackaging.dll.manifest',
    'Microsoft.Windows.Build.Appx.AppxSip.dll.manifest','Microsoft.Windows.Build.Appx.OpcServices.dll.manifest',
    'Microsoft.Windows.Build.Signing.mssign32.dll.manifest','Microsoft.Windows.Build.Signing.wintrust.dll.manifest'
)
foreach ($name in $sdk) { $required += "shell/$name" }
$pins = @{
    'radio/firmware/iwlwifi-ma-b0-hr-b0-89.ucode' = '50E64CC84D5E993745E12014B8842AED2D7DD22F5B01631E3672169FC81A1090'
    'driver/winawdl_regproxy.inf' = 'A9E77D1B703EE829B68DC102923C75FB89531B4A20FEB2AA943338113D95E47C'
    'driver/winawdl_regproxy.cat' = '583C4C3B2473AD57A04E490D558923A14FA520BD805CAE8AA85650D93A0D7A06'
    'driver/winawdl_regproxy.dll' = '3D559353CE6536FDB286E87EB834098B723BF0A9E595583ED2A3C72826BAAFD2'
    'shell/signtool.exe' = '0D0189AF3356554A462C2A60D0D59F6006B68D743F5C0CC93C530B083706F075'
}

function Test-FtPayloadName([string]$Name) {
    $Name -in $required -or $Name -eq 'radio/firmware/LICENSE.iwlwifi-firmware' -or
        $Name -match '^licenses/[a-z0-9][a-z0-9._+-]*\.txt\z'
}

function Get-FtPayload {
    $file = Join-Path $stage 'payload.json'
    $bytes = [IO.File]::ReadAllBytes($file)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') }
    finally { $sha.Dispose() }
    if ($ManifestHash -and $ManifestHash -ne $digest) { throw 'Payload manifest checksum mismatch.' }
    $manifest = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xfeff) | ConvertFrom-Json
    $files = @{}
    foreach ($entry in $manifest.PSObject.Properties) {
        $name = $entry.Name
        if (-not (Test-FtPayloadName $name) -or $entry.Value -notmatch '^[A-Fa-f0-9]{64}$') {
            throw "Unexpected payload entry: $name"
        }
        $path = $stage
        foreach ($part in $name.Split('/')) {
            $path = Join-Path $path $part
            if ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) {
                throw "Linked payload entry: $name"
            }
        }
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
        if ($hash -ne $entry.Value -or ($pins.ContainsKey($name) -and $hash -ne $pins[$name])) {
            throw "Checksum mismatch: $name"
        }
        $files.Add($name,$hash)
    }
    foreach ($name in $required) {
        if (-not $files.ContainsKey($name)) { throw "Missing component: $name" }
    }
    foreach ($entry in Get-ChildItem -LiteralPath (Join-Path $stage 'shell') -Force) {
        if ($entry.Name -notin $sdk) { throw 'Unexpected signing tool dependency.' }
    }
    $files
}

function Get-FtProxyPackages {
    foreach ($inf in Get-ChildItem -LiteralPath $ftInfDir -File -Filter 'oem*.inf') {
        if ($inf.Name -match $ftOem -and [IO.File]::ReadAllText($inf.FullName) -match '(?i)winawdl_regproxy|42c93386-3172-4834-9a73-d5dbe38443f8') {
            $inf
        }
    }
}

function Get-FtPreflight {
    Assert-FtTarget $Target $CheckOnly.IsPresent
    if (Test-Path -LiteralPath $ftRoot) {
        foreach ($entry in Get-ChildItem -LiteralPath $ftRoot -Force) {
            if ($entry.PSIsContainer -or $entry.Name -notmatch '^unins[0-9]+\.(exe|dat|msg)$') {
                throw "Target already contains $($entry.Name). Nothing was overwritten."
            }
            Assert-FtProtected $entry.FullName
        }
    }
    if ((Get-FtService) -or (Test-Path -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Services\$ftService")) {
        throw 'The service name is already in use. Uninstall the existing service first.'
    }
    if ((Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'nekodrop\nekodrop.exe')) -or
        (Get-Process -Name 'FeiTou','nekodrop','nekodrop-service-rs','nekodrop-airdrop','nekodrop-radio','awdld' -ErrorAction SilentlyContinue)) {
        throw 'An existing AirDrop application is installed or running.'
    }
    if (Get-FtProxyPackages) { throw 'A WinAWDL register proxy is already published. Existing driver retained.' }
    $conflicts = Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object { $_.Name -in $ftRules }
    if ($conflicts) { throw 'A FeiTou firewall rule already exists.' }
    if (Test-FtAdmin) { Assert-FtData }
    else { Write-Warning 'Protected machine data will be checked again by the elevated installer.' }
    $card = Get-FtCard (Join-Path $stage 'driver\winawdl_regproxy.inf')
    $binding = Get-FtBinding $card.InstanceId
    if (-not $binding.Ready) { throw 'A working Intel vendor Wi-Fi driver is required before installation.' }
    [ordered]@{
        format='FeiTou-83D2-v1'; target=$ftRoot; instance=$card.InstanceId
        intelInf=$binding.Inf; intelHash=(Get-FtHash (Join-Path $ftInfDir $binding.Inf))
        serviceHash=$payload['nekodrop-service-rs.exe']; proxyInf=''; thumbprint=''
        subject=('CN=FeiTou AX203 ' + [guid]::NewGuid().ToString('N'))
    }
}

function Initialize-FtData {
    if (-not (Test-Path -LiteralPath $ftData)) {
        $acl = New-Object Security.AccessControl.DirectorySecurity
        $acl.SetSecurityDescriptorSddlForm('O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)')
        [void][IO.Directory]::CreateDirectory($ftData,$acl)
    }
    Assert-FtData
    $path = Join-Path $ftData 'service.json'
    $config = [pscustomobject]@{ mode='off' }
    if (Test-Path -LiteralPath $path) {
        $config = [IO.File]::ReadAllText($path) | ConvertFrom-Json
        $config | Add-Member -NotePropertyName mode -NotePropertyValue 'off' -Force
    }
    $temp = Join-Path $ftData ([guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::WriteAllText($temp,($config | ConvertTo-Json -Depth 64 -Compress))
        if ([IO.File]::Exists($path)) { [IO.File]::Replace($temp,$path,[System.Management.Automation.Language.NullString]::Value) }
        else { [IO.File]::Move($temp,$path) }
    } finally { if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) } }
}

function Set-FtSignatures($Record) {
    $tool = Join-Path $stage 'shell\signtool.exe'
    $dir = Join-Path $ftRoot 'driver'
    $public = Join-Path $dir 'FeiTou.cer'
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $Record.subject -CertStoreLocation 'Cert:\CurrentUser\My' -KeyExportPolicy NonExportable -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(10)
    $Record.thumbprint = $cert.Thumbprint
    try {
        Export-Certificate -Cert $cert -FilePath $public | Out-Null
        foreach ($store in $ftStores) {
            Import-Certificate -FilePath $public -CertStoreLocation "Cert:\LocalMachine\$store" | Out-Null
        }
        foreach ($name in 'winawdl_regproxy.cat','winawdl_regproxy.dll') {
            $full = Join-Path $dir $name
            & $tool sign /fd SHA256 /s My /sha1 $cert.Thumbprint $full
            if ($LASTEXITCODE -ne 0) { throw "Signing failed: $name" }
            & $tool verify /pa /q $full
            if ($LASTEXITCODE -ne 0 -or (Get-AuthenticodeSignature -FilePath $full).SignerCertificate.Thumbprint -ne $cert.Thumbprint) {
                throw "Signature verification failed: $name"
            }
        }
    } finally {
        try { Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey }
        finally { if ([IO.File]::Exists($public)) { [IO.File]::Delete($public) } }
    }
}

function Install-FtPayload($Record) {
    $created = New-Object 'System.Collections.Generic.List[string]'
    $dirs = New-Object 'System.Collections.Generic.List[string]'
    $rules = @()
    $serviceCreated = $false
    $published = $false
    try {
        foreach ($dir in $ftRoot,"$ftRoot\driver","$ftRoot\awdl","$ftRoot\radio","$ftRoot\radio\firmware","$ftRoot\licenses") {
            if (-not [IO.Directory]::Exists($dir)) {
                [void][IO.Directory]::CreateDirectory($dir)
                $dirs.Add($dir)
            }
            Assert-FtProtected $dir
        }
        foreach ($name in $payload.Keys) {
            if ($name -eq 'deploy.ps1' -or $name -like 'shell/*') { continue }
            $out = Join-Path $ftRoot $name
            [IO.File]::Copy((Join-Path $stage $name),$out,$false)
            $created.Add($out)
            if ((Get-FtHash $out) -ne $payload[$name]) { throw "File verification failed: $name" }
        }
        Set-FtSignatures $Record
        $driver = Join-Path $ftRoot 'driver\winawdl_regproxy.inf'
        & "$env:SystemRoot\System32\pnputil.exe" /add-driver $driver
        if ($LASTEXITCODE -ne 0) { throw "Driver staging failed ($LASTEXITCODE)." }
        $published = $true
        $matchesFound = @(Get-FtProxyPackages | Where-Object { (Get-FtHash $_.FullName) -eq $ftInfHash })
        if ($matchesFound.Count -ne 1) { throw 'Cannot uniquely identify the staged driver.' }
        $Record.proxyInf = $matchesFound[0].Name
        [IO.File]::WriteAllText($ftReceipt,($Record | ConvertTo-Json))
        $created.Add($ftReceipt)
        $common = @{
            Group=$ftGroup; Direction='Inbound'; Action='Allow'; Profile='Any'; RemoteAddress='fe80::/64'
            Program=(Join-Path $ftRoot 'nekodrop-airdrop.exe'); PolicyStore='PersistentStore'
        }
        New-NetFirewallRule @common -Name $ftRules[0] -DisplayName 'FeiTou AirDrop receive' -Protocol TCP -LocalPort '8771-8779','18771-18779','28771-28779' | Out-Null
        $rules += $ftRules[0]
        New-NetFirewallRule @common -Name $ftRules[1] -DisplayName 'FeiTou AirDrop discovery' -Protocol UDP -LocalPort 5353 | Out-Null
        $rules += $ftRules[1]
        Initialize-FtData
        New-Service -Name $ftService -BinaryPathName ('"' + $ftImage + '"') -DisplayName $ftGroup -StartupType Automatic -Description 'FeiTou AirDrop for the Intel AX203. Windows keeps Wi-Fi until requested.' | Out-Null
        $serviceCreated = $true
        Start-Service -Name $ftService
        if ((Get-FtService).State -ne 'Running' -or -not (Get-FtBinding $Record.instance).Ready) {
            throw 'Service startup or initial Wi-Fi check failed.'
        }
    } catch {
        $cause = $_.Exception.Message
        try {
            if ($published -and -not $Record.proxyInf) {
                throw 'Unconfirmed driver publication. Preserving files for diagnosis.'
            }
            Remove-FtResources $Record $rules $serviceCreated
            foreach ($file in $created) { [IO.File]::Delete($file) }
            $dirs.Reverse()
            foreach ($dir in $dirs) {
                if (-not (Get-ChildItem -LiteralPath $dir -Force)) { [IO.Directory]::Delete($dir,$false) }
            }
        } catch { throw "$cause Rollback incomplete: $($_.Exception.Message)" }
        throw $cause
    }
}

try {
    if ($SelfTest) {
        foreach ($bad in '..\FeiTou.exe','licenses/../bad.txt','shell/nekodrop-shell.msix','nekodrop.exe','radio/extra.exe','licenses/test.exe') {
            if (Test-FtPayloadName $bad) { throw "Accepted unexpected file: $bad" }
        }
        if (-not (Test-FtPayloadName 'licenses/iwlwifi-firmware.txt') -or $sdk.Count -ne 13) {
            throw 'Payload self-test failed.'
        }
        'PASS deploy allowlist'
        exit 0
    }
    $payload = Get-FtPayload
    . (Join-Path $stage 'remove.ps1') -Library -Target $Target -CheckOnly:$CheckOnly
    $record = Get-FtPreflight
    if ($CheckOnly) { 'PASS FeiTou 83D2 / Intel AX203 Ma / payload, Wi-Fi and conflicts'; exit 0 }
    Install-FtPayload $record
    'FeiTou installed. AirDrop is off.'
    exit 0
} catch {
    if (-not $CheckOnly -and -not $SelfTest) { try { [IO.File]::WriteAllText((Join-Path $stage 'problem.txt'), $_.Exception.Message, [Text.Encoding]::UTF8) } catch {} }
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
    exit 1
}
