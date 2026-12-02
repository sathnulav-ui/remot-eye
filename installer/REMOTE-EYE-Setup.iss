#define MyAppName "REMOTE EYE"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "REMOTE EYE"
#define MyAppExeName "REMOT-EYE.exe"

[Setup]
AppId={{A9D4B6C1-7E32-4F85-9B11-6A3E2D8F1042}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\REMOTE EYE
DefaultGroupName=REMOTE EYE
DisableProgramGroupPage=yes
OutputDir=../installer-output
OutputBaseFilename=REMOTE-EYE-Setup-{#MyAppVersion}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\REMOTE EYE"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\REMOTE EYE"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch REMOTE EYE"; Flags: postinstall nowait skipifsilent
