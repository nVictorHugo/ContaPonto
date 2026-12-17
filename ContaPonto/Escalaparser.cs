using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ContaPonto.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ContaPonto.Services
{
    /// <summary>
    /// Acerta a jornada de cada dia pela escala que valia naquele dia.
    ///
    /// O espelho padrão do NatCorp imprime a escala ATUAL em todos os dias do período:
    /// depois de uma troca de escala, os dias de antes saem com a jornada nova. O Espelho
    /// Detalhado traz o código da escala de cada dia (coluna "Cód.", ex.: 3051 até 15/12 e
    /// 3067 a partir de 16/12), e as legendas dos PDFs dizem os horários de cada código
    /// ("3051 - DAS 07:00 AS 12:00-13:00 AS 16:48 SEG/SEX").
    /// </summary>
    public static class EscalaParser
    {
        // "3051 - DAS 07:00 AS 12:00-13:00 AS 16:48": código e os horários depois do "DAS".
        private static readonly Regex RxEscala = new(
            @"(?<cod>\d{3,6})\s*-?\s*DAS\s+(?<horas>\d{2}:\d{2}(?:\s*(?:-|AS)\s*\d{2}:\d{2})+)",
            RegexOptions.IgnoreCase);
        private static readonly Regex RxHora = new(@"\d{2}:\d{2}");
        private static readonly Regex RxCodigo = new(@"^\d{3,6}$");

        /// <summary>
        /// Código da escala de cada dia, lido do Espelho Detalhado (coluna "Cód." da tabela
        /// de marcações). Dias sem código ficam de fora.
        /// </summary>
        public static Dictionary<DateOnly, string> LerCodigosPorDia(string caminhoDetalhado)
        {
            var codigos = new Dictionary<DateOnly, string>();
            using var documento = PdfDocument.Open(caminhoDetalhado);
            foreach (var pagina in documento.GetPages())
            {
                var palavras = pagina.GetWords().ToList();
                var rotulo = palavras.FirstOrDefault(w => w.Text.StartsWith("Cód", StringComparison.OrdinalIgnoreCase));
                if (rotulo is null) continue;

                // O código fica alinhado embaixo do "Cód." (um pouco à esquerda dele).
                double ini = rotulo.BoundingBox.Left - 25, fim = rotulo.BoundingBox.Right + 15;

                foreach (var linha in EspelhoPontoParser.AgruparLinhas(palavras))
                {
                    var palavraData = linha.OrderBy(w => w.BoundingBox.Left)
                        .FirstOrDefault(w => EspelhoPontoParser.RxData.IsMatch(w.Text));
                    if (palavraData is null || palavraData.BoundingBox.Left > ini) continue;
                    if (!EspelhoPontoParser.TentarData(palavraData.Text, out var data)) continue;

                    var codigo = linha.FirstOrDefault(w => RxCodigo.IsMatch(w.Text)
                        && w.BoundingBox.Left >= ini && w.BoundingBox.Right <= fim);
                    if (codigo is not null)
                        codigos[data] = codigo.Text;
                }
            }
            return codigos;
        }

        /// <summary>
        /// Horários de cada código de escala, das legendas dos PDFs informados (o primeiro
        /// tem prioridade). Dentro de um PDF, vale a caixa "Escala" do cabeçalho, que fica
        /// acima do "Nome"; a linha "Jornadas Período" só completa: nela o NatCorp já
        /// imprimiu horário errado (3067 "DAS 07:00" em vez de 08:00).
        /// </summary>
        public static Dictionary<string, List<TimeOnly>> LerEscalas(params string?[] caminhos)
        {
            var escalas = new Dictionary<string, List<TimeOnly>>();
            foreach (var caminho in caminhos)
            {
                if (string.IsNullOrEmpty(caminho)) continue;
                using var documento = PdfDocument.Open(caminho);
                var pagina = documento.GetPage(1);
                var palavras = pagina.GetWords().ToList();

                var rotuloNome = palavras.FirstOrDefault(w => w.Text == "Nome");
                double yNome = rotuloNome is null ? double.MaxValue
                    : (rotuloNome.BoundingBox.Top + rotuloNome.BoundingBox.Bottom) / 2;

                var cabecalho = new List<(string Codigo, List<TimeOnly> Jornada)>();
                var demais = new List<(string Codigo, List<TimeOnly> Jornada)>();
                foreach (var linha in EspelhoPontoParser.AgruparLinhas(palavras))
                {
                    var texto = string.Join(" ", linha.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text));
                    double y = (linha[0].BoundingBox.Top + linha[0].BoundingBox.Bottom) / 2;
                    foreach (Match m in RxEscala.Matches(texto))
                    {
                        var jornada = RxHora.Matches(m.Groups["horas"].Value)
                            .Select(h => TimeOnly.ParseExact(h.Value, "HH:mm", CultureInfo.InvariantCulture))
                            .ToList();
                        if (jornada.Count < 2 || jornada.Count % 2 != 0) continue;
                        (y > yNome ? cabecalho : demais).Add((m.Groups["cod"].Value, jornada));
                    }
                }

                foreach (var (codigo, jornada) in cabecalho.Concat(demais))
                    escalas.TryAdd(codigo, jornada);
            }
            return escalas;
        }

        /// <summary>
        /// Confere a jornada de cada dia do espelho padrão com a escala do dia. A escala do
        /// último dia é a atual, a mesma que o espelho padrão imprime: esses dias mantêm a
        /// jornada impressa. Dias de outra escala recebem os horários da legenda dela, só
        /// quando o espelho traz jornada de dia útil (fins de semana e feriados ficam como
        /// estão). Devolve quantos dias tiveram a jornada trocada.
        /// </summary>
        public static int Aplicar(EspelhoPonto espelho, IReadOnlyDictionary<DateOnly, string> codigos,
            IReadOnlyDictionary<string, List<TimeOnly>> escalas)
        {
            if (codigos.Count == 0) return 0;
            var atual = codigos[codigos.Keys.Max()];

            int trocados = 0;
            foreach (var dia in espelho.Dias)
            {
                if (!codigos.TryGetValue(dia.Data, out var codigo)) continue;

                if (codigo == atual)
                {
                    dia.ConfirmarJornada();
                    continue;
                }

                bool diaUtil = !dia.Feriado && dia.JornadaPrevista.Count >= 2 && dia.JornadaPrevista.Count % 2 == 0;
                if (!diaUtil || !escalas.TryGetValue(codigo, out var jornada)) continue;

                dia.ConfirmarJornada(jornada);
                trocados++;
            }
            return trocados;
        }
    }
}
