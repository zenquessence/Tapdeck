; Tapdeck installer. Build with:  ISCC installer\Tapdeck.iss
; Override the folder with the published app:  ISCC /DSourceDir=D:\Tapdeck-release installer\Tapdeck.iss
;
; - Installs for the current user only (no administrator prompt), into %LOCALAPPDATA%\Programs\Tapdeck.
; - Does not bundle VB-CABLE or any other virtual audio cable.
; - Does not check for or download updates.
; - Uninstalling removes only what the installer put in the install folder and its shortcuts. The user's settings
;   (%APPDATA%\Tapdeck\settings.json) and profile files are never touched.

#define AppName "Tapdeck"
#define AppVersion "1.0.0"
#define AppExe "Tapdeck.App.exe"

#ifndef SourceDir
  #define SourceDir "D:\Tapdeck-release"
#endif
#ifndef OutputDir
  #define OutputDir "D:\"
#endif

[Setup]
; Never change this GUID: it is how Windows tells that a newer installer is an upgrade of this one.
AppId={{6F0B7B7E-3C1D-4D5A-9B47-2E8A1C5D9F10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\src\Tapdeck.App\tapdeck.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename=Tapdeck-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; Windows 10 or later, which is what .NET 10 supports.
MinVersion=10.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; There is deliberately no [UninstallDelete] section for %APPDATA%\Tapdeck.
