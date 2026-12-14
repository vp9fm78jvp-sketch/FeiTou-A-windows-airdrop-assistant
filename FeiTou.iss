#include "Hashes.iss"
[Setup]
AppId={{5F96E47B-62E1-45AE-9654-34144338DC03}
AppName={cm:AppTitle}
AppVersion=1.3.1
AppVerName={cm:AppTitle} 1.3.1 · {cm:Edition}
VersionInfoVersion=1.3.1.0
VersionInfoDescription=FeiTou 1.3.1 Adaptive PCI Wi-Fi Setup
VersionInfoProductName=FeiTou
DefaultDirName={autopf}\FeiTou
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
CloseApplications=no
RestartApplications=no
WizardStyle=modern
SetupIconFile=FeiTou.ico
UninstallDisplayIcon={app}\FeiTou.exe
UninstallDisplayName={cm:AppTitle} · {cm:Edition}
OutputDir=dist
OutputBaseFilename=FeiTou-1.3.1-Auto-Setup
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
Source: "stage\FeiTou.exe"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall
Source: "stage\restore.ps1"; DestDir: "{tmp}"; DestName: "ft-hardware.ps1"; Flags: dontcopy
Source: "stage\*"; Excludes: "payload.json,FeiTou.exe"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall recursesubdirs createallsubdirs
Source: "stage\payload.json"; DestDir: "{tmp}\FeiTouPayload"; Flags: ignoreversion deleteafterinstall; AfterInstall: InstallPayload
[Icons]
Name: "{commonprograms}\{cm:AppTitle}\{cm:AppTitle}"; Filename: "{app}\FeiTou.exe"
Name: "{commonprograms}\{cm:AppTitle}\{cm:AppTitle} · {cm:RescueTool}"; Filename: "{app}\FeiTou.exe"; Parameters: "--recover"
Name: "{commondesktop}\{cm:AppTitle}"; Filename: "{app}\FeiTou.exe"; Tasks: desktopicon
#include "Delete.iss"
[Code]
var
  CheckPage: TOutputMarqueeProgressWizardPage;
  HardwarePage: TWizardPage;
  ReportMemo: TNewMemo;
  RetryButton, CopyButton: TNewButton;
  Checking, CheckedOnce, CanInstall: Boolean;

function DecodeReport(const Encoded: String): String;
var
  I, N, Value: Integer;
  Bytes: AnsiString;
begin
  Result := '';
  N := Length(Encoded);
  if (N=0) or (N>131072) or ((N mod 2)<>0) then Exit;
  SetLength(Bytes,N div 2);
  for I:=1 to N div 2 do begin
    Value:=StrToIntDef('$'+Copy(Encoded,2*I-1,2),-1);
    if (Value<1) or (Value>255) then Exit;
    Bytes[I]:=Chr(Value);
  end;
  Result:=UTF8Decode(Bytes);
end;

procedure CopyReport(Sender: TObject);
begin
  ReportMemo.SelectAll;
  SendMessage(ReportMemo.Handle,$0301,0,0); { WM_COPY }
  ReportMemo.SelStart:=0;
  CopyButton.Caption:=CustomMessage('ProbeCopied');
end;

procedure RunCheck(Sender: TObject);
var
  Desktop, Text: String;
  Code: Integer;
  Capture: TExecOutput;
begin
  if Checking then Exit;
  Checking:=True;
  CanInstall:=False;
  CheckedOnce:=True;
  WizardForm.NextButton.Enabled:=False;
  WizardForm.BackButton.Enabled:=False;
  RetryButton.Enabled:=False;
  CopyButton.Enabled:=False;
  CopyButton.Caption:=CustomMessage('ProbeCopy');
  ReportMemo.Text:=CustomMessage('ProbeBusy');
  ReportMemo.Update;
  try
    try
      Desktop:=ExpandConstant('{tmp}\FeiTou.exe');
      if not FileExists(Desktop) then ExtractTemporaryFile('FeiTou.exe');
      if CompareText(GetSHA256OfFile(Desktop),'{#DesktopHash}')<>0 then begin
        ReportMemo.Text:=CustomMessage('BadDigest');
        Exit;
      end;
      Text:='';
      if ExecAndCaptureOutput(Desktop,'--setup-check '+ActiveLanguage,ExpandConstant('{tmp}'),
                              SW_HIDE,ewWaitUntilTerminated,Code,Capture) then begin
        if not Capture.Error and (GetArrayLength(Capture.StdOut)=1) then
          Text:=DecodeReport(Capture.StdOut[0]);
      end;
      if Text='' then begin ReportMemo.Text:=CustomMessage('ProbeCannotRun'); Exit; end;
      if FileExists(ExpandConstant('{autopf}\FeiTou\FeiTou.install.json')) then begin
        Text:=CustomMessage('AlreadyInstalled')+#13#10+#13#10+Text;
        Code:=16;
      end;
      CanInstall:=(Code=0);
      if not CanInstall then Text:=Text+#13#10+'FT-'+IntToStr(Code);
      ReportMemo.Text:=Text;
      ReportMemo.SelStart:=0;
      CopyButton.Enabled:=True;
      Log('FeiTou compatibility check result: '+IntToStr(Code));
    except
      CanInstall:=False;
      ReportMemo.Text:=CustomMessage('ProbeCannotRun');
    end;
  finally
    Checking:=False;
    RetryButton.Enabled:=True;
    WizardForm.BackButton.Enabled:=True;
    WizardForm.NextButton.Enabled:=CanInstall;
  end;
end;

procedure InitializeWizard();
begin
  CheckPage := CreateOutputMarqueeProgressPage(CustomMessage('AppTitle'), CustomMessage('ProbeBusy'));
  HardwarePage:=CreateCustomPage(wpWelcome,CustomMessage('ProbeTitle'),CustomMessage('ProbeSubtitle'));
  ReportMemo:=TNewMemo.Create(HardwarePage);
  ReportMemo.Parent:=HardwarePage.Surface;
  ReportMemo.SetBounds(0,0,HardwarePage.SurfaceWidth,HardwarePage.SurfaceHeight-ScaleY(34));
  ReportMemo.ReadOnly:=True;
  ReportMemo.WordWrap:=True;
  ReportMemo.ScrollBars:=ssVertical;
  ReportMemo.Anchors:=[akLeft,akTop,akRight,akBottom];
  RetryButton:=TNewButton.Create(HardwarePage);
  RetryButton.Parent:=HardwarePage.Surface;
  RetryButton.SetBounds(0,HardwarePage.SurfaceHeight-ScaleY(26),(HardwarePage.SurfaceWidth-ScaleX(8)) div 2,ScaleY(25));
  RetryButton.Anchors:=[akLeft,akBottom];
  RetryButton.Caption:=CustomMessage('ProbeRetry');
  RetryButton.OnClick:=@RunCheck;
  CopyButton:=TNewButton.Create(HardwarePage);
  CopyButton.Parent:=HardwarePage.Surface;
  CopyButton.SetBounds(HardwarePage.SurfaceWidth-RetryButton.Width,RetryButton.Top,RetryButton.Width,RetryButton.Height);
  CopyButton.Anchors:=[akRight,akBottom];
  CopyButton.Caption:=CustomMessage('ProbeCopy');
  CopyButton.OnClick:=@CopyReport;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID=HardwarePage.ID then begin
    if not CheckedOnce then RunCheck(nil);
    WizardForm.NextButton.Enabled:=CanInstall;
  end else if CurPageID=wpWelcome then WizardForm.NextButton.Enabled:=True;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result:=(not Checking) and ((CurPageID<>HardwarePage.ID) or CanInstall);
end;

function PowerShellExe: String;
begin
  Result := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  if FileExists(ExpandConstant('{win}\sysnative\WindowsPowerShell\v1.0\powershell.exe')) then
    Result := ExpandConstant('{win}\sysnative\WindowsPowerShell\v1.0\powershell.exe');
end;
function InitializeSetup(): Boolean;
begin
  Result := not WizardSilent;
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Probe, Key: String;
  Code: Integer;
begin
  Result := '';
  if not CanInstall then begin Result:=CustomMessage('ProbeCannotRun'); Exit; end;
  if FileExists(ExpandConstant('{autopf}\FeiTou\FeiTou.install.json')) then begin
    Result:=CustomMessage('AlreadyInstalled'); Exit;
  end;
  CheckPage.Show;
  try
    CheckPage.Animate;
    Probe := ExpandConstant('{tmp}\ft-hardware.ps1');
    if not FileExists(Probe) then ExtractTemporaryFile('ft-hardware.ps1');
    if CompareText(GetSHA256OfFile(Probe),'{#ProbeHash}')<>0 then begin
      Result := CustomMessage('BadDigest');
      Exit;
    end;
    if not Exec(PowerShellExe,'-NoProfile -NonInteractive -File "'+Probe+'" -ProbeOnly',ExpandConstant('{tmp}'),SW_HIDE,ewWaitUntilTerminated,Code) then Code := -1;
    if Code<>0 then begin
      case Code of
        11: Key := 'ProbeNone';
        12: Key := 'ProbeMany';
        13: Key := 'ProbeVariant';
        14: Key := 'ProbeDriver';
        15: Key := 'ProbeSystem';
        16: Key := 'ProbeExisting';
        17: Key := 'ProbeFailed';
      else
        Key := 'ProbeScript';
      end;
      Result := CustomMessage(Key) + '  (FT-' + IntToStr(Code) + ')';
      Log('FeiTou preflight: ' + Key + ', code ' + IntToStr(Code));
    end;
  finally
    CheckPage.Hide;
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
    if LoadStringsFromFile(D+'\problem.txt',Detail) and (GetArrayLength(Detail)>0) then
      Msg:=Msg+#13#10+Detail[0]
    else Msg:=Msg+#13#10+CustomMessage('ProbeScript');
    Log(Msg);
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

