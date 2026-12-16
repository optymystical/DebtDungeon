; Debt Dungeon installer (Inno Setup 6). Dec 10, Chris/Claude.
; Beta cards: "Installer for the game" and "Play the game without needing to enable administrator mode".
;
; How to use:
;   1. In Unity: File > Build Profiles > Windows, build into  <repo>\Builds\Windows\  (exe name: DebtDungeon.exe).
;   2. Install Inno Setup 6 (free): https://jrsoftware.org/isdl.php
;   3. Open this file in Inno Setup and press Compile (or run: iscc Installer\DebtDungeon.iss).
;   4. The installer appears in  <repo>\Builds\Installer\DebtDungeon_Setup_<version>.exe
;
; It installs per user (into %LOCALAPPDATA%\Programs), so it never asks for administrator rights, adds a Start menu
; shortcut (and an optional desktop one), and registers an uninstaller under Settings > Apps.

#define AppName "Debt Dungeon"
#define AppVersion "0.9.0-beta"
#define AppPublisher "Debt Collectors"
#define AppExe "Debt Dungeon.exe"
#define BuildDir "C:\Unity\Builds\DebtDungeon_Beta"

[Setup]
; AppId identifies the game to Windows so updates replace the old install. Never change it after release.
AppId={{7EC06F20-ADBC-4FB3-AAF7-0D4DF04D8721}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\Builds\Installer
OutputBaseFilename=DebtDungeon_Setup_{#AppVersion}
SetupIconFile=DebtDungeon.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Everything Unity built: the exe, UnityPlayer.dll, the _Data folder and MonoBleedingEdge (or GameAssembly for IL2CPP).
Source: "{#BuildDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*_BurstDebugInformation_DoNotShip\*,*_BackUpThisFolder_ButDontShipItWithYourGame\*"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
