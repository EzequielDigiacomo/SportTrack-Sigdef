using System;
using System.Collections.Generic;

namespace SportTrack_Sigdef.Controladores.Pago.Dtos
{
    public class PagoDto
    {
        public int Id { get; set; }
        public string TipoPago { get; set; } = string.Empty;
        public int? ClubId { get; set; }
        public string? ClubNombre { get; set; }
        public int? ParticipanteId { get; set; }
        public string? ParticipanteNombre { get; set; }
        public int? ParticipanteClubId { get; set; }
        public string? ParticipanteClubNombre { get; set; }
        public int? InscripcionId { get; set; }
        public string? EventoNombre { get; set; }
        public string? PruebaNombre { get; set; }
        
        public decimal Monto { get; set; }
        public DateTime FechaPago { get; set; }
        public string? Referencia { get; set; }
        public string? RegistradoPor { get; set; }
        public string? Notas { get; set; }
        public int? AvisoPagoId { get; set; }
        public string? ComprobanteUrl { get; set; }
        public string? ComprobanteNombre { get; set; }
    }

    public class RegistrarPagoDto
    {
        public string TipoPago { get; set; } = string.Empty; // "ClubAfiliacion", "AtletaAfiliacion", "InscripcionEvento"
        public int? ClubId { get; set; }
        public int? ParticipanteId { get; set; }
        public int? InscripcionId { get; set; }
        public decimal Monto { get; set; }
        public string? Referencia { get; set; }
        public string? Notas { get; set; }
    }

    public class AvisoPagoAtletaDto
    {
        public int ParticipanteId { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string Documento { get; set; } = string.Empty;
        public int EstadoPagoActual { get; set; }
    }

    public class AvisoPagoDto
    {
        public int Id { get; set; }
        public int IdFederacion { get; set; }
        public int IdClub { get; set; }
        public string ClubNombre { get; set; } = string.Empty;
        public string EnviadoPor { get; set; } = string.Empty;
        public bool IncluyeAfiliacionClub { get; set; }
        public List<AvisoPagoAtletaDto> Atletas { get; set; } = new();
        public int CantidadAtletas { get; set; }
        public decimal MontoInformado { get; set; }
        public string MedioPago { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public string? Notas { get; set; }
        public int Estado { get; set; } // 0 = Pendiente, 1 = Aprobado, 2 = Rechazado
        public string EstadoLabel { get; set; } = "Pendiente";
        public DateTime FechaEnvio { get; set; }
        public DateTime? FechaRevision { get; set; }
        public string? RevisadoPor { get; set; }
        public string? MotivoRechazo { get; set; }
        public string? ComprobanteUrl { get; set; }
        public string? ComprobanteNombre { get; set; }
        public string? ComprobanteContentType { get; set; }
    }

    public class CrearAvisoPagoDto
    {
        public bool IncluyeAfiliacionClub { get; set; }
        public List<int> AtletasIds { get; set; } = new();
        public decimal MontoInformado { get; set; }
        public string MedioPago { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public string? Notas { get; set; }
    }

    public class RevisarAvisoPagoDto
    {
        public string? Motivo { get; set; }
    }
}
