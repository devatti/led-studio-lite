; Installer di LED Studio Lite (Inno Setup 6). Compilare con build.ps1, che prima pubblica l'app in ..\publish.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{8C1F4E2A-6B3D-4C7E-9A51-2F0D7E3B9C11}
AppName=LED Studio Lite
AppVersion={#AppVersion}
AppVerName=LED Studio Lite {#AppVersion}
AppPublisher=LED Studio Lite
DefaultDirName={autopf}\LED Studio Lite
DefaultGroupName=LED Studio Lite
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=LedStudio-Setup-{#AppVersion}
SetupIconFile=..\src\LedStudio\Assets\LedStudio.ico
UninstallDisplayIcon={app}\LedStudio.exe
UninstallDisplayName=LED Studio Lite
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=force
RestartApplications=no

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Avvia LED Studio Lite all'accesso a Windows (in background, nell'area di notifica)"; GroupDescription: "Avvio:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; collegamenti delle versioni chiamate «LED Studio» (prima del cambio di nome)
Type: files; Name: "{autoprograms}\LED Studio.lnk"
Type: files; Name: "{autodesktop}\LED Studio.lnk"

[Icons]
Name: "{autoprograms}\LED Studio Lite"; Filename: "{app}\LedStudio.exe"
Name: "{autodesktop}\LED Studio Lite"; Filename: "{app}\LedStudio.exe"; Tasks: desktopicon

[Registry]
; Stesso valore che l'app scrive da Impostazioni (Core\AutoStart.cs)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LedStudio"; ValueData: """{app}\LedStudio.exe"" --tray"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\LedStudio.exe"; Description: "{cm:LaunchProgram,LED Studio Lite}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM LedStudio.exe"; Flags: runhidden; RunOnceId: "KillLedStudio"
; le icone ricolorate stanno nelle cartelle dell'app: prima di togliere il programma si rimettono le originali
Filename: "{app}\LedStudio.exe"; Parameters: "--restore-icons"; RunOnceId: "RestoreIcons"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    { l'avvio automatico può essere stato attivato anche dall'app: lo togliamo comunque }
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LedStudio');
    if MsgBox('Eliminare anche le impostazioni di LED Studio Lite?', mbConfirmation, MB_YESNO) = IDYES then
      DelTree(ExpandConstant('{userappdata}\LedStudio'), True, True, True);
  end;
end;
