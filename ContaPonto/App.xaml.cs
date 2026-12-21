using System.Windows;

namespace ContaPonto
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // Aplica o tema salvo (claro, escuro ou o do Windows) antes da primeira janela.
            Tema.Iniciar();
            base.OnStartup(e);
        }
    }

}
