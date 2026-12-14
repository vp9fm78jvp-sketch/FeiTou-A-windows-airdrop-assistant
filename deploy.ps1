# FeiTou / adaptive PCI build. Run from the installer's temporary, verified payload.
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
$required = @(
    'deploy.ps1','remove.ps1','restore.ps1','FeiTou.exe','nekodrop-service-rs.exe','nekodrop-airdrop.exe',
    'radio/nekodrop-radio.exe','awdl/awdld.exe','awdl/wintun.dll',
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
    'radio/firmware/iwlwifi-bz-b0-fm-c0-100.ucode' = 'C6C8FB5B81172EBFA24D5E291C023479BDF56DD08F01FC0043BF6E438764B712'
    'radio/firmware/iwlwifi-bz-b0-gf-a0-100.ucode' = 'FAC2D6609A1983CBDE715BF030F13116AC7D50252C22EDC62FFD260BC655CA3E'
    'radio/firmware/iwlwifi-bz-b0-gf-a0.pnvm' = 'F9D1DB89359AF5426D4B912EDDBCCC29260C98991EA2B5BE07154519198F3572'
    'radio/firmware/iwlwifi-bz-b0-hr-b0-100.ucode' = '589ACC51DD2753BE24C0355AF8074A72A43DBABCBF2A34D709F7D8AAE4FFC2ED'
    'radio/firmware/iwlwifi-bz-b0-hr-b0.pnvm' = '9C6BFCD07D6E15711EB8E5E7ABA83018999C2D65079FE38997641001C0A46EEB'
    'radio/firmware/iwlwifi-cc-a0-68.ucode' = '4847C55420863D20D111B6A72F1FE2CF9ECD143081C57353020099BE6E2AF40C'
    'radio/firmware/iwlwifi-gl-c0-fm-c0-100.ucode' = 'F8CC54927AE551025A7550CF2117BDDA30DC1F392EE925E5C60D80A9CDB0179B'
    'radio/firmware/iwlwifi-ma-b0-gf-a0-89.ucode' = 'FD745741F4B9D722CFDC313747F04B4375C1E30370B97DE59E2E9712E151822E'
    'radio/firmware/iwlwifi-ma-b0-gf-a0.pnvm' = '9D540DDE17B8FCE6BC08D39AC7745BAFA724B6D49825C745AEB5650223424D98'
    'radio/firmware/iwlwifi-ma-b0-hr-b0-89.ucode' = '50E64CC84D5E993745E12014B8842AED2D7DD22F5B01631E3672169FC81A1090'
    'radio/firmware/iwlwifi-Qu-b0-hr-b0-68.ucode' = '09CD336771BAD4FC41184131C805ABC3E136061F9E3FB5F92BCAC687A3F3976D'
    'radio/firmware/iwlwifi-Qu-b0-jf-b0-68.ucode' = '15167F513E2596E82B34A99AA73783E5DFE5A713C289BAF3ADBE9809C90131F5'
    'radio/firmware/iwlwifi-Qu-c0-hr-b0-68.ucode' = '80A25E1C86872F811A52FB6022F3F1182E2B4EC641954183AA20F492AB4055FB'
    'radio/firmware/iwlwifi-Qu-c0-jf-b0-68.ucode' = '08ECD3782784DEB0C2D397D169B444ADC93257F984B4C0133A9058CDA53570BD'
    'radio/firmware/iwlwifi-QuZ-a0-hr-b0-68.ucode' = 'B2ECFFD017E337712A37D7B54AB73C1296DD9752DF58ED3258AA9B4ED79CEC31'
    'radio/firmware/iwlwifi-QuZ-a0-jf-b0-68.ucode' = '76BCB0A3D5E744B75833C3B1D5512231C37F52F56AEE5D3F0830C554BFB3825B'
    'radio/firmware/iwlwifi-sc-a0-gf-a0-100.ucode' = '9E660E664024CA4A32D4E3D17C11B764C976C4C722B0F49D2DF2833985830D77'
    'radio/firmware/iwlwifi-sc-a0-wh-b0-c102.ucode' = 'B39CD6EB37CD299AD4122ADB534717E8FD16EB32195BACBD4143EB1FFD0A0C20'
    'radio/firmware/iwlwifi-so-a0-gf-a0-68.ucode' = '08F78A57BD7052E07C2F597A0F22F5CD214EAF9F215912A467CDC2C1A1AE127D'
    'radio/firmware/iwlwifi-so-a0-gf-a0.pnvm' = 'AEDADB2C9E6EF9019902837D52C5CEB191603DB8EA0A34D522C164250D1E02E9'
    'radio/firmware/iwlwifi-so-a0-gf4-a0-68.ucode' = '665483F7F4D79235DC0C7CB281A32E49C7A7B8154B30E7891F45965698BA875C'
    'radio/firmware/iwlwifi-so-a0-gf4-a0.pnvm' = '97C141B1201B538A30BB5E038FBD9AF6141118B3148D78DD6FEDF27287B0FD4E'
    'radio/firmware/iwlwifi-so-a0-hr-b0-68.ucode' = '1550C08C54AE779AE3D3A6D5E99A4239AF2EF99C8404463A0869CD242A806BA0'
    'radio/firmware/iwlwifi-so-a0-jf-b0-68.ucode' = 'D152DDB16A12582216EFA70375764EABC506146422C27E08BF082F66A3E8CAB0'
    'radio/firmware/iwlwifi-ty-a0-gf-a0-68.ucode' = '6CBC5C1D375E901C7CF57B2151CDB661B39157112884BB7D12DED69C210375EB'
    'radio/firmware/iwlwifi-ty-a0-gf-a0.pnvm' = 'D3CB727B4A912007E5E6D3E77827A029EF21BF3CB5010D2AAEF1220BFF4EF772'
    'radio/firmware/LICENSE.iwlwifi-firmware' = 'EDEE3B7B1DA4332761A237562A85DCBBBD9B54D55FD715739119037751734A21'
    'radio/firmware/rtw8922a_fw-1.bin' = '4340BC322912F30F1793BB57A1747C23B15E40DB2DF628D6687D1DDF722F2828'
    'radio/firmware/rtw8922a_fw-2.bin' = '9CA08CD3098B954CC0D44EDD5C0B079877E5DD9B98D55CFEC1C302B41475D88C'
    'radio/firmware/rtw8922a_fw-3.bin' = '484F496BC149706B92C7352925FEF4155FECB60BC61EC0F5C55A3B651ED915F4'
    'radio/firmware/rtw8922a_fw-4.bin' = 'D11927F593C82879BD0437435475D7915A60932374747984B3DC906A23009DEA'
    'radio/firmware/rtw8922a_fw.bin' = '84458F2FA7C9A730FAE242D858A82814141421D66A1F672A10121982513DAF6D'
    'radio/firmware/WIFI_MT6639_PATCH_MCU_2_1_hdr.bin' = '7A5AACF68ED8526C1D94BA962F84046496B3909562DECF8BB690CFBD8DE5B65E'
    'radio/firmware/WIFI_MT7902_patch_mcu_1_1_hdr.bin' = 'D73BA9E982F781221A2B9F10C42031F20A9DCE046929FC0D55C791A417EFE30A'
    'radio/firmware/WIFI_MT7922_patch_mcu_1_1_hdr.bin' = '5356256C3A361CE6A06165F67CB01B55AECAAC0E2F8D2D9CBDE6312C4CF1A91C'
    'radio/firmware/WIFI_MT7925_PATCH_MCU_1_1_hdr.bin' = '67FF85F1A39D1A100A51ABD8E2A26EDD2F198D7052514B6B8981948B231E5016'
    'radio/firmware/WIFI_MT7961_patch_mcu_1_2_hdr.bin' = 'A276C06C2B772ADB50B86639D33C82824FF4C21D617FEB78CAEA74C040B873F6'
    'radio/firmware/WIFI_RAM_CODE_MT6639_2_1.bin' = 'E841F5ED4FE547FF2F15275A2F330BB19A253DB92E3E59CBDFD8581D72B2582D'
    'radio/firmware/WIFI_RAM_CODE_MT7902_1.bin' = 'B5958AC72C71FB8405E080F52D378D02B484812B9F1010C8843727056BBFC998'
    'radio/firmware/WIFI_RAM_CODE_MT7922_1.bin' = 'AE4DAB06CC1849682E254FE97183ED093C51382BACA9B3F8A00FD6809AB71884'
    'radio/firmware/WIFI_RAM_CODE_MT7925_1_1.bin' = '329C0E27F780550789E4EBA47452731B1723F69F9E67F525D0E50BF3CD2978AC'
    'radio/firmware/WIFI_RAM_CODE_MT7961_1.bin' = 'B94217A951518A9C14095765F367BC5DD7698F2DC033941D6F18FC2EBD6A2AB9'
    'radio/nekodrop-radio-mt.exe' = 'E97B40608B9A3DBB0B2656C4606DA1EFD5C45D187C823D8D52E646F406EB0F28'
    'radio/nekodrop-radio-mtk.exe' = '3654BB10D1150138CBC29631AEC5C976B7688071007AC5808684C1BBD9DD7D08'
    'radio/nekodrop-radio-rtl.exe' = '1C12D35F5A61260AFACA8C19BDE05A213613638A352CC928F0E2FADBB252B447'
    'radio/nekodrop-radio-rtw89.exe' = '2701F9857B9E496E516AFA65F33FD640502774FBCA919024F6DAC85A0E7017F4'
    'driver/winawdl_regproxy.inf' = 'A9E77D1B703EE829B68DC102923C75FB89531B4A20FEB2AA943338113D95E47C'
    'driver/winawdl_regproxy.cat' = '583C4C3B2473AD57A04E490D558923A14FA520BD805CAE8AA85650D93A0D7A06'
    'driver/winawdl_regproxy.dll' = '3D559353CE6536FDB286E87EB834098B723BF0A9E595583ED2A3C72826BAAFD2'
    'shell/signtool.exe' = '0D0189AF3356554A462C2A60D0D59F6006B68D743F5C0CC93C530B083706F075'
}

foreach ($key in $pins.Keys) { if ($key -like 'radio/*') { $required += $key } }
function Test-FtPayloadName([string]$Name) {
    $Name -in $required -or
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
        (Get-Process -Name 'FeiTou','nekodrop','nekodrop-service-rs','nekodrop-airdrop','nekodrop-radio*','awdld' -ErrorAction SilentlyContinue)) {
        throw 'An existing AirDrop application is installed or running.'
    }
    if (Get-FtProxyPackages) { throw 'A WinAWDL register proxy is already published. Existing driver retained.' }
    $conflicts = Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object { $_.Name -in $ftRules }
    if ($conflicts) { throw 'A FeiTou firewall rule already exists.' }
    if (Test-FtAdmin) { Assert-FtData }
    else { Write-Warning 'Protected machine data will be checked again by the elevated installer.' }
    $card = Get-FtCard (Join-Path $stage 'driver\winawdl_regproxy.inf')
    $binding = Get-FtBinding $card.InstanceId
    if (-not $binding.Ready) { throw '[FT04] A working original Wi-Fi driver is required before installation.' }
    if (-not $payload.ContainsKey('radio/'+$binding.Radio)) { throw 'Missing radio backend.' }
    $name=([string]$card.FriendlyName -replace '[\p{Cc}\p{Cf}]','').Trim()
    if (-not $name -or $name.Length -gt 96) { $name=$binding.Id }
    [ordered]@{
        format='FeiTou-Auto-v2'; target=$ftRoot; instance=$card.InstanceId
        adapterName=$name; radio=$binding.Radio
        vendorInf=$binding.Inf; vendorHash=(Get-FtHash (Join-Path $ftInfDir $binding.Inf))
        serviceHash=$payload['nekodrop-service-rs.exe']; proxyInf=''; thumbprint=''
        subject=('CN=FeiTou Auto ' + [guid]::NewGuid().ToString('N'))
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
        New-Service -Name $ftService -BinaryPathName ('"' + $ftImage + '"') -DisplayName $ftGroup -StartupType Automatic -Description 'FeiTou AirDrop. Windows keeps Wi-Fi until requested.' | Out-Null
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
    if ($CheckOnly) { 'PASS FeiTou adaptive PCI / payload, Wi-Fi and conflicts'; exit 0 }
    Install-FtPayload $record
    'FeiTou installed. AirDrop is off.'
    exit 0
} catch {
    if (-not $CheckOnly -and -not $SelfTest) { try { [IO.File]::WriteAllText((Join-Path $stage 'problem.txt'), $_.Exception.Message, [Text.Encoding]::UTF8) } catch {} }
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
    exit 1
}
