using System;
using System.Windows;
using ContaPonto.Services;

namespace ContaPonto
{
    /// <summary>Janela modal de configurações: acesso ao NatCorp e opções de importação.</summary>
    public partial class JanelaConfiguracao : Window
    {
        private readonly Configuracao _config;

        public JanelaConfiguracao(Configuracao config)
        {
            InitializeComponent();
            _config = config;

            TxtEmpresa.Text = config.NatCorp.Empresa;
            TxtMatricula.Text = config.NatCorp.Matricula;
            PwdSenha.Password = config.NatCorp.Senha;
            TxtUrl.Text = config.NatCorp.Url;
            ChkSobrescrever.IsChecked = config.Importacao.SobrescreverNatCorp;
        }

        private void Salvar_Click(object sender, RoutedEventArgs e)
        {
            _config.NatCorp.Empresa = TxtEmpresa.Text.Trim();
            _config.NatCorp.Matricula = TxtMatricula.Text.Trim();
            _config.NatCorp.Senha = PwdSenha.Password;
            _config.NatCorp.Url = TxtUrl.Text.Trim();
            _config.Importacao.SobrescreverNatCorp = ChkSobrescrever.IsChecked == true;

            try
            {
                _config.Salvar();
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível salvar as configurações.\n\n" + ex.Message,
                    "Configurações", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Cancelar_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
