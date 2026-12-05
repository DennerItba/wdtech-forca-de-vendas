; WDTECH Força de Vendas — Instalador Profissional Inno Setup 6
; Versão: 1.0.0-rc.1 | Marca: WDTECH — A tecnologia em suas mãos.

#define MyAppName "WDTECH Força de Vendas"
#define MyAppVersion "1.0.0-rc.1"
#define MyAppPublisher "WDTECH"
#define MyAppURL "http://localhost:5080/"

[Setup]
AppId={{B4F9E3C2-8D1A-4E6B-9A2C-7F1E2D3C4B5A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
DefaultDirName=C:\WDTECH\ForcaVendas
DisableDirPage=no
DefaultGroupName={#MyAppName}
OutputDir=C:\WDTECH\ForcaVendas\Distribuicao
OutputBaseFilename=WDTECH-ForcaVendas-Setup
SetupIconFile=..\..\frontend\public\branding\favicon.ico
Compression=lzma2/ultra64
SolidCompression=yes
PrivilegesRequired=admin
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "C:\WDTECH\ForcaVendas\App\*"; DestDir: "{app}\App"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\scripts\windows\install_service.ps1"; DestDir: "{app}\Scripts\windows"; Flags: ignoreversion
Source: "..\..\scripts\windows\update_service.ps1"; DestDir: "{app}\Scripts\windows"; Flags: ignoreversion
Source: "..\..\scripts\windows\uninstall_service.ps1"; DestDir: "{app}\Scripts\windows"; Flags: ignoreversion
Source: "..\..\scripts\backup\backup_wdtech.ps1"; DestDir: "{app}\Scripts\backup"; Flags: ignoreversion
Source: "..\..\scripts\backup\test_restore_wdtech.ps1"; DestDir: "{app}\Scripts\backup"; Flags: ignoreversion
Source: "..\..\scripts\backup\register_daily_backup_task.ps1"; DestDir: "{app}\Scripts\backup"; Flags: ignoreversion
Source: "setup_wizard.ps1"; DestDir: "{app}\Scripts"; Flags: ignoreversion

[Icons]
Name: "{group}\Abrir WDTECH Força de Vendas"; Filename: "{#MyAppURL}"
Name: "{group}\Configurar Conexão ANSG e Serviço"; Filename: "powershell.exe"; Parameters: "-ExecutionPolicy Bypass -File ""{app}\Scripts\setup_wizard.ps1"""
Name: "{group}\Executar Backup Criptografado"; Filename: "powershell.exe"; Parameters: "-ExecutionPolicy Bypass -File ""{app}\Scripts\backup\backup_wdtech.ps1"""
Name: "{group}\Desinstalar WDTECH Força de Vendas"; Filename: "{uninstallexe}"

[Run]
Filename: "powershell.exe"; Parameters: "-ExecutionPolicy Bypass -File ""{app}\Scripts\setup_wizard.ps1"" -InstallRoot ""{app}"" -Unattended"; StatusMsg: "Configurando serviço Windows WDTECHForcaVendas (ERP_WRITE_ENABLED=false)..."; Flags: runhidden waituntilterminated

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-ExecutionPolicy Bypass -File ""{app}\Scripts\windows\uninstall_service.ps1"" -InstallRoot ""{app}"""; RunOnceId: "RemoveWdtechService"; Flags: runhidden waituntilterminated
