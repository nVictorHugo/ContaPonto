# Core – modelos e cálculo

- `CalculadoraHoras` é estática e **muta** os `DiaPonto` (preenche Situacao, Saldo,
  Observacao). Sempre recalcula do zero; não guarda estado.
- O cálculo usa `DiaPonto.BatidasEfetivas` (ajuste manual se existir, senão PDF).
  Nunca usar `Batidas` direto em regra de negócio.
- `Horas.SomarPares` devolve `null` para quantidade ímpar e trata saída < entrada
  como virada de meia-noite.
- `DiaPonto` implementa `INotifyPropertyChanged`; depois de recalcular, a UI chama
  `Notificar()` em cada dia em vez de recriar a lista (para não cancelar edição).
- `BatidasCampo` (setter) lança `FormatException` com texto amigável: o WPF mostra
  isso como erro de validação na célula. Manter a mensagem em português.

Regras de negócio completas: `../docs/regras-calculo.md`.
