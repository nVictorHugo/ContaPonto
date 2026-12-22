# Conta Ponto

Calculadora de banco de horas para Windows. Baixa ou importa o espelho de ponto do
NatCorp RH em PDF, calcula o previsto x trabalhado de cada dia com tolerância e mostra
a hora de saída para zerar o dia ou o saldo.

## O que faz

- **Baixa o espelho de ponto do NatCorp.** O botão *Baixar do NatCorp* (F5) abre o
  portal no Microsoft Edge, faz login com a matrícula e a senha configuradas, baixa o PDF
  e já calcula. Se o login automático não der certo, dá para logar à mão na janela aberta.
- **Baixa o Espelho Detalhado.** O botão *Espelho detalhado* (Ctrl+E) faz o mesmo
  caminho no portal, mas escolhe o tipo de relatório "Espelho Detalhado", salva o PDF em
  `Documentos\ContaPonto` e o abre. Ele é só para consulta: não muda os dias do app.
- **Importa um PDF local.** O botão *Importar PDF local* (Ctrl+O) carrega um espelho que
  você já tenha salvo. Também dá para arrastar o PDF para a janela.
- **Calcula o saldo de cada dia:** horas previstas (pela jornada do PDF), horas
  trabalhadas (pelas batidas) e a diferença entre as duas.
- **Aplica tolerância diária.** Por padrão, uma variação de até 10 min no dia, para mais
  ou para menos, conta como zero. O valor é configurável (0 a 60 min) e a opção pode ser
  desligada.
- **Sugere a hora de saída.**
  - Passe o mouse na coluna *Previsto* para ver a hora de sair e fechar **o dia** zerado.
    A conta já inclui o almoço previsto que ainda falta e mostra a faixa da tolerância.
  - O card *Sair às* mostra a hora de sair hoje para zerar **o saldo final** do período.
- **Diz a hora de voltar do almoço.** O card *Voltar do almoço às* soma à saída para o
  almoço (2ª batida de hoje) o intervalo da jornada do dia. Exemplo: saída às 12:10 com
  1h24 de almoço dá volta às **13:34**.
- **Permite corrigir batidas.** Se o sistema web estiver desatualizado, selecione o dia e
  pressione F2 (ou clique duas vezes na coluna *Batidas*) e digite os horários (ex.:
  `08:00 12:00 13:00 17:00`). Deixe em branco para voltar ao que veio do PDF. Dias
  ajustados à mão ficam marcados.
- **Tem uma calculadora de horas.** O botão de calculadora na barra (ou Ctrl+K) abre uma
  janela para somar e subtrair durações no formato HH:mm (ex.: `08:48 + 01:12 - 00:30`
  = `09:30`). O resultado sai na hora, pode passar de 24h ou ficar negativo, e a janela
  fica aberta ao lado da tabela enquanto você confere os dias.
- **Guarda o histórico** num SQLite local, para que os ajustes e os dias já importados
  sobrevivam entre sessões e entre novas importações.
- **Tem modo escuro.** Por padrão o app segue o modo de cor dos apps do Windows. O botão
  de sol/lua na barra (ou Ctrl+Shift+L) alterna entre claro e escuro, e em
  *Configurações → Aparência* dá para escolher *Igual ao Windows*, *Claro* ou *Escuro*.

### Atalhos do teclado

| Atalho | Ação |
|---|---|
| F5 ou Ctrl+D | Baixar do NatCorp |
| Ctrl+E | Baixar e abrir o Espelho Detalhado (só consulta) |
| Ctrl+O | Importar PDF local |
| Ctrl+H | Ir para hoje |
| F2 | Corrigir as batidas do dia selecionado (Enter salva, Esc cancela) |
| Ctrl+T | Ligar/desligar a tolerância |
| Ctrl+Shift+F | Ligar/desligar a folga no fim de semana |
| Ctrl+K | Calculadora de horas (somar e subtrair durações) |
| Ctrl+Shift+L | Alternar entre o modo escuro e o claro |
| Ctrl+, | Configurações |
| Ctrl+Shift+Delete | Apagar dados importados |
| Ctrl+I | Sobre: versão, procurar atualizações, pastas e dados do sistema |
| F1 | Mostrar os atalhos |

### Importação e dias já salvos

Em **Configurações → Importação**, a opção *Baixar do NatCorp atualiza os dias já
importados* vem ligada. Com ela, cada download do NatCorp troca as batidas e os feriados
dos dias já salvos pelos mais recentes. Assim, um dia importado pela manhã (ainda sem
todas as batidas) é completado no download seguinte. A jornada registrada de cada dia e as
correções manuais são mantidas. Desligada, só entram os dias que ainda não existem.

O *Importar PDF local* nunca sobrescreve, porque o arquivo pode ser um espelho antigo.

## Regras de cálculo

| Situação | Como conta |
|---|---|
| Dia útil com batidas pares | saldo = trabalhado − previsto. Se \|saldo\| ≤ tolerância, vira 0 |
| Dia útil sem batidas | falta: o saldo é −previsto |
| Número ímpar de batidas | *Batidas incompletas*: fica fora do saldo (verifique com o RH) |
| Dia da emissão do espelho | *Em andamento* enquanto faltarem batidas da jornada (inclusive no almoço): ainda não entra no saldo |
| Feriado (marcado no PDF) | folga: previsto 0. Se trabalhou, tudo conta como extra |
| Sábado e domingo | folga, se a opção *Fim de semana é folga* estiver ligada |
| Antes da admissão / depois da emissão | ignorado |

- **Previsto** é a soma dos períodos da jornada do PDF. Exemplo: `08:00 12:00 13:24 17:48`
  dá 4h + 4h24 = **8h24**, com 1h24 de almoço.
- **Jornada fora de ordem.** O NatCorp às vezes imprime a jornada embaralhada (ex.:
  `17:48 12:00 13:24 08:00`). O app reordena os horários antes de somar. Jornadas que
  passam da meia-noite (ex.: `22:00 02:00 03:00 06:00`) são mantidas como vieram.
- **Saldo final** = saldo de BH anterior (lido do rodapé do PDF) + saldo do período.

### Mudança de jornada

O espelho padrão do NatCorp imprime a jornada **atual** em todos os dias, inclusive nos
anteriores à mudança. Por isso o *Baixar do NatCorp* também baixa, na mesma sessão, o
**Espelho Detalhado**, que traz o código da escala de cada dia (ex.: `3051` até 15/12 e
`3067` a partir de 16/12). Os dias de uma escala anterior recebem os horários dela, lidos da
caixa *Escala* do cabeçalho, e a jornada certa substitui a que estava salva. Isso acontece
mesmo com a opção de atualizar dias desligada. Se o detalhado não sair, a importação segue
normalmente e mantém a jornada já salva.

O *Importar PDF local* não tem o detalhado: cada dia fica com a jornada da **primeira**
importação, e a importação nunca a troca depois. Para corrigir, use *Baixar do NatCorp*.

## Instalação

Baixe o `ContaPonto.App-win-Setup.exe` da [última release](../../releases/latest) e
execute. Não precisa de administrador nem de .NET instalado. O instalador:

- instala o app em `%LOCALAPPDATA%\ContaPonto.App`;
- cria atalhos no Menu Iniciar e na Área de Trabalho;
- registra o app em *Aplicativos instalados*, de onde dá para desinstalar.

Na primeira execução, abra **Configurações** e informe o endereço do portal NatCorp, o
código da empresa, a matrícula e a senha. Nenhum desses dados fica no código ou no
repositório.

> **Quem usava o instalador antigo** (pasta `%LOCALAPPDATA%\Programs\ContaPonto`): basta
> rodar o Setup novo uma vez. Ele remove a instalação antiga e mantém banco e
> configurações. Daí em diante as atualizações são automáticas.

### Atualizações

Ao abrir, o app procura uma versão nova nas releases do GitHub. Se houver, mostra uma
mensagem com as novidades e pergunta se quer atualizar. Ao aceitar, ele baixa a
atualização, fecha e abre de novo já na versão nova.

A atualização troca só os arquivos do programa. Banco, `appsettings.json` e sessão ficam
em `%LOCALAPPDATA%\ContaPonto`, fora da pasta do app, e não são tocados (nem ao
desinstalar).

### Publicar uma versão nova

1. Aumente a `<Version>` em `ContaPonto/ContaPonto.csproj` (ex.: `1.1.0` → `1.2.0`).
2. Faça o commit e o push para o `main`. A mensagem do commit vira o texto de novidades
   que aparece para os usuários.

O workflow [`.github/workflows/release.yml`](.github/workflows/release.yml) compila,
empacota com o [Velopack](https://velopack.io) e publica a release `v<versão>`. Push sem
mudança de versão não gera release.

Para gerar o pacote localmente (para testar), com o `vpk` na mesma versão do pacote
Velopack do projeto:

```powershell
dotnet tool install -g vpk --version 1.2.161
```

```powershell
powershell -ExecutionPolicy Bypass -File ContaPonto\Instalador\gerar-instalador.ps1
```

O resultado fica em `ContaPonto\Instalador\saida\`.

## Desenvolvimento

Requisitos:

- Windows;
- [.NET 10 SDK](https://dotnet.microsoft.com/download);
- Microsoft Edge (usado pelo Playwright para acessar o NatCorp).

```powershell
dotnet run --project ContaPonto
```

Dependências: [PdfPig](https://github.com/UglyToad/PdfPig) (leitura do PDF),
[Microsoft.Playwright](https://playwright.dev/dotnet/) (automação do portal),
Microsoft.Data.Sqlite (banco local), [Velopack](https://velopack.io) (instalador e
atualização automática) e [MaterialDesignInXamlToolkit](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit)
(visual Material Design 3).

### Estrutura

O código fica em `ContaPonto/`:

| Arquivo | Responsabilidade |
|---|---|
| `MainWindow.xaml(.cs)` | tela principal, importação, edição de batidas, cards de resumo |
| `JanelaConfiguracao.xaml(.cs)` | tela de credenciais do NatCorp, importação e aparência |
| `Espelhopontoparser.cs` | lê o PDF pelas coordenadas das palavras e remonta as linhas da tabela |
| `Escalaparser.cs` | lê a escala de cada dia no Espelho Detalhado e acerta a jornada dos dias de escala anterior |
| `Calculadorahoras.cs` | saldo por dia, tolerância, sugestão de hora de saída |
| `Horas.cs` | utilitários de minutos, formatação e ordenação da jornada |
| `Diaponto.cs` / `Espelhoponto.cs` | modelos de um dia e do espelho |
| `Bancodados.cs` | persistência em SQLite (dias, ajustes manuais, cabeçalho) |
| `Navegadorplaywright.cs` | wrapper do Playwright: navegação, download, sessão salva |
| `Configuracao.cs` | leitura e gravação das credenciais |
| `Comandos.cs` | ações do app e seus atalhos de teclado |
| `Tema.cs` / `Temas/Cores*.xaml` | modo claro/escuro: tema do Material Design, cores do app e barra de título |
| `Program.cs` | ponto de entrada: inicializa o Velopack antes do WPF |
| `Atualizador.cs` | procura versão nova, pergunta e aplica a atualização |
| `JanelaSobre.xaml(.cs)` / `InfoSistema.cs` | janela "Sobre": versão, instalação, pastas e ambiente |
| `JanelaCalculadora.xaml(.cs)` | calculadora de horas: soma e subtrai durações (a conta fica em `Horas.cs`) |
| `Instalador/gerar-instalador.ps1` | compila e empacota com o Velopack (usado pelo CI) |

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
