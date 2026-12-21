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
            Tema.Acompanhar(this);
            _config = config;

            TxtEmpresa.Text = config.NatCorp.Empresa;
            TxtMatricula.Text = config.NatCorp.Matricula;
            PwdSenha.Password = config.NatCorp.Senha;
            TxtUrl.Text = config.NatCorp.Url;
            ChkSobrescrever.IsChecked = config.Importacao.SobrescreverNatCorp;
            // Mostra o tema em uso agora (o botão da barra pode ter mudado depois de salvo).
            (Tema.Escolhido switch
            {
                TemaApp.Claro => RadTemaClaro,
                TemaApp.Escuro => RadTemaEscuro,
                _ => RadTemaSistema
            }).IsChecked = true;
        }

        private TemaApp TemaMarcado =>
            RadTemaClaro.IsChecked == true ? TemaApp.Claro
            : RadTemaEscuro.IsChecked == true ? TemaApp.Escuro
            : TemaApp.Sistema;

        private void Salvar_Click(object sender, RoutedEventArgs e)
        {
            _config.NatCorp.Empresa = TxtEmpresa.Text.Trim();
            _config.NatCorp.Matricula = TxtMatricula.Text.Trim();
            _config.NatCorp.Senha = PwdSenha.Password;
            _config.NatCorp.Url = TxtUrl.Text.Trim();
            _config.Importacao.SobrescreverNatCorp = ChkSobrescrever.IsChecked == true;
            _config.Aparencia.Tema = TemaMarcado;

            try
            {
                _config.Salvar();
                if (TemaMarcado != Tema.Escolhido) Tema.Aplicar(TemaMarcado);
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
