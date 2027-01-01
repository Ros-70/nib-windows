; The installer: for this person only, without administrator rights. The notes are kept elsewhere and are never touched.
#ifndef Version
  #error Version is missing
#endif
#ifdef Trial
  #define Name "Nib DEBUG"
  #define Id "{{6D0A5E6C-4C53-4B0E-9C55-2D1B6C1F0D01}"
  #define Suffix "-debug"
  #define Icon "Trial.ico"
#else
  #define Name "Nib"
  #define Id "{{A4C1B0F7-52B0-4E1C-8F5B-7B0E0E3D9A10}"
  #define Suffix ""
  #define Icon "Nib.ico"
#endif
[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#Version}{#Suffix}
AppVerName={#Name} {#Version}
AppPublisher=Nib
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\{#Name}
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=..\out
OutputBaseFilename=nib-windows-v{#Version}{#Suffix}-setup
SetupIconFile=..\src\Nib\{#Icon}
UninstallDisplayIcon={app}\Nib.exe
UninstallDisplayName={#Name}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
[InstallDelete]
; Parts of an older version that are no longer needed.
Type: filesandordirs; Name: "{app}\*"
[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{userprograms}\{#Name}"; Filename: "{app}\Nib.exe"
Name: "{userdesktop}\{#Name}"; Filename: "{app}\Nib.exe"
[Run]
Filename: "{app}\Nib.exe"; Description: "Open {#Name}"; Flags: nowait postinstall skipifsilent
[Messages]
WelcomeLabel2=This puts {#Name} on your laptop, or updates it. Your notes stay as they are.
FinishedLabel=[name] is ready. You will find it on the desktop and in the Start menu.
[Code]
procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if (Step = usPostUninstall) and not UninstallSilent then
    MsgBox('Your notes were not deleted. They are in:' + #13#10 + ExpandConstant('{localappdata}\{#Name} notes'), mbInformation, MB_OK);
end;
