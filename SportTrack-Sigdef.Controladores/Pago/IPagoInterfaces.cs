using Microsoft.AspNetCore.Http;
using SportTrack_Sigdef.Controladores.Pago.Dtos;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controladores.Pago
{
    public interface IPagoService
    {
        Task<IEnumerable<PagoDto>> GetHistorialPagosAsync(int? fedId, string? role);
        Task<PagoDto> RegistrarPagoAsync(RegistrarPagoDto dto, string registradoPor);
        Task<bool> ToggleClubPagoStatusAsync(int clubId, bool alDia);
        Task<bool> ToggleAtletaPagoStatusAsync(int participanteId, bool alDia);
        Task<bool> ToggleInscripcionPagoStatusAsync(int inscripcionId, bool pagado);
        Task<bool> SetSolicitudPagoPendienteAsync(int clubId, bool pendiente);
        Task<bool> EliminarPagoAsync(int pagoId, string eliminadoPor);
        Task<int> EliminarPagosAsync(IEnumerable<int> pagoIds, string eliminadoPor);

        // Avisos de pago enviados por clubes a la federación
        Task<IEnumerable<AvisoPagoDto>> GetAvisosPagoAsync(int? fedId, int? clubId, string? role);
        Task<AvisoPagoDto> CrearAvisoPagoAsync(CrearAvisoPagoDto dto, int clubId, int? usuarioId, string username, string sistemaOrigen, IFormFile? comprobante = null);
        Task<AvisoPagoDto> AprobarAvisoPagoAsync(int avisoId, int? scopedFedId, bool isGlobalAdmin, string revisadoPor, int? revisorUsuarioId, string sistemaOrigen);
        Task<AvisoPagoDto> RechazarAvisoPagoAsync(int avisoId, string motivo, int? scopedFedId, bool isGlobalAdmin, string revisadoPor, int? revisorUsuarioId, string sistemaOrigen);
    }
}
