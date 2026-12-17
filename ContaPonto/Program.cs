using System;
using ContaPonto.Services;
using Velopack;

namespace ContaPonto
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Tem que ser a primeira coisa do app: o instalador e o atualizador do Velopack
            // chamam o exe com argumentos especiais (instalar, atualizar, desinstalar),
            // e aqui ele trata esses casos e encerra antes de abrir qualquer janela.
            VelopackApp.Build()
                .OnAfterInstallFastCallback(_ => Atualizador.RemoverInstalacaoAntiga())
                .Run();

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
    }
}
