using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Entidades.Entidades
{
    public class Federacion
    {
        [Key]
        public int IdFederacion { get; set; }
        
        public string? Sigla { get; set; }
        public bool Activo { get; set; } = true;

        [Required, MaxLength(100)]
        public string Nombre { get; set; } = string.Empty;

        [Required, MaxLength(20)]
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

        // Configuración personalizable por federación (etiquetas de becas)
        [MaxLength(60)]
        public string NombreBeca1 { get; set; } = "ENARD";

        [MaxLength(60)]
        public string NombreBeca2 { get; set; } = "SDN";

        // Tarifas configurables por federación (fichaje por atleta y afiliación de club)
        public decimal TarifaAtleta { get; set; } = 0m;
        public decimal TarifaClub { get; set; } = 0m;

        // Vigencia de afiliaciones. Modo: 0 = sin vencimiento, 1 = período desde el pago, 2 = fecha anual fija.
        public int VigenciaClubModo { get; set; } = 0;
        public int VigenciaClubCantidad { get; set; } = 12;
        [MaxLength(10)]
        public string VigenciaClubUnidad { get; set; } = "meses";
        public int VigenciaClubDia { get; set; } = 31;
        public int VigenciaClubMes { get; set; } = 12;

        public int VigenciaAtletaModo { get; set; } = 0;
        public int VigenciaAtletaCantidad { get; set; } = 12;
        [MaxLength(10)]
        public string VigenciaAtletaUnidad { get; set; } = "meses";
        public int VigenciaAtletaDia { get; set; } = 31;
        public int VigenciaAtletaMes { get; set; } = 12;

        public virtual ICollection<DelegadoFederacionClub> DelegadosClub { get; set; } = new List<DelegadoFederacionClub>();
        public virtual ICollection<Club> Clubes { get; set; } = new List<Club>();
        public virtual ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
        public virtual ICollection<Evento> Eventos { get; set; } = new List<Evento>();
        public virtual ICollection<AtletaFederacion> AtletasFederados { get; set; } = new List<AtletaFederacion>();
        public virtual ICollection<EntrenadorFederacion> Entrenadores { get; set; } = new List<EntrenadorFederacion>();

        // SaaS Plan
        public int? PlanSaaSId { get; set; }
        public PlanSaaS? PlanSaaS { get; set; }

        public DateTime? FechaAltaPlan { get; set; }
        public DateTime? FechaVencimientoPlan { get; set; }
        public string? FrecuenciaPago { get; set; } // "Mensual", "Anual"
        public bool BloqueadaPorFaltaDePago { get; set; } = false;
    }
}
