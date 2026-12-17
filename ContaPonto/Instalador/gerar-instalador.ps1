# Gera o pacote do Velopack (Setup.exe + arquivos de atualização) a partir da <Version>
# do ContaPonto.csproj. Usado pelo GitHub Actions (.github/workflows/release.yml) e
# também pode rodar local para testar.
#
# Uso local:  powershell -ExecutionPolicy Bypass -File Instalador\gerar-instalador.ps1
# Requer o vpk na MESMA versão do pacote Velopack do csproj:
#             dotnet tool install -g vpk --version 1.2.161
param(
    [string]$Saida = (Join-Path $PSScriptRoot 'saida'),
    [string]$Notas = ''
)
$ErrorActionPreference = 'Stop'

$raiz   = Split-Path $PSScriptRoot -Parent
$csproj = Join-Path $raiz 'ContaPonto.csproj'

[xml]$projeto = Get-Content $csproj
$versao = @($projeto.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $versao) { throw 'Não encontrei <Version> no ContaPonto.csproj.' }

$publish = Join-Path ([IO.Path]::GetTempPath()) 'ContaPonto-publish'
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Write-Host "> dotnet publish $versao (win-x64, self-contained)"
dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish falhou.' }

# O appsettings.json distribuído vai SEMPRE em branco. As credenciais de cada usuário
# ficam em %LocalAppData%\ContaPonto\appsettings.json, fora da pasta do app: instalar
# ou atualizar nunca mexe nelas.
$vazio = [ordered]@{ NatCorp = [ordered]@{ Url = ''; Empresa = ''; Matricula = ''; Senha = '' } }
$vazio | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $publish 'appsettings.json') -Encoding UTF8

# packId diferente de "ContaPonto": o Velopack instala em %LocalAppData%\<packId> e apaga
# essa pasta ao desinstalar. Os dados do usuário ficam em %LocalAppData%\ContaPonto.
$argumentos = @(
    'pack',
    '--packId', 'ContaPonto.App',
    '--packVersion', $versao,
    '--packDir', $publish,
    '--mainExe', 'ContaPonto.exe',
    '--packTitle', 'Conta Ponto',
    '--packAuthors', 'Conta Ponto',
    '--icon', (Join-Path $raiz 'Assets\ContaPonto.ico'),
    '--outputDir', $Saida
)
if ($Notas) { $argumentos += @('--releaseNotes', $Notas) }

Write-Host "> vpk pack $versao"
vpk @argumentos
if ($LASTEXITCODE -ne 0) { throw 'vpk pack falhou.' }

Remove-Item -Recurse -Force $publish
Write-Host "OK: versão $versao em $Saida"
