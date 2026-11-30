#define MyAppName "InventoryTracker"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppPublisher "Robert Moore"
#define MyAppURL "https://github.com/RobertMoore2052/InventoryTrackerv2"
#define MyAppExeName "InventoryTracker.Launcher.exe"

[Setup]

; Application identity
AppId=RobertMoore.InventoryTrackerV2
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

; Installation configuration
DefaultDirName={localappdata}\Programs\InventoryTracker
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest

; Windows architecture
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os

; Installer output
OutputDir=..\Publish\Installer
OutputBaseFilename=InventoryTracker-v{#MyAppVersion}-win-x64-Setup

; Installer appearance
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

; Uninstallation configuration
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\Launcher\{#MyAppExeName}

; Prevent installation while the launcher is running
AppMutex=Local\InventoryTrackerV2.Launcher
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]

; API application
Source: "..\Publish\Api\*"; DestDir: "{app}\Api"; Excludes: "*.db,*.db-wal,*.db-shm,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

; Web application
Source: "..\Publish\Web\*"; DestDir: "{app}\Web"; Excludes: "*.db,*.db-wal,*.db-shm,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

; Application launcher
Source: "..\Publish\Launcher\*"; DestDir: "{app}\Launcher"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]

; Start menu shortcut
Name: "{autoprograms}\InventoryTracker"; Filename: "{app}\Launcher\{#MyAppExeName}"; WorkingDir: "{app}\Launcher"

; Optional desktop shortcut
Name: "{autodesktop}\InventoryTracker"; Filename: "{app}\Launcher\{#MyAppExeName}"; WorkingDir: "{app}\Launcher"; Tasks: desktopicon

[Run]

; Launch application after installation
Filename: "{app}\Launcher\{#MyAppExeName}"; WorkingDir: "{app}\Launcher"; Description: "Launch InventoryTracker"; Flags: nowait postinstall skipifsilent
