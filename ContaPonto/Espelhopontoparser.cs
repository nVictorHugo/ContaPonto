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
    /// Lê o espelho de ponto usando as coordenadas das palavras no PDF.
    /// A extração de texto "corrida" separa o documento em colunas (todas as datas,
    /// depois todos os horários...), por isso as linhas são remontadas pela posição vertical.
    /// </summary>
    public static class EspelhoPontoParser
    {
        internal static readonly Regex RxData = new(@"\d{2}/\d{2}/\d{4}");
        private static readonly Regex RxHora = new(@"(?<![\d:])\d{2}:\d{2}(?![\d:])");
        private static readonly Regex RxSaldo = new(@"^[+-]?\d{1,4}:\d{2}$");
        private static readonly CultureInfo PtBr = new("pt-BR");

        private static readonly HashSet<string> DiasSemana =
            new(StringComparer.OrdinalIgnoreCase) { "SEG", "TER", "QUA", "QUI", "SEX", "SÁB", "SAB", "DOM" };

        /// <summary>Palavras cujo centro vertical está a até esta distância são da mesma linha.</summary>
        private const double ToleranciaLinha = 3.0;

        public static EspelhoPonto Ler(string caminho)
        {
            var espelho = new EspelhoPonto();

            using (var documento = PdfDocument.Open(caminho))
            {
                foreach (var pagina in documento.GetPages())
                {
                    var palavras = pagina.GetWords().ToList();
                    if (palavras.Count == 0) continue;

                    if (pagina.Number == 1)
                        LerCabecalho(palavras, espelho);

                    LerRodape(palavras, espelho);
                    espelho.Dias.AddRange(LerDias(palavras, pagina.Width));
                }
            }

            if (espelho.Dias.Count == 0)
                throw new InvalidOperationException(
                    "Nenhum dia de ponto foi encontrado no PDF.\n" +
                    "Verifique se o arquivo é um espelho de ponto com texto selecionável (não escaneado).");

            espelho.Dias = espelho.Dias
                .GroupBy(d => d.Data)
                .Select(g => g.First())
                .OrderBy(d => d.Data)
                .ToList();

            return espelho;
        }

        // ------------------------------------------------------------------ dias

        private static IEnumerable<DiaPonto> LerDias(List<Word> palavras, double larguraPagina)
        {
            // Limites das colunas a partir dos títulos da tabela; se não achar, usa proporções do layout.
            double inicioPrevista = Achar(palavras, "Jornada")?.BoundingBox.Left - 10 ?? larguraPagina * 0.17;
            double inicioBatidas = Achar(palavras, "Batidas")?.BoundingBox.Left - 15 ?? larguraPagina * 0.37;
            double fimBatidas = Achar(palavras, "H.Trab.")?.BoundingBox.Left - 5 ?? larguraPagina * 0.67;

            foreach (var linha in AgruparLinhas(palavras))
            {
                // A linha precisa começar com uma data (coluna da esquerda) e ter o dia da semana.
                var palavraData = linha.FirstOrDefault(w =>
                    w.BoundingBox.Left < inicioPrevista && RxData.IsMatch(w.Text));
                if (palavraData is null) continue;

                bool temDiaSemana = linha.Any(w => w.Text.Split(' ').Any(DiasSemana.Contains));
                if (!temDiaSemana) continue;

                if (!TentarData(palavraData.Text, out var data)) continue;

                var prevista = new List<TimeOnly>();
                var batidas = new List<TimeOnly>();
                bool feriado = false;

                foreach (var w in linha.OrderBy(w => w.BoundingBox.Left))
                {
                    double x = w.BoundingBox.Left;

                    if (w.Text.Contains("FERIADO", StringComparison.OrdinalIgnoreCase))
                        feriado = true;

                    foreach (Match m in RxHora.Matches(w.Text))
                    {
                        if (!TimeOnly.TryParseExact(m.Value, "HH:mm", CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out var hora))
                            continue;

                        if (x >= inicioPrevista && x < inicioBatidas) prevista.Add(hora);
                        else if (x >= inicioBatidas && x < fimBatidas) batidas.Add(hora);
                        // Horários fora dessas faixas (ex.: coluna H.Trab.) são ignorados.
                    }
                }

                yield return new DiaPonto
                {
                    Data = data,
                    DiaSemana = data.ToString("ddd", PtBr).TrimEnd('.').ToUpperInvariant(),
                    Feriado = feriado,
                    JornadaPrevista = prevista,
                    Batidas = batidas
                };
            }
        }

        // ------------------------------------------------------------- cabeçalho

        private static void LerCabecalho(List<Word> palavras, EspelhoPonto espelho)
        {
            // Data de emissão: a data posicionada mais acima na página (no PdfPig o Y cresce para cima).
            var emissao = palavras
                .Where(w => RxData.IsMatch(w.Text))
                .OrderByDescending(w => w.BoundingBox.Top)
                .FirstOrDefault();
            if (emissao != null && TentarData(emissao.Text, out var dEmissao))
                espelho.DataEmissao = dEmissao;

            // Nome: linha abaixo do rótulo "Nome", até a coluna "Centro de Custo".
            var rotuloNome = palavras.FirstOrDefault(w => w.Text == "Nome");
            if (rotuloNome != null)
            {
                double limite = Achar(palavras, "Centro")?.BoundingBox.Left - 5 ?? double.MaxValue;
                espelho.Nome = string.Join(" ",
                    LinhaAbaixo(palavras, rotuloNome)
                        .Where(w => w.BoundingBox.Left < limite)
                        .Select(w => w.Text));
            }

            // Período: o rótulo "Período" mais à direita (há outro em "Jornadas Período").
            var rotuloPeriodo = palavras
                .Where(w => w.Text == "Período")
                .OrderByDescending(w => w.BoundingBox.Left)
                .FirstOrDefault();
            if (rotuloPeriodo != null)
            {
                espelho.Periodo = string.Join(" ",
                    LinhaAbaixo(palavras, rotuloPeriodo)
                        .Where(w => w.BoundingBox.Left >= rotuloPeriodo.BoundingBox.Left - 15)
                        .Select(w => w.Text));
            }

            // Admissão: data logo abaixo do rótulo.
            var rotuloAdmissao = palavras.FirstOrDefault(w =>
                w.Text.StartsWith("Admiss", StringComparison.OrdinalIgnoreCase));
            if (rotuloAdmissao != null)
            {
                var dataAdm = LinhaAbaixo(palavras, rotuloAdmissao)
                    .Where(w => Math.Abs(w.BoundingBox.Left - rotuloAdmissao.BoundingBox.Left) < 40)
                    .FirstOrDefault(w => RxData.IsMatch(w.Text));
                if (dataAdm != null && TentarData(dataAdm.Text, out var dAdm))
                    espelho.Admissao = dAdm;
            }
        }

        private static void LerRodape(List<Word> palavras, EspelhoPonto espelho)
        {
            // "Saldo de BH Anterior: 00:00" — valor na mesma linha, à direita do rótulo.
            var rotulo = palavras.FirstOrDefault(w =>
                w.Text.StartsWith("Anterior", StringComparison.OrdinalIgnoreCase));
            if (rotulo is null) return;

            var valor = palavras
                .Where(w => MesmaLinha(w, rotulo) && w.BoundingBox.Left > rotulo.BoundingBox.Right)
                .OrderBy(w => w.BoundingBox.Left)
                .FirstOrDefault(w => RxSaldo.IsMatch(w.Text));

            if (valor != null)
                espelho.SaldoBhAnteriorMinutos = Horas.ParseSaldo(valor.Text);
        }

        // ------------------------------------------------------------- auxiliares

        private static double CentroY(Word w) => (w.BoundingBox.Top + w.BoundingBox.Bottom) / 2;

        private static bool MesmaLinha(Word a, Word b) =>
            Math.Abs(CentroY(a) - CentroY(b)) <= ToleranciaLinha;

        private static Word? Achar(List<Word> palavras, string texto) =>
            palavras.FirstOrDefault(w => w.Text.Equals(texto, StringComparison.OrdinalIgnoreCase));

        /// <summary>Agrupa as palavras em linhas, de cima para baixo.</summary>
        internal static List<List<Word>> AgruparLinhas(List<Word> palavras)
        {
            var linhas = new List<List<Word>>();
            foreach (var w in palavras.OrderByDescending(CentroY))
            {
                var ultima = linhas.LastOrDefault();
                if (ultima != null && Math.Abs(CentroY(ultima[0]) - CentroY(w)) <= ToleranciaLinha)
                    ultima.Add(w);
                else
                    linhas.Add(new List<Word> { w });
            }
            return linhas;
        }

        /// <summary>Palavras da primeira linha imediatamente abaixo do rótulo.</summary>
        private static IEnumerable<Word> LinhaAbaixo(List<Word> palavras, Word rotulo)
        {
            double yRotulo = CentroY(rotulo);
            var candidatas = palavras
                .Where(w => yRotulo - CentroY(w) > 5 && yRotulo - CentroY(w) < 30)
                .ToList();
            if (candidatas.Count == 0) return Enumerable.Empty<Word>();

            double yLinha = candidatas.Max(CentroY);
            return candidatas
                .Where(w => Math.Abs(CentroY(w) - yLinha) <= ToleranciaLinha)
                .OrderBy(w => w.BoundingBox.Left);
        }

        internal static bool TentarData(string texto, out DateOnly data) =>
            DateOnly.TryParseExact(RxData.Match(texto).Value, "dd/MM/yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out data);
    }
}