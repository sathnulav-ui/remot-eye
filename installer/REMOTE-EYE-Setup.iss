#define MyAppName "REMOTE EYE"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "REMOTE EYE"
#define MyAdminExeName "RemoteEYE Admin.exe"
#define MyClientExeName "RemoteEYE Client.exe"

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
SetupIconFile=..\client\Resources\remote-eye.ico
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64
UninstallDisplayIcon={app}\REMOTE-EYE.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicons"; Description: "Create desktop shortcuts for Admin and Client"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\REMOTE EYE\RemoteEYE Admin"; Filename: "{app}\{#MyAdminExeName}"; IconFilename: "{app}\REMOTE-EYE.ico"
Name: "{autoprograms}\REMOTE EYE\RemoteEYE Client"; Filename: "{app}\{#MyClientExeName}"; IconFilename: "{app}\REMOTE-EYE.ico"
Name: "{autodesktop}\RemoteEYE Admin"; Filename: "{app}\{#MyAdminExeName}"; IconFilename: "{app}\REMOTE-EYE.ico"; Tasks: desktopicons
Name: "{autodesktop}\RemoteEYE Client"; Filename: "{app}\{#MyClientExeName}"; IconFilename: "{app}\REMOTE-EYE.ico"; Tasks: desktopicons

[Run]
Filename: "{app}\{#MyAdminExeName}"; Description: "Launch REMOTE EYE Admin"; Flags: postinstall nowait skipifsilent
