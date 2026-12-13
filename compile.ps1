param([string]$Dotnet=(Get-Command dotnet.exe -ErrorAction Stop).Source,[switch]$LoopOnly)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$compiler=Join-Path (Split-Path $Dotnet) 'sdk\8.0.428\Roslyn\bincore\csc.dll'
$refs=@("mscorlib","System","System.Core","System.Drawing","System.Management","System.Windows.Forms","System.Web.Extensions","System.Xml","System.Xaml","WPF\WindowsBase","WPF\PresentationCore","WPF\PresentationFramework")|ForEach-Object{"/r:$fx\$_.dll"}
$source=@("Transport.cs","LoopTest.cs","App.cs","/target:winexe","/win32icon:FeiTou.ico","/resource:Panel.xaml,Panel.xaml","/resource:FeiTou.ico,FeiTou.ico","/out:stage\FeiTou.exe")
if ($LoopOnly){ $source=@("Transport.cs","LoopTest.cs","Harness.cs","/target:exe","/out:stage\Loop.exe") }
& $Dotnet $compiler /nologo /deterministic /nostdlib+ /noconfig /platform:x64 /langversion:latest /utf8output /codepage:65001 /optimize+ $refs $source
if($LASTEXITCODE -ne 0){throw 'C# build failed'}
