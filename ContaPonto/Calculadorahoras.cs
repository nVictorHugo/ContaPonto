using System;
using System.Collections.Generic;
using System.Linq;
using ContaPonto.Models;

namespace ContaPonto.Services
{
    public record OpcoesCalculo(
        bool IgnorarFimDeSemana,
        bool AplicarTolerancia,
        int ToleranciaMinutos);

    public record ResumoSaldo(
        int MinutosExtras,
        int MinutosFaltantes,
        int SaldoPeriodo,
        int DiasContabilizados,
        int DiasComAlerta);

    public static class CalculadoraHoras
    {
        public static ResumoSaldo Calcular(EspelhoPonto espelho, OpcoesCalculo opcoes)
        {
            // Dias depois da emissão do espelho ainda não aconteceram.
            var referencia = espelho.DataEmissao ?? DateOnly.FromDateTime(DateTime.Today);

            int extras = 0, faltantes = 0, contabilizados = 0, alertas = 0;

            foreach (var dia in espelho.Dias)
            {
                CalcularDia(dia, espelho.Admissao, referencia, opcoes);

                if (dia.Situacao == SituacaoDia.Incompleto) alertas++;

                if (dia.SaldoMinutos is int s)
                {
                    contabilizados++;
                    if (s > 0) extras += s;
                    else faltantes += -s;
                }
            }

            return new ResumoSaldo(extras, faltantes, extras - faltantes, contabilizados, alertas);
        }

        /// <summary>
        /// Sugere a hora de bater a saída hoje para que o saldo final fique zerado.
        /// Ex.: se a saída normal seria 17:00 e há +30min acumulados, sugere 16:30
        /// (sai mais cedo para gastar o extra). Com saldo negativo, sugere sair mais tarde.
        ///
        /// Só vale quando há um dia em andamento (você está "picado" dentro do expediente)
        /// e já é o último período do dia — aí não falta nenhum intervalo pelo caminho.
        /// Retorna null quando não dá para sugerir ou a hora cairia fora do dia.
        /// </summary>
        /// <param name="saldoAcumuladoMinutos">
        /// Saldo final atual (BH anterior + saldo dos dias fechados). O dia em andamento
        /// ainda não entra nesse total, então é exatamente o que precisa ser abatido.
        /// </param>
        public static TimeOnly? SugerirHoraSaida(EspelhoPonto espelho, int saldoAcumuladoMinutos)
        {
            // Dia em aberto: marcado como "em andamento" e com número ímpar de batidas
            // (a última é uma entrada, ou seja, você está trabalhando agora).
            var dia = espelho.Dias.FirstOrDefault(d =>
                d.Situacao == SituacaoDia.EmAndamento && d.BatidasEfetivas.Count % 2 == 1);
            if (dia is null) return null;

            var batidas = dia.BatidasEfetivas;

            // Precisa estar no último período previsto; senão ainda há intervalos (almoço)
            // a descontar e a conta erraria. Sem jornada prevista, aceita o melhor esforço.
            bool ultimoPeriodo = dia.JornadaPrevista.Count == 0
                || batidas.Count >= dia.JornadaPrevista.Count - 1;
            if (!ultimoPeriodo) return null;

            // Minutos já fechados (pares completos) e a hora da última entrada em aberto.
            var fechadas = batidas.Take(batidas.Count - 1).ToList();
            int trabalhadoAteAgora = Horas.SomarPares(fechadas) ?? 0;
            var ultimaEntrada = batidas[^1];

            // Saída para zerar o DIA (bater exatamente a jornada prevista).
            int saidaNormal = Horas.EmMinutos(ultimaEntrada) + (dia.MinutosPrevistos - trabalhadoAteAgora);

            // E para zerar o SALDO FINAL, abate o acumulado dessa saída.
            int sugerida = saidaNormal - saldoAcumuladoMinutos;

            if (sugerida < 0 || sugerida >= 24 * 60) return null;
            return new TimeOnly(sugerida / 60, sugerida % 60);
        }

        /// <summary>
        /// Hora de voltar do almoço hoje: a saída para o almoço (2ª batida) mais a duração
        /// do intervalo na jornada do dia. Ex.: saiu 12:10 com jornada 08:00 12:00 13:24
        /// 17:48 (1h24 de almoço) → 13:34. Continua valendo depois da volta, para conferir.
        /// Retorna null se hoje ainda não há saída ou se a jornada não prevê almoço.
        /// </summary>
        public static TimeOnly? SugerirVoltaAlmoco(EspelhoPonto espelho, DateOnly hoje)
        {
            var dia = espelho.Dias.FirstOrDefault(d => d.Data == hoje);
            if (dia is null || dia.BatidasEfetivas.Count < 2) return null;

            // Em folga o NatCorp imprime a jornada incompleta (ex.: "17:48 12:00 13:24"),
            // que não serve para saber o intervalo.
            var jornada = dia.JornadaPrevista;
            if (jornada.Count < 4 || jornada.Count % 2 != 0) return null;

            return dia.BatidasEfetivas[1].AddMinutes(DuracaoIntervalo(jornada, 0));
        }

        /// <summary>
        /// Hora em que o funcionário deve (ou deveria) bater a saída para fechar o DIA
        /// zerado, ou seja, trabalhar exatamente a jornada prevista daquele dia.
        /// Não considera banco de horas nem saldo acumulado (para isso, veja
        /// <see cref="SugerirHoraSaida"/>). Retorna o texto exibido ao passar o mouse
        /// na coluna "Previsto", ou null quando não há o que mostrar.
        ///
        /// Casos:
        ///  - Batidas ímpares (dentro de um período): saída = última entrada + o que falta
        ///    trabalhar + os intervalos previstos que ainda vêm pela frente (ex.: almoço).
        ///  - Batidas pares, mas menos que a jornada (em intervalo): supõe a volta após a
        ///    duração prevista do intervalo e projeta a saída a partir dela.
        ///  - Batidas pares completas (dia fechado): hora em que deveria ter saído no
        ///    último período para bater a jornada, comparada com a saída real.
        /// </summary>
        public static string? DescreverSaidaParaZerarDia(DiaPonto dia)
        {
            if (dia.MinutosPrevistos <= 0) return null;
            if (dia.Situacao is SituacaoDia.Futuro or SituacaoDia.AntesAdmissao) return null;

            var batidas = dia.BatidasEfetivas;
            var jornada = dia.JornadaPrevista;
            int previsto = dia.MinutosPrevistos;
            int tolerancia = dia.ToleranciaMinutos;
            int n = batidas.Count;

            if (n == 0)
                return "Sem batidas no dia: não há entrada para calcular a saída.";

            // Dia fechado: o último par é a saída final.
            if (n % 2 == 0 && (jornada.Count == 0 || n >= jornada.Count))
            {
                int antes = Horas.SomarPares(batidas.Take(n - 2).ToList()) ?? 0;
                int saidaZerada = Horas.EmMinutos(batidas[^2]) + (previsto - antes);
                int saidaReal = Horas.EmMinutos(batidas[^1]);
                int diferenca = DiferencaNoRelogio(saidaReal, saidaZerada);

                string comparacao = diferenca switch
                {
                    0 => "saiu exatamente nesse horário",
                    > 0 => $"saiu às {FormatarRelogio(saidaReal)}, {Horas.Formatar(diferenca)} depois",
                    _ => $"saiu às {FormatarRelogio(saidaReal)}, {Horas.Formatar(diferenca)} antes"
                };
                if (tolerancia > 0 && diferenca != 0 && Math.Abs(diferenca) <= tolerancia)
                    comparacao += $" — dentro da tolerância de {tolerancia} min, dia zerado";

                var fechado = $"Para zerar o dia, deveria sair às {FormatarRelogio(saidaZerada)}\n({comparacao})";
                return fechado + TextoFaixaTolerancia(saidaZerada, tolerancia);
            }

            // Dia em aberto: calcula a partir da última entrada (real ou estimada).
            int trabalhado = Horas.SomarPares(batidas.Take(n - n % 2).ToList()) ?? 0;
            int restante = previsto - trabalhado;

            if (restante <= 0)
                return $"Jornada do dia já cumprida ({Horas.FormatarSaldo(-restante)} além do previsto).";

            int baseMinutos;
            int periodoAtual;          // índice do período (0 = 1º período) em que está ou vai entrar
            string? observacaoVolta = null;

            if (n % 2 == 1)
            {
                baseMinutos = Horas.EmMinutos(batidas[^1]);
                periodoAtual = (n - 1) / 2;
            }
            else
            {
                // Saiu para um intervalo: estima a volta pela duração prevista dele.
                int duracaoIntervalo = DuracaoIntervalo(jornada, n / 2 - 1);
                baseMinutos = Horas.EmMinutos(batidas[^1]) + duracaoIntervalo;
                periodoAtual = n / 2;
                observacaoVolta = $"supondo volta às {FormatarRelogio(baseMinutos)} " +
                                  $"(intervalo de {Horas.Formatar(duracaoIntervalo)})";
            }

            // Intervalos previstos que ainda vêm depois do período atual.
            int intervalosRestantes = 0;
            for (int i = periodoAtual; 2 * i + 2 < jornada.Count; i++)
                intervalosRestantes += DuracaoIntervalo(jornada, i);

            int saida = baseMinutos + restante + intervalosRestantes;

            // Dia passado com batida faltando: a conta é só uma referência.
            string verbo = dia.Situacao == SituacaoDia.Incompleto ? "deveria sair" : "saia";
            var texto = $"Para zerar o dia, {verbo} às {FormatarRelogio(saida)}\n" +
                        $"(faltam {Horas.Formatar(restante)} de trabalho";
            if (intervalosRestantes > 0)
                texto += $" + {Horas.Formatar(intervalosRestantes)} de intervalo previsto";
            texto += ")";
            if (observacaoVolta != null)
                texto += $"\n{char.ToUpper(observacaoVolta[0])}{observacaoVolta[1..]}";
            return texto + TextoFaixaTolerancia(saida, tolerancia);
        }

        /// <summary>
        /// Com tolerância ativa, qualquer saída até N minutos antes ou depois da exata
        /// ainda fecha o dia zerado (o cálculo do saldo trata |saldo| ≤ N como 0).
        /// </summary>
        private static string TextoFaixaTolerancia(int saidaExata, int tolerancia) =>
            tolerancia <= 0
                ? ""
                : $"\nCom tolerância de {tolerancia} min: entre {FormatarRelogio(saidaExata - tolerancia)} " +
                  $"e {FormatarRelogio(saidaExata + tolerancia)}";

        /// <summary>Duração do i-ésimo intervalo da jornada (entre a saída do período i e a entrada do i+1).</summary>
        private static int DuracaoIntervalo(IReadOnlyList<TimeOnly> jornada, int i)
        {
            if (i < 0 || 2 * i + 2 >= jornada.Count) return 0;
            int d = Horas.EmMinutos(jornada[2 * i + 2]) - Horas.EmMinutos(jornada[2 * i + 1]);
            return d < 0 ? d + 24 * 60 : d;
        }

        /// <summary>Minutos (podem passar de 24h ou ser negativos) → "HH:mm" no relógio.</summary>
        private static string FormatarRelogio(int minutos)
        {
            int m = ((minutos % (24 * 60)) + 24 * 60) % (24 * 60);
            return $"{m / 60:00}:{m % 60:00}";
        }

        /// <summary>Diferença real − esperado no relógio, considerando a virada da meia-noite (−12h..+12h).</summary>
        private static int DiferencaNoRelogio(int real, int esperado)
        {
            int d = ((real - esperado) % (24 * 60) + 24 * 60) % (24 * 60);
            return d > 12 * 60 ? d - 24 * 60 : d;
        }

        private static void CalcularDia(DiaPonto dia, DateOnly? admissao, DateOnly referencia, OpcoesCalculo opcoes)
        {
            dia.MinutosPrevistos = 0;
            dia.MinutosTrabalhados = null;
            dia.SaldoMinutos = null;
            dia.Observacao = "";
            dia.ToleranciaMinutos = opcoes.AplicarTolerancia ? Math.Max(0, opcoes.ToleranciaMinutos) : 0;

            if (admissao is DateOnly adm && dia.Data < adm)
            {
                dia.Situacao = SituacaoDia.AntesAdmissao;
                return;
            }

            if (dia.Data > referencia)
            {
                dia.Situacao = SituacaoDia.Futuro;
                return;
            }

            bool fimDeSemana = dia.Data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            bool folga = dia.Feriado || (opcoes.IgnorarFimDeSemana && fimDeSemana);
            var situacaoFolga = dia.Feriado ? SituacaoDia.Feriado : SituacaoDia.FimDeSemana;

            dia.MinutosPrevistos = folga ? 0 : Horas.SomarPares(dia.JornadaPrevista) ?? 0;

            var batidas = dia.BatidasEfetivas;

            // Número ímpar de batidas: não dá para saber qual marcação está faltando.
            if (batidas.Count % 2 != 0)
            {
                dia.Situacao = dia.Data == referencia ? SituacaoDia.EmAndamento : SituacaoDia.Incompleto;
                dia.Observacao = dia.Situacao == SituacaoDia.EmAndamento
                    ? "Dia da emissão do espelho, ainda em andamento"
                    : $"{batidas.Count} batida(s): verifique com o RH. Dia fora do saldo.";
                return;
            }

            if (batidas.Count == 0)
            {
                if (folga)
                {
                    dia.Situacao = situacaoFolga;
                    return;
                }
                if (dia.Data == referencia)
                {
                    dia.Situacao = SituacaoDia.EmAndamento;
                    dia.Observacao = "Dia da emissão do espelho, sem batidas ainda";
                    return;
                }

                dia.Situacao = SituacaoDia.Falta;
                dia.MinutosTrabalhados = 0;
                dia.SaldoMinutos = -dia.MinutosPrevistos;
                dia.Observacao = "Sem batidas em dia útil";
                return;
            }

            // Saiu para o almoço e ainda não voltou: o dia não acabou. Sem isto, o resto da
            // jornada contaria como hora faltante até a próxima batida.
            if (!folga && dia.Data == referencia && batidas.Count < dia.JornadaPrevista.Count)
            {
                dia.Situacao = SituacaoDia.EmAndamento;
                dia.Observacao = "Dia da emissão do espelho, em intervalo";
                return;
            }

            int trabalhado = Horas.SomarPares(batidas) ?? 0;
            int saldo = trabalhado - dia.MinutosPrevistos;

            if (folga)
            {
                dia.Situacao = situacaoFolga;
                dia.Observacao = "Trabalho em dia de folga: tudo conta como extra";
            }
            else
            {
                dia.Situacao = SituacaoDia.Normal;
                if (opcoes.AplicarTolerancia && saldo != 0 && Math.Abs(saldo) <= opcoes.ToleranciaMinutos)
                {
                    dia.Observacao = $"Variação de {Horas.FormatarSaldo(saldo)} dentro da tolerância";
                    saldo = 0;
                }
            }

            dia.MinutosTrabalhados = trabalhado;
            dia.SaldoMinutos = saldo;
        }
    }
}