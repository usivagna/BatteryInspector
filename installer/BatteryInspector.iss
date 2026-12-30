; Builds one setup program that holds the x64 and the Arm64 app and installs whichever fits the PC.
; It expects the app in publish\x64 and publish\arm64, which is where .github\workflows\release.yml puts it.

#ifndef Version
  #error Say which version to build, such as: iscc /DVersion=1.2.0 installer\BatteryInspector.iss
#endif

#define Exe "BatteryInspector.exe"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#define RunSwitchKey "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

[Setup]
; Windows recognizes an update by this ID, so it must never change.
AppId={{FC3E0ABE-58B2-40F2-A05D-2BFB92C13237}
AppName=Battery Inspector
AppVersion={#Version}
AppPublisher=usivagna
AppPublisherURL=https://github.com/usivagna/BatteryInspector
AppSupportURL=https://github.com/usivagna/BatteryInspector/issues
AppUpdatesURL=https://github.com/usivagna/BatteryInspector/releases
UninstallDisplayName=Battery Inspector
UninstallDisplayIcon={app}\{#Exe}
; This one only takes digits, so 1.2.0-beta.1 becomes 1.2.0.
VersionInfoVersion={#Copy(Version, 1, Pos("-", Version + "-") - 1)}

MinVersion=10.0.17763
ArchitecturesAllowed=win64
ArchitecturesInstallIn64BitMode=win64

; It installs for one person and never needs an administrator, so nobody has to answer a security question.
PrivilegesRequired=lowest
DefaultDirName={autopf}\Battery Inspector

; The only thing to decide is whether it starts by itself.
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
; Setup doesn't count files that depend on the PC, so this says roughly how much space the app takes.
ExtraDiskSpaceRequired=75_000_000

OutputDir=..\publish
OutputBaseFilename=BatteryInspector-{#Version}-setup
SetupIconFile=..\src\BatteryInspector.App\Assets\AppIcon.ico
WizardStyle=modern dynamic
WizardSmallImageFile=icon.png
WizardSmallImageFileDynamicDark=icon.png
Compression=lzma2/ultra64
SolidCompression=yes

[Messages]
WizardSelectTasks=Ready to install
SelectTasksDesc=This takes a few seconds and doesn't change anything else on your laptop.
SelectTasksLabel2=Battery Inspector puts a number next to the clock that shows how fast your battery charges or empties.
FinishedHeadingLabel=Battery Inspector is installed
FinishedLabel=Look for the number next to the clock, at the bottom right of the screen.%n%nIf you can't see it, select the ^ arrow there. You can drag the icon from there onto the taskbar, so that it's always in view.
ClickFinish=

[Tasks]
; An update leaves this as it is, because it can also be changed in the app.
Name: startup; Description: "Start when I sign in, so that the number is always there"; GroupDescription: "Recommended:"; Check: IsFirstTime

[Files]
Source: "..\publish\x64\*"; DestDir: "{app}"; Excludes: "*.pdb"; Check: not IsArm64; Flags: ignoreversion recursesubdirs
; Compressed on its own, so that Setup doesn't have to unpack the version it isn't installing.
Source: "..\publish\arm64\*"; DestDir: "{app}"; Excludes: "*.pdb"; Check: IsArm64; Flags: ignoreversion recursesubdirs solidbreak

[Icons]
Name: "{autoprograms}\Battery Inspector"; Filename: "{app}\{#Exe}"

[Registry]
; The same entry as in Settings.cs.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "BatteryInspector"; ValueData: """{app}\{#Exe}"" --tray"; Tasks: startup
; These add nothing. They remove what the app or Windows may have put there since.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: none; ValueName: "BatteryInspector"; Flags: dontcreatekey uninsdeletevalue
Root: HKCU; Subkey: "{#RunSwitchKey}"; ValueType: none; ValueName: "BatteryInspector"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\{#Exe}"; Description: "Open Battery Inspector"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#Exe}"; Parameters: "--tray"; Flags: nowait skipifnotsilent; Check: WasRunning

[UninstallDelete]
; Settings, and the charging speeds it has learned.
Type: filesandordirs; Name: "{localappdata}\BatteryInspector"

[Code]
const
  TrayWindow = 'BatteryInspector.Tray';
  { Exists for as long as the app runs. See Program.cs. }
  AppMutex = 'BatteryInspector-b2b2c1f0';
  WM_CLOSE = $0010;

var
  FirstTime: Boolean;
  Running: Boolean;

function IsFirstTime: Boolean;
begin
  Result := FirstTime;
end;

function WasRunning: Boolean;
begin
  Result := Running;
end;

{ The app is usually there as just an icon, which Windows can't close for Setup. It goes away when asked. }
procedure CloseApp;
var
  Tries: Integer;
begin
  Tries := 0;
  while CheckForMutexes(AppMutex) and (Tries < 100) do
  begin
    if Tries mod 10 = 0 then
      PostMessage(FindWindowByClassName(TrayWindow), WM_CLOSE, 0, 0);
    Sleep(100);
    Tries := Tries + 1;
  end;
end;

function InitializeSetup: Boolean;
begin
  FirstTime := not RegKeyExists(HKEY_CURRENT_USER,
    ExpandConstant('Software\Microsoft\Windows\CurrentVersion\Uninstall\{#SetupSetting("AppId")}_is1'));
  Result := True;
end;

procedure CurPageChanged(Page: Integer);
begin
  if (Page = wpSelectTasks) or (Page = wpReady) then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Running := CheckForMutexes(AppMutex);
  CloseApp;
  Result := '';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then
    CloseApp;
end;
