# Como funciona a memória em camadas (guia para você, não para o Claude)

Este arquivo **não** é carregado automaticamente: o nome não é `CLAUDE.md`.

## As 3 camadas

| Camada | Arquivo(s) | Quando entra no contexto |
|---|---|---|
| 1. Raiz | `CLAUDE.md` | Sempre, no início da sessão |
| 2. Por pasta | `UI/`, `Core/`, `Integracao/`, `Dados/` → `CLAUDE.md` | Só quando o Claude lê ou edita um arquivo daquela pasta |
| 3. Sob demanda | `docs/*.md` | Só quando o Claude decide abrir, porque a raiz ou a pasta apontam para eles |

A camada 3 funciona porque os caminhos aparecem **sem `@`**. Com `@docs/...` o
arquivo seria importado junto com a raiz e carregado sempre.

## Como testar na prática

1. Abra uma **sessão nova** com a pasta `ExemploMemoria` como diretório de trabalho.
   (Se a sessão for aberta na pasta de cima, o `CLAUDE.md` daqui vira "camada 2" e só
   carrega quando um arquivo daqui for tocado.)
2. Peça coisas diferentes e observe o que é lido:
   - "Muda o texto do botão de abrir PDF" → raiz + `UI/CLAUDE.md`.
   - "A tolerância deveria valer por batida" → raiz + `Core/CLAUDE.md` + `docs/regras-calculo.md`.
   - "O login do NatCorp parou de funcionar" → raiz + `docs/integracao-natcorp.md`
     + `UI/CLAUDE.md` (o roteiro de cliques está na MainWindow).
   - "Quero guardar a observação no banco" → raiz + `Dados/CLAUDE.md` + `docs/banco-dados.md`.
3. Use `/context` ou `/memory` para ver quais arquivos de memória estão carregados.

## Regras para manter isso útil

- Raiz: mapa + fluxo + comandos + ponteiros. Se passar de ~80 linhas, mova detalhes para `docs/`.
- Pasta: só o que alguém erraria ao mexer **naquela pasta** (armadilhas, convenções locais).
- docs: regras de negócio e passo a passo longos.
- Não copie código para a memória; aponte o arquivo e o método.
- Mudou o comportamento? Atualize a memória no mesmo commit; memória errada custa mais que nenhuma.

## Tamanho aproximado de cada arquivo

| Arquivo | Linhas |
|---|---|
| `CLAUDE.md` (raiz) | ~40 |
| `*/CLAUDE.md` (cada pasta) | 10–15 |
| `docs/regras-calculo.md` | ~55 |
| `docs/integracao-natcorp.md` | ~50 |
| `docs/banco-dados.md` | ~40 |

Tudo num arquivo só daria ~250 linhas carregadas sempre. Com as camadas, uma tarefa
típica carrega de 50 a 120 linhas.

## Diferenças em relação ao projeto original

- Arquivos separados em `UI/`, `Core/`, `Integracao/` e `Dados/`. Namespaces e
  código são os mesmos; só o `StartupUri` do `App.xaml` mudou.
- `appsettings.json` desta cópia está **sem matrícula e senha**.
- O `ContaPonto.csproj` original ganhou um `DefaultItemExcludes` para não compilar
  esta pasta junto (senão as classes ficariam duplicadas).
