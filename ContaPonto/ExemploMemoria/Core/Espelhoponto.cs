using System;
using System.Collections.Generic;

namespace ContaPonto.Models
{
    /// <summary>Dados gerais do espelho de ponto e a lista de dias lidos do PDF.</summary>
    public class EspelhoPonto
    {
        public string Nome { get; set; } = "";
        public string Periodo { get; set; } = "";
        public DateOnly? DataEmissao { get; set; }
        public DateOnly? Admissao { get; set; }

        /// <summary>Saldo de banco de horas anterior informado no PDF, em minutos.</summary>
        public int? SaldoBhAnteriorMinutos { get; set; }

        public List<DiaPonto> Dias { get; set; } = new();
    }
}