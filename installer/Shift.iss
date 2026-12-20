#if Ver < EncodeVer(6, 7, 0)
  #error Shift requires Inno Setup 6.7 or later.
#endif
#define AppExe "..\bin\Release\net48\Shift.exe"
#define FullVersion GetVersionNumbersString(AppExe)
#define ReleaseVersion RemoveFileExt(FullVersion)

[Setup]
AppId={{C6E27757-6E8F-40CA-A630-78CBB3D6B869}
AppName=Shift
AppVersion={#ReleaseVersion}
AppPublisher=Shift contributors
AppCopyright=Copyright (c) 2026 Shift contributors
VersionInfoVersion={#FullVersion}
VersionInfoProductName=Shift
VersionInfoDescription=Shift Setup
PrivilegesRequired=lowest
MinVersion=10.0.22000
DefaultDirName={localappdata}\Programs\Shift Keyboard
DefaultGroupName=Shift
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableFinishedPage=yes
AllowNoIcons=yes
UninstallDisplayIcon={app}\Shift.exe
UninstallDisplayName=Shift
AppMutex=Local\Shift.LayoutSwitcher.Running.BC56A47F
SetupMutex=Local\Shift.LayoutSwitcher.Setup.BC56A47F
RestartApplications=no
WizardStyle=modern dark
WizardBackColor=#0D2D38
WizardBackImageFile=..\Assets\Aurora.png
WizardBackImageOpacity=98
WizardImageFile=
WizardSmallImageFile=
SetupIconFile=..\Assets\Shift.ico
LicenseFile=..\LICENSE.txt
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=no
OutputDir=..\dist
OutputBaseFilename=Shift-Setup-{#ReleaseVersion}
Compression=lzma2
SolidCompression=yes

[Languages]
Name: en; MessagesFile: "compiler:Default.isl"
Name: ru; MessagesFile: "compiler:Languages\Russian.isl"
Name: de; MessagesFile: "compiler:Languages\German.isl"
Name: fr; MessagesFile: "compiler:Languages\French.isl"
Name: es; MessagesFile: "compiler:Languages\Spanish.isl"
Name: pt; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: ptbr; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: it; MessagesFile: "compiler:Languages\Italian.isl"
Name: nl; MessagesFile: "compiler:Languages\Dutch.isl"
Name: pl; MessagesFile: "compiler:Languages\Polish.isl"
Name: uk; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: tr; MessagesFile: "compiler:Languages\Turkish.isl"
Name: ja; MessagesFile: "compiler:Languages\Japanese.isl"
Name: ko; MessagesFile: "compiler:Languages\Korean.isl"
Name: ar; MessagesFile: "compiler:Languages\Arabic.isl"
Name: th; MessagesFile: "compiler:Languages\Thai.isl"

[Messages]
ru.SetupAppRunningError=Shift работает в трее. Нажмите правой кнопкой на значок Shift рядом с часами и выберите «Выход». Затем нажмите «ОК», чтобы продолжить установку.
ru.UninstallAppRunningError=Shift работает в трее. Нажмите правой кнопкой на значок Shift рядом с часами и выберите «Выход». Затем нажмите «ОК», чтобы продолжить удаление.
en.SetupAppRunningError=Shift is running. Right-click the Shift icon in the system tray, choose Quit, then click OK to continue installation.
en.UninstallAppRunningError=Shift is running. Right-click the Shift icon in the system tray, choose Quit, then click OK to continue uninstalling.

[Files]
Source: "{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
; The application changes "pending" to "seen" when the guide becomes visible.
; Keeping the file during upgrades preserves both states.
Source: "Shift.install"; DestDir: "{app}"; Flags: onlyifdoesntexist

[Icons]
Name: "{userprograms}\Shift"; Filename: "{app}\Shift.exe"; Parameters: "--open"; WorkingDir: "{app}"

[Run]
Filename: "{app}\Shift.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Cmd, Exe: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Exe := ExpandConstant('{app}\Shift.exe');
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Shift', Cmd) then
    if (CompareText(Cmd, '"' + Exe + '" --startup') = 0) or
       (CompareText(Cmd, '"' + Exe + '"') = 0) or (CompareText(Cmd, Exe) = 0) then
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Shift');
end;
