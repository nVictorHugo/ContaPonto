using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Playwright;

namespace ContaPonto.Services
{
    public class OpcoesNavegador
    {
        /// <summary>false = mostra a janela do navegador (bom para acompanhar e para depurar).</summary>
        public bool Oculto { get; set; } = false;

        /// <summary>Pausa em ms entre as ações. Use 0 em produção.</summary>
        public float LentidaoMs { get; set; } = 0;

        /// <summary>Tempo máximo de espera por elementos e páginas.</summary>
        public int TimeoutMs { get; set; } = 30_000;

        /// <summary>"msedge" usa o Edge do Windows. null usa o Chromium baixado pelo Playwright.</summary>
        public string? Canal { get; set; } = "msedge";

        /// <summary>Guarda cookies/login entre execuções (criptografado com DPAPI).</summary>
        public bool ManterSessao { get; set; } = true;

        public string PastaDownloads { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ContaPonto");

        public string ArquivoSessao { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContaPonto", "sessao.bin");
    }

    /// <summary>
    /// Envolve o Playwright para uso no WPF: abre o navegador, navega, preenche, clica,
    /// baixa arquivos e mantém a sessão (login) salva entre execuções.
    ///
    /// Uso:
    /// <code>
    /// await using var nav = new NavegadorPlaywright(new OpcoesNavegador(), msg => Log(msg));
    /// await nav.IniciarAsync();
    /// await nav.IrParaAsync("https://...");
    /// var pdf = await nav.BaixarAsync(p => p.Locator("#btnPdf").ClickAsync());
    /// </code>
    /// </summary>
    public sealed class NavegadorPlaywright : IAsyncDisposable
    {
        private readonly OpcoesNavegador _opcoes;
        private readonly Action<string>? _log;

        private IPlaywright? _playwright;
        private IBrowser? _browser;
        private IBrowserContext? _contexto;
        private IPage? _pagina;

        public NavegadorPlaywright(OpcoesNavegador? opcoes = null, Action<string>? log = null)
        {
            _opcoes = opcoes ?? new OpcoesNavegador();
            _log = log;
        }

        /// <summary>A aba atual, para usos que os métodos auxiliares não cobrem.</summary>
        public IPage Pagina => _pagina ?? throw new InvalidOperationException("Chame IniciarAsync() antes.");

        public bool Iniciado => _pagina != null;

        // ------------------------------------------------------------ ciclo de vida

        public async Task IniciarAsync()
        {
            if (Iniciado) return;

            Log("Iniciando navegador...");
            _playwright = await Playwright.CreateAsync();

            try
            {
                _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Channel = _opcoes.Canal,
                    Headless = _opcoes.Oculto,
                    SlowMo = _opcoes.LentidaoMs
                });
            }
            catch (PlaywrightException ex)
            {
                throw new InvalidOperationException(
                    _opcoes.Canal == "msedge"
                        ? "Não foi possível abrir o Microsoft Edge. Verifique se ele está instalado."
                        : "Navegador do Playwright não encontrado. Rode: pwsh bin/Debug/net8.0-windows/playwright.ps1 install chromium",
                    ex);
            }

            var opcoesContexto = new BrowserNewContextOptions
            {
                AcceptDownloads = true,
                Locale = "pt-BR",
                TimezoneId = "America/Sao_Paulo"
            };

            var sessao = CarregarSessao();
            if (sessao != null)
            {
                opcoesContexto.StorageState = sessao;
                Log("Sessão anterior carregada.");
            }

            _contexto = await _browser.NewContextAsync(opcoesContexto);
            _contexto.SetDefaultTimeout(_opcoes.TimeoutMs);
            _contexto.SetDefaultNavigationTimeout(_opcoes.TimeoutMs);

            _pagina = await _contexto.NewPageAsync();
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (_contexto != null && _opcoes.ManterSessao)
                    await SalvarSessaoAsync();
            }
            catch (Exception ex)
            {
                Log("Não foi possível salvar a sessão: " + ex.Message);
            }

            if (_contexto != null) await _contexto.CloseAsync();
            if (_browser != null) await _browser.CloseAsync();
            _playwright?.Dispose();

            _pagina = null;
            _contexto = null;
            _browser = null;
            _playwright = null;
        }

        // ------------------------------------------------------------ navegação

        public async Task IrParaAsync(string url)
        {
            Log($"Abrindo {url}");
            await Pagina.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        }

        /// <summary>Espera a URL corresponder ao padrão (ex.: "**/home", "**/frequencia*").</summary>
        public Task EsperarUrlAsync(string padrao, int? timeoutMs = null) =>
            Pagina.WaitForURLAsync(padrao, new PageWaitForURLOptions { Timeout = timeoutMs });

        public Task EsperarElementoAsync(string seletor, int? timeoutMs = null) =>
            Pagina.Locator(seletor).First.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = timeoutMs
            });

        /// <summary>Verifica se um elemento está visível agora, sem esperar.</summary>
        public Task<bool> ExisteAsync(string seletor) => Pagina.Locator(seletor).First.IsVisibleAsync();

        // ------------------------------------------------------------ interação

        public async Task PreencherAsync(string seletor, string valor, bool ocultarNoLog = false)
        {
            Log($"Preenchendo {seletor}" + (ocultarNoLog ? "" : $" = {valor}"));
            await Pagina.Locator(seletor).First.FillAsync(valor);
        }

        public async Task ClicarAsync(string seletor)
        {
            Log($"Clicando em {seletor}");
            await Pagina.Locator(seletor).First.ClickAsync();
        }

        /// <summary>Clica no elemento que contém o texto (útil para menus: "Frequência", "Folha de ponto").</summary>
        public async Task ClicarNoTextoAsync(string texto)
        {
            Log($"Clicando em \"{texto}\"");
            await Pagina.GetByText(texto, new PageGetByTextOptions { Exact = true }).First.ClickAsync();
        }

        public async Task SelecionarAsync(string seletor, string valorOuTexto)
        {
            Log($"Selecionando {valorOuTexto} em {seletor}");
            await Pagina.Locator(seletor).First.SelectOptionAsync(new SelectOptionValue { Label = valorOuTexto });
        }

        public async Task<string> LerTextoAsync(string seletor) =>
            (await Pagina.Locator(seletor).First.InnerTextAsync()).Trim();

        // ------------------------------------------------------------ arquivos

        /// <summary>
        /// Executa a ação que dispara o download (ex.: clicar no botão "Gerar PDF")
        /// e salva o arquivo na pasta de downloads. Retorna o caminho salvo.
        /// </summary>
        public async Task<string> BaixarAsync(Func<IPage, Task> acaoQueDisparaDownload, string? nomeArquivo = null)
        {
            Directory.CreateDirectory(_opcoes.PastaDownloads);

            Log("Aguardando download...");
            var download = await Pagina.RunAndWaitForDownloadAsync(() => acaoQueDisparaDownload(Pagina));

            var falha = await download.FailureAsync();
            if (falha != null)
                throw new InvalidOperationException("O download falhou: " + falha);

            var nome = nomeArquivo ?? download.SuggestedFilename;
            var destino = CaminhoLivre(Path.Combine(_opcoes.PastaDownloads, nome));

            await download.SaveAsAsync(destino);
            Log($"Arquivo salvo em {destino}");
            return destino;
        }

        /// <summary>
        /// Para sistemas que abrem o PDF numa nova aba em vez de baixar:
        /// captura a nova aba e salva o conteúdo dela.
        /// </summary>
        public async Task<string> BaixarDeNovaAbaAsync(Func<IPage, Task> acaoQueAbreAba, string nomeArquivo)
        {
            Directory.CreateDirectory(_opcoes.PastaDownloads);

            var novaAba = await _contexto!.RunAndWaitForPageAsync(() => acaoQueAbreAba(Pagina));
            await novaAba.WaitForLoadStateAsync();

            var resposta = await _contexto.APIRequest.GetAsync(novaAba.Url);
            if (!resposta.Ok)
                throw new InvalidOperationException($"Falha ao obter o arquivo ({resposta.Status}).");

            var destino = CaminhoLivre(Path.Combine(_opcoes.PastaDownloads, nomeArquivo));
            await File.WriteAllBytesAsync(destino, await resposta.BodyAsync());
            await novaAba.CloseAsync();

            Log($"Arquivo salvo em {destino}");
            return destino;
        }

        public async Task<string> PrintAsync(string nomeArquivo = "tela.png")
        {
            Directory.CreateDirectory(_opcoes.PastaDownloads);
            var destino = Path.Combine(_opcoes.PastaDownloads, nomeArquivo);
            await Pagina.ScreenshotAsync(new PageScreenshotOptions { Path = destino, FullPage = true });
            return destino;
        }

        // ------------------------------------------------------------ sessão

        /// <summary>Salva cookies e localStorage criptografados para o usuário atual do Windows.</summary>
        public async Task SalvarSessaoAsync()
        {
            if (_contexto is null) return;

            var json = await _contexto.StorageStateAsync();
            var protegido = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser);

            Directory.CreateDirectory(Path.GetDirectoryName(_opcoes.ArquivoSessao)!);
            await File.WriteAllBytesAsync(_opcoes.ArquivoSessao, protegido);
            Log("Sessão salva.");
        }

        /// <summary>Apaga a sessão salva (força um novo login na próxima vez).</summary>
        public void LimparSessao()
        {
            if (File.Exists(_opcoes.ArquivoSessao))
                File.Delete(_opcoes.ArquivoSessao);
        }

        private string? CarregarSessao()
        {
            if (!_opcoes.ManterSessao || !File.Exists(_opcoes.ArquivoSessao)) return null;

            try
            {
                var bytes = ProtectedData.Unprotect(File.ReadAllBytes(_opcoes.ArquivoSessao), null,
                    DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (CryptographicException)
            {
                // Arquivo corrompido ou de outro usuário: ignora e começa sem sessão.
                LimparSessao();
                return null;
            }
        }

        // ------------------------------------------------------------ auxiliares

        private void Log(string mensagem) => _log?.Invoke($"[{DateTime.Now:HH:mm:ss}] {mensagem}");

        /// <summary>Evita sobrescrever: arquivo.pdf → arquivo (2).pdf</summary>
        private static string CaminhoLivre(string caminho)
        {
            if (!File.Exists(caminho)) return caminho;

            var pasta = Path.GetDirectoryName(caminho)!;
            var nome = Path.GetFileNameWithoutExtension(caminho);
            var ext = Path.GetExtension(caminho);

            for (int i = 2; ; i++)
            {
                var candidato = Path.Combine(pasta, $"{nome} ({i}){ext}");
                if (!File.Exists(candidato)) return candidato;
            }
        }
    }
}