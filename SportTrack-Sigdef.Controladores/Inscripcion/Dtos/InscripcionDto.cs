using System;
using System.Collections.Generic;

namespace SportTrack_Sigdef.Controladores.Inscripcion.Dtos
{
    public class InscripcionDto
    {
        public int Id { get; set; }
        public int EventoPruebaId { get; set; }
        public int? ParticipanteId { get; set; }
        public string? ParticipanteNombreCompleto { get; set; }
        public string? ClubNombre { get; set; }
        public string? ClubSigla { get; set; }
        public DateTime FechaInscripcion { get; set; }
        public string NumeroCompetidor { get; set; } = string.Empty;
        public bool EsCabezaDeSerie { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool Pagado { get; set; }
        public int? ClubId { get; set; }
        public int? ParticipanteClubId { get; set; }
        public int? EventoId { get; set; }
        public string? EventoNombre { get; set; }
        public DateTime? FechaEvento { get; set; }
        public string? PruebaNombre { get; set; }
        /// <summary>Categoría de la prueba (para filtrar reemplazos).</summary>
        public int? CategoriaId { get; set; }
        /// <summary>Sexo de la prueba (1 Masc, 2 Fem, 3 Mixto).</summary>
        public int? SexoId { get; set; }

        /// <summary>Carreras del cronograma donde está asignado el bote.</summary>
        public ICollection<InscripcionCarreraDto> Carreras { get; set; } = new List<InscripcionCarreraDto>();

        public ICollection<InscripcionTripulanteDto> Tripulantes { get; set; } = new List<InscripcionTripulanteDto>();
    }

    public class InscripcionCarreraDto
    {
        public int FaseId { get; set; }
        public int NumeroPrueba { get; set; }
        public string NombreFase { get; set; } = string.Empty;
        public DateTime? FechaHoraProgramada { get; set; }
    }

    public class InscripcionTripulanteDto
    {
        public int Id { get; set; }
        public int ParticipanteId { get; set; }
        public string? ParticipanteNombreCompleto { get; set; }
        public int? PosicionEnBote { get; set; }
    }
}
