# Gera Instalador\saida\ContaPonto-Setup.exe (self-contained, não exige .NET no outro PC).
# Uso: powershell -ExecutionPolicy Bypass -File Instalador\gerar-instalador.ps1
$ErrorActionPreference = 'Stop'
$raiz    = Split-Path $PSScriptRoot -Parent
$saida   = Join-Path $PSScriptRoot 'saida'
$tmp     = Join-Path $env:TEMP 'ContaPonto-instalador'
$publish = Join-Path $tmp 'publish'
$pacote  = Join-Path $tmp 'pacote'

if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
New-Item -ItemType Directory -Force $publish, $pacote, $saida | Out-Null

Write-Host '> dotnet publish (win-x64, self-contained)'
dotnet publish (Join-Path $raiz 'ContaPonto.csproj') -c Release -r win-x64 --self-contained true -p:DebugType=None -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish falhou' }

# Não distribuir as credenciais de quem gerou o pacote: appsettings.json vai em branco.
$cfg = Get-Content (Join-Path $publish 'appsettings.json') -Raw | ConvertFrom-Json
$cfg.NatCorp.Matricula = ''
$cfg.NatCorp.Senha = ''
$cfg | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $publish 'appsettings.json') -Encoding UTF8

Write-Host '> compactando'
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($publish, (Join-Path $pacote 'ContaPonto.zip'), 'Optimal', $false)

# PowerShell 5.1 precisa de BOM para ler acentos corretamente.
$texto = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'instalar.ps1'))
[System.IO.File]::WriteAllText((Join-Path $pacote 'instalar.ps1'), $texto, (New-Object System.Text.UTF8Encoding $true))
Set-Content (Join-Path $pacote 'instalar.cmd') -Encoding ASCII -Value '@powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0instalar.ps1"'

Write-Host '> iexpress'
$exe = Join-Path $saida 'ContaPonto-Setup.exe'
if (Test-Path $exe) { Remove-Item -Force $exe }
$sed = Join-Path $tmp 'ContaPonto.sed'
@"
[Version]
Class=IEXPRESS
SEDVersion=3
[Options]
PackagePurpose=InstallApp
ShowInstallProgramWindow=1
HideExtractAnimation=0
UseLongFileName=1
InsideCompressed=0
CAB_FixedSize=0
CAB_ResvCodeSigning=0
RebootMode=N
InstallPrompt=%InstallPrompt%
DisplayLicense=%DisplayLicense%
FinishMessage=%FinishMessage%
TargetName=%TargetName%
FriendlyName=%FriendlyName%
AppLaunched=%AppLaunched%
PostInstallCmd=%PostInstallCmd%
AdminQuietInstCmd=%AdminQuietInstCmd%
UserQuietInstCmd=%UserQuietInstCmd%
SourceFiles=SourceFiles
[Strings]
InstallPrompt=Instalar o Conta Ponto neste computador?
DisplayLicense=
FinishMessage=
TargetName=$exe
FriendlyName=Conta Ponto - Instalador
AppLaunched=cmd /c instalar.cmd
PostInstallCmd=<None>
AdminQuietInstCmd=
UserQuietInstCmd=
FILE0="ContaPonto.zip"
FILE1="instalar.ps1"
FILE2="instalar.cmd"
[SourceFiles]
SourceFiles0=$pacote\
[SourceFiles0]
%FILE0%=
%FILE1%=
%FILE2%=
"@ | Set-Content $sed -Encoding ASCII

$p = Start-Process -FilePath "$env:WINDIR\System32\iexpress.exe" -ArgumentList '/N', '/Q', $sed -Wait -PassThru
if ($p.ExitCode -ne 0 -or -not (Test-Path $exe)) { throw "iexpress falhou (código $($p.ExitCode))" }

Remove-Item -Recurse -Force $tmp
Write-Host ("OK: {0} ({1:N1} MB)" -f $exe, ((Get-Item $exe).Length / 1MB))
