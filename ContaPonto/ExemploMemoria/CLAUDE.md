# ContaPonto

App desktop WPF (.NET 10, `net10.0-windows`) que importa o espelho de ponto (PDF)
do NatCorp RH, calcula o saldo de horas e permite corrigir batidas manualmente.

## Fluxo principal
NatCorp (Playwright) ou PDF arrastado → `EspelhoPontoParser` → `BancoDados.SalvarNovos`
→ `BancoDados.CarregarTudo` → `CalculadoraHoras.Calcular` → grade na `MainWindow`

## Camadas (cada pasta tem seu próprio CLAUDE.md)
- `UI/` – janelas WPF. Orquestra o fluxo; o roteiro de cliques no NatCorp mora aqui.
- `Core/` – modelos (`DiaPonto`, `EspelhoPonto`) e cálculo (`CalculadoraHoras`, `Horas`).
- `Integracao/` – Playwright, parser do PDF (PdfPig) e configuração/credenciais.
- `Dados/` – SQLite local (`Microsoft.Data.Sqlite`, SQL puro, sem ORM).

## Namespaces
`ContaPonto` (UI), `ContaPonto.Models` (modelos), `ContaPonto.Services` (todo o resto).
As pastas são só organização: mover arquivo de pasta não muda namespace.

## Comandos
- Build: `dotnet build`
- Rodar: `dotnet run`
- Não há projeto de testes.

## Convenções
- Código, nomes e mensagens em português.
- Horas sempre em minutos inteiros (`int`); horários em `TimeOnly`, datas em `DateOnly`.
- Erros para o usuário via `MessageBox`, nunca exceção sem tratamento na UI.

## Dados locais do usuário (fora do repositório)
- `%LocalAppData%\ContaPonto\` – `contaponto.db`, `sessao.bin`, `appsettings.json`
- `%UserProfile%\Documents\ContaPonto\` – PDFs baixados

## Documentação detalhada (ler só quando a tarefa pedir)
- Regras de saldo, tolerância, faltas, feriados, sugestão de saída: `docs/regras-calculo.md`
- Login, seletores e passo a passo no NatCorp; leitura do PDF: `docs/integracao-natcorp.md`
- Schema, regra de importação e ajustes manuais: `docs/banco-dados.md`
