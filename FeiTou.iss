#include "Hashes.iss"
[Setup]
AppId={{5F96E47B-62E1-45AE-9654-34144338DC03}
AppName={cm:AppTitle}
AppVersion=1.2.2
AppVerName={cm:AppTitle} 1.2.2 · {cm:Edition}
VersionInfoVersion=1.2.2.0
VersionInfoDescription=FeiTou 1.2.2 Setup for Intel AX203
VersionInfoProductName=FeiTou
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
UninstallDisplayName={cm:AppTitle} · {cm:Edition}
OutputDir=dist
OutputBaseFilename=FeiTou-AX203-Setup
SetupMutex=FeiTouInstaller_v1
AppMutex=Local\FeiTou-83D2-v1
ShowLanguageDialog=yes
LanguageDetectionMethod=uilanguage
Compression=lzma2/normal
SolidCompression=yes
[Languages]
Name: "zh_CN"; MessagesFile: "ChineseSimplified.isl"; InfoBeforeFile: "installer\Notice.zh-CN.txt"
Name: "en"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "installer\Notice.en.txt"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"; InfoBeforeFile: "installer\Notice.ru.txt"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"; InfoBeforeFile: "installer\Notice.es.txt"
Name: "pt_PT"; MessagesFile: "compiler:Languages\Portuguese.isl"; InfoBeforeFile: "installer\Notice.pt-PT.txt"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"; InfoBeforeFile: "installer\Notice.fr.txt"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"; InfoBeforeFile: "installer\Notice.de.txt"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"; InfoBeforeFile: "installer\Notice.ja.txt"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"; InfoBeforeFile: "installer\Notice.ko.txt"
Name: "zh_TW"; MessagesFile: "installer\ChineseTraditional.isl"; InfoBeforeFile: "installer\Notice.zh-TW.txt"
#include "installer\Messages.iss"
[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"
[Files]
Source: "stage\*"; Excludes: "payload.json"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall recursesubdirs createallsubdirs
Source: "stage\payload.json"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall; AfterInstall: InstallPayload
[Icons]
Name: "{commonprograms}\{cm:AppTitle}\{cm:AppTitle}"; Filename: "{app}\FeiTou.exe"
Name: "{commonprograms}\{cm:AppTitle}\{cm:AppTitle} · {cm:RescueTool}"; Filename: "{app}\FeiTou.exe"; Parameters: "--recover"
Name: "{commondesktop}\{cm:AppTitle}"; Filename: "{app}\FeiTou.exe"; Tasks: desktopicon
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
    MsgBox(CustomMessage('AlreadyInstalled'),mbError,MB_OK);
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
    RaiseException(CustomMessage('BadDigest'));
  WizardForm.StatusLabel.Caption := CustomMessage('PleaseWait');
  WizardForm.ProgressGauge.Style := npbstMarquee;
  try
    if not Exec(PowerShellExe,'-NoProfile -NonInteractive -File "'+D+'\deploy.ps1" -Target "'+ExpandConstant('{app}')+'" -ManifestHash {#ManifestHash}',D,SW_HIDE,ewWaitUntilTerminated,Code) then Code:=-1;
  finally
    WizardForm.ProgressGauge.Style := npbstNormal;
  end;
  if Code<>0 then begin
    Msg:=CustomMessage('InstallProblem');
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
      MsgBox(CustomMessage('RemoveProblem'),mbError,MB_OK);
      Abort;
    end;
    if RegQueryStringValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','FeiTouAX203',Command) and
       (CompareText(Command,'"'+ExpandConstant('{app}\FeiTou.exe')+'" --tray')=0) then
       RegDeleteValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','FeiTouAX203');
  end;
end;

