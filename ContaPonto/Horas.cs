using System;
using System.Collections.Generic;

namespace ContaPonto.Services
{
    /// <summary>Utilitários de horas. Tudo é calculado em minutos inteiros.</summary>
    public static class Horas
    {
        public static int EmMinutos(TimeOnly t) => t.Hour * 60 + t.Minute;

        /// <summary>
        /// Soma os intervalos (entrada, saída), (entrada, saída)...
        /// Retorna null se a quantidade de horários for ímpar.
        /// Saída menor que a entrada é tratada como virada de meia-noite.
        /// </summary>
        public static int? SomarPares(IReadOnlyList<TimeOnly> horarios)
        {
            if (horarios.Count % 2 != 0) return null;

            int total = 0;
            for (int i = 0; i < horarios.Count; i += 2)
            {
                int diff = EmMinutos(horarios[i + 1]) - EmMinutos(horarios[i]);
                if (diff < 0) diff += 24 * 60;
                total += diff;
            }
            return total;
        }

        /// <summary>
        /// Põe a jornada prevista em ordem cronológica quando ela vem embaralhada.
        /// O NatCorp passou a imprimir "17:48 12:00 13:24 08:00" (saída, almoço, volta,
        /// entrada); lido como pares, isso dá 36h48 por dia. Uma jornada real volta no
        /// relógio no máximo uma vez (virada da meia-noite, ex.: 22:00 02:00 03:00 06:00),
        /// então só reordena quando há mais de um "recuo" entre horários consecutivos.
        /// </summary>
        public static List<TimeOnly> OrdenarJornada(IEnumerable<TimeOnly> horarios)
        {
            var lista = new List<TimeOnly>(horarios);
            int recuos = 0;
            for (int i = 1; i < lista.Count; i++)
                if (lista[i] < lista[i - 1]) recuos++;

            if (recuos > 1) lista.Sort();
            return lista;
        }

        /// <summary>480 → "08:00"</summary>
        public static string Formatar(int minutos)
        {
            minutos = Math.Abs(minutos);
            return $"{minutos / 60:00}:{minutos % 60:00}";
        }

        /// <summary>3 → "+00:03", -528 → "-08:48", 0 → "00:00"</summary>
        public static string FormatarSaldo(int minutos) => minutos switch
        {
            > 0 => "+" + Formatar(minutos),
            < 0 => "-" + Formatar(minutos),
            _ => "00:00"
        };

        /// <summary>"08:48", "-01:30", "+120:05" → minutos. Retorna null se inválido.</summary>
        public static int? ParseSaldo(string texto)
        {
            texto = texto.Trim();
            int sinal = 1;
            if (texto.StartsWith('-')) { sinal = -1; texto = texto[1..]; }
            else if (texto.StartsWith('+')) { texto = texto[1..]; }

            var partes = texto.Split(':');
            if (partes.Length != 2 ||
                !int.TryParse(partes[0], out int h) ||
                !int.TryParse(partes[1], out int m))
                return null;

            return sinal * (h * 60 + m);
        }

        /// <summary>
        /// Soma e subtrai durações: "08:48 + 01:12 - 00:30" → 570 (09:30). Aceita resultado
        /// negativo, mais de 24h, sinal no começo e o menos tipográfico (−). Um operador
        /// sobrando no fim (a pessoa ainda está digitando) é ignorado. Se algum termo não for
        /// uma duração HH:mm válida, retorna false e devolve o termo em <paramref name="termoInvalido"/>.
        /// </summary>
        public static bool TentarSomarExpressao(string texto, out int total, out string? termoInvalido)
        {
            total = 0;
            termoInvalido = null;
            int sinal = 1;
            var termo = new System.Text.StringBuilder();

            foreach (char c in texto + "+") // o "+" final fecha o último termo
            {
                bool mais = c == '+';
                bool menos = c is '-' or '−' or '–';
                if (!mais && !menos)
                {
                    termo.Append(c);
                    continue;
                }

                string t = termo.ToString().Trim();
                if (t.Length > 0)
                {
                    if (ParseDuracao(t) is not int minutos)
                    {
                        termoInvalido = t;
                        return false;
                    }
                    total += sinal * minutos;
                    sinal = 1;
                    termo.Clear();
                }
                if (menos) sinal = -sinal; // "- -01:00" vira soma
            }
            return true;
        }

        /// <summary>
        /// "8:48", "08:48", "120:05" → minutos. Minutos acima de 59, sem dois dígitos ou
        /// horas com mais de 5 dígitos (estouraria a conta) → null.
        /// </summary>
        private static int? ParseDuracao(string texto)
        {
            var partes = texto.Split(':');
            if (partes.Length != 2 || partes[0].Length is 0 or > 5 || partes[1].Length != 2 ||
                !partes[0].All(char.IsAsciiDigit) || !partes[1].All(char.IsAsciiDigit) ||
                partes[1][0] > '5')
                return null;
            return ParseSaldo(texto);
        }
    }
}