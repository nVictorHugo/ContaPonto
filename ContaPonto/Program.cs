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

            // Desenha as janelas pelo processador em vez da placa de vídeo. Com a GPU, o
            // driver reserva 110~140 MB dentro do processo (medido numa Intel Graphics);
            // por software o app fica em ~100 MB, com a mesma aparência e sem CPU parado.
            // A tela é simples, então a renderização por software não pesa.
            System.Windows.Media.RenderOptions.ProcessRenderMode =
                System.Windows.Interop.RenderMode.SoftwareOnly;

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
    }
}
