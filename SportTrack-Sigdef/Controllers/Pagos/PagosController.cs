using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SportTrack_Sigdef.Controladores.Pago;
using SportTrack_Sigdef.Controladores.Pago.Dtos;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controllers.Pagos
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class PagosController : ControllerBase
    {
        private readonly IPagoService _pagoService;

        public PagosController(IPagoService pagoService)
        {
            _pagoService = pagoService;
        }

        [HttpGet("historial")]
        public async Task<ActionResult<IEnumerable<PagoDto>>> GetHistorial([FromQuery] int? idFederacion = null)
        {
            var role = User.FindFirst(ClaimTypes.Role)?.Value;
            var federacionClaim = User.FindFirst("FederacionId")?.Value;
            var clubClaim = User.FindFirst("ClubId")?.Value;

            int? scopeId = null;

            // SuperAdmin puede acotar por federación vía query.
            if ((role == "SuperAdmin" || role == "soporte_tecnico") && idFederacion.HasValue && idFederacion.Value > 0)
            {
                scopeId = idFederacion.Value;
                // Reutilizar filtro de Admin por federación.
                role = "Admin";
            }
            else if (role == "Admin")
            {
                if (int.TryParse(federacionClaim, out int fedId) && fedId > 0)
                    scopeId = fedId;
            }
            else if (int.TryParse(clubClaim, out int clubId) && clubId > 0)
            {
                scopeId = clubId;
            }

            var result = await _pagoService.GetHistorialPagosAsync(scopeId, role);
            return Ok(result);
        }

        [HttpPost("registrar")]
        public async Task<ActionResult<PagoDto>> RegistrarPago(RegistrarPagoDto dto)
        {
            var username = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                           ?? User.FindFirst(ClaimTypes.Name)?.Value 
                           ?? "System";

            var result = await _pagoService.RegistrarPagoAsync(dto, username);
            return Ok(result);
        }

        [HttpPut("clubes/{id}/toggle")]
        public async Task<IActionResult> ToggleClubPago(int id, [FromBody] bool alDia)
        {
            var result = await _pagoService.ToggleClubPagoStatusAsync(id, alDia);
            if (!result) return BadRequest("No se pudo actualizar el estado de pago del club");
            return NoContent();
        }

        [HttpPut("clubes/{id}/solicitar-pago")]
        public async Task<IActionResult> SolicitarPago(int id, [FromBody] bool pendiente)
        {
            var result = await _pagoService.SetSolicitudPagoPendienteAsync(id, pendiente);
            if (!result) return BadRequest("No se pudo registrar la solicitud de pago");
            return NoContent();
        }

        [HttpPut("atletas/{id}/toggle")]
        public async Task<IActionResult> ToggleAtletaPago(int id, [FromBody] bool alDia)
        {
            var result = await _pagoService.ToggleAtletaPagoStatusAsync(id, alDia);
            if (!result) return BadRequest("No se pudo actualizar el estado de pago del atleta");
            return NoContent();
        }

        [HttpPut("inscripciones/{id}/toggle")]
        public async Task<IActionResult> ToggleInscripcionPago(int id, [FromBody] bool pagado)
        {
            var result = await _pagoService.ToggleInscripcionPagoStatusAsync(id, pagado);
            if (!result) return BadRequest("No se pudo actualizar el estado de pago de la inscripción");
            return NoContent();
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> EliminarPago(int id)
        {
            var username = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                           ?? User.FindFirst(ClaimTypes.Name)?.Value
                           ?? "System";

            var result = await _pagoService.EliminarPagoAsync(id, username);
            if (!result) return BadRequest("No se pudo eliminar el recibo");
            return NoContent();
        }

        [HttpDelete("bulk")]
        public async Task<IActionResult> EliminarPagos([FromBody] List<int> ids)
        {
            if (ids == null || ids.Count == 0)
                return BadRequest("Debés seleccionar al menos un recibo.");

            var username = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                           ?? User.FindFirst(ClaimTypes.Name)?.Value
                           ?? "System";

            var deleted = await _pagoService.EliminarPagosAsync(ids, username);
            return Ok(new { eliminados = deleted });
        }

        [HttpGet("avisos")]
        public async Task<ActionResult<IEnumerable<AvisoPagoDto>>> GetAvisos([FromQuery] int? idFederacion = null)
        {
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;
            var federacionClaim = User.FindFirst("FederacionId")?.Value;
            var clubClaim = User.FindFirst("ClubId")?.Value;

            int? fedId = null;
            int? clubId = null;

            if ((role == "SuperAdmin" || role == "soporte_tecnico") && idFederacion.HasValue && idFederacion.Value > 0)
            {
                fedId = idFederacion.Value;
                role = "Admin";
            }
            else if (role == "Admin")
            {
                if (int.TryParse(federacionClaim, out int parsedFed) && parsedFed > 0)
                    fedId = parsedFed;
            }
            else if (int.TryParse(clubClaim, out int parsedClub) && parsedClub > 0)
            {
                clubId = parsedClub;
                role = "Club";
            }

            var result = await _pagoService.GetAvisosPagoAsync(fedId, clubId, role);
            return Ok(result);
        }

        [HttpPost("avisos")]
        [RequestSizeLimit(7 * 1024 * 1024)]
        public async Task<ActionResult<AvisoPagoDto>> CrearAviso()
        {
            var clubClaim = User.FindFirst("ClubId")?.Value;
            if (!int.TryParse(clubClaim, out int clubId) || clubId <= 0)
                return BadRequest(new { message = "Tu usuario no está asociado a un club." });

            CrearAvisoPagoDto? dto;
            IFormFile? comprobante = null;

            if (Request.HasFormContentType)
            {
                var form = await Request.ReadFormAsync();
                var incluyeRaw = form["incluyeAfiliacionClub"].FirstOrDefault();
                var incluyeClub = string.Equals(incluyeRaw, "true", StringComparison.OrdinalIgnoreCase)
                                  || incluyeRaw == "1";

                var montoRaw = (form["montoInformado"].FirstOrDefault() ?? string.Empty).Trim().Replace(',', '.');
                decimal.TryParse(montoRaw, NumberStyles.Number, CultureInfo.InvariantCulture, out var monto);

                var atletasIds = new List<int>();
                var atletasJson = form["atletasIdsJson"].FirstOrDefault() ?? form["atletasIds"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(atletasJson) && atletasJson.TrimStart().StartsWith('['))
                {
                    try
                    {
                        atletasIds = JsonSerializer.Deserialize<List<int>>(atletasJson) ?? new List<int>();
                    }
                    catch
                    {
                        return BadRequest(new { message = "El listado de atletas tiene un formato inválido." });
                    }
                }
                else
                {
                    foreach (var val in form["atletasIds"])
                    {
                        if (int.TryParse(val, out var pid) && pid > 0)
                            atletasIds.Add(pid);
                    }
                }

                dto = new CrearAvisoPagoDto
                {
                    IncluyeAfiliacionClub = incluyeClub,
                    AtletasIds = atletasIds,
                    MontoInformado = monto,
                    MedioPago = form["medioPago"].FirstOrDefault() ?? string.Empty,
                    Referencia = form["referencia"].FirstOrDefault() ?? string.Empty,
                    Notas = form["notas"].FirstOrDefault()
                };

                comprobante = form.Files.GetFile("comprobante") ?? form.Files.FirstOrDefault();
            }
            else
            {
                dto = await JsonSerializer.DeserializeAsync<CrearAvisoPagoDto>(
                    Request.Body,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }

            if (dto == null)
                return BadRequest(new { message = "Datos del aviso inválidos." });

            var username = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                           ?? User.FindFirst(ClaimTypes.Name)?.Value
                           ?? "Club";
            var clientApp = Request.Headers["X-Client-App"].FirstOrDefault() ?? "sigdef";

            var result = await _pagoService.CrearAvisoPagoAsync(dto, clubId, null, username, clientApp, comprobante);
            return Ok(result);
        }

        [HttpPost("avisos/{id:int}/aprobar")]
        [Authorize(Roles = "Admin,SuperAdmin,soporte_tecnico")]
        public async Task<ActionResult<AvisoPagoDto>> AprobarAviso(int id, [FromQuery] int? idFederacion = null)
        {
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;
            var isGlobalAdmin = role == "SuperAdmin" || role == "soporte_tecnico";
            var federacionClaim = User.FindFirst("FederacionId")?.Value;

            int? scopedFedId = null;
            if (isGlobalAdmin && idFederacion.HasValue && idFederacion.Value > 0)
                scopedFedId = idFederacion.Value;
            else if (int.TryParse(federacionClaim, out int parsedFed) && parsedFed > 0)
                scopedFedId = parsedFed;

            var username = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                           ?? User.FindFirst(ClaimTypes.Name)?.Value
                           ?? "Admin";
            var clientApp = Request.Headers["X-Client-App"].FirstOrDefault() ?? "sigdef";

            var result = await _pagoService.AprobarAvisoPagoAsync(id, scopedFedId, isGlobalAdmin, username, null, clientApp);
            return Ok(result);
        }

        [HttpPost("avisos/{id:int}/rechazar")]
        [Authorize(Roles = "Admin,SuperAdmin,soporte_tecnico")]
        public async Task<ActionResult<AvisoPagoDto>> RechazarAviso(
            int id,
            [FromBody] RevisarAvisoPagoDto dto,
            [FromQuery] int? idFederacion = null)
        {
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;
            var isGlobalAdmin = role == "SuperAdmin" || role == "soporte_tecnico";
            var federacionClaim = User.FindFirst("FederacionId")?.Value;

            int? scopedFedId = null;
            if (isGlobalAdmin && idFederacion.HasValue && idFederacion.Value > 0)
                scopedFedId = idFederacion.Value;
            else if (int.TryParse(federacionClaim, out int parsedFed) && parsedFed > 0)
                scopedFedId = parsedFed;

            var username = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                           ?? User.FindFirst(ClaimTypes.Name)?.Value
                           ?? "Admin";
            var clientApp = Request.Headers["X-Client-App"].FirstOrDefault() ?? "sigdef";

            var result = await _pagoService.RechazarAvisoPagoAsync(
                id,
                dto?.Motivo ?? string.Empty,
                scopedFedId,
                isGlobalAdmin,
                username,
                null,
                clientApp);
            return Ok(result);
        }
    }
}

