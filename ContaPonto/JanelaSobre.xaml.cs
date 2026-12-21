using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using ContaPonto.Services;
using MaterialDesignThemes.Wpf;

namespace ContaPonto
{
    /// <summary>Janela "Sobre": versão, tipo de instalação, pastas usadas e ambiente.</summary>
    public partial class JanelaSobre : Window
    {
        private readonly InfoSistema _info = new();

        public JanelaSobre()
        {
            InitializeComponent();
            Tema.Acompanhar(this);

            LblVersao.Text = "Versão " + _info.VersaoCompleta;
            LblInstalacao.Text = _info.TipoInstalacao;
            IconeInstalacao.Kind = _info.Instalado ? PackIconKind.CheckCircleOutline : PackIconKind.CodeBraces;

            TxtPastaApp.Text = _info.PastaApp;
            TxtPastaDados.Text = _info.PastaDados;
            TxtPastaPdfs.Text = _info.PastaPdfs;
            TxtRuntime.Text = _info.Runtime;
            TxtWindows.Text = _info.Windows;
        }

        private async void ProcurarAtualizacoes_Click(object sender, RoutedEventArgs e)
        {
            BtnAtualizacoes.IsEnabled = false;
            try
            {
                await Atualizador.VerificarAsync(this, manual: true);
            }
            finally
            {
                BtnAtualizacoes.IsEnabled = true;
            }
        }

        private void AbrirPasta_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: string pasta }) return;
            if (!Directory.Exists(pasta))
            {
                MessageBox.Show(this, "Essa pasta ainda não existe:\n\n" + pasta, "Sobre",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{pasta}\"") { UseShellExecute = true });
        }

        private void CopiarInformacoes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(_info.ParaCopiar());
                MessageBox.Show(this, "Informações copiadas.", "Sobre",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                // A área de transferência pode estar presa por outro programa.
                MessageBox.Show(this, "Não foi possível copiar agora.\n\n" + ex.Message, "Sobre",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PaginaProjeto_Click(object sender, RoutedEventArgs e) =>
            Process.Start(new ProcessStartInfo(InfoSistema.Repositorio + "/releases") { UseShellExecute = true });

        private void Fechar_Click(object sender, RoutedEventArgs e) => Close();
    }
}
