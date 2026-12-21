using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace ContaPonto
{
    /// <summary>
    /// Ações do app com atalho de teclado. Os botões usam estes comandos, então o atalho
    /// e o clique fazem exatamente a mesma coisa. A lista <see cref="Todos"/> alimenta a
    /// janela de atalhos (F1).
    /// </summary>
    public static class Comandos
    {
        // Precisa vir antes dos comandos: inicializadores estáticos rodam na ordem do arquivo.
        private static readonly Dictionary<RoutedUICommand, string> Descricoes = new();

        public static readonly RoutedUICommand BaixarNatCorp = Criar(
            "Baixar do NatCorp", "Baixa o espelho mais recente do NatCorp e importa",
            new KeyGesture(Key.F5), new KeyGesture(Key.D, ModifierKeys.Control));

        public static readonly RoutedUICommand BaixarEspelhoDetalhado = Criar(
            "Espelho detalhado", "Baixa o Espelho Detalhado do NatCorp e abre o PDF (só para consulta)",
            new KeyGesture(Key.E, ModifierKeys.Control));

        public static readonly RoutedUICommand ImportarPdfLocal = Criar(
            "Importar PDF local", "Importa um PDF de espelho salvo no computador",
            new KeyGesture(Key.O, ModifierKeys.Control));

        public static readonly RoutedUICommand IrParaHoje = Criar(
            "Ir para hoje", "Seleciona o dia de hoje na tabela",
            new KeyGesture(Key.H, ModifierKeys.Control));

        public static readonly RoutedUICommand EditarBatidas = Criar(
            "Corrigir batidas", "Edita as batidas do dia selecionado (Enter salva, Esc cancela)",
            new KeyGesture(Key.F2));

        public static readonly RoutedUICommand AlternarTolerancia = Criar(
            "Liga/desliga tolerância", "Liga ou desliga a tolerância diária",
            new KeyGesture(Key.T, ModifierKeys.Control));

        public static readonly RoutedUICommand AlternarFimDeSemana = Criar(
            "Liga/desliga folga no fim de semana", "Sábado e domingo contam ou não como folga",
            new KeyGesture(Key.F, ModifierKeys.Control | ModifierKeys.Shift));

        public static readonly RoutedUICommand CalculadoraHoras = Criar(
            "Calculadora de horas", "Soma e subtrai durações, ex.: 08:48 + 01:12 - 00:30",
            new KeyGesture(Key.K, ModifierKeys.Control));

        public static readonly RoutedUICommand AlternarTema = Criar(
            "Modo escuro / claro", "Alterna entre o tema escuro e o claro (o padrão segue o Windows)",
            new KeyGesture(Key.L, ModifierKeys.Control | ModifierKeys.Shift));

        public static readonly RoutedUICommand Configuracoes = Criar(
            "Configurações", "Acesso ao NatCorp e opções de importação",
            new KeyGesture(Key.OemComma, ModifierKeys.Control, "Ctrl+,"));

        public static readonly RoutedUICommand ApagarDados = Criar(
            "Apagar dados importados", "Apaga todos os dias e ajustes manuais salvos",
            new KeyGesture(Key.Delete, ModifierKeys.Control | ModifierKeys.Shift));

        public static readonly RoutedUICommand MostrarSobre = Criar(
            "Sobre o Conta Ponto", "Versão, atualizações, pastas usadas e dados do sistema",
            new KeyGesture(Key.I, ModifierKeys.Control));

        public static readonly RoutedUICommand MostrarAtalhos = Criar(
            "Atalhos do teclado", "Mostra esta lista",
            new KeyGesture(Key.F1));

        public static IEnumerable<Atalho> Todos => new[]
        {
            BaixarNatCorp, BaixarEspelhoDetalhado, ImportarPdfLocal, IrParaHoje, EditarBatidas, AlternarTolerancia,
            AlternarFimDeSemana, CalculadoraHoras, AlternarTema, Configuracoes, ApagarDados, MostrarSobre, MostrarAtalhos
        }.Select(c => new Atalho(Teclas(c), c.Text, Descricoes[c]));

        /// <summary>Texto das teclas do comando, ex.: "F5 ou Ctrl+D".</summary>
        public static string Teclas(RoutedUICommand comando) =>
            string.Join(" ou ", comando.InputGestures.OfType<KeyGesture>()
                .Select(g => g.GetDisplayStringForCulture(System.Globalization.CultureInfo.CurrentUICulture)));

        private static RoutedUICommand Criar(string texto, string descricao, params KeyGesture[] teclas)
        {
            var comando = new RoutedUICommand(texto, texto, typeof(Comandos),
                new InputGestureCollection(teclas));
            Descricoes[comando] = descricao;
            return comando;
        }
    }

    /// <summary>Uma linha da janela de atalhos.</summary>
    public record Atalho(string Teclas, string Acao, string Descricao);
}
