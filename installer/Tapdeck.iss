; Tapdeck installer. Build with:  ISCC installer\Tapdeck.iss
; Override the folder with the published app:  ISCC /DSourceDir=D:\Tapdeck-release installer\Tapdeck.iss
;
; - Installs for the current user only (no administrator prompt), into %LOCALAPPDATA%\Programs\Tapdeck.
; - Does not bundle VB-CABLE or any other virtual audio cable.
; - Does not check for or download updates.
; - Setup and the uninstaller refuse to go on while Tapdeck is running (it may only be a tray icon), so no file is in use and no
;   unsaved profile is lost. They find it by the mutex that SingleInstance.cs in the app creates.
; - Uninstalling removes only what the installer put in the install folder and its shortcuts. The user's settings
;   (%APPDATA%\Tapdeck\settings.json) and profile files are never touched.

#define AppName "Tapdeck"
#define AppExe "Tapdeck.App.exe"
; The mutex the running app holds. Keep in step with SingleInstance.DefaultName in the app.
#define AppMutex "Tapdeck.SingleInstance.6F0B7B7E-3C1D-4D5A-9B47-2E8A1C5D9F10"

#ifndef SourceDir
  #define SourceDir "D:\Tapdeck-release"
#endif
#ifndef OutputDir
  #define OutputDir "D:\"
#endif

; The version comes from the published app (1.2.0.0, without the last part), so it is never typed here.
#define FileVersion GetVersionNumbersString(AddBackslash(SourceDir) + AppExe)
#if FileVersion == ""
  #error Tapdeck.App.exe was not found in SourceDir. Publish the app first.
#endif
#define AppVersion Copy(FileVersion, 1, RPos(".", FileVersion) - 1)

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

[Code]
// Tapdeck keeps running in the system tray when its window is closed, so the user may not know it is open. Ask them to exit it
// from the tray (which also asks about unsaved changes) and check again. A silent run, which cannot ask, stops instead.
function TapdeckStillRunning(const Action: String): Boolean;
begin
  Result := False;
  while CheckForMutexes('{#AppMutex}') do
  begin
    if SuppressibleMsgBox(
      'Tapdeck is running, possibly only as an icon in the system tray.' + #13#10 + #13#10 +
      'Right-click the Tapdeck tray icon and choose Exit, then click Retry to ' + Action + '.',
      mbInformation, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := not TapdeckStillRunning('continue with setup');
end;

function InitializeUninstall(): Boolean;
begin
  Result := not TapdeckStillRunning('continue with the uninstall');
end;
