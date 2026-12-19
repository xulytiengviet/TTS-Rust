#define AppVersion "0.2.0"
[Setup]
AppId={{BE75C085-62FF-4C05-90A2-A8FDDEE78035}
AppName=TTS-Rust Studio
AppVersion={#AppVersion}
AppPublisher=TTS-Rust
AppPublisherURL=https://github.com/xulytiengviet/TTS-Rust
DefaultDirName={localappdata}\Programs\TTS-Rust
DefaultGroupName=TTS-Rust Studio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\..\dist
OutputBaseFilename=TTS-Rust-Studio-Setup-x64
SetupIconFile=..\..\dist\studio.ico
UninstallDisplayIcon={app}\TTS-Rust.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
AppMutex=Local\TTSRustStudioBrowser02
CloseApplications=yes
RestartApplications=no
LicenseFile=..\..\LICENSE
[Files]
Source: "..\..\dist\stage\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{userdesktop}\TTS-Rust Studio"; Filename: "{app}\TTS-Rust.exe"; WorkingDir: "{app}"
Name: "{userprograms}\TTS-Rust Studio"; Filename: "{app}\TTS-Rust.exe"; WorkingDir: "{app}"
[Run]
Filename: "{app}\TTS-Rust.exe"; Description: "Open TTS-Rust Studio"; Flags: nowait postinstall skipifsilent
