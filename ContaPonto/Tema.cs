using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ContaPonto.Services;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;

namespace ContaPonto
{
    /// <summary>Aparência escolhida nas configurações.</summary>
    public enum TemaApp
    {
        /// <summary>Segue o modo de cor dos apps do Windows (claro ou escuro).</summary>
        Sistema,
        Claro,
        Escuro
    }

    /// <summary>
    /// Troca o app entre o tema claro e o escuro: o tema base do Material Design, as cores
    /// próprias do app (Temas/Cores*.xaml) e a barra de título das janelas abertas.
    /// </summary>
    public static class Tema
    {
        private const string PastaCores = "Temas/";

        /// <summary>Tema pedido pelo usuário (pode ser "Sistema").</summary>
        public static TemaApp Escolhido { get; private set; } = TemaApp.Sistema;

        /// <summary>true quando a tela está no escuro agora.</summary>
        public static bool EstaEscuro { get; private set; }

        /// <summary>Avisa quando a aparência muda (ex.: trocar o ícone do botão).</summary>
        public static event Action? Mudou;

        private static bool _acompanhandoWindows;

        /// <summary>Aplica o tema salvo. Chamar uma vez, antes de abrir a primeira janela.</summary>
        public static void Iniciar()
        {
            Aplicar(Configuracao.Carregar().Aparencia.Tema);
        }

        /// <summary>Aplica e grava o tema escolhido.</summary>
        public static void Escolher(TemaApp tema)
        {
            Aplicar(tema);
            var cfg = Configuracao.Carregar();
            cfg.Aparencia.Tema = tema;
            cfg.Salvar();
        }

        /// <summary>Alterna entre claro e escuro (sai do "Sistema", se estiver nele).</summary>
        public static void Alternar() => Escolher(EstaEscuro ? TemaApp.Claro : TemaApp.Escuro);

        /// <summary>Aplica o tema na tela, sem gravar (quem chama grava a configuração).</summary>
        public static void Aplicar(TemaApp tema)
        {
            Escolhido = tema;
            EstaEscuro = tema switch
            {
                TemaApp.Escuro => true,
                TemaApp.Claro => false,
                _ => WindowsEstaEscuro()
            };

            // "Sistema": acompanha a troca de modo no Windows com o app aberto.
            if (tema == TemaApp.Sistema && !_acompanhandoWindows)
            {
                SystemEvents.UserPreferenceChanged += PreferenciaDoWindowsMudou;
                _acompanhandoWindows = true;
            }

            // Tema base do Material Design (fundo, cartões, textos, tabela, botões).
            var paleta = new PaletteHelper();
            var tm = paleta.GetTheme();
            tm.SetBaseTheme(EstaEscuro ? BaseTheme.Dark : BaseTheme.Light);
            paleta.SetTheme(tm);

            // Cores próprias do app: troca o dicionário claro pelo escuro (ou o contrário).
            var dicionarios = Application.Current.Resources.MergedDictionaries;
            var atual = dicionarios.FirstOrDefault(d =>
                d.Source?.OriginalString.Contains(PastaCores, StringComparison.OrdinalIgnoreCase) == true);
            var novo = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/{PastaCores}{(EstaEscuro ? "CoresEscuras" : "CoresClaras")}.xaml")
            };
            if (atual is null) dicionarios.Add(novo);
            else dicionarios[dicionarios.IndexOf(atual)] = novo;

            foreach (Window janela in Application.Current.Windows)
                AjustarBarraDeTitulo(janela);

            Mudou?.Invoke();
        }

        private static void PreferenciaDoWindowsMudou(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General || Escolhido != TemaApp.Sistema) return;
            if (WindowsEstaEscuro() == EstaEscuro) return;
            Application.Current?.Dispatcher.BeginInvoke(() => Aplicar(TemaApp.Sistema));
        }

        /// <summary>Lê no registro se o Windows está com os apps no modo escuro.</summary>
        private static bool WindowsEstaEscuro()
        {
            try
            {
                using var chave = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return chave?.GetValue("AppsUseLightTheme") is int claro && claro == 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------- barra de título

        /// <summary>
        /// Deixa a barra de título da janela no tema atual. A barra é do Windows, não do WPF;
        /// chamar no construtor de cada janela.
        /// </summary>
        public static void Acompanhar(Window janela)
        {
            janela.SourceInitialized += (_, _) => AjustarBarraDeTitulo(janela);
        }

        private static void AjustarBarraDeTitulo(Window janela)
        {
            var hwnd = new WindowInteropHelper(janela).Handle;
            if (hwnd == IntPtr.Zero) return; // ainda não foi criada: o SourceInitialized cuida
            int escuro = EstaEscuro ? 1 : 0;
            // Windows 11 e Windows 10 20H1+. Em versões antigas a chamada só falha, sem efeito.
            _ = DwmSetWindowAttribute(hwnd, DwmUsarModoEscuro, ref escuro, sizeof(int));
        }

        private const int DwmUsarModoEscuro = 20; // DWMWA_USE_IMMERSIVE_DARK_MODE

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);
    }
}
