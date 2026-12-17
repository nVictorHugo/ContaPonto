# Instala o ContaPonto para o usuário atual (sem precisar de administrador).
# Executado pelo ContaPonto-Setup.exe, que extrai este script e o ContaPonto.zip numa pasta temporária.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.IO.Compression.FileSystem

$nome    = 'ContaPonto'
$destino = Join-Path $env:LOCALAPPDATA "Programs\$nome"
$zip     = Join-Path $PSScriptRoot "$nome.zip"
$exe     = Join-Path $destino "$nome.exe"

try {
    # Fecha o app se estiver aberto (atualização).
    Get-Process -Name $nome -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 500

    if (Test-Path $destino) { Remove-Item -Recurse -Force $destino }
    New-Item -ItemType Directory -Force $destino | Out-Null
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $destino)

    # Atalhos no Menu Iniciar e na Área de Trabalho.
    $shell = New-Object -ComObject WScript.Shell
    $atalhos = @(
        (Join-Path ([Environment]::GetFolderPath('Programs')) "Conta Ponto.lnk"),
        (Join-Path ([Environment]::GetFolderPath('Desktop'))  "Conta Ponto.lnk")
    )
    foreach ($lnk in $atalhos) {
        $s = $shell.CreateShortcut($lnk)
        $s.TargetPath = $exe
        $s.WorkingDirectory = $destino
        $s.IconLocation = "$exe,0"
        $s.Description = 'Conta Ponto'
        $s.Save()
    }

    # Desinstalador.
    $desinstalar = Join-Path $destino 'desinstalar.ps1'
    @"
`$ErrorActionPreference = 'SilentlyContinue'
Get-Process -Name '$nome' | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item '$($atalhos[0])','$($atalhos[1])' -Force
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$nome' -Recurse -Force
Set-Location `$env:TEMP
Remove-Item '$destino' -Recurse -Force
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.MessageBox]::Show('Conta Ponto foi removido. Seus dados em %LOCALAPPDATA%\$nome foram mantidos.', 'Conta Ponto') | Out-Null
"@ | Set-Content -Path $desinstalar -Encoding UTF8

    # Registro em "Aplicativos instalados" do Windows.
    $chave = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$nome"
    New-Item -Path $chave -Force | Out-Null
    $versao = (Get-Item $exe).VersionInfo.ProductVersion
    $tamanhoKb = [int]((Get-ChildItem $destino -Recurse | Measure-Object Length -Sum).Sum / 1KB)
    $valores = @{
        DisplayName     = 'Conta Ponto'
        DisplayIcon     = "$exe,0"
        DisplayVersion  = "$versao"
        Publisher       = 'Conta Ponto'
        InstallLocation = $destino
        UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$desinstalar`""
    }
    foreach ($k in $valores.Keys) { New-ItemProperty -Path $chave -Name $k -Value $valores[$k] -PropertyType String -Force | Out-Null }
    New-ItemProperty -Path $chave -Name EstimatedSize -Value $tamanhoKb -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $chave -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $chave -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null

    $r = [System.Windows.Forms.MessageBox]::Show(
        "Conta Ponto instalado com sucesso.`n`nNa primeira vez, abra Configurações no app e informe matrícula e senha do NatCorp.`n`nAbrir agora?",
        'Conta Ponto', 'YesNo', 'Information')
    if ($r -eq 'Yes') { Start-Process -FilePath $exe -WorkingDirectory $destino }
}
catch {
    [System.Windows.Forms.MessageBox]::Show("Falha na instalação:`n`n$($_.Exception.Message)", 'Conta Ponto', 'OK', 'Error') | Out-Null
    exit 1
}
