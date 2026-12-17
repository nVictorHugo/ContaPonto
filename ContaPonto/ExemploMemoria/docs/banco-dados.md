# Banco de dados (SQLite)

Arquivo: `%LocalAppData%\ContaPonto\contaponto.db`. Código: `Dados/Bancodados.cs`.

## Schema
```sql
dias (
  data             TEXT PRIMARY KEY,  -- yyyy-MM-dd
  dia_semana       TEXT NOT NULL,
  feriado          INTEGER NOT NULL,  -- 0/1
  jornada_prevista TEXT NOT NULL,     -- 'HH:mm,HH:mm,...'
  batidas_pdf      TEXT NOT NULL,     -- como veio do PDF
  batidas_manual   TEXT               -- NULL = sem ajuste
)
meta (chave TEXT PRIMARY KEY, valor TEXT)
-- chaves: nome, periodo, emissao, admissao (yyyy-MM-dd), saldo_bh_anterior (minutos)
```

## Regra de importação
- `SalvarNovos`: `INSERT OR IGNORE` por data, numa transação. Dias já salvos
  **não mudam**, nem as batidas do PDF – mesmo que o PDF novo traga correções.
- A tabela `meta` é sobrescrita a cada importação (upsert).
- A UI mostra quantos dias novos entraram no tooltip do nome do arquivo.

## Ajuste manual
- O usuário edita a coluna de batidas na grade → `SalvarAjusteManual(data, lista)`.
- Campo vazio ou igual ao PDF → grava NULL (desfaz o ajuste).
- Ao carregar, `batidas_manual` não nulo vira `DiaPonto.DefinirBatidasManual`.

## Limpar
- `Limpar()` apaga `dias` e `meta` inteiros. A UI pede confirmação antes.

## Consequência prática
Se o RH corrigir uma batida no sistema depois que o dia já foi importado, o app
**não** pega a correção: é preciso ajustar à mão ou limpar o banco e reimportar.
