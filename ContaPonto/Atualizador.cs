using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Velopack;
using Velopack.Sources;

namespace ContaPonto.Services
{
    /// <summary>
    /// Atualização automática via Velopack, a partir das Releases do GitHub.
    ///
    /// O app instalado fica em %LocalAppData%\ContaPonto.App (pasta do Velopack). Os dados
    /// do usuário (banco, appsettings.json, sessão) ficam em %LocalAppData%\ContaPonto, que
    /// o Velopack não conhece: atualizar ou desinstalar nunca mexe neles.
    /// </summary>
    public static class Atualizador
    {
        /// <summary>Tamanho máximo das notas da versão exibidas na mensagem.</summary>
        private const int LimiteNotas = 600;

        private static UpdateManager CriarGerenciador() =>
            new(new GithubSource(InfoSistema.Repositorio, null, false));

        /// <summary>true quando o app roda da instalação do Velopack (e pode se atualizar).</summary>
        public static bool EstaInstalado()
        {
            try { return CriarGerenciador().IsInstalled; }
            catch { return false; }
        }

        /// <summary>
        /// Procura uma versão nova e, se houver, pergunta se o usuário quer atualizar.
        /// Automático (ao abrir o app): sem internet, sem novidade ou fora da instalação,
        /// não diz nada. Manual (<paramref name="manual"/>, pela janela Sobre): sempre
        /// responde, inclusive "já está na versão mais recente" e erros.
        /// </summary>
        public static async Task VerificarAsync(Window dono, bool manual = false)
        {
            UpdateManager gerenciador;
            UpdateInfo? novidade;
            try
            {
                gerenciador = CriarGerenciador();
                if (!gerenciador.IsInstalled)
                {
                    if (manual)
                        MessageBox.Show(dono,
                            "Este Conta Ponto não está instalado pelo instalador (modo desenvolvimento), " +
                            "então não se atualiza sozinho.\n\nBaixe o instalador na página de versões do projeto.",
                            "Atualizações", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (manual) Mouse.OverrideCursor = Cursors.Wait;
                novidade = await gerenciador.CheckForUpdatesAsync();
                if (manual) Mouse.OverrideCursor = null;

                if (novidade is null)
                {
                    if (manual)
                        MessageBox.Show(dono,
                            $"Você já está usando a versão mais recente ({gerenciador.CurrentVersion}).",
                            "Atualizações", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }
            catch (Exception ex)
            {
                // No automático, falha de rede ou do GitHub não deve atrapalhar o uso do app.
                Mouse.OverrideCursor = null;
                Debug.WriteLine("Verificação de atualização falhou: " + ex.Message);
                if (manual)
                    MessageBox.Show(dono, "Não foi possível procurar atualizações agora.\n\n" + ex.Message,
                        "Atualizações", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var alvo = novidade.TargetFullRelease;
            var mensagem =
                $"Há uma nova versão do Conta Ponto: {alvo.Version} (você usa a {gerenciador.CurrentVersion}).";

            var notas = (alvo.NotesMarkdown ?? "").Trim();
            if (notas.Length > 0)
                mensagem += "\n\nNovidades:\n" +
                            (notas.Length > LimiteNotas ? notas[..LimiteNotas] + "…" : notas);

            mensagem += "\n\nAtualizar agora? O app fecha e abre de novo sozinho. " +
                        "Seus dados e configurações são mantidos.";

            var resposta = MessageBox.Show(dono, mensagem, "Atualização disponível",
                MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (resposta != MessageBoxResult.Yes) return;

            try
            {
                Mouse.OverrideCursor = Cursors.Wait;
                await gerenciador.DownloadUpdatesAsync(novidade);
                gerenciador.ApplyUpdatesAndRestart(alvo);
            }
            catch (Exception ex)
            {
                Mouse.OverrideCursor = null;
                MessageBox.Show(dono, "Não foi possível atualizar agora.\n\n" + ex.Message,
                    "Conta Ponto", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // -------------------------------------------------- migração do instalador antigo

        private static readonly string PastaAntiga = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "ContaPonto");

        private const string ChaveDesinstalarAntiga =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ContaPonto";

        /// <summary>
        /// Roda uma vez, logo depois da instalação pelo Velopack: remove a instalação feita
        /// pelo instalador antigo (IExpress), para não ficarem dois apps instalados.
        /// Só apaga o que for comprovadamente daquela instalação; dados do usuário ficam.
        /// Nunca lança exceção (o gancho do Velopack precisa terminar rápido e sem erro).
        /// </summary>
        public static void RemoverInstalacaoAntiga()
        {
            try
            {
                using (var chave = Registry.CurrentUser.OpenSubKey(ChaveDesinstalarAntiga))
                {
                    var local = chave?.GetValue("InstallLocation") as string;
                    if (local is not null && MesmoCaminho(local, PastaAntiga))
                        Registry.CurrentUser.DeleteSubKeyTree(ChaveDesinstalarAntiga, false);
                }
            }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }

            try
            {
                if (File.Exists(Path.Combine(PastaAntiga, "ContaPonto.exe")))
                    Directory.Delete(PastaAntiga, true);
            }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }
        }

        private static bool MesmoCaminho(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
    }
}
