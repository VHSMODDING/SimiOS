; SimiOS installer for Windows (Inno Setup 6).
;
; Build it after the Windows release folder (build.ps1 -Publish, or the GitHub workflow):
;   iscc /DSourceDir=..\..\..\..\publish\SimiOS-Windows /DAppVersion=1.0 SimiOS.iss
; It makes SimiOS-Setup-<version>.exe in Client\SimiOS\SimiOS.Windows\Installer\Output.
;
; The game installs for the current user, without administrator rights, in %LOCALAPPDATA%\Programs\SimiOS:
; SimiOS keeps the player's data (saves, settings, caches) in that folder ("Data", next to SimiOS.exe), and
; Program Files could not be written to. Installing a new version over it keeps the data. Uninstalling asks
; whether to delete the saves too.

#ifndef SourceDir
  #define SourceDir "..\..\..\..\publish\SimiOS-Windows"
#endif
#ifndef AppVersion
  #define AppVersion "1.0"
#endif

[Setup]
AppId={{5B0C8D52-6F5E-4F57-9C3B-51A1D0E2F7A4}
AppName=SimiOS
AppVersion={#AppVersion}
AppVerName=SimiOS {#AppVersion}
AppPublisher=SimiOS
DefaultDirName={autopf}\SimiOS
DefaultGroupName=SimiOS
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=SimiOS-Setup-{#AppVersion}
SetupIconFile=..\Icon.ico
UninstallDisplayIcon={app}\SimiOS.exe
UninstallDisplayName=SimiOS
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; An update is installed silently from the running game, which still holds locks on
; SimiOS.exe and lib\*.dll. Force the game (and its launcher) closed through the
; Restart Manager so its files can always be replaced; [Run]/WizardSilent then
; relaunches it. Without this the update would silently fail to apply on Windows.
CloseApplications=force
RestartApplications=no

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
french.DesktopIcon=Créer une icône sur le Bureau
english.DesktopIcon=Create a desktop icon
french.LaunchGame=Lancer SimiOS
english.LaunchGame=Launch SimiOS
french.DeleteSaves=Supprimer aussi vos parties sauvegardées et vos réglages ?%n%nSi vous répondez Non, ils restent dans le dossier d'installation pour une prochaine installation.
english.DeleteSaves=Also delete your saved games and settings?%n%nIf you answer No, they stay in the install folder for a future install.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
; the launcher, renamed SimiOS.exe (it starts lib\SimiOS.exe)
Source: "{#SourceDir}\SimiOS.exe"; DestDir: "{app}"; DestName: "SimiOS.exe"; Flags: ignoreversion
Source: "{#SourceDir}\lib\*"; DestDir: "{app}\lib"; Flags: ignoreversion recursesubdirs createallsubdirs

[Dirs]
; the player's data, writable, kept when updating
Name: "{app}\Data"; Flags: uninsneveruninstall

[Icons]
Name: "{autoprograms}\SimiOS"; Filename: "{app}\SimiOS.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\SimiOS"; Filename: "{app}\SimiOS.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\SimiOS.exe"; Description: "{cm:LaunchGame}"; Flags: nowait postinstall skipifsilent
; an update installed from the game (silent): the game starts again by itself
Filename: "{app}\SimiOS.exe"; Flags: nowait; Check: WizardSilent

[InstallDelete]
; an update replaces the game's files completely (old files left behind could clash), never the Data folder
Type: filesandordirs; Name: "{app}\lib"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    if DirExists(ExpandConstant('{app}\Data')) then
      if MsgBox(ExpandConstant('{cm:DeleteSaves}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(ExpandConstant('{app}\Data'), True, True, True);
    RemoveDir(ExpandConstant('{app}'));
  end;
end;
