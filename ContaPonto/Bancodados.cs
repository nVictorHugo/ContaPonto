using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ContaPonto.Models;
using Microsoft.Data.Sqlite;

namespace ContaPonto.Services
{
    /// <summary>
    /// Guarda os dias de ponto num SQLite local para que os ajustes manuais e os dias
    /// já importados sobrevivam entre sessões e entre novas importações.
    ///
    /// Regra de importação: cada dia é identificado pela data. Ao importar um PDF novo,
    /// <see cref="SalvarNovos"/> só insere dias que ainda não existem no banco — dias já
    /// salvos (com ou sem ajuste manual) NÃO são tocados. Para começar do zero, use
    /// <see cref="Limpar"/>.
    /// </summary>
    public sealed class BancoDados
    {
        private readonly string _stringConexao;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public BancoDados(string? caminho = null)
        {
            caminho ??= CaminhoPadrao();
            Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
            _stringConexao = new SqliteConnectionStringBuilder { DataSource = caminho }.ToString();
            Inicializar();
        }

        public static string CaminhoPadrao() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ContaPonto", "contaponto.db");

        private SqliteConnection Abrir()
        {
            var conexao = new SqliteConnection(_stringConexao);
            conexao.Open();
            return conexao;
        }

        private void Inicializar()
        {
            using var conexao = Abrir();
            using var cmd = conexao.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS dias (
                    data             TEXT PRIMARY KEY,   -- yyyy-MM-dd
                    dia_semana       TEXT NOT NULL,
                    feriado          INTEGER NOT NULL,
                    jornada_prevista TEXT NOT NULL,       -- 'HH:mm,HH:mm,...'
                    batidas_pdf      TEXT NOT NULL,       -- batidas lidas do PDF
                    batidas_manual   TEXT                 -- NULL = sem ajuste manual
                );
                CREATE TABLE IF NOT EXISTS meta (
                    chave TEXT PRIMARY KEY,
                    valor TEXT
                );";
            cmd.ExecuteNonQuery();
        }

        // ------------------------------------------------------------ importação

        /// <summary>
        /// Insere no banco apenas os dias ainda inexistentes (INSERT OR IGNORE pela data)
        /// e atualiza os dados de cabeçalho (nome, período, saldo anterior...).
        /// Dias já salvos ficam intactos, preservando ajustes manuais.
        /// Retorna quantos dias novos foram inseridos.
        /// </summary>
        public int SalvarNovos(EspelhoPonto espelho)
        {
            using var conexao = Abrir();
            using var transacao = conexao.BeginTransaction();

            int inseridos;
            using (var cmd = conexao.CreateCommand())
            {
                cmd.Transaction = transacao;
                cmd.CommandText = @"
                    INSERT OR IGNORE INTO dias
                        (data, dia_semana, feriado, jornada_prevista, batidas_pdf, batidas_manual)
                    VALUES (@data, @dia, @feriado, @prevista, @pdf, NULL);";

                var pData = cmd.CreateParameter(); pData.ParameterName = "@data"; cmd.Parameters.Add(pData);
                var pDia = cmd.CreateParameter(); pDia.ParameterName = "@dia"; cmd.Parameters.Add(pDia);
                var pFer = cmd.CreateParameter(); pFer.ParameterName = "@feriado"; cmd.Parameters.Add(pFer);
                var pPrev = cmd.CreateParameter(); pPrev.ParameterName = "@prevista"; cmd.Parameters.Add(pPrev);
                var pPdf = cmd.CreateParameter(); pPdf.ParameterName = "@pdf"; cmd.Parameters.Add(pPdf);

                inseridos = 0;
                foreach (var dia in espelho.Dias)
                {
                    pData.Value = Chave(dia.Data);
                    pDia.Value = dia.DiaSemana;
                    pFer.Value = dia.Feriado ? 1 : 0;
                    pPrev.Value = Csv(dia.JornadaPrevista);
                    pPdf.Value = Csv(dia.Batidas);
                    inseridos += cmd.ExecuteNonQuery();
                }
            }

            GravarMeta(conexao, transacao, espelho);
            transacao.Commit();
            return inseridos;
        }

        /// <summary>Grava/atualiza o ajuste manual de um dia (NULL desfaz o ajuste).</summary>
        public void SalvarAjusteManual(DateOnly data, IReadOnlyList<TimeOnly>? batidasManual)
        {
            using var conexao = Abrir();
            using var cmd = conexao.CreateCommand();
            cmd.CommandText = "UPDATE dias SET batidas_manual = @manual WHERE data = @data;";
            cmd.Parameters.AddWithValue("@data", Chave(data));
            cmd.Parameters.AddWithValue("@manual",
                batidasManual is null ? DBNull.Value : Csv(batidasManual));
            cmd.ExecuteNonQuery();
        }

        // ------------------------------------------------------------ leitura

        /// <summary>Monta um espelho com TODOS os dias e o cabeçalho salvos no banco.</summary>
        public EspelhoPonto CarregarTudo()
        {
            using var conexao = Abrir();
            var espelho = LerMeta(conexao);

            using var cmd = conexao.CreateCommand();
            cmd.CommandText = @"
                SELECT data, dia_semana, feriado, jornada_prevista, batidas_pdf, batidas_manual
                FROM dias ORDER BY data;";

            using var leitor = cmd.ExecuteReader();
            while (leitor.Read())
            {
                var data = DateOnly.ParseExact(leitor.GetString(0), "yyyy-MM-dd", Inv);
                var dia = new DiaPonto
                {
                    Data = data,
                    DiaSemana = leitor.GetString(1),
                    Feriado = leitor.GetInt32(2) != 0,
                    JornadaPrevista = Horarios(leitor.GetString(3)),
                    Batidas = Horarios(leitor.GetString(4))
                };

                if (!leitor.IsDBNull(5))
                    dia.DefinirBatidasManual(Horarios(leitor.GetString(5)));

                espelho.Dias.Add(dia);
            }

            return espelho;
        }

        /// <summary>Quantidade de dias guardados (0 = banco vazio).</summary>
        public int ContarDias()
        {
            using var conexao = Abrir();
            using var cmd = conexao.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dias;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        /// <summary>Apaga todos os dias e o cabeçalho.</summary>
        public void Limpar()
        {
            using var conexao = Abrir();
            using var cmd = conexao.CreateCommand();
            cmd.CommandText = "DELETE FROM dias; DELETE FROM meta;";
            cmd.ExecuteNonQuery();
        }

        // ------------------------------------------------------------ meta (cabeçalho)

        private static void GravarMeta(SqliteConnection conexao, SqliteTransaction transacao, EspelhoPonto e)
        {
            void Set(string chave, string? valor)
            {
                using var cmd = conexao.CreateCommand();
                cmd.Transaction = transacao;
                cmd.CommandText = @"
                    INSERT INTO meta (chave, valor) VALUES (@c, @v)
                    ON CONFLICT(chave) DO UPDATE SET valor = excluded.valor;";
                cmd.Parameters.AddWithValue("@c", chave);
                cmd.Parameters.AddWithValue("@v", (object?)valor ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            Set("nome", e.Nome);
            Set("periodo", e.Periodo);
            Set("emissao", e.DataEmissao?.ToString("yyyy-MM-dd", Inv));
            Set("admissao", e.Admissao?.ToString("yyyy-MM-dd", Inv));
            Set("saldo_bh_anterior", e.SaldoBhAnteriorMinutos?.ToString(Inv));
        }

        private static EspelhoPonto LerMeta(SqliteConnection conexao)
        {
            var dados = new Dictionary<string, string?>();
            using (var cmd = conexao.CreateCommand())
            {
                cmd.CommandText = "SELECT chave, valor FROM meta;";
                using var leitor = cmd.ExecuteReader();
                while (leitor.Read())
                    dados[leitor.GetString(0)] = leitor.IsDBNull(1) ? null : leitor.GetString(1);
            }

            var espelho = new EspelhoPonto
            {
                Nome = dados.GetValueOrDefault("nome") ?? "",
                Periodo = dados.GetValueOrDefault("periodo") ?? ""
            };

            if (DateOnly.TryParseExact(dados.GetValueOrDefault("emissao"), "yyyy-MM-dd", Inv,
                    DateTimeStyles.None, out var emissao))
                espelho.DataEmissao = emissao;

            if (DateOnly.TryParseExact(dados.GetValueOrDefault("admissao"), "yyyy-MM-dd", Inv,
                    DateTimeStyles.None, out var admissao))
                espelho.Admissao = admissao;

            if (int.TryParse(dados.GetValueOrDefault("saldo_bh_anterior"), NumberStyles.Integer, Inv,
                    out var saldo))
                espelho.SaldoBhAnteriorMinutos = saldo;

            return espelho;
        }

        // ------------------------------------------------------------ auxiliares

        private static string Chave(DateOnly data) => data.ToString("yyyy-MM-dd", Inv);

        private static string Csv(IEnumerable<TimeOnly> horarios) =>
            string.Join(",", horarios.Select(t => t.ToString("HH:mm", Inv)));

        private static List<TimeOnly> Horarios(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return new List<TimeOnly>();
            return csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => TimeOnly.ParseExact(p, "HH:mm", Inv))
                .ToList();
        }
    }
}
