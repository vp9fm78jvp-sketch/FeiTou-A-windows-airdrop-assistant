#include "Hashes.iss"
[Setup]
AppId={{5F96E47B-62E1-45AE-9654-34144338DC03}
AppName=飞投
AppVersion=1.0
AppVerName=飞投 1.0 · AX203 专版
VersionInfoVersion=1.0.0.0
DefaultDirName={autopf}\FeiTou
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
CloseApplications=no
RestartApplications=no
WizardStyle=modern
SetupIconFile=FeiTou.ico
UninstallDisplayIcon={app}\FeiTou.exe
UninstallDisplayName=飞投 · AX203 专版
OutputDir=dist
OutputBaseFilename=FeiTou-AX203-Setup
SetupMutex=FeiTouInstaller_v1
AppMutex=Local\FeiTou-83D2-v1
InfoBeforeFile=Notice.txt
Compression=lzma2/normal
SolidCompression=yes
[Languages]
Name: "zh"; MessagesFile: "ChineseSimplified.isl"
[Tasks]
Name: desktopicon; Description: "创建桌面快捷方式"
[Files]
Source: "stage\*"; Excludes: "payload.json"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall recursesubdirs createallsubdirs
Source: "stage\payload.json"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall; AfterInstall: InstallPayload
[Icons]
Name: "{commonprograms}\飞投\飞投"; Filename: "{app}\FeiTou.exe"
Name: "{commonprograms}\飞投\飞投 · 应急恢复 Wi-Fi"; Filename: "{app}\FeiTou.exe"; Parameters: "--recover"
Name: "{commondesktop}\飞投"; Filename: "{app}\FeiTou.exe"; Tasks: desktopicon
#include "Delete.iss"
[Code]
function PowerShellExe: String;
begin
  Result := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  if FileExists(ExpandConstant('{win}\sysnative\WindowsPowerShell\v1.0\powershell.exe')) then
    Result := ExpandConstant('{win}\sysnative\WindowsPowerShell\v1.0\powershell.exe');
end;
function InitializeSetup(): Boolean;
begin
  Result := not WizardSilent;
  if DirExists(ExpandConstant('{autopf}\FeiTou')) and FileExists(ExpandConstant('{autopf}\FeiTou\FeiTou.install.json')) then begin
    MsgBox('已安装飞投。请先退出并从系统设置卸载原版本。',mbError,MB_OK);
    Result := False;
  end;
end;
procedure InstallPayload();
var
  D, Msg: String;
  Detail: TArrayOfString;
  Code: Integer;
begin
  D := ExpandConstant('{tmp}\FeiTouPayload');
  if (CompareText(GetSHA256OfFile(D+'\deploy.ps1'),'{#DeployHash}')<>0) or
     (CompareText(GetSHA256OfFile(D+'\payload.json'),'{#ManifestHash}')<>0) then
    RaiseException('安装文件校验失败。');
  WizardForm.StatusLabel.Caption := '正在检查设备、配置驱动和本地服务，请稍候…';
  WizardForm.ProgressGauge.Style := npbstMarquee;
  try
    if not Exec(PowerShellExe,'-NoProfile -NonInteractive -File "'+D+'\deploy.ps1" -Target "'+ExpandConstant('{app}')+'" -ManifestHash {#ManifestHash}',D,SW_HIDE,ewWaitUntilTerminated,Code) then Code:=-1;
  finally
    WizardForm.ProgressGauge.Style := npbstNormal;
  end;
  if Code<>0 then begin
    Msg:='安装未完成。请检查机型、管理员权限、已有投送软件及驱动冲突。';
    if LoadStringsFromFile(D+'\problem.txt',Detail) then
      if GetArrayLength(Detail)>0 then Msg:=Msg+#13#10+Detail[0];
    RaiseException(Msg+' ('+IntToStr(Code)+')');
  end;
end;
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Command: String;
begin
  if CurUninstallStep=usUninstall then begin
    if not Exec(PowerShellExe,'-NoProfile -NonInteractive -File "'+ExpandConstant('{app}\remove.ps1')+'" -Target "'+ExpandConstant('{app}')+'" -Inno',ExpandConstant('{app}'),SW_HIDE,ewWaitUntilTerminated,Code) then Code:=-1;
    if Code<>0 then begin
      MsgBox('无法确认无线网卡或驱动已安全恢复，未完成卸载。请退出飞投，重启后再试。',mbError,MB_OK);
      Abort;
    end;
    if RegQueryStringValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','FeiTouAX203',Command) and
       (CompareText(Command,'"'+ExpandConstant('{app}\FeiTou.exe')+'" --tray')=0) then
       RegDeleteValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','FeiTouAX203');
  end;
end;

