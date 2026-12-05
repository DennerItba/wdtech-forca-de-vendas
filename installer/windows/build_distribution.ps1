<#
.SYNOPSIS
    Empacota a distribuição oficial WDTECH Força de Vendas v1.0.0-rc.1 em C:\WDTECH\ForcaVendas\Distribuicao.
.DESCRIPTION
    Gera:
    - WDTECH-ForcaVendas-Setup.exe (instalador auto-extraível nativo Windows via IExpress)
    - WDTECH-ForcaVendas-Update-1.0.0-rc.1.zip (pacote de atualização Windows sem perda de dados)
    - Copia artefatos Android (APK / AAB assinados, se presentes)
    - Copia todos os manuais, relatórios e documentação técnica
    - Gera manifesto SHA256SUMS.txt
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDir = "",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$Version = "1.0.0-rc.1"
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

$distDir = Join-Path $InstallRoot "Distribuicao"
$appDir = Join-Path $InstallRoot "App"
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

if (-not (Test-Path (Join-Path $appDir "WdtechForcaVendas.Api.exe"))) {
    throw "Aplicação Release não encontrada em $appDir. Execute scripts\windows\install_service.ps1 primeiro."
}

# 1. Atualiza wwwroot com o build mais recente do frontend (1.0.0-rc.1)
$frontDist = Join-Path $WorkspaceDir "frontend\dist"
$wwwroot = Join-Path $appDir "wwwroot"
if (Test-Path $frontDist) {
    if (Test-Path $wwwroot) { Remove-Item $wwwroot -Recurse -Force }
    Copy-Item $frontDist $wwwroot -Recurse -Force
}

# 2. Gera Pacote de Atualização Windows (ZIP via staging robocopy para suportar serviço em execução)
$updateZip = Join-Path $distDir "WDTECH-ForcaVendas-Update-$Version.zip"
if (Test-Path $updateZip) { Remove-Item $updateZip -Force }
Write-Host "[WDTECH Dist] Gerando pacote de atualização Windows..."
$appStage = Join-Path $env:TEMP "wdtech_dist_app_stage"
if (Test-Path $appStage) { Remove-Item $appStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $appStage | Out-Null
& robocopy $appDir $appStage /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
Compress-Archive -Path "$appStage\*" -DestinationPath $updateZip -Force
Remove-Item $appStage -Recurse -Force -ErrorAction SilentlyContinue

# 3. Gera Instalador Windows executável WDTECH-ForcaVendas-Setup.exe via Inno Setup 6 ou SFX nativo C# (x64 + UAC)
$setupExe = Join-Path $distDir "WDTECH-ForcaVendas-Setup.exe"
Get-ChildItem $distDir -Filter "~WDTECH-*" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
$iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if (Test-Path $iscc) {
    Write-Host "[WDTECH Dist] Compilando WDTECH-ForcaVendas-Setup.exe via Inno Setup 6..."
    & $iscc (Join-Path $WorkspaceDir "installer\windows\WDTECH-ForcaVendas.iss")
} else {
    Write-Host "[WDTECH Dist] Compilando WDTECH-ForcaVendas-Setup.exe (SFX nativo x64 com manifesto UAC)..."
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) { throw "Compilador C# do Windows não encontrado em $csc." }

    $sfxStage = Join-Path $env:TEMP "wdtech_sfx_stage"
    if (Test-Path $sfxStage) { Remove-Item $sfxStage -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $sfxStage | Out-Null

    $appZipRes = Join-Path $sfxStage "App.zip"
    $wizardRes = Join-Path $sfxStage "setup_wizard.ps1"
    Copy-Item $updateZip $appZipRes -Force
    Copy-Item (Join-Path $WorkspaceDir "installer\windows\setup_wizard.ps1") $wizardRes -Force

    $manifestPath = Join-Path $sfxStage "setup.manifest"
    $manifestXml = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity version="1.0.0.0" processorArchitecture="amd64" name="WDTECH.ForcaVendas.Setup" type="win32"/>
  <description>WDTECH Forca de Vendas - Instalador Oficial</description>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3">
    <security>
      <requestedPrivileges>
        <requestedExecutionLevel level="requireAdministrator" uiAccess="false"/>
      </requestedPrivileges>
    </security>
  </trustInfo>
</assembly>
'@
    [System.IO.File]::WriteAllText($manifestPath, $manifestXml, (New-Object System.Text.UTF8Encoding($false)))

    $csPath = Join-Path $sfxStage "SetupBootstrapper.cs"
    $csCode = @"
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle("WDTECH Forca de Vendas Setup")]
[assembly: AssemblyDescription("Instalador Oficial WDTECH Forca de Vendas - A tecnologia em suas maos.")]
[assembly: AssemblyCompany("WDTECH")]
[assembly: AssemblyProduct("WDTECH Forca de Vendas")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("$Version")]

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.Title = "WDTECH Forca de Vendas v$Version - Instalador";
        Console.WriteLine("============================================================");
        Console.WriteLine("  WDTECH Forca de Vendas v$Version");
        Console.WriteLine("  A tecnologia em suas maos.");
        Console.WriteLine("============================================================");
        Console.WriteLine();

        string tempDir = Path.Combine(Path.GetTempPath(), "WDTECH_Setup_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            Console.WriteLine("Extraindo arquivos de instalacao...");
            ExtractResource("App.zip", Path.Combine(tempDir, "App.zip"));
            ExtractResource("setup_wizard.ps1", Path.Combine(tempDir, "setup_wizard.ps1"));

            string extraArgs = "";
            foreach (string a in args)
            {
                if (string.Equals(a, "/SILENT", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/VERYSILENT", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-Unattended", StringComparison.OrdinalIgnoreCase))
                {
                    extraArgs = " -Unattended";
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(tempDir, "setup_wizard.ps1") + "\"" + extraArgs,
                WorkingDirectory = tempDir,
                UseShellExecute = false
            };

            using (var proc = Process.Start(psi))
            {
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Erro na instalacao: " + ex.Message);
            return 1;
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void ExtractResource(string name, string destPath)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (s == null) throw new InvalidOperationException("Recurso embutido nao encontrado: " + name);
            using (FileStream fs = File.Create(destPath))
            {
                s.CopyTo(fs);
            }
        }
    }
}
"@
    [System.IO.File]::WriteAllText($csPath, $csCode, (New-Object System.Text.UTF8Encoding($false)))

    $icoPath = Join-Path $WorkspaceDir "frontend\public\branding\favicon.ico"
    $cscArgs = @("/nologo", "/optimize+", "/platform:x64", "/target:exe", "/win32manifest:$manifestPath", "/resource:$appZipRes,App.zip", "/resource:$wizardRes,setup_wizard.ps1", "/out:$setupExe")
    if (Test-Path $icoPath) { $cscArgs += "/win32icon:$icoPath" }
    $cscArgs += $csPath
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $setupExe)) {
        throw "Falha ao compilar $setupExe via csc.exe (ExitCode=$LASTEXITCODE)."
    }
    Remove-Item $sfxStage -Recurse -Force -ErrorAction SilentlyContinue
}

# 4. Copia artefatos Android se gerados
$apkSigned = Join-Path $WorkspaceDir "frontend\android\app\build\outputs\apk\release\app-release.apk"
$apkDebug = Join-Path $WorkspaceDir "frontend\android\app\build\outputs\apk\debug\app-debug.apk"
if (Test-Path $apkSigned) {
    Copy-Item $apkSigned (Join-Path $distDir "WDTECH-ForcaVendas-Android.apk") -Force
} elseif (Test-Path $apkDebug) {
    Copy-Item $apkDebug (Join-Path $distDir "WDTECH-ForcaVendas-Android.apk") -Force
}

$aabSigned = Join-Path $WorkspaceDir "frontend\android\app\build\outputs\bundle\release\app-release.aab"
if (Test-Path $aabSigned) {
    Copy-Item $aabSigned (Join-Path $distDir "WDTECH-ForcaVendas-Android-$Version.aab") -Force
}

# 5. Copia manuais, relatórios e documentação técnica
$docsToCopy = @(
    "docs\distribuicao\MANUAL_INSTALACAO.md",
    "docs\distribuicao\MANUAL_USUARIO.md",
    "docs\distribuicao\MANUAL_ADMINISTRATIVO.md",
    "docs\distribuicao\RELATORIO_TESTES.md",
    "docs\distribuicao\RELATORIO_SEGURANCA.md",
    "docs\ARQUITETURA_E_HOMOLOGACAO_NEREUS.md",
    "docs\PROCEDIMENTO_HOMOLOGACAO_NEREUS.md",
    "infra\cloudflare\README_CLOUDFLARE.md"
)
foreach ($d in $docsToCopy) {
    $src = Join-Path $WorkspaceDir $d
    if (Test-Path $src) { Copy-Item $src $distDir -Force }
}

# 6. Gera Checksums SHA-256 de todos os artefatos
$shaFile = Join-Path $distDir "SHA256SUMS.txt"
Get-ChildItem $distDir -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | Sort-Object Name | ForEach-Object {
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash
    "$hash  $($_.Name)"
} | Set-Content -Path $shaFile -Encoding UTF8

Write-Host "[WDTECH Dist] Distribuição v$Version concluída em: $distDir"
Get-ChildItem $distDir -File | Format-Table Name, Length -AutoSize
