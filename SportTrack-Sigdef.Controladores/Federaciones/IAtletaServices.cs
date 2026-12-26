using Microsoft.AspNetCore.Mvc;
using SIGDEF.DTOs;
using SportTrack_Sigdef.Entidades.DTOs.AtletaFederacion;
using SportTrack_Sigdef.Entidades.DTOs.Base;
using SportTrack_Sigdef.Entidades.Enums;

namespace SportTrack_Sigdef.Controladores.Federaciones
{
    public interface IAtletaServices
    {
        Task<IActionResult> DeleteAtleta(int id);
        Task<ActionResult<AtletaDetailDto>> GetAtleta(int id);
        Task<ActionResult<IEnumerable<AtletaDetailDto>>> GetAtletas(bool incluirDadosDeBaja = false);
        Task<ActionResult<IEnumerable<AtletaDetailDto>>> GetAtletasByClub(int clubId, bool incluirDadosDeBaja = false);
        Task<ActionResult<PagedResponseDto<AtletaListDto>>> GetAtletasPaginadosAsync(PaginationParamsDto parameters, bool incluirDadosDeBaja = false);
        Task<ActionResult<AtletaDto>> PostAtleta(AtletaCreateDto atletaCreateDto);
        Task<ActionResult<AtletaDto>> PostAtletaFull(AtletaFullCreateDto atletaFullCreateDto);
        Task<IActionResult> PutAtleta(int id, AtletaCreateDto atletaCreateDto);
        Task<IActionResult> LiberarAtleta(int id);
        Task<IActionResult> DejarDeSerAtleta(int id);

        Task<ActionResult<IEnumerable<AtletaDetailDto>>> GetFichajesPendientes(EstadoFichaje? estado = null);
        Task<IActionResult> AprobarFichaje(int id);
        Task<IActionResult> ObservarFichaje(int id, FichajeRevisionRequestDto dto);
        Task<IActionResult> RechazarFichaje(int id, FichajeRevisionRequestDto dto);
        Task<ActionResult<IEnumerable<FichajeHistorialDto>>> GetHistorialFichaje(int id);

        Task<ActionResult<IEnumerable<PadronAtletaDto>>> GetPadron(PadronFiltroDto filtro);
        Task<ActionResult<ReporteAdminResumenDto>> GetReporteResumen();
    }
}
