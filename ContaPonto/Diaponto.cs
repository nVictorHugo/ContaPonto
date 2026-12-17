using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using ContaPonto.Services;

namespace ContaPonto.Models
{
    public enum SituacaoDia
    {
        Normal,
        Falta,
        Incompleto,
        EmAndamento,
        Feriado,
        FimDeSemana,
        Futuro,
        AntesAdmissao
    }

    /// <summary>Uma linha do espelho de ponto.</summary>
    public class DiaPonto : INotifyPropertyChanged
    {
        private static readonly string[] FormatosHora = { "HH:mm", "H:mm" };

        // ---- Dados lidos do PDF ----
        public DateOnly Data { get; init; }
        public string DiaSemana { get; init; } = "";
        public bool Feriado { get; init; }
        /// <summary>
        /// Jornada do PDF, já em ordem cronológica (o NatCorp às vezes imprime fora de
        /// ordem; ver <see cref="Horas.OrdenarJornada"/>). Ex.: 08:00 12:00 13:24 17:48 =
        /// 8h24 de carga e 1h24 de almoço.
        /// </summary>
        public List<TimeOnly> JornadaPrevista
        {
            get => _jornadaPrevista;
            init => _jornadaPrevista = Horas.OrdenarJornada(value);
        }
        private List<TimeOnly> _jornadaPrevista = new();

        /// <summary>
        /// true quando a jornada foi conferida com a escala do dia no Espelho Detalhado.
        /// O espelho padrão imprime a escala ATUAL em todos os dias, inclusive nos de antes
        /// de uma troca de escala; só a jornada conferida corrige a que já está no banco.
        /// </summary>
        public bool JornadaConfirmada { get; private set; }

        /// <summary>Marca a jornada como conferida, trocando-a pela da escala quando informada.</summary>
        public void ConfirmarJornada(IEnumerable<TimeOnly>? jornadaDaEscala = null)
        {
            if (jornadaDaEscala is not null)
                _jornadaPrevista = Horas.OrdenarJornada(jornadaDaEscala.ToList());
            JornadaConfirmada = true;
        }

        public List<TimeOnly> Batidas { get; init; } = new();

        // ---- Ajuste manual ----
        // O sistema web às vezes está desatualizado. Quando o usuário digita batidas
        // aqui, elas passam a valer no lugar das do PDF para o cálculo das horas.
        private List<TimeOnly>? _batidasManual;

        /// <summary>true quando o dia foi corrigido manualmente (difere do PDF).</summary>
        public bool Ajustado => _batidasManual != null;

        /// <summary>As batidas que valem para o cálculo: as manuais, se houver; senão as do PDF.</summary>
        public IReadOnlyList<TimeOnly> BatidasEfetivas => _batidasManual ?? Batidas;

        /// <summary>O ajuste manual atual (null = sem ajuste), para persistência no banco.</summary>
        public IReadOnlyList<TimeOnly>? BatidasManual => _batidasManual;

        /// <summary>Define o ajuste manual direto (usado ao carregar do banco).</summary>
        public void DefinirBatidasManual(IEnumerable<TimeOnly>? horarios)
        {
            _batidasManual = horarios?.ToList();
            Notificar();
        }

        // ---- Resultado do cálculo ----
        public int MinutosPrevistos { get; set; }
        public int? MinutosTrabalhados { get; set; }
        public int? SaldoMinutos { get; set; }
        public SituacaoDia Situacao { get; set; }
        public string Observacao { get; set; } = "";

        /// <summary>Tolerância em vigor no último cálculo (0 = opção desmarcada).</summary>
        public int ToleranciaMinutos { get; set; }

        // ---- Textos para exibição ----
        public string DataTexto => Data.ToString("dd/MM/yyyy");

        public string PrevistaTexto => Feriado
            ? "FERIADO"
            : string.Join("  ", JornadaPrevista.Select(t => t.ToString("HH:mm")));

        public string BatidasTexto => Batidas.Count == 0
            ? "—"
            : string.Join("  ", Batidas.Select(t => t.ToString("HH:mm")));

        /// <summary>
        /// Coluna editável de batidas. Mostra as batidas em vigor (manuais ou do PDF) e,
        /// ao receber texto, interpreta os horários como ajuste manual.
        /// Campo vazio desfaz o ajuste e volta a usar as batidas do PDF.
        /// </summary>
        public string BatidasCampo
        {
            get => string.Join(" ", BatidasEfetivas.Select(t => t.ToString("HH:mm")));
            set
            {
                var texto = (value ?? "").Trim();

                if (texto.Length == 0)
                {
                    // Desfaz o ajuste: volta às batidas do PDF.
                    _batidasManual = null;
                }
                else
                {
                    var horarios = InterpretarHorarios(texto);
                    // Se o usuário digitou exatamente o que já vinha do PDF, não marca como ajuste.
                    _batidasManual = horarios.SequenceEqual(Batidas) ? null : horarios;
                }

                Notificar();
            }
        }

        public string PrevistoTexto => MinutosPrevistos > 0 ? Horas.Formatar(MinutosPrevistos) : "—";

        /// <summary>
        /// Texto do balão da coluna "Previsto": a hora de saída para fechar o dia zerado.
        /// null = sem balão (folga, dia futuro etc.).
        /// </summary>
        public string? SaidaZeradaTexto => CalculadoraHoras.DescreverSaidaParaZerarDia(this);

        public string TrabalhadoTexto => MinutosTrabalhados is int m ? Horas.Formatar(m) : "—";

        public string SaldoTexto => SaldoMinutos is int s ? Horas.FormatarSaldo(s) : "—";

        /// <summary>-1 negativo, 0 zerado/sem saldo, 1 positivo (usado para colorir).</summary>
        public int SaldoSinal => SaldoMinutos is int s ? Math.Sign(s) : 0;

        public string SituacaoTexto => Situacao switch
        {
            SituacaoDia.Normal => "OK",
            SituacaoDia.Falta => "Falta",
            SituacaoDia.Incompleto => "Batidas incompletas",
            SituacaoDia.EmAndamento => "Em andamento",
            SituacaoDia.Feriado => "Feriado",
            SituacaoDia.FimDeSemana => "Folga",
            SituacaoDia.Futuro => "Futuro",
            SituacaoDia.AntesAdmissao => "Antes da admissão",
            _ => ""
        };

        // ---- Edição / notificação ----

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Avisa a interface que os valores exibidos mudaram (string vazia = todos).</summary>
        public void Notificar(string? propriedade = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propriedade ?? string.Empty));

        /// <summary>
        /// Transforma "08:00 12:00 13:00 17:00" numa lista de horários.
        /// Aceita espaço, vírgula ou ponto-e-vírgula como separador.
        /// Lança <see cref="FormatException"/> em horário inválido (vira aviso na célula).
        /// </summary>
        private static List<TimeOnly> InterpretarHorarios(string texto)
        {
            var tokens = texto.Split(new[] { ' ', ',', ';', '\t' },
                StringSplitOptions.RemoveEmptyEntries);

            var lista = new List<TimeOnly>();
            foreach (var token in tokens)
            {
                if (!TimeOnly.TryParseExact(token, FormatosHora, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var hora))
                    throw new FormatException(
                        $"Horário inválido: \"{token}\". Use HH:mm separados por espaço, " +
                        "ex.: 08:00 12:00 13:00 17:00.");

                lista.Add(hora);
            }
            return lista;
        }
    }
}
