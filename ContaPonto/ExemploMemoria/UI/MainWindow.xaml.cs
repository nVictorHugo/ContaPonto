using System;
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

        public MainWindow()
        {
            InitializeComponent();
            // Ao abrir, mostra o que já estiver salvo no banco (dias e ajustes manuais).
            Loaded += async (_, _) => await CarregarDoBancoAsync();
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

        // ------------------------------------------------------------- abrir PDF

        private async void AbrirPdf_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new OpenFileDialog
            {
                Title = "Selecione o espelho de ponto",
                Filter = "Arquivos PDF (*.pdf)|*.pdf"
            };

            if (dialogo.ShowDialog(this) == true)
                await CarregarAsync(dialogo.FileName);
        }

        // ------------------------------------------------------------- configurações

        private void Configuracoes_Click(object sender, RoutedEventArgs e)
        {
            var janela = new JanelaConfiguracao(Configuracao.Carregar()) { Owner = this };
            janela.ShowDialog();
            // O próximo clique em "Importar PDF do NatCorp" já relê a configuração salva.
        }

        // ------------------------------------------------------------- NatCorp RH

        private async void AbrirNatCorp_Click(object sender, RoutedEventArgs e)
        {
            // O endereço do portal não fica no código: vem da tela de Configurações.
            if (string.IsNullOrWhiteSpace(Configuracao.Carregar().NatCorp.Url))
            {
                MessageBox.Show(this,
                    "Informe o endereço do NatCorp em Configurações antes de importar.",
                    "NatCorp RH", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            BtnNatCorp.IsEnabled = false;
            try
            {
                // Credenciais e endereço vêm do appsettings.json (fora do código-fonte).
                var cfg = Configuracao.Carregar().NatCorp;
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
                try
                {
                    await nav.EsperarElementoAsync("#P900_COD_EMPRESA", 15_000);

                    if (!string.IsNullOrWhiteSpace(cfg.Empresa))
                        await nav.Pagina.Locator("#P900_COD_EMPRESA")
                                 .SelectOptionAsync(new SelectOptionValue { Value = cfg.Empresa });

                    if (!string.IsNullOrWhiteSpace(cfg.Matricula))
                        await nav.PreencherAsync("#P900_MATRICULA", cfg.Matricula);

                    if (!string.IsNullOrWhiteSpace(cfg.Senha))
                        await nav.PreencherAsync("#P900_SENHA", cfg.Senha, ocultarNoLog: true);

                    if (!string.IsNullOrWhiteSpace(cfg.Matricula) && !string.IsNullOrWhiteSpace(cfg.Senha))
                        await nav.ClicarAsync("#B142365385170429793868");
                }
                catch (PlaywrightException)
                {
                    // Sem tela de login (provavelmente já logado): segue o fluxo.
                }

                var pdf = await NavegarAteOPdfAsync(nav);
                await CarregarAsync(pdf);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível baixar o espelho automaticamente.\n\n" + ex.Message,
                    "NatCorp RH", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                BtnNatCorp.IsEnabled = true;
            }
        }

        /// <summary>
        /// Passos dentro do RH, depois do login, até baixar o PDF do espelho.
        ///
        /// Na primeira vez faça o login normalmente — a sessão fica salva (criptografada
        /// com DPAPI) e nas próximas execuções o RH já abre logado, indo direto nos cliques.
        ///
        /// Fluxo: menu "Frequência" → tile "Espelho de Ponto" → "Listar Relatório"
        /// (habilita o botão de gerar) → "Gerar Relatório" (dispara o PDF).
        /// </summary>
        private static async Task<string> NavegarAteOPdfAsync(NavegadorPlaywright nav)
        {
            //Login

            // O "Espelho de Ponto" costuma abrir numa NOVA aba e o portal às vezes fecha
            // a aba anterior. Por isso guardamos o contexto agora e, após os cliques,
            // procuramos a aba que de fato contém o botão (em vez de ficar presos na velha).
            var ctx = nav.Pagina.Context;

            // 1) Menu lateral: Frequência
            await nav.ClicarNoTextoAsync("Frequência");

            // 2) Tile "Espelho de Ponto" (pode abrir em nova aba e fechar a atual)
            try
            {
                await nav.ClicarNoTextoAsync("Espelho de Ponto");
            }
            catch (PlaywrightException)
            {
                // A aba anterior pode ter sido fechada ao abrir a nova: seguimos adiante.
            }

            // 3) Acha a aba que contém o "Listar" (a mesma ou a nova) e espera o APEX
            //    terminar de amarrar os Dynamic Actions nela (sinal: apex.da.gEventList).
            //    Sem isso, o clique no "Listar" cai antes do handler existir e não lista.
            var pagina = await EsperarPaginaComAsync(ctx, "#P45_LIST_ESPELHO", 30_000);
            await pagina.BringToFrontAsync();
            await pagina.WaitForFunctionAsync(
                "() => window.apex && apex.da && Array.isArray(apex.da.gEventList)",
                null, new PageWaitForFunctionOptions { Timeout = 30_000 });

            // A página do espelho dispara vários AJAX de inicialização que preenchem itens
            // ocultos (empresa, matrícula, controle de assinatura). Se o "Listar" for clicado
            // antes disso, ele roda "vazio" e não lista. Esperamos a rede ficar ociosa.
            await AssentarAsync(pagina, 20_000);

            // 4) Lista o relatório (AJAX que preenche a grade e habilita o "Gerar").
            await pagina.Locator("#P45_LIST_ESPELHO").First.ClickAsync();

            // 5) Espera o AJAX da listagem terminar (grade preenchida) e o "Gerar" pronto.
            await AssentarAsync(pagina, 30_000);
            await pagina.Locator("#P45_REL_ESPELHO:not([disabled])").First
                .WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 60_000
                });

            // 6) Clica no "Gerar". O sistema gera o PDF e o abre como blob numa NOVA aba
            //    (disposição "inline"), em vez de baixar. Então, no lugar de esperar um
            //    download, capturamos a nova aba e buscamos os bytes do blob.
            var abaBlob = await ctx.RunAndWaitForPageAsync(
                () => pagina.Locator("#P45_REL_ESPELHO").First.ClickAsync(),
                new BrowserContextRunAndWaitForPageOptions { Timeout = 60_000 });

            var urlBlob = abaBlob.Url;
            if (string.IsNullOrEmpty(urlBlob) || !urlBlob.StartsWith("blob:"))
            {
                await abaBlob.WaitForLoadStateAsync();
                urlBlob = abaBlob.Url;
            }

            // O blob foi criado pela página do espelho (createObjectURL), então é nela,
            // mesma origem, que conseguimos lê-lo. Trazemos os bytes em base64.
            var base64 = await pagina.EvaluateAsync<string>(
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
            var destino = Path.Combine(pasta, $"espelho-ponto-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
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
            catch (PlaywrightException)
            {
                // A rede não ficou totalmente ociosa a tempo: seguimos mesmo assim.
            }
        }

        /// <summary>
        /// Procura o seletor em todas as abas abertas do contexto e devolve a primeira
        /// onde ele está visível. Cobre o caso de o espelho abrir numa nova aba.
        /// </summary>
        private static async Task<IPage> EsperarPaginaComAsync(
            IBrowserContext ctx, string seletor, int timeoutMs)
        {
            var limite = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < limite)
            {
                foreach (var pagina in ctx.Pages)
                {
                    if (pagina.IsClosed) continue;
                    try
                    {
                        if (await pagina.Locator(seletor).First.IsVisibleAsync())
                            return pagina;
                    }
                    catch
                    {
                        // Aba navegando/fechando: ignora e tenta na próxima varredura.
                    }
                }
                await Task.Delay(300);
            }
            throw new TimeoutException(
                $"Não encontrei '{seletor}' em nenhuma aba aberta. A tela do espelho chegou a abrir?");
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
                await CarregarAsync(caminho);
        }

        private static string? ObterPdfArrastado(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            var arquivos = (string[])e.Data.GetData(DataFormats.FileDrop);
            return arquivos.FirstOrDefault(a =>
                string.Equals(Path.GetExtension(a), ".pdf", StringComparison.OrdinalIgnoreCase));
        }

        private async Task CarregarAsync(string caminho)
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;

                // Lê o PDF, salva no banco só os dias ainda inexistentes (dias já salvos,
                // com ajustes manuais, ficam intactos) e recarrega o conjunto completo.
                int novos = 0;
                _espelho = await Task.Run(() =>
                {
                    var importado = EspelhoPontoParser.Ler(caminho);
                    novos = _banco.SalvarNovos(importado);
                    return _banco.CarregarTudo();
                });

                AtualizarCabecalho(Path.GetFileName(caminho));
                LblArquivo.ToolTip =
                    $"{caminho}\n{novos} dia(s) novo(s) adicionado(s); dias já salvos foram mantidos.";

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

        // ------------------------------------------------------------- limpar banco

        private void LimparBanco_Click(object sender, RoutedEventArgs e)
        {
            var resposta = MessageBox.Show(this,
                "Isso apaga TODOS os dias e ajustes manuais salvos no banco. Não dá para desfazer.\n\nContinuar?",
                "Limpar banco", MessageBoxButton.YesNo, MessageBoxImage.Warning);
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
                DefinirSaldo(LblSaldoAnterior, 0);
                DefinirSaldo(LblSaldoFinal, 0);

                PainelVazio.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível limpar o banco.\n\n" + ex.Message,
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
            DefinirSaldo(LblSaldoAnterior, anterior);
            DefinirSaldo(LblSaldoFinal, final);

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
            alvo.Foreground = minutos switch
            {
                > 0 => (Brush)FindResource("Positivo"),
                < 0 => (Brush)FindResource("Negativo"),
                _ => Brushes.Black
            };
        }

        private static string Vazio(string texto) => string.IsNullOrWhiteSpace(texto) ? "—" : texto;
    }
}