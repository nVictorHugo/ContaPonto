using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using ContaPonto.Services;

namespace ContaPonto
{
    /// <summary>
    /// Calculadora de horas: soma e subtrai durações HH:mm (ex.: 08:48 + 01:12 - 00:30).
    /// Não é modal, para dar para olhar a tabela enquanto faz a conta.
    /// </summary>
    public partial class JanelaCalculadora : Window
    {
        public JanelaCalculadora()
        {
            InitializeComponent();
            Tema.Acompanhar(this);
            Loaded += (_, _) => TxtConta.Focus();
            Calcular();
        }

        private void TxtConta_TextChanged(object sender, TextChangedEventArgs e) => Calcular();

        // Começo de uma duração ("8", "08:", "08:4"): a pessoa ainda está digitando o último termo.
        private static readonly Regex DuracaoIncompleta = new(@"^\d{1,5}(:([0-5]\d?)?)?$");

        /// <summary>
        /// Refaz a conta a cada tecla. Com um termo inválido, o resultado anterior fica na tela,
        /// apagado, e o aviso aparece embaixo; enquanto o último termo ainda está sendo digitado, o aviso
        /// é só uma dica, sem vermelho.
        /// </summary>
        private void Calcular()
        {
            if (!Horas.TentarSomarExpressao(TxtConta.Text, out int total, out string? invalido))
            {
                bool digitando = TxtConta.Text.TrimEnd().EndsWith(invalido!) && DuracaoIncompleta.IsMatch(invalido!);
                LblDetalhe.SetResourceReference(TextBlock.ForegroundProperty, digitando ? "Suave" : "Negativo");
                LblDetalhe.Text = digitando
                    ? "Continue digitando: HH:mm, ex.: 08:48."
                    : $"\"{invalido}\" não é uma duração válida. Use HH:mm, ex.: 08:48.";
                TxtResultado.SetResourceReference(Control.ForegroundProperty, "TextoApagado");
                BtnCopiar.IsEnabled = false;
                return;
            }

            LblDetalhe.SetResourceReference(TextBlock.ForegroundProperty, "Suave");
            TxtResultado.Text = total < 0 ? Horas.FormatarSaldo(total) : Horas.Formatar(total);
            TxtResultado.SetResourceReference(Control.ForegroundProperty,
                total < 0 ? "Negativo" : "MaterialDesign.Brush.Foreground");
            LblDetalhe.Text = total == 0 ? "" : Extenso(total);
            BtnCopiar.IsEnabled = true;
        }

        /// <summary>570 → "9 horas e 30 minutos"; -45 → "menos 45 minutos".</summary>
        private static string Extenso(int minutos)
        {
            int h = Math.Abs(minutos) / 60, m = Math.Abs(minutos) % 60;
            string horas = h == 1 ? "1 hora" : $"{h} horas";
            string mins = m == 1 ? "1 minuto" : $"{m} minutos";
            string texto = (h, m) switch
            {
                (0, _) => mins,
                (_, 0) => horas,
                _ => $"{horas} e {mins}"
            };
            return minutos < 0 ? "menos " + texto : texto;
        }

        private void CopiarResultado_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(TxtResultado.Text);
            }
            catch (Exception ex)
            {
                // A área de transferência pode estar presa por outro programa.
                MessageBox.Show(this, "Não foi possível copiar agora.\n\n" + ex.Message, "Calculadora de horas",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Fechar_Click(object sender, RoutedEventArgs e) => Close();
    }
}
