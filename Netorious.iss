; Inno Setup 6 installer script for Netorious
; Build locally or in CI with: iscc /DAppVersion=0.2.0 /DOutputName=Netorious-v0.2.0-win-setup Netorious.iss

#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif

#ifndef OutputName
  #define OutputName "Netorious-v0.2.0-win-setup"
#endif

[Setup]
AppId={{8D6E7B92-3F81-4B66-9211-4F8C0F4D7A01}
AppName=Netorious
AppVersion={#AppVersion}
AppVerName=Netorious {#AppVersion}
AppPublisher=DoctorLestrange
AppPublisherURL=https://github.com/DoctorLestrange/Netorious
AppSupportURL=https://github.com/DoctorLestrange/Netorious/issues
DefaultDirName={autopf}\Netorious
DefaultGroupName=Netorious
AllowNoIcons=yes
LicenseFile=LICENSE
OutputDir=dist
OutputBaseFilename={#OutputName}
SetupIconFile=Netorious Windows Icon.ico
UninstallDisplayIcon={app}\Netorious.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\Netorious_SingleInstance_Mutex
CloseApplications=yes
CloseApplicationsFilter=Netorious.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany=DoctorLestrange
VersionInfoProductName=Netorious

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "Netorious.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Netorious Windows Icon.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Netorious"; Filename: "{app}\Netorious.exe"; IconFilename: "{app}\Netorious Windows Icon.ico"
Name: "{group}\{cm:UninstallProgram,Netorious}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Netorious"; Filename: "{app}\Netorious.exe"; IconFilename: "{app}\Netorious Windows Icon.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\Netorious.exe"; Description: "{cm:LaunchProgram,Netorious}"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""Netorious Autostart"" /F"; Flags: runhidden; RunOnceId: "RemoveAutostart"
