using SportTrack_Sigdef.Entidades.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Entidades.DTOs.AtletaFederacion
{
    public class AtletaDto
    {
        public int ParticipanteId { get; set; }
        public int IdPersona => ParticipanteId;
        public int? IdClub { get; set; }
        public string Documento { get; set; }
        public DateTime FechaNacimiento { get; set; }
        public EstadoPago EstadoPago { get; set; }
        public DateTime? FechaInicioAfiliacion { get; set; }
        public DateTime? FechaVencimientoAfiliacion { get; set; }
        public bool PerteneceSeleccion { get; set; }
        public CategoriaEdad? Categoria { get; set; }
        public bool BecadoEnard { get; set; }
        public bool BecadoSdn { get; set; }
        public decimal MontoBeca { get; set; }
        public bool PresentoAptoMedico { get; set; }
        public DateTime? FechaAptoMedico { get; set; }
        public DateTime? FechaVencimientoApto { get; set; }
        public EstadoFichaje EstadoFichaje { get; set; }

        public DateTime FechaCreacion { get; set; }
        public string? Nombre { get; set; }
        public string? Apellido { get; set; }
        public string? NombrePersona { get; set; }
        public string? NombreClub { get; set; }
    }
}
