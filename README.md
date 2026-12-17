# Conta Ponto

Calculadora de banco de horas para Windows. Baixa ou importa o espelho de ponto do
NatCorp RH em PDF, calcula o previsto x trabalhado de cada dia com tolerância e mostra
a hora de saída para zerar o dia ou o saldo.

## O que faz

- **Importa o espelho de ponto do NatCorp.** O botão *Importar PDF do NatCorp* abre o
  portal no Microsoft Edge, faz login com a matrícula e a senha configuradas, baixa o PDF
  e já calcula. Se o login automático não der certo, dá para logar à mão na janela aberta.
  O botão *Abrir PDF...* carrega um espelho que você já tenha salvo.
- **Calcula o saldo de cada dia:** horas previstas (pela jornada do PDF), horas
  trabalhadas (pelas batidas) e a diferença entre as duas.
- **Aplica tolerância diária.** Por padrão, uma variação de até 10 min no dia, para mais
  ou para menos, conta como zero. O valor é configurável (0 a 60 min) e a opção pode ser
  desligada.
- **Sugere a hora de saída.**
  - Passe o mouse na coluna *Previsto* para ver a hora de sair e fechar **o dia** zerado.
    A conta já inclui o almoço previsto que ainda falta e mostra a faixa da tolerância.
  - O card *Sair às* mostra a hora de sair hoje para zerar **o saldo final** do período.
- **Permite corrigir batidas.** Se o sistema web estiver desatualizado, clique duas vezes
  na coluna *Batidas* e digite os horários (ex.: `08:00 12:00 13:00 17:00`). Deixe em
  branco para voltar ao que veio do PDF. Dias ajustados à mão ficam marcados.
- **Guarda o histórico** num SQLite local, para que os ajustes e os dias já importados
  sobrevivam entre sessões e entre novas importações.

## Regras de cálculo

| Situação | Como conta |
|---|---|
| Dia útil com batidas pares | saldo = trabalhado − previsto. Se \|saldo\| ≤ tolerância, vira 0 |
| Dia útil sem batidas | falta: o saldo é −previsto |
| Número ímpar de batidas | *Batidas incompletas*: fica fora do saldo (verifique com o RH) |
| Dia da emissão do espelho | *Em andamento*: ainda não entra no saldo |
| Feriado (marcado no PDF) | folga: previsto 0. Se trabalhou, tudo conta como extra |
| Sábado e domingo | folga, se a opção *Sábados e domingos são folga* estiver marcada |
| Antes da admissão / depois da emissão | ignorado |

- **Previsto** é a soma dos períodos da jornada do PDF. Exemplo: `08:00 12:00 13:24 17:48`
  dá 4h + 4h24 = **8h24**, com 1h24 de almoço.
- **Jornada fora de ordem.** O NatCorp às vezes imprime a jornada embaralhada (ex.:
  `17:48 12:00 13:24 08:00`). O app reordena os horários antes de somar. Jornadas que
  passam da meia-noite (ex.: `22:00 02:00 03:00 06:00`) são mantidas como vieram.
- **Saldo final** = saldo de BH anterior (lido do rodapé do PDF) + saldo do período.

### Mudança de jornada

O NatCorp imprime a jornada **atual** em todos os dias do PDF, inclusive nos anteriores à
mudança. O app guarda cada dia com a jornada da **primeira** importação e nunca sobrescreve
dias que já estão no banco. Por isso, depois de *Limpar banco*, importe primeiro um PDF
emitido antes da mudança e só depois o mais recente.

## Instalação

O instalador não exige administrador nem .NET instalado (é self-contained):

```powershell
powershell -ExecutionPolicy Bypass -File ContaPonto\Instalador\gerar-instalador.ps1
```

Isso gera `ContaPonto\Instalador\saida\ContaPonto-Setup.exe`. Ao rodar o instalador, ele:

- instala o app em `%LOCALAPPDATA%\Programs\ContaPonto`;
- cria atalhos no Menu Iniciar e na Área de Trabalho;
- registra o app em *Aplicativos instalados*, de onde dá para desinstalar.

Rodar de novo atualiza a instalação. O pacote é gerado com matrícula e senha em branco.

Na primeira execução, abra **Configurações** e informe o endereço do portal NatCorp, o
código da empresa, a matrícula e a senha. Nenhum desses dados fica no código ou no
repositório.

## Desenvolvimento

Requisitos:

- Windows;
- [.NET 10 SDK](https://dotnet.microsoft.com/download);
- Microsoft Edge (usado pelo Playwright para acessar o NatCorp).

```powershell
dotnet run --project ContaPonto
```

Dependências: [PdfPig](https://github.com/UglyToad/PdfPig) (leitura do PDF),
[Microsoft.Playwright](https://playwright.dev/dotnet/) (automação do portal) e
Microsoft.Data.Sqlite (banco local).

### Estrutura

O código fica em `ContaPonto/`:

| Arquivo | Responsabilidade |
|---|---|
| `MainWindow.xaml(.cs)` | tela principal, importação, edição de batidas, cards de resumo |
| `JanelaConfiguracao.xaml(.cs)` | tela de credenciais do NatCorp |
| `Espelhopontoparser.cs` | lê o PDF pelas coordenadas das palavras e remonta as linhas da tabela |
| `Calculadorahoras.cs` | saldo por dia, tolerância, sugestão de hora de saída |
| `Horas.cs` | utilitários de minutos, formatação e ordenação da jornada |
| `Diaponto.cs` / `Espelhoponto.cs` | modelos de um dia e do espelho |
| `Bancodados.cs` | persistência em SQLite (dias, ajustes manuais, cabeçalho) |
| `Navegadorplaywright.cs` | wrapper do Playwright: navegação, download, sessão salva |
| `Configuracao.cs` | leitura e gravação das credenciais |
| `Instalador/` | scripts que geram o instalador (IExpress) |

`ExemploMemoria/` é uma cópia didática do projeto organizada em pastas, com `CLAUDE.md`
e documentação. Ela não é compilada junto (fica excluída no `.csproj`).

## Onde ficam os dados

| O quê | Caminho |
|---|---|
| Banco (dias e ajustes) | `%LOCALAPPDATA%\ContaPonto\contaponto.db` |
| Configuração (credenciais) | `%LOCALAPPDATA%\ContaPonto\appsettings.json` |
| Sessão do navegador (criptografada com DPAPI) | `%LOCALAPPDATA%\ContaPonto\sessao.bin` |
| PDFs baixados e log da importação | `Documentos\ContaPonto\` |

> **Credenciais:** a configuração do usuário fica fora do repositório. O
> `ContaPonto/appsettings.json` serve apenas de semente e deve ficar com todos os campos
> em branco. Não faça commit dele com URL, empresa, matrícula ou senha preenchidos.
