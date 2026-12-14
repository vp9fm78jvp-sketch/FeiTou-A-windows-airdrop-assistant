param([string]$Source=(Join-Path $PSScriptRoot 'stock312\{tmp}\nekodrop-stage'), [string]$Service=(Join-Path $PSScriptRoot 'cargo-build\release\nekodrop-service.exe'), [string]$Radio=(Join-Path $PSScriptRoot 'radio-src\build\ax203\nekodrop-radio.exe'),[switch]$Init)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$stage=Join-Path $PSScriptRoot 'stage'
$null=New-Item -ItemType Directory -Path $stage -Force
function Copy-FtPart([string]$rel,[string]$src) {
 $dest=Join-Path $stage $rel
 $null=New-Item -ItemType Directory -Path (Split-Path $dest) -Force
 Copy-Item -LiteralPath $src -Destination $dest -Force
}
foreach($rel in @('nekodrop-airdrop.exe','driver\winawdl_regproxy.inf','driver\winawdl_regproxy.cat','driver\winawdl_regproxy.dll','awdl\awdld.exe','awdl\wintun.dll')) { Copy-FtPart $rel (Join-Path $Source $rel) }
# Copy only pinned upstream radio assets. Intel uses the local build.
$assets=[regex]::Matches([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'deploy.ps1')),"(?m)^\s*'(radio/[a-zA-Z0-9_./-]+)'\s*=\s*'([A-F0-9]{64})'")
if ($assets.Count -ne 46) { throw 'Radio assets missing from build manifest' }
foreach($asset in $assets) {
 $rel=$asset.Groups[1].Value
 $inputPath=Join-Path $Source $rel
 if ((Get-FileHash -LiteralPath $inputPath).Hash -ne $asset.Groups[2].Value) { throw "Unexpected radio asset: $rel" }
 Copy-FtPart $rel $inputPath
}
foreach($folder in 'shell','licenses') {
 Get-ChildItem -LiteralPath (Join-Path $Source $folder) -File | Where-Object { $_.Extension -ne '.msix' } | ForEach-Object { Copy-FtPart "$folder\$($_.Name)" $_.FullName }
}
Copy-FtPart 'radio\nekodrop-radio.exe' $Radio
Copy-FtPart 'nekodrop-service-rs.exe' $Service
foreach($script in 'deploy.ps1','restore.ps1','remove.ps1'){ Copy-FtPart $script (Join-Path $PSScriptRoot $script) }
if($Init){return}
$files=[ordered]@{}
$entries=Get-ChildItem -LiteralPath $stage -File -Recurse|Where-Object {$_.Name -ne "payload.json"} |Sort-Object FullName
foreach($file in $entries){$files[$file.FullName.Substring($stage.Length+1).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName).Hash}
$files|ConvertTo-Json |Set-Content -LiteralPath "$stage\payload.json" -Encoding UTF8
$del=@('[UninstallDelete]')
foreach($name in $files.Keys){
 if($name -match '^shell/|^deploy.ps1$'){continue}
 $del+='Type: files; Name: "{app}\'+$name.Replace('/','\')+'"'
}
$del+='Type: files; Name: "{app}\FeiTou.install.json"'
foreach($name in 'radio\firmware','radio','licenses','driver','awdl'){$del+='Type: dirifempty; Name: "{app}\'+$name+'"'}
$del|Set-Content -LiteralPath 'Delete.iss' -Encoding utf8
@('#define DesktopHash "'+$files['FeiTou.exe']+'"'+[environment]::NewLine+'#define ProbeHash "'+$files['restore.ps1']+'"'+[environment]::NewLine+'#define DeployHash "'+$files['deploy.ps1']+'"'+[environment]::NewLine+'#define ManifestHash "'+(Get-FileHash "$stage\payload.json").Hash+'"')|Set-Content -LiteralPath 'Hashes.iss' -Encoding ascii
"Verified list of $($files.Count) components prepared"
