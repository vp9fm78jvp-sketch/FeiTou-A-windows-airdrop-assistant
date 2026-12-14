$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$inf='..\stage\driver\winawdl_regproxy.inf'
if((Get-FileHash -LiteralPath $inf).Hash -ne 'A9E77D1B703EE829B68DC102923C75FB89531B4A20FEB2AA943338113D95E47C'){throw 'Wrong INF'}
$ids=@()
foreach($m in [regex]::Matches((Get-Content -LiteralPath $inf -Raw),'(?im)^\s*%\w+%\s*=\s*RegProxy,\s*(PCI\\VEN_\w{4}&DEV_\w{4})')){$ids+=$m.Groups[1].Value}
if($ids.Count -ne 35){throw "Invalid card list $($ids.Count)"}
# Generate the read-only profile table from the same allowlist and provider rules as Setup.
function Export-RadioProfiles {
    $oldPath=$env:PSModulePath
    try {
        . '..\restore.ps1' -Library
        Test-FtGuards
        $table=@($ftAdapter,$ftOem)
        foreach($id in $ids) {
            $valid=Get-FtProfile "$id&SUBSYS_00948086&REV_01\4&TEST"
            if(!$valid){throw "Unrecognized hardware ID in INF $id"}
            $restricted=if(Get-FtProfile "$id&SUBSYS_00000000&REV_01\4&TEST"){'*'}else{'00948086'}
            if(($restricted -ne '*') -ne ($valid.Id -eq '8086/E440')){throw "Unexpected subsystem restriction for $id"}
            $table+=($id,$restricted,$valid.Provider -join [char]9)
        }
        $table | Set-Content -LiteralPath 'radios.txt' -Encoding ascii
    } finally { $env:PSModulePath=$oldPath }
}
Export-RadioProfiles
} finally { Pop-Location }
