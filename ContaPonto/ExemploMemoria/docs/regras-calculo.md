# Regras de cálculo de horas

Implementação: `Core/Calculadorahoras.cs` (`CalcularDia`, `SugerirHoraSaida`) e `Core/Horas.cs`.

## Data de referência
- É a **data de emissão do espelho** (lida do PDF). Sem ela, usa hoje.
- Dias depois da referência → `Futuro` (fora do saldo).
- Dias antes da admissão → `AntesAdmissao` (fora do saldo).

## Jornada prevista
- Soma dos pares da coluna "Jornada" do PDF (ex.: 08:00 12:00 13:00 17:00 = 8h).
- Em feriado (coluna diz "FERIADO") ou fim de semana com a opção marcada, a
  prevista é 0.

## Situação de cada dia (ordem de avaliação)
1. Antes da admissão → `AntesAdmissao`.
2. Depois da referência → `Futuro`.
3. Número **ímpar** de batidas:
   - se é o dia da referência → `EmAndamento` (você ainda está trabalhando);
   - senão → `Incompleto`, **fica fora do saldo** e conta como alerta.
4. Zero batidas:
   - folga (feriado/fim de semana) → `Feriado` / `FimDeSemana`;
   - dia da referência → `EmAndamento`;
   - dia útil → `Falta`, saldo = −prevista.
5. Batidas pares → saldo = trabalhado − previsto.
   - Em folga: tudo conta como extra (prevista é 0).
   - Em dia útil: `Normal`, com tolerância (abaixo).

## Tolerância
- Configurável na tela (padrão 10 min, limitado a 0–60).
- Aplicada no **saldo do dia inteiro**, não por batida.
- Se |saldo do dia| ≤ tolerância, o saldo do dia vira 0. Se passar, conta o
  valor **inteiro** (não só o excedente).
- Não se aplica a dias de folga.

## Totais
- Saldo do período = Σ extras − Σ faltantes (só dias com saldo).
- Saldo final = saldo de BH anterior (rodapé do PDF) + saldo do período.

## Sugestão de hora de saída
- Só existe se há um dia `EmAndamento` com batidas ímpares **e** você já está no
  último período previsto (ex.: voltou do almoço).
- Saída sugerida = saída que zera o dia − saldo final acumulado.
  Saldo +30 min → sai 30 min mais cedo; saldo negativo → sai mais tarde.
- Retorna nada se o horário cair fora de 00:00–23:59.

## Formatos
- Tudo em minutos inteiros. `FormatarSaldo`: +00:03, -08:48, 00:00.
- Saída menor que entrada num par = virada de meia-noite (+24h).
