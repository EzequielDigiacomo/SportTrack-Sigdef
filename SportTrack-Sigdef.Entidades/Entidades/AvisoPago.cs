using System;
using System.ComponentModel.DataAnnotations;

namespace SportTrack_Sigdef.Entidades.Entidades
{
    public class AvisoPago
    {
        [Key]
        public int Id { get; set; }

        public int IdFederacion { get; set; }
        public Federacion? Federacion { get; set; }

        public int IdClub { get; set; }
        public Club? Club { get; set; }

        public int? EnviadoPorUsuarioId { get; set; }

        [MaxLength(120)]
        public string EnviadoPor { get; set; } = string.Empty;

        public bool IncluyeAfiliacionClub { get; set; }

        /// <summary>Lista JSON de ParticipanteId de los atletas incluidos en el aviso.</summary>
        public string AtletasIdsJson { get; set; } = "[]";

        public decimal MontoInformado { get; set; }

        [Required, MaxLength(80)]
        public string MedioPago { get; set; } = string.Empty;

        [Required, MaxLength(120)]
        public string Referencia { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Notas { get; set; }

        /// <summary>0 = Pendiente, 1 = Aprobado, 2 = Rechazado</summary>
        public int Estado { get; set; } = 0;

        public DateTime FechaEnvio { get; set; } = DateTime.UtcNow;
        public DateTime? FechaRevision { get; set; }

        [MaxLength(120)]
        public string? RevisadoPor { get; set; }

        [MaxLength(500)]
        public string? MotivoRechazo { get; set; }

        public string? ComprobanteUrl { get; set; }

        [MaxLength(300)]
        public string? ComprobantePublicId { get; set; }

        [MaxLength(260)]
        public string? ComprobanteNombre { get; set; }

        [MaxLength(100)]
        public string? ComprobanteContentType { get; set; }
    }
}
