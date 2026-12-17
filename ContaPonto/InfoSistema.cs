using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ContaPonto.Services
{
    /// <summary>Dados do app e do ambiente mostrados na janela "Sobre".</summary>
    public sealed class InfoSistema
    {
        public const string Repositorio = "https://github.com/nVictorHugo/ContaPonto";

        /// <summary>Versão, ex.: "1.2.0".</summary>
        public string Versao { get; }

        /// <summary>Commit de onde a versão foi gerada (7 caracteres), ou "" se não houver.</summary>
        public string Commit { get; }

        /// <summary>true quando roda da instalação (Velopack); false em desenvolvimento.</summary>
        public bool Instalado { get; }

        public string PastaApp { get; } = AppContext.BaseDirectory.TrimEnd('\\');
        public string PastaDados { get; } = Path.GetDirectoryName(BancoDados.CaminhoPadrao())!;
        public string PastaPdfs { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ContaPonto");

        public string Runtime { get; } = RuntimeInformation.FrameworkDescription;
        public string Windows { get; } =
            $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";

        public InfoSistema()
        {
            // O SDK grava "1.2.0+<sha do commit>" na versão informativa do assembly.
            var informativa = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
            var partes = informativa.Split('+', 2);
            Versao = partes[0].Length > 0 ? partes[0] : "?";
            Commit = partes.Length > 1 && partes[1].Length >= 7 ? partes[1][..7] : "";

            Instalado = Atualizador.EstaInstalado();
        }

        public string VersaoCompleta => Commit.Length > 0 ? $"{Versao} (commit {Commit})" : Versao;

        public string TipoInstalacao => Instalado
            ? "Instalado, com atualização automática"
            : "Desenvolvimento (sem atualização automática)";

        /// <summary>Texto para colar num chamado ou mensagem de suporte.</summary>
        public string ParaCopiar() =>
            $"Conta Ponto {VersaoCompleta}\n" +
            $"Instalação: {TipoInstalacao}\n" +
            $"Pasta do app: {PastaApp}\n" +
            $"Pasta de dados: {PastaDados}\n" +
            $"PDFs e log: {PastaPdfs}\n" +
            $".NET: {Runtime}\n" +
            $"Windows: {Windows}";
    }
}
