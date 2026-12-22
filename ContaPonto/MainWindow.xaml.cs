using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ContaPonto.Models;
using ContaPonto.Services;
using Microsoft.Playwright;
using Microsoft.Win32;

namespace ContaPonto
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private EspelhoPonto? _espelho;
        private readonly BancoDados _banco = new();

        /// <summary>true enquanto o download do NatCorp está em andamento (evita rodar duas vezes).</summary>
        private bool _baixandoNatCorp;

        public MainWindow()
        {
            InitializeComponent();
            Tema.Acompanhar(this);
            AtualizarBotaoTema();
            Tema.Mudou += AtualizarBotaoTema;
            Closed += (_, _) => Tema.Mudou -= AtualizarBotaoTema;
            ListaAtalhos.ItemsSource = Comandos.Todos.ToList();
            BtnVersao.Content = "v" + new InfoSistema().Versao;
            // Ao abrir, mostra o que já estiver salvo no banco (dias e ajustes manuais)
            // e depois procura uma versão nova do app no GitHub.
            Loaded += async (_, _) =>
            {
                await CarregarDoBancoAsync();
                await Atualizador.VerificarAsync(this);
            };
        }

        private async Task CarregarDoBancoAsync()
        {
            try
            {
                var espelho = await Task.Run(() =>
                    _banco.ContarDias() > 0 ? _banco.CarregarTudo() : null);
                if (espelho is null) return;

                _espelho = espelho;
                AtualizarCabecalho("Banco de dados");
                PainelVazio.Visibility = Visibility.Collapsed;
                Recalcular();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível abrir o banco de dados.\n\n" + ex.Message,
                    "Conta Ponto", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ------------------------------------------------------------- importar PDF local

        private async void ImportarPdfLocal_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var dialogo = new OpenFileDialog
            {
                Title = "Importar PDF do espelho de ponto",
                Filter = "Arquivos PDF (*.pdf)|*.pdf",
                InitialDirectory = PastaPdfs
            };

            // PDF local só acrescenta dias novos: pode ser um espelho antigo, e não deve
            // apagar batidas mais recentes que já estão salvas.
            if (dialogo.ShowDialog(this) == true)
                await CarregarAsync(dialogo.FileName, sobrescreverExistentes: false);
        }

        private static string PastaPdfs
        {
            get
            {
                var pasta = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ContaPonto");
                return Directory.Exists(pasta) ? pasta : "";
            }
        }

        // ------------------------------------------------------------- tema

        private void AlternarTema_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            try
            {
                Tema.Alternar();
            }
            catch (Exception ex)
            {
                // O tema já mudou na tela; só não ficou salvo para a próxima vez.
                Avisos.MessageQueue?.Enqueue("Não foi possível salvar o tema: " + ex.Message);
            }
        }

        /// <summary>Botão da barra: lua no claro (vai para o escuro), sol no escuro.</summary>
        private void AtualizarBotaoTema()
        {
            BarraApp.Mode = Tema.EstaEscuro
                ? MaterialDesignThemes.Wpf.ColorZoneMode.PrimaryDark
                : MaterialDesignThemes.Wpf.ColorZoneMode.PrimaryMid;
            IconeTema.Kind = Tema.EstaEscuro
                ? MaterialDesignThemes.Wpf.PackIconKind.WeatherSunny
                : MaterialDesignThemes.Wpf.PackIconKind.WeatherNight;
            var teclas = Comandos.Teclas(Comandos.AlternarTema);
            BtnTema.ToolTip = (Tema.EstaEscuro ? "Usar o tema claro" : "Usar o modo escuro") + $" ({teclas})";
        }

        // ------------------------------------------------------------- configurações

        private void Configuracoes_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var janela = new JanelaConfiguracao(Configuracao.Carregar()) { Owner = this };
            if (janela.ShowDialog() == true)
                Avisos.MessageQueue?.Enqueue("Configurações salvas.");
            // O próximo "Baixar do NatCorp" já relê a configuração salva.
        }

        // ------------------------------------------------------------- NatCorp RH

        /// <summary>
        /// Baixa o espelho de ponto padrão do NatCorp e importa no app. Na mesma sessão baixa
        /// também o Espelho Detalhado, que diz a escala de cada dia: com ele a jornada dos
        /// dias de antes de uma troca de escala fica certa (o padrão imprime a atual em todos).
        /// </summary>
        private async void BaixarNatCorp_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var pdfs = await BaixarPdfsDoNatCorpAsync(
                new[]
                {
                    new RelatorioNatCorp(null, "espelho-ponto"),
                    new RelatorioNatCorp("Detalhad", "espelho-detalhado", Opcional: true)
                },
                BtnNatCorp, TxtBtnNatCorp, "Baixar do NatCorp");
            if (pdfs?[0] is string pdf)
                await CarregarAsync(pdf, Configuracao.Carregar().Importacao.SobrescreverNatCorp, pdfs[1]);
        }

        /// <summary>
        /// Um relatório a gerar na tela do espelho. <paramref name="TextoTipo"/> escolhe o
        /// "Tipo Relatório" pelo texto da opção (null = padrão da tela). Se um relatório
        /// opcional falhar, os outros seguem e ele volta null.
        /// </summary>
        private sealed record RelatorioNatCorp(string? TextoTipo, string PrefixoArquivo, bool Opcional = false);

        /// <summary>
        /// Baixa o "Espelho Detalhado" do NatCorp e abre o PDF. Ele só serve para consulta:
        /// não é importado (o leitor de PDF do app conhece só o layout do espelho padrão).
        /// </summary>
        private async void BaixarEspelhoDetalhado_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var pdfs = await BaixarPdfsDoNatCorpAsync(new[] { new RelatorioNatCorp("Detalhad", "espelho-detalhado") },
                BtnDetalhado, TxtBtnDetalhado, "Espelho detalhado");
            if (pdfs?[0] is not string pdf) return;

            Avisos.MessageQueue?.Enqueue("Espelho detalhado salvo em Documentos\\ContaPonto.");
            try
            {
                Process.Start(new ProcessStartInfo(pdf) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"O PDF foi salvo, mas não deu para abrir.\n\n{pdf}\n\n{ex.Message}",
                    "Espelho detalhado", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        /// <summary>
        /// Entra no NatCorp, gera os relatórios pedidos (na ordem, na mesma sessão) e salva os
        /// PDFs em Documentos\ContaPonto. Mostra o progresso no botão informado. Devolve o
        /// caminho de cada PDF (null para um opcional que falhou), ou null se o download
        /// falhou (o erro já foi mostrado).
        /// </summary>
        private async Task<string?[]?> BaixarPdfsDoNatCorpAsync(IReadOnlyList<RelatorioNatCorp> relatorios,
            System.Windows.Controls.Button botao, System.Windows.Controls.TextBlock rotulo, string textoBotao)
        {
            if (_baixandoNatCorp) return null;

            // O endereço do portal não fica no código: vem da tela de Configurações.
            var configuracao = Configuracao.Carregar();
            if (string.IsNullOrWhiteSpace(configuracao.NatCorp.Url))
            {
                MessageBox.Show(this,
                    "Informe o endereço do NatCorp em Configurações (Ctrl+,) antes de baixar.",
                    "NatCorp RH", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }

            DefinirBaixando(true, botao, rotulo, textoBotao);
            RegistrarEtapa($"===== Download do NatCorp iniciado ({textoBotao}) =====");
            try
            {
                // Credenciais e endereço vêm da configuração do usuário (fora do código-fonte).
                var cfg = configuracao.NatCorp;
                var url = cfg.Url;

                var opcoes = new OpcoesNavegador
                {
                    Oculto = false,            // janela visível: você acompanha e loga quando precisa
                    TimeoutMs = 5 * 60 * 1000  // 5 min de folga para o login manual na primeira vez
                };

                await using var nav = new NavegadorPlaywright(opcoes);
                await nav.IniciarAsync();
                await nav.IrParaAsync(url);

                // Tela de login: espera o dropdown de empresa aparecer e preenche o que
                // estiver no appsettings.json. A espera é necessária porque o :LOGOUT:
                // redireciona antes de mostrar o login. Campos em branco são pulados; se
                // o dropdown não aparecer (sessão já ativa), ignora e segue.
                //
                // Cada passo do login tem timeout CURTO e próprio. Sem isso, valeria o
                // padrão de 5 min do contexto: se o portal mudar um seletor, o app ficaria
                // 5 min travado aqui, mesmo com o usuário já logado à mão.
                const int timeoutLogin = 15_000;
                var pg = nav.Pagina;
                RegistrarEtapa("Tela de login: preenchendo empresa, matrícula e senha");
                try
                {
                    await nav.EsperarElementoAsync("#P900_COD_EMPRESA", timeoutLogin);

                    if (!string.IsNullOrWhiteSpace(cfg.Empresa))
                        await pg.Locator("#P900_COD_EMPRESA").SelectOptionAsync(
                            new SelectOptionValue { Value = cfg.Empresa },
                            new LocatorSelectOptionOptions { Timeout = timeoutLogin });

                    if (!string.IsNullOrWhiteSpace(cfg.Matricula))
                        await pg.Locator("#P900_MATRICULA").FillAsync(cfg.Matricula,
                            new LocatorFillOptions { Timeout = timeoutLogin });

                    if (!string.IsNullOrWhiteSpace(cfg.Senha))
                        await pg.Locator("#P900_SENHA").FillAsync(cfg.Senha,
                            new LocatorFillOptions { Timeout = timeoutLogin });

                    if (!string.IsNullOrWhiteSpace(cfg.Matricula) && !string.IsNullOrWhiteSpace(cfg.Senha))
                        await ClicarEntrarAsync(pg, timeoutLogin);
                }
                catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
                {
                    // Sem tela de login (já logado) ou algo mudou no formulário:
                    // segue o fluxo. O passo seguinte espera o menu "Frequência" por até
                    // 5 min, tempo para o usuário concluir o login manualmente.
                    RegistrarEtapa("Login automático não concluído (siga manualmente): " +
                                   ex.Message.Split('\n')[0]);
                }

                var (ctx, frame) = await AbrirTelaDoEspelhoAsync(nav);
                var pdfs = new string?[relatorios.Count];
                for (var i = 0; i < relatorios.Count; i++)
                {
                    var r = relatorios[i];
                    try
                    {
                        pdfs[i] = await GerarRelatorioAsync(ctx, frame, r.TextoTipo, r.PrefixoArquivo);
                        RegistrarEtapa("PDF salvo em " + pdfs[i]);
                    }
                    catch (Exception ex) when (r.Opcional)
                    {
                        RegistrarEtapa($"Relatório opcional \"{r.PrefixoArquivo}\" não saiu (seguindo sem ele): " +
                                       ex.Message.Split('\n')[0]);
                    }
                }
                return pdfs;
            }
            catch (Exception ex)
            {
                RegistrarEtapa("ERRO: " + ex.Message);
                MessageBox.Show(this,
                    "Não foi possível baixar o espelho automaticamente.\n\n" +
                    $"Parou em: {_etapaAtual}\n\n{ex.Message}\n\nDetalhes em: {ArquivoLogNatCorp}",
                    "NatCorp RH", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }
            finally
            {
                DefinirBaixando(false, botao, rotulo, textoBotao);
            }
        }

        /// <summary>
        /// Mostra no botão que o download está em andamento (anel de progresso e texto).
        /// Só um download do NatCorp por vez: os dois botões compartilham a trava.
        /// </summary>
        private void DefinirBaixando(bool baixando, System.Windows.Controls.Button botao,
            System.Windows.Controls.TextBlock rotulo, string textoBotao)
        {
            _baixandoNatCorp = baixando;
            MaterialDesignThemes.Wpf.ButtonProgressAssist.SetIsIndicatorVisible(botao, baixando);
            rotulo.Text = baixando ? "Baixando…" : textoBotao;
        }

        // ---- Diagnóstico da importação: passo atual + log em arquivo ----

        private static string _etapaAtual = "";

        private static readonly string ArquivoLogNatCorp = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ContaPonto", "natcorp.log");

        /// <summary>
        /// Clica em "Entrar" no login do NatCorp e confirma que o login saiu.
        ///
        /// O botão não tem ação própria (onclick="void(0)"): quem faz o login é um Dynamic
        /// Action do APEX ligado ao clique só quando a página termina de carregar. Clicar
        /// antes disso não faz nada. Por isso esperamos o APEX ligar o clique, clicamos e
        /// conferimos se o botão sumiu (o próprio Dynamic Action o esconde) ou a página
        /// mudou; se não, tentamos de novo.
        /// </summary>
        private static async Task ClicarEntrarAsync(IPage pg, int timeoutMs)
        {
            // O ID do botão já mudou uma vez (era um ID gerado pelo APEX).
            // Tenta o ID atual e, se sumir de novo, o botão com o texto "Entrar".
            var entrar = pg.Locator("#BTN_ENTRAR")
                .Or(pg.GetByRole(AriaRole.Button, new() { Name = "Entrar", Exact = true }))
                .First;

            try
            {
                await pg.WaitForFunctionAsync(
                    @"() => {
                        const b = document.getElementById('BTN_ENTRAR');
                        const jq = window.apex && apex.jQuery;
                        if (!b || !jq || !jq._data) return false;
                        const ev = jq._data(b, 'events');
                        return !!(ev && ev.click && ev.click.length);
                    }",
                    null, new PageWaitForFunctionOptions { Timeout = timeoutMs });
            }
            catch (TimeoutException)
            {
                // Não deu para confirmar (portal mudou?): clica mesmo assim.
                RegistrarEtapa("Login: ação do botão Entrar não detectada; clicando assim mesmo");
            }

            for (var tentativa = 1; tentativa <= 3; tentativa++)
            {
                RegistrarEtapa($"Login: clicando em Entrar (tentativa {tentativa})");
                if (tentativa == 2)
                    await pg.Locator("#P900_SENHA").PressAsync("Enter",
                        new LocatorPressOptions { Timeout = timeoutMs });   // o portal liga Enter na senha ao Entrar
                else
                    await entrar.ClickAsync(new LocatorClickOptions { Timeout = timeoutMs });

                if (await LoginSaiuAsync(pg, 5_000)) return;
            }
            RegistrarEtapa("Login: o botão Entrar não respondeu; conclua o login manualmente");
        }

        /// <summary>True se o botão Entrar sumiu ou a página navegou dentro do prazo.</summary>
        private static async Task<bool> LoginSaiuAsync(IPage pg, int timeoutMs)
        {
            try
            {
                await pg.WaitForFunctionAsync(
                    @"() => {
                        const b = document.getElementById('BTN_ENTRAR');
                        return !b || b.offsetParent === null;
                    }",
                    null, new PageWaitForFunctionOptions { Timeout = timeoutMs });
                return true;
            }
            catch (TimeoutException)
            {
                return false;
            }
            catch (PlaywrightException)
            {
                // "Execution context was destroyed": a página navegou (login enviado).
                return true;
            }
        }

        /// <summary>Marca o passo em andamento e grava no log (para saber onde a automação parou).</summary>
        private static void RegistrarEtapa(string etapa)
        {
            if (!etapa.StartsWith("ERRO")) _etapaAtual = etapa;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ArquivoLogNatCorp)!);
                File.AppendAllText(ArquivoLogNatCorp, $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] {etapa}{Environment.NewLine}");
            }
            catch
            {
                // Log é só ajuda de diagnóstico; nunca derruba a importação.
            }
        }

        /// <summary>
        /// Passos dentro do RH, depois do login, até a tela do espelho pronta para gerar
        /// relatórios (ver <see cref="GerarRelatorioAsync"/>). Devolve o contexto do navegador
        /// e o frame do relatório.
        ///
        /// Na primeira vez faça o login normalmente — a sessão fica salva (criptografada
        /// com DPAPI) e nas próximas execuções o RH já abre logado, indo direto nos cliques.
        ///
        /// Fluxo: menu "Frequência" → tile "Espelho de Ponto" → data final = hoje.
        /// </summary>
        private static async Task<(IBrowserContext Ctx, IFrame Frame)> AbrirTelaDoEspelhoAsync(NavegadorPlaywright nav)
        {
            //Login

            // O "Espelho de Ponto" costuma abrir numa NOVA aba e o portal às vezes fecha
            // a aba anterior. Por isso guardamos o contexto agora e, após os cliques,
            // procuramos a aba que de fato contém o botão (em vez de ficar presos na velha).
            var ctx = nav.Pagina.Context;

            // 1) Menu lateral: Frequência
            RegistrarEtapa("Esperando a tela inicial (menu \"Frequência\") — faça o login se necessário");
            await nav.ClicarNoTextoAsync("Frequência");

            // 2) Tile "Espelho de Ponto" (pode abrir em nova aba e fechar a atual)
            RegistrarEtapa("Abrindo \"Espelho de Ponto\"");
            try
            {
                await nav.ClicarNoTextoAsync("Espelho de Ponto");
            }
            catch (PlaywrightException)
            {
                // A aba anterior pode ter sido fechada ao abrir a nova: seguimos adiante.
            }

            // 3) Acha onde está o "Listar". Hoje o portal abre a página 800, que é só uma
            //    moldura: o relatório (app 950607, página 45) vem DENTRO de um iframe.
            //    Por isso procuramos em todos os frames de todas as abas e, daqui em
            //    diante, tudo (cliques, data, leitura do PDF) é feito nesse frame.
            //    Depois esperamos o APEX do frame amarrar os Dynamic Actions (sinal:
            //    apex.da.gEventList); sem isso o clique no "Listar" não lista.
            RegistrarEtapa("Procurando o botão \"Listar Relatório\" (inclusive dentro de iframes)");
            var frame = await EsperarFrameComAsync(ctx, "#P45_LIST_ESPELHO", 60_000);
            var pagina = frame.Page;
            RegistrarEtapa($"Relatório encontrado ({(frame == pagina.MainFrame ? "na página" : "num iframe")}); esperando o APEX carregar");
            await pagina.BringToFrontAsync();
            await frame.WaitForFunctionAsync(
                "() => window.apex && apex.da && Array.isArray(apex.da.gEventList)",
                null, new FrameWaitForFunctionOptions { Timeout = 30_000 });

            // A página do espelho dispara vários AJAX de inicialização que preenchem itens
            // ocultos (empresa, matrícula, controle de assinatura). Se o "Listar" for clicado
            // antes disso, ele roda "vazio" e não lista. Esperamos a rede ficar ociosa.
            await AssentarAsync(pagina, 20_000);

            // 3.1) Data final do período = hoje. O campo é um datepicker do APEX
            //      (dd/MM/yyyy); usamos a API apex.item para o valor entrar no estado
            //      do item e disparar o "change" que os Dynamic Actions esperam.
            var hoje = DateTime.Today.ToString("dd/MM/yyyy",
                System.Globalization.CultureInfo.InvariantCulture);
            RegistrarEtapa($"Ajustando a data final para {hoje}");
            await frame.EvaluateAsync(
                @"(valor) => {
                    if (window.apex && apex.item && apex.item('P45_DATA_FIM').node) {
                        apex.item('P45_DATA_FIM').setValue(valor);
                    } else {
                        const el = document.querySelector('#P45_DATA_FIM');
                        el.value = valor;
                        el.dispatchEvent(new Event('change', { bubbles: true }));
                    }
                }", hoje);
            await AssentarAsync(pagina, 10_000);
            return (ctx, frame);
        }

        /// <summary>
        /// Gera um relatório na tela do espelho já aberta e salva o PDF em Documentos\ContaPonto.
        /// Pode ser chamado várias vezes na mesma tela, um relatório depois do outro.
        ///
        /// Fluxo: tipo do relatório → "Listar Relatório" (habilita o botão de gerar) →
        /// "Gerar Relatório" (abre o PDF numa aba, de onde lemos os bytes).
        /// </summary>
        private static async Task<string> GerarRelatorioAsync(IBrowserContext ctx, IFrame frame,
            string? textoTipoRelatorio, string prefixoArquivo)
        {
            var pagina = frame.Page;

            // 3.2) Tipo de relatório (select #P45_TIPO_RELATORIO: Espelho Abonado, Folha de
            //      Ponto, Horas Contratual, Espelho Detalhado...). Escolhe pela parte do texto da
            //      opção, não pelo código, para sobreviver a mudanças de código no portal.
            //      Sem tipo pedido, fica o que estiver na tela: o padrão, numa sessão nova
            //      (o login começa por :LOGOUT:). Por isso, numa mesma sessão, o relatório
            //      padrão vem antes dos que trocam o tipo.
            if (textoTipoRelatorio is not null)
            {
                RegistrarEtapa($"Escolhendo o tipo de relatório \"{textoTipoRelatorio}…\"");
                var escolhido = await frame.EvaluateAsync<string?>(
                    @"(texto) => {
                        const sel = document.querySelector('#P45_TIPO_RELATORIO');
                        if (!sel) return null;
                        const op = [...sel.options].find(o => o.text.toLowerCase().includes(texto.toLowerCase()));
                        if (!op) return null;
                        if (window.apex && apex.item && apex.item('P45_TIPO_RELATORIO').node) {
                            apex.item('P45_TIPO_RELATORIO').setValue(op.value);
                        } else {
                            sel.value = op.value;
                            sel.dispatchEvent(new Event('change', { bubbles: true }));
                        }
                        return op.text.trim();
                    }", textoTipoRelatorio);
                if (escolhido is null)
                    throw new InvalidOperationException(
                        $"Não encontrei a opção \"{textoTipoRelatorio}…\" no campo \"Tipo Relatório\" do NatCorp.");
                RegistrarEtapa("Tipo de relatório: " + escolhido);
                await AssentarAsync(pagina, 10_000);
            }

            // 4) Lista o relatório (AJAX que preenche a grade e habilita o "Gerar").
            RegistrarEtapa("Clicando em \"Listar Relatório\"");
            await frame.Locator("#P45_LIST_ESPELHO").First.ClickAsync();

            // 5) Espera o AJAX da listagem terminar (grade preenchida) e o "Gerar" pronto.
            //    (Existe também um P45_REL_ESPELHO_V2 oculto; o visível é o P45_REL_ESPELHO.)
            RegistrarEtapa("Esperando o botão \"Gerar Relatório\" ser habilitado");
            await AssentarAsync(pagina, 30_000);
            await frame.Locator("#P45_REL_ESPELHO:not([disabled])").First
                .WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 60_000
                });

            // 6) Clica no "Gerar". O sistema gera o PDF e o abre como blob numa NOVA aba
            //    (disposição "inline"), em vez de baixar. Então, no lugar de esperar um
            //    download, capturamos a nova aba e buscamos os bytes do blob.
            RegistrarEtapa("Clicando em \"Gerar Relatório\" e esperando a aba do PDF");
            var abaBlob = await ctx.RunAndWaitForPageAsync(
                () => frame.Locator("#P45_REL_ESPELHO").First.ClickAsync(),
                new BrowserContextRunAndWaitForPageOptions { Timeout = 60_000 });

            var urlBlob = abaBlob.Url;
            if (string.IsNullOrEmpty(urlBlob) || !urlBlob.StartsWith("blob:"))
            {
                await abaBlob.WaitForLoadStateAsync();
                urlBlob = abaBlob.Url;
            }

            // O blob foi criado pelo frame do espelho (createObjectURL), então é nele,
            // mesma origem, que conseguimos lê-lo. Trazemos os bytes em base64.
            RegistrarEtapa("Lendo o PDF gerado");
            var base64 = await frame.EvaluateAsync<string>(
                @"async (url) => {
                    const resp = await fetch(url);
                    const bytes = new Uint8Array(await resp.arrayBuffer());
                    let bin = '';
                    const chunk = 0x8000;
                    for (let i = 0; i < bytes.length; i += chunk)
                        bin += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
                    return btoa(bin);
                }", urlBlob);

            await abaBlob.CloseAsync();

            var bytes = Convert.FromBase64String(base64);
            var pasta = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ContaPonto");
            Directory.CreateDirectory(pasta);
            var destino = Path.Combine(pasta, $"{prefixoArquivo}-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
            await File.WriteAllBytesAsync(destino, bytes);
            return destino;
        }

        /// <summary>
        /// Espera a rede da página ficar ociosa (AJAX terminados), limitado por tempo.
        /// Não lança se o tempo esgotar — apenas segue em frente.
        /// </summary>
        private static async Task AssentarAsync(IPage pagina, int timeoutMs)
        {
            try
            {
                await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle,
                    new PageWaitForLoadStateOptions { Timeout = timeoutMs });
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // A rede não ficou totalmente ociosa a tempo: seguimos mesmo assim.
            }
        }

        /// <summary>
        /// Procura o seletor em todos os frames (a página e seus iframes) de todas as
        /// abas abertas e devolve o primeiro frame onde ele está visível. Cobre o espelho
        /// abrir numa nova aba e também vir embutido num iframe (página 800 do portal).
        /// </summary>
        private static async Task<IFrame> EsperarFrameComAsync(
            IBrowserContext ctx, string seletor, int timeoutMs)
        {
            var limite = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < limite)
            {
                foreach (var pagina in ctx.Pages)
                {
                    if (pagina.IsClosed) continue;
                    foreach (var frame in pagina.Frames)
                    {
                        try
                        {
                            if (!frame.IsDetached && await frame.Locator(seletor).First.IsVisibleAsync())
                                return frame;
                        }
                        catch
                        {
                            // Frame navegando/sendo removido: ignora e tenta na próxima varredura.
                        }
                    }
                }
                await Task.Delay(300);
            }
            throw new TimeoutException(
                $"Não encontrei '{seletor}' em nenhuma aba (nem em iframes). A tela do espelho chegou a abrir?");
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = ObterPdfArrastado(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private async void Window_Drop(object sender, DragEventArgs e)
        {
            var caminho = ObterPdfArrastado(e);
            if (caminho != null)
                await CarregarAsync(caminho, sobrescreverExistentes: false);
        }

        private static string? ObterPdfArrastado(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            var arquivos = (string[])e.Data.GetData(DataFormats.FileDrop);
            return arquivos.FirstOrDefault(a =>
                string.Equals(Path.GetExtension(a), ".pdf", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Lê o PDF, grava no banco e recarrega tudo. Dias novos sempre entram; os já
        /// salvos só recebem batidas e feriado do PDF quando <paramref name="sobrescreverExistentes"/>
        /// (jornada registrada e ajustes manuais ficam). Ver <see cref="BancoDados.Salvar"/>.
        /// Com o <paramref name="pdfDetalhado"/>, a jornada de cada dia é conferida com a
        /// escala do dia (<see cref="EscalaParser"/>) e corrige a gravada.
        /// </summary>
        private async Task CarregarAsync(string caminho, bool sobrescreverExistentes, string? pdfDetalhado = null)
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;

                ResultadoImportacao? resultado = null;
                _espelho = await Task.Run(() =>
                {
                    var importado = EspelhoPontoParser.Ler(caminho);
                    if (pdfDetalhado is not null)
                    {
                        try
                        {
                            var codigos = EscalaParser.LerCodigosPorDia(pdfDetalhado);
                            var escalas = EscalaParser.LerEscalas(caminho, pdfDetalhado);
                            int trocados = EscalaParser.Aplicar(importado, codigos, escalas);
                            RegistrarEtapa($"Escalas por dia: {codigos.Count} dias lidos do detalhado, " +
                                           $"{trocados} com escala anterior à atual");
                        }
                        catch (Exception ex)
                        {
                            // Sem as escalas, importa como antes (jornada gravada fica).
                            RegistrarEtapa("Não deu para ler as escalas do Espelho Detalhado: " + ex.Message);
                        }
                    }
                    resultado = _banco.Salvar(importado, sobrescreverExistentes);
                    return _banco.CarregarTudo();
                });

                AtualizarCabecalho(Path.GetFileName(caminho));
                var resumo = DescreverImportacao(resultado!, sobrescreverExistentes);
                LblArquivo.ToolTip = $"{caminho}\n{resumo}";
                Avisos.MessageQueue?.Enqueue(resumo);

                PainelVazio.Visibility = Visibility.Collapsed;
                Recalcular();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Não foi possível ler o PDF.\n\n{ex.Message}",
                    "Conta Ponto", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }

        private static string DescreverImportacao(ResultadoImportacao r, bool sobrescrever)
        {
            var novos = r.Novos == 1 ? "1 dia novo" : $"{r.Novos} dias novos";
            var jornadas = r.JornadasCorrigidas switch
            {
                0 => "",
                1 => " Jornada corrigida em 1 dia pela escala do dia.",
                _ => $" Jornada corrigida em {r.JornadasCorrigidas} dias pela escala do dia."
            };
            if (!sobrescrever)
                return $"Importado: {novos}. Dias já salvos foram mantidos.{jornadas}";
            var atualizados = r.Atualizados == 1 ? "1 dia atualizado" : $"{r.Atualizados} dias atualizados";
            return $"Importado: {novos}, {atualizados}.{jornadas}";
        }

        private void AtualizarCabecalho(string arquivo)
        {
            if (_espelho is null) return;
            LblNome.Text = Vazio(_espelho.Nome);
            LblPeriodo.Text = Vazio(_espelho.Periodo);
            LblEmissao.Text = _espelho.DataEmissao?.ToString("dd/MM/yyyy") ?? "—";
            LblArquivo.Text = arquivo;
            LblArquivo.ToolTip = arquivo;
        }

        // ------------------------------------------------------------- cálculo

        private void Opcoes_Changed(object sender, RoutedEventArgs e) => Recalcular();

        /// <summary>
        /// Terminou a edição de uma célula (batidas manuais): o binding grava o valor
        /// ao perder o foco, então adiamos o recálculo para rodar logo depois disso.
        /// </summary>
        private void GridDias_CellEditEnding(object sender, System.Windows.Controls.DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != System.Windows.Controls.DataGridEditAction.Commit) return;
            if (e.Row.Item is not DiaPonto dia) return;

            // O binding grava BatidasCampo no modelo ao fim da edição; adiamos para
            // persistir o ajuste e recalcular logo depois disso.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    _banco.SalvarAjusteManual(dia.Data, dia.BatidasManual);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Não foi possível salvar o ajuste manual.\n\n" + ex.Message,
                        "Conta Ponto", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                Recalcular();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // ------------------------------------------------------------- atalhos da tabela e opções

        private void IrParaHoje_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var dia = DiaDeHoje();
            if (dia is null) return;
            GridDias.SelectedItem = dia;
            GridDias.ScrollIntoView(dia);
            GridDias.Focus();
        }

        /// <summary>F2: entra na edição das batidas do dia selecionado (ou de hoje, se nada estiver selecionado).</summary>
        private void EditarBatidas_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var dia = GridDias.SelectedItem as DiaPonto ?? DiaDeHoje();
            if (dia is null) return;

            GridDias.SelectedItem = dia;
            GridDias.ScrollIntoView(dia, ColunaBatidas);
            GridDias.Focus();
            GridDias.CurrentCell = new System.Windows.Controls.DataGridCellInfo(dia, ColunaBatidas);
            GridDias.BeginEdit();
        }

        /// <summary>
        /// A tabela trata F2 sozinha (edita a célula atual, que pode ser outra coluna).
        /// Aqui o F2 vai sempre para a coluna Batidas, exceto se já estiver digitando.
        /// </summary>
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.F2 || Keyboard.Modifiers != ModifierKeys.None) return;
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;

            Comandos.EditarBatidas.Execute(null, this);
            e.Handled = true;
        }

        /// <summary>O dia da emissão do espelho (o "hoje" do PDF) ou, na falta dele, a data de hoje.</summary>
        private DiaPonto? DiaDeHoje()
        {
            if (_espelho is null) return null;
            var hoje = _espelho.DataEmissao ?? DateOnly.FromDateTime(DateTime.Today);
            return _espelho.Dias.LastOrDefault(d => d.Data <= hoje) ?? _espelho.Dias.FirstOrDefault();
        }

        private void AlternarTolerancia_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            ChkTolerancia.IsChecked = ChkTolerancia.IsChecked != true;
            Avisos.MessageQueue?.Enqueue(ChkTolerancia.IsChecked == true
                ? $"Tolerância ligada ({TxtTolerancia.Text} min/dia)."
                : "Tolerância desligada.");
        }

        private void AlternarFimDeSemana_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            ChkFimDeSemana.IsChecked = ChkFimDeSemana.IsChecked != true;
            Avisos.MessageQueue?.Enqueue(ChkFimDeSemana.IsChecked == true
                ? "Sábado e domingo contam como folga."
                : "Sábado e domingo contam como dia útil.");
        }

        private void MostrarAtalhos_Executed(object sender, ExecutedRoutedEventArgs e) =>
            DialogoAtalhos.IsOpen = true;

        private void MostrarSobre_Executed(object sender, ExecutedRoutedEventArgs e) =>
            new JanelaSobre { Owner = this }.ShowDialog();

        // Uma calculadora só: o atalho com ela já aberta traz a janela para a frente.
        private JanelaCalculadora? _calculadora;

        private void CalculadoraHoras_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            if (_calculadora is null)
            {
                _calculadora = new JanelaCalculadora { Owner = this };
                _calculadora.Closed += (_, _) => _calculadora = null;
                _calculadora.Show();
            }
            else
            {
                if (_calculadora.WindowState == WindowState.Minimized) _calculadora.WindowState = WindowState.Normal;
                _calculadora.Activate();
            }
        }

        // ------------------------------------------------------------- apagar dados

        private void ApagarDados_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            var resposta = MessageBox.Show(this,
                "Isso apaga TODOS os dias importados e os ajustes manuais. Não dá para desfazer.\n\n" +
                "Suas configurações (acesso ao NatCorp) são mantidas.\n\nContinuar?",
                "Apagar dados importados", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (resposta != MessageBoxResult.Yes) return;

            try
            {
                _banco.Limpar();
                _espelho = null;
                GridDias.ItemsSource = null;

                LblNome.Text = LblPeriodo.Text = LblEmissao.Text = LblArquivo.Text = "—";
                LblArquivo.ToolTip = null;
                LblAlerta.Visibility = Visibility.Collapsed;
                LblExtras.Text = LblFaltantes.Text = "00:00";
                DefinirSaldo(LblSaldoPeriodo, 0);
                DefinirSaldo(LblSaldoFinal, 0);

                PainelVazio.Visibility = Visibility.Visible;
                LblVoltaAlmoco.Text = LblSugestaoSaida.Text = "—";
                Avisos.MessageQueue?.Enqueue("Dados importados apagados.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível apagar os dados.\n\n" + ex.Message,
                    "Conta Ponto", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Recalcular()
        {
            // Os eventos das opções disparam durante o InitializeComponent; ignora até ter um PDF.
            if (_espelho is null) return;

            int tolerancia = int.TryParse(TxtTolerancia.Text, out var t) ? Math.Clamp(t, 0, 60) : 10;

            var opcoes = new OpcoesCalculo(
                IgnorarFimDeSemana: ChkFimDeSemana.IsChecked == true,
                AplicarTolerancia: ChkTolerancia.IsChecked == true,
                ToleranciaMinutos: tolerancia);

            var resumo = CalculadoraHoras.Calcular(_espelho, opcoes);

            // As propriedades calculadas mudaram. Em vez de recriar a tabela (o que
            // cancelaria a edição em curso), avisamos cada linha para se atualizar.
            if (!ReferenceEquals(GridDias.ItemsSource, _espelho.Dias))
                GridDias.ItemsSource = _espelho.Dias;
            foreach (var dia in _espelho.Dias)
                dia.Notificar();

            int anterior = _espelho.SaldoBhAnteriorMinutos ?? 0;
            int final = anterior + resumo.SaldoPeriodo;

            LblExtras.Text = Horas.FormatarSaldo(resumo.MinutosExtras);
            LblFaltantes.Text = Horas.FormatarSaldo(-resumo.MinutosFaltantes);
            DefinirSaldo(LblSaldoPeriodo, resumo.SaldoPeriodo);
            DefinirSaldo(LblSaldoFinal, final);

            // Hora de voltar do almoço: saída para o almoço + intervalo da jornada de hoje.
            var volta = CalculadoraHoras.SugerirVoltaAlmoco(_espelho, DateOnly.FromDateTime(DateTime.Today));
            LblVoltaAlmoco.Text = volta?.ToString("HH:mm") ?? "—";

            // Hora de sair hoje para que o saldo final fique zerado (abate o acumulado).
            var saida = CalculadoraHoras.SugerirHoraSaida(_espelho, final);
            LblSugestaoSaida.Text = saida?.ToString("HH:mm") ?? "—";

            if (resumo.DiasComAlerta > 0)
            {
                LblAlerta.Text = $"⚠ {resumo.DiasComAlerta} dia(s) com número ímpar de batidas ficaram fora do saldo. " +
                                 "Confira esses dias com o RH ou o gestor.";
                LblAlerta.Visibility = Visibility.Visible;
            }
            else
            {
                LblAlerta.Visibility = Visibility.Collapsed;
            }
        }

        private void DefinirSaldo(System.Windows.Controls.TextBlock alvo, int minutos)
        {
            alvo.Text = Horas.FormatarSaldo(minutos);
            // Referência dinâmica: a cor acompanha a troca de tema sem recalcular.
            if (minutos > 0) alvo.SetResourceReference(ForegroundProperty, "Positivo");
            else if (minutos < 0) alvo.SetResourceReference(ForegroundProperty, "Negativo");
            else alvo.ClearValue(ForegroundProperty); // cor normal do texto do tema
        }

        private static string Vazio(string texto) => string.IsNullOrWhiteSpace(texto) ? "—" : texto;
    }
}