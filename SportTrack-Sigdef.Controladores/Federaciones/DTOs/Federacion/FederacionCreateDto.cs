using System.ComponentModel.DataAnnotations;

namespace SportTrack_Sigdef.Entidades.DTOs.Federacion
{
    public class FederacionCreateDto
    {
        [Required, MaxLength(100)]
        public string Nombre { get; set; } = string.Empty;

        [MaxLength(20)]
        public string Cuit { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Email { get; set; } = string.Empty;

        [MaxLength(20)]
        public string Telefono { get; set; } = string.Empty;

        [MaxLength(200)]
        public string Direccion { get; set; } = string.Empty;

        [MaxLength(100)]
        public string BancoNombre { get; set; } = string.Empty;

        [MaxLength(50)]
        public string TipoCuenta { get; set; } = string.Empty;

        [MaxLength(50)]
        public string NumeroCuenta { get; set; } = string.Empty;

        [MaxLength(100)]
        public string TitularCuenta { get; set; } = string.Empty;

        [MaxLength(100)]
        public string EmailCobro { get; set; } = string.Empty;

        // Configuración personalizable por federación (opcional en PUT para no pisar si no se envía)
        [MaxLength(60)]
        public string? NombreBeca1 { get; set; }

        [MaxLength(60)]
        public string? NombreBeca2 { get; set; }

        public decimal? TarifaAtleta { get; set; }
        public decimal? TarifaClub { get; set; }

        // SaaS fields
        public int? PlanSaaSId { get; set; }
        public DateTime? FechaAltaPlan { get; set; }
        public DateTime? FechaVencimientoPlan { get; set; }
        public string? FrecuenciaPago { get; set; }
        public bool? BloqueadaPorFaltaDePago { get; set; }
    }
}
