using System;

namespace SportTrack_Sigdef.Entidades.Entidades
{
    /// <summary>Cobro único por atleta y evento, independiente de la cantidad de pruebas.</summary>
    public class CobroEvento
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public Evento Evento { get; set; } = null!;
        public int ParticipanteId { get; set; }
        public Participante Participante { get; set; } = null!;
        public decimal Monto { get; set; }
        public bool Pagado { get; set; }
        public decimal? MontoPagado { get; set; }
        public DateTime FechaGeneracion { get; set; } = DateTime.UtcNow;
        public DateTime? FechaPago { get; set; }
        /// <summary>El atleta mantiene al menos una inscripción en el evento.</summary>
        public bool Activo { get; set; } = true;
    }
}
