using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContaPonto.Services
{
    /// <summary>Credenciais e endereço do NatCorp RH, lidos do appsettings.json.</summary>
    public sealed class ConfiguracaoNatCorp
    {
        public string Url { get; set; } = "";
        public string Empresa { get; set; } = "";
        public string Matricula { get; set; } = "";
        public string Senha { get; set; } = "";
    }

    /// <summary>Como a importação trata os dias que já estão no banco.</summary>
    public sealed class ConfiguracaoImportacao
    {
        /// <summary>
        /// true (padrão): o "Baixar do NatCorp" atualiza batidas e feriados dos dias já
        /// salvos. A jornada registrada de cada dia e os ajustes manuais são mantidos.
        /// false: só acrescenta os dias que ainda não existem.
        /// </summary>
        public bool SobrescreverNatCorp { get; set; } = true;
    }

    /// <summary>Aparência da tela.</summary>
    public sealed class ConfiguracaoAparencia
    {
        /// <summary>Sistema (padrão: segue o Windows), Claro ou Escuro. Gravado como texto.</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<TemaApp>))]
        public TemaApp Tema { get; set; } = TemaApp.Sistema;
    }

    /// <summary>
    /// Configuração do app. É gravada no perfil do usuário (LocalAppData) pela janela de
    /// configurações, sem precisar editar arquivo à mão. Na primeira vez, se ainda não
    /// houver arquivo do usuário, usa o appsettings.json distribuído junto do executável.
    /// </summary>
    public sealed class Configuracao
    {
        public ConfiguracaoNatCorp NatCorp { get; set; } = new();
        public ConfiguracaoImportacao Importacao { get; set; } = new();
        public ConfiguracaoAparencia Aparencia { get; set; } = new();

        private static readonly JsonSerializerOptions OpcoesLeitura = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly JsonSerializerOptions OpcoesGravacao = new()
        {
            WriteIndented = true
        };

        /// <summary>Arquivo gravável, no perfil do usuário do Windows.</summary>
        public static string CaminhoUsuario => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ContaPonto", "appsettings.json");

        /// <summary>Arquivo semente, ao lado do executável (somente leitura).</summary>
        private static string CaminhoBase => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

        /// <summary>
        /// Lê a configuração: primeiro a do usuário; se não existir, a distribuída com o app.
        /// Se nada for encontrado ou o JSON estiver inválido, devolve uma configuração vazia.
        /// </summary>
        public static Configuracao Carregar()
        {
            foreach (var caminho in new[] { CaminhoUsuario, CaminhoBase })
            {
                try
                {
                    if (!File.Exists(caminho)) continue;
                    var cfg = JsonSerializer.Deserialize<Configuracao>(File.ReadAllText(caminho), OpcoesLeitura);
                    if (cfg != null) return cfg;
                }
                catch (Exception)
                {
                    // Arquivo inválido ou sem permissão: tenta o próximo.
                }
            }
            return new Configuracao();
        }

        /// <summary>Grava a configuração no perfil do usuário.</summary>
        public void Salvar()
        {
            var caminho = CaminhoUsuario;
            Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
            File.WriteAllText(caminho, JsonSerializer.Serialize(this, OpcoesGravacao));
        }
    }
}
