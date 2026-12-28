using SportTrack_Sigdef.Entidades.Enums;
using System;
using System.Collections.Generic;

namespace SportTrack_Sigdef.Entidades.DTOs.AtletaFederacion
{
    public class AtletaListDto
    {
        public int ParticipanteId { get; set; }
        public int IdPersona => ParticipanteId;
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public string NombrePersona { get; set; } = "";
        public string? Documento { get; set; }
        public DateTime FechaNacimiento { get; set; }
        public int? Edad { get; set; }
        public int? IdClub { get; set; }
        public string? NombreClub { get; set; }
        public CategoriaEdad? Categoria { get; set; }
        /// <summary>FK al catálogo compartido (misma fuente que SportTrack /participantes).</summary>
        public int? CategoriaId { get; set; }
        /// <summary>Nombre de categoría desde catalogos.Categorias.</summary>
        public string? CategoriaNombre { get; set; }
        public bool PerteneceSeleccion { get; set; }
        public EstadoPago EstadoPago { get; set; }
        public DateTime? FechaInicioAfiliacion { get; set; }
        public DateTime? FechaVencimientoAfiliacion { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public int? CantidadDocumentos { get; set; }
        public TutorListDto? TutorInfo { get; set; }

        public EstadoFichaje EstadoFichaje { get; set; }
        public bool PresentoAptoMedico { get; set; }
        public DateTime? FechaVencimientoApto { get; set; }
        public bool EstaHabilitado { get; set; }
        public string EstadoHabilitacion { get; set; } = "NoHabilitado";
        public string EstadoApto { get; set; } = "Faltante";
        public List<string> MotivosBloqueo { get; set; } = new();

        public bool EsDelegado { get; set; }
        public bool EsTutor { get; set; }
        public bool EsEntrenador { get; set; }
        public bool DadoDeBaja => EstadoFichaje == EstadoFichaje.Baja;
    }

    public class TutorListDto
    {
        public int ParticipanteId { get; set; }
        public int IdPersona => ParticipanteId;
        public string? Nombre { get; set; }
        public string? Apellido { get; set; }
        public string? Documento { get; set; }
        public string? Telefono { get; set; }
    }
}
