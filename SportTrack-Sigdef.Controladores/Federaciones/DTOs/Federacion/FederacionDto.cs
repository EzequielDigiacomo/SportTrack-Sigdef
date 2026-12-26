using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Entidades.DTOs.Federacion
{
    public class FederacionDto
    {
        public int IdFederacion { get; set; }
        public string? Sigla { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Cuit { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public string Direccion { get; set; } = string.Empty;
        public string BancoNombre { get; set; } = string.Empty;
        public string TipoCuenta { get; set; } = string.Empty;
        public string NumeroCuenta { get; set; } = string.Empty;
        public string TitularCuenta { get; set; } = string.Empty;
        public string EmailCobro { get; set; } = string.Empty;

        // Configuración personalizable por federación
        public string NombreBeca1 { get; set; } = "ENARD";
        public string NombreBeca2 { get; set; } = "SDN";
        public decimal TarifaAtleta { get; set; }
        public decimal TarifaClub { get; set; }

        // SaaS Properties
        public int? PlanSaaSId { get; set; }
        public DateTime? FechaAltaPlan { get; set; }
        public DateTime? FechaVencimientoPlan { get; set; }
        public string? FrecuenciaPago { get; set; }
        public bool BloqueadaPorFaltaDePago { get; set; }
        public bool Activo { get; set; }
    }
}
