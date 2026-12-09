; KeyWin11 Lati - Windows 11 Self-Contained Installer (x64 & ARM64)
; Domain-client friendly by default (asInvoker, no Admin required to install or launch).
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef EnableUIAccess
  #define EnableUIAccess "0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif
#ifndef CertFile
  #define CertFile ""
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#if Arch == "arm64"
  #define ArchAllowed "arm64"
  #define Arch64Mode "arm64"
  #define ArchLabel "ARM64"
  #define RidLabel "win-arm64"
#else
  #define ArchAllowed "x64compatible"
  #define Arch64Mode "x64compatible"
  #define ArchLabel "x64"
  #define RidLabel "win-x64"
#endif

#if EnableUIAccess == "1"
  #define OutputName "KeyWin11Lati-Setup-" + AppVersion + "-" + RidLabel + "-UIAccess"
#else
  #define OutputName "KeyWin11Lati-Setup-" + AppVersion + "-" + RidLabel
#endif

[Setup]
AppId={{8F67A9A1-6C5B-4B9E-8F43-1B76140D2A91}
AppName=KeyWin11 Lati ({#ArchLabel})
AppVersion={#AppVersion}
AppVerName=KeyWin11 Lati {#AppVersion} ({#ArchLabel})
AppPublisher=Lati
DefaultDirName={autopf}\KeyWin11Lati
DefaultGroupName=KeyWin11 Lati
AllowNoIcons=yes
#if EnableUIAccess == "1"
PrivilegesRequired=admin
#else
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
#endif
ArchitecturesAllowed={#ArchAllowed}
ArchitecturesInstallIn64BitMode={#Arch64Mode}
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=force
RestartApplications=no
UninstallDisplayName=KeyWin11 Lati {#AppVersion} ({#ArchLabel})
UninstallDisplayIcon={app}\KeyWin11Lati.exe
SetupIconFile=..\src\KeyWin11Lati\Assets\KeyWin11Lati.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Additional options:"
Name: "autostart"; Description: "Start KeyWin11 Lati automatically with &Windows (minimized)"; GroupDescription: "Additional options:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#if EnableUIAccess == "1"
Source: "{#CertFile}"; DestDir: "{app}"; DestName: "KeyWin11Lati-UIAccess.cer"; Flags: ignoreversion
#endif

[Icons]
Name: "{group}\KeyWin11 Lati"; Filename: "{app}\KeyWin11Lati.exe"; IconFilename: "{app}\KeyWin11Lati.exe"
Name: "{group}\Uninstall KeyWin11 Lati"; Filename: "{uninstallexe}"
Name: "{autodesktop}\KeyWin11 Lati"; Filename: "{app}\KeyWin11Lati.exe"; IconFilename: "{app}\KeyWin11Lati.exe"; Tasks: desktopicon

[Registry]
; HKA writes to HKCU for standard domain users (no admin) and HKLM when IT installs for all users.
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "KeyWin11Lati"; ValueData: """{app}\KeyWin11Lati.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
#if EnableUIAccess == "1"
Filename: "{sys}\certutil.exe"; Parameters: "-addstore -f Root ""{app}\KeyWin11Lati-UIAccess.cer"""; StatusMsg: "Registering UIAccess certificate (Root)..."; Flags: runhidden waituntilterminated
Filename: "{sys}\certutil.exe"; Parameters: "-addstore -f TrustedPublisher ""{app}\KeyWin11Lati-UIAccess.cer"""; StatusMsg: "Registering UIAccess certificate (TrustedPublisher)..."; Flags: runhidden waituntilterminated
Filename: "{app}\KeyWin11Lati.exe"; Description: "Launch KeyWin11 Lati now"; Flags: shellexec nowait postinstall skipifsilent runasoriginaluser
#else
Filename: "{app}\KeyWin11Lati.exe"; Description: "Launch KeyWin11 Lati now"; Flags: shellexec nowait postinstall skipifsilent
#endif

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM KeyWin11Lati.exe"; Flags: runhidden waituntilterminated; RunOnceId: "KillKeyWin11Lati"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM KeyWin11Lati.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(250);
  Result := '';
end;
