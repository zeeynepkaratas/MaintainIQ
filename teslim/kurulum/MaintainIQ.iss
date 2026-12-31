; MaintainIQ kurulum betiği (Inno Setup 6.3 veya üzeri).
; Doğrudan derlemeyin: setup-olustur.ps1 önce DevExpress lisansını denetler, sonra bu betiği çağırır.
; /DDeneme: kısayol ve kaldırma kaydı oluşturmayan, yalnızca bu bilgisayarda sınama amaçlı derleme.
#ifndef Yayin
  #error Yayin klasoru verilmedi. setup-olustur.ps1 kullanin.
#endif
#define Surum "1.0.0"

[Setup]
AppId={{7C1E0B52-2F0C-4B2E-9B7B-5C0D7A5E3A11}
AppName=MaintainIQ
AppVersion={#Surum}
AppPublisher=MaintainIQ öğrenci projesi
DefaultDirName={autopf}\MaintainIQ
DefaultGroupName=MaintainIQ
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=MaintainIQ-Setup-{#Surum}
WizardStyle=modern
InfoBeforeFile=on-kosullar.txt
#ifdef Deneme
Compression=zip/1
Uninstallable=no
CreateUninstallRegKey=no
#else
Compression=lzma2
SolidCompression=yes
#endif

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

#ifndef Deneme
[Tasks]
Name: "masaustu"; Description: "Masaüstü kısayolu oluştur"; Flags: unchecked
#endif

[Files]
Source: "{#Yayin}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs ignoreversion
Source: "..\..\db\*"; DestDir: "{app}\db"; Flags: recursesubdirs ignoreversion

#ifndef Deneme
[Icons]
Name: "{group}\MaintainIQ"; Filename: "{app}\MaintainIQ.UI.exe"
Name: "{group}\Veritabanı klasörü"; Filename: "{app}\db"
Name: "{autodesktop}\MaintainIQ"; Filename: "{app}\MaintainIQ.UI.exe"; Tasks: masaustu

[Run]
Filename: "{app}\MaintainIQ.UI.exe"; Description: "MaintainIQ uygulamasını başlat"; Flags: nowait postinstall skipifsilent unchecked
#endif
