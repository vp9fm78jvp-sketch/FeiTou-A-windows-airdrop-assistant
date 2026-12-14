param([string]$Dotnet=(Get-Command dotnet.exe -ErrorAction Stop).Source,[switch]$LoopOnly,[switch]$Companion)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$compiler=Join-Path (Split-Path $Dotnet) 'sdk\8.0.428\Roslyn\bincore\csc.dll'
$refs=@("mscorlib","System","System.Core","System.Drawing","System.Management","System.Windows.Forms","System.Web.Extensions","System.Xml","System.Xaml","WPF\WindowsBase","WPF\PresentationCore","WPF\PresentationFramework")|ForEach-Object{"/r:$fx\$_.dll"}
$source=@("Transport.cs","LoopTest.cs","App.cs","Discovery.cs","Language.cs","/target:winexe","/win32icon:FeiTou.ico","/resource:Panel.xaml,Panel.xaml","/resource:FeiTou.ico,FeiTou.ico","/out:stage\FeiTou.exe")
if ($LoopOnly){ $source=@("Transport.cs","LoopTest.cs","Harness.cs","Language.cs","App.cs","Discovery.cs","/resource:Panel.xaml,Panel.xaml","/resource:FeiTou.ico,FeiTou.ico","/main:Harness","/target:exe","/out:stage\Loop.exe") }
if ($Companion) {
    if($LoopOnly){throw 'Choose one build target'}
    $null=New-Item -ItemType Directory -Path .\dist -Force
    $source=@($source | Where-Object {$_ -notlike '/out:*'})+@('/define:COMPANION','/out:dist\FeiTou-1.3.1-Desktop.exe')
}
$source+=@("Drop.cs","VirtualFiles.cs","FileQueue.cs")
& .\check\profiles.ps1
$source+=@("check\Check.cs","check\Flags.cs","check\Probe.cs","check\ProbeStrings.cs","check\SetupDiagnostics.cs",
           "/resource:check\View.xaml,View.xaml","/resource:check\radios.txt,radios.txt")
foreach($code in @("zh-CN","en","ru","es","pt-PT","fr","de","ja","ko","zh-TW")){
    $path="i18n\$code.json"
    if(-not (Test-Path -LiteralPath $path)){throw "Missing translation $path"}
    $source+="/resource:$path,FeiTou.i18n.$code.json"
}
& $Dotnet $compiler /nologo /deterministic /nostdlib+ /noconfig /platform:x64 /langversion:latest /utf8output /codepage:65001 /optimize+ $refs $source
if($LASTEXITCODE -ne 0){throw 'C# build failed'}
