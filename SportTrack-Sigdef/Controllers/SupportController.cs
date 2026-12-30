using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Controladores.Audit;
using SportTrack_Sigdef.Controladores.Timing;
using System;
using System.Threading.Tasks;
using System.Linq;

namespace SportTrack_Sigdef.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize] // Protegido inicialmente, luego filtraremos por rol o nombre
    public class SupportController : ControllerBase
    {
        private readonly SportTrackDbContext _context;
        private readonly IAuditService _auditService;
        private readonly IAuditRetentionService _auditRetention;
        private readonly ITimingOutboxService _timingOutboxService;

        public SupportController(
            SportTrackDbContext context,
            IAuditService auditService,
            IAuditRetentionService auditRetention,
            ITimingOutboxService timingOutboxService)
        {
            _context = context;
            _auditService = auditService;
            _auditRetention = auditRetention;
            _timingOutboxService = timingOutboxService;
        }

        [HttpGet("por-eventos")]
        public async Task<IActionResult> GetActividadPorEventos(
            [FromQuery] int eventosLimit = 12,
            [FromQuery] int logsPerEvento = 8)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();

            await PurgeForbidSchemeNoiseAsync();

            const string forbidNoise = "No authentication handler is registered for the scheme";
            var scoped = _context.Auditoria.Where(a =>
                !(a.Accion == "ERROR_FATAL" && a.Detalle != null && a.Detalle.Contains(forbidNoise)));

            var cards = await AuditEventCardsQuery.BuildCardsAsync(_context, scoped, eventosLimit, logsPerEvento);
            return Ok(cards);
        }

        [HttpPost("client-action")]
        public async Task<IActionResult> PostClientAction([FromBody] ClientAuditDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Accion))
                return BadRequest(new { message = "Acción requerida." });

            var accion = dto.Accion.Trim();
            if (accion.Length > 100) accion = accion[..100];
            var modulo = string.IsNullOrWhiteSpace(dto.Modulo) ? "Frontend" : dto.Modulo.Trim();
            var detalle = string.IsNullOrWhiteSpace(dto.Detalle) ? "{}" : dto.Detalle.Trim();

            await _auditService.RegistrarAccionAsync(
                accion,
                detalle,
                null,
                modulo,
                dto.EventoId,
                dto.EventoPruebaId);

            return Ok(new { ok = true });
        }

        private bool CanAccessSupportLogs()
        {
            var userRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            var userName = User.Identity?.Name;
            return userRole == "SuperAdmin" || userName == "soporte_tecnico" || userName == "admin";
        }

        private IActionResult SupportForbidden() => StatusCode(StatusCodes.Status403Forbidden, new
        {
            message = "No tienes permisos para acceder a los registros de soporte."
        });

        [HttpGet("timing-outbox")]
        public async Task<IActionResult> GetTimingOutboxPending()
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();

            var pending = await _timingOutboxService.GetAllPendingForSupportAsync();
            return Ok(pending);
        }

        [HttpPost("timing-outbox/{faseId:int}/commit")]
        public async Task<IActionResult> CommitTimingOutbox(int faseId, [FromBody] SupportTimingOutboxCommitDto dto)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();
            if (string.IsNullOrWhiteSpace(dto?.Username))
                return BadRequest(new { message = "Username requerido." });

            var username = dto.Username.Trim();
            var result = await _timingOutboxService.CommitAsync(username, faseId);

            if (!result.Success)
                return Conflict(result);

            await _auditService.RegistrarAccionAsync(
                "SUPPORT_TIMING_OUTBOX_COMMIT",
                $"Soporte confirmó cola temporal fase {faseId} del usuario '{username}'.",
                User.Identity?.Name,
                "Soporte");

            return Ok(result);
        }

        [HttpDelete("timing-outbox/{id:int}")]
        public async Task<IActionResult> DiscardTimingOutbox(int id)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();

            await _timingOutboxService.RemoveByIdAsync(id);

            await _auditService.RegistrarAccionAsync(
                "SUPPORT_TIMING_OUTBOX_DISCARD",
                $"Soporte descartó cola temporal Id {id}.",
                User.Identity?.Name,
                "Soporte");

            return NoContent();
        }

        [HttpGet("logs")]
        public async Task<IActionResult> GetLogs(
            [FromQuery] string modulo = null,
            [FromQuery] int limit = 100,
            [FromQuery] int? pageNumber = null,
            [FromQuery] int pageSize = 10,
            [FromQuery] string search = null,
            [FromQuery] int? idFederacion = null)
        {
            // Solo permitir a usuarios específicos o con el rol SuperAdmin
            var userRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            var userName = User.Identity?.Name;

            if (userRole != "SuperAdmin" && userName != "soporte_tecnico" && userName != "admin")
            {
                // Forbid(string) interpreta el argumento como esquema de auth, no como mensaje.
                return SupportForbidden();
            }

            // Limpia ERROR_FATAL causados por Forbid("mensaje") mal usado (ya corregido).
            await PurgeForbidSchemeNoiseAsync();

            var query = _context.Auditoria.AsQueryable();

            if (!string.IsNullOrEmpty(modulo))
            {
                query = query.Where(a => a.Modulo == modulo);
            }

            if (idFederacion.HasValue && idFederacion.Value > 0)
            {
                query = ApplyFederacionScope(query, idFederacion.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                // ILike (PostgreSQL) para coincidencias case-insensitive en usuario/detalle/acción/etc.
                query = query.Where(a =>
                    EF.Functions.ILike(a.Usuario ?? string.Empty, $"%{q}%")
                    || EF.Functions.ILike(a.Accion ?? string.Empty, $"%{q}%")
                    || EF.Functions.ILike(a.Detalle ?? string.Empty, $"%{q}%")
                    || EF.Functions.ILike(a.Modulo ?? string.Empty, $"%{q}%")
                    || EF.Functions.ILike(a.IP ?? string.Empty, $"%{q}%"));
            }

            var ordered = query.OrderByDescending(a => a.Fecha);

            if (pageNumber.HasValue || Request.Query.ContainsKey("pageSize"))
            {
                pageSize = Math.Clamp(pageSize, 1, 100);
                var page = Math.Max(1, pageNumber ?? 1);
                var totalCount = await query.CountAsync();
                var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
                if (page > totalPages) page = totalPages;

                var items = await ordered
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                return Ok(new
                {
                    items,
                    totalCount,
                    pageNumber = page,
                    pageSize,
                    totalPages,
                });
            }

            limit = Math.Clamp(limit, 1, 2000);
            var logs = await ordered.Take(limit).ToListAsync();
            return Ok(logs);
        }

        [HttpPost("frontend-error")]
        [AllowAnonymous] // Permitir reportes incluso si no hay sesión (ej: falla el login)
        public async Task<IActionResult> PostFrontendError([FromBody] FrontendErrorDto errorDto)
        {
            var detail = new
            {
                Error = errorDto.Message,
                Url = errorDto.Url,
                Stack = errorDto.Stack,
                Browser = errorDto.BrowserInfo,
                User = User.Identity?.Name ?? "Anónimo"
            };

            await _context.Auditoria.AddAsync(new SportTrack_Sigdef.Entidades.Entidades.Auditoria
            {
                Accion = "FRONTEND_CRASH",
                Modulo = "ReactApp",
                Detalle = System.Text.Json.JsonSerializer.Serialize(detail),
                Usuario = User.Identity?.Name ?? "Anónimo",
                Fecha = DateTime.UtcNow,
                IP = Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.0"
            });

            await _context.SaveChangesAsync();
            return Ok();
        }

        public class FrontendErrorDto
        {
            public string Message { get; set; }
            public string Url { get; set; }
            public string Stack { get; set; }
            public string BrowserInfo { get; set; }
        }

        public class ClientAuditDto
        {
            public string Accion { get; set; } = string.Empty;
            public string? Detalle { get; set; }
            public string? Modulo { get; set; }
            public int? EventoId { get; set; }
            public int? EventoPruebaId { get; set; }
        }

        public class SupportTimingOutboxCommitDto
        {
            public string Username { get; set; } = string.Empty;
        }

        [HttpDelete("logs/clear")]
        public async Task<IActionResult> ClearLogs()
        {
            var userRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            if (userRole != "SuperAdmin") return Forbid();

            // Solo borramos los de tipo ERROR para no perder auditoría legal
            var logsToRemove = _context.Auditoria.Where(a => a.Accion == "ERROR_FATAL");
            _context.Auditoria.RemoveRange(logsToRemove);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Logs de error eliminados." });
        }

        /// <summary>
        /// Vacía por completo la tabla Auditoria (TRUNCATE) y libera espacio en disco.
        /// Solo SuperAdmin.
        /// </summary>
        [HttpPost("audit-retention/truncate-all")]
        public async Task<IActionResult> TruncateAllAudit()
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();

            var countBefore = await _context.Auditoria.CountAsync();
            await _auditRetention.TruncateAllAsync();

            // Primer registro post-vaciado: queda trazabilidad de quién lo hizo.
            await _auditService.RegistrarAccionAsync(
                "AUDIT_TRUNCATE_ALL",
                $"TRUNCATE Auditoria ejecutado. Registros eliminados: {countBefore}. Espacio liberado.",
                User.Identity?.Name,
                "Soporte");

            return Ok(new
            {
                deleted = countBefore,
                message = $"Auditoría vaciada por completo ({countBefore} registro(s)). Espacio liberado con TRUNCATE.",
            });
        }

        /// <summary>
        /// Reclama espacio en disco tras DELETEs previos (VACUUM FULL de Auditoria).
        /// </summary>
        [HttpPost("audit-retention/vacuum")]
        public async Task<IActionResult> VacuumAudit()
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();

            try
            {
                await _auditRetention.VacuumAsync();
                await _auditService.RegistrarAccionAsync(
                    "AUDIT_VACUUM",
                    "VACUUM FULL ANALYZE ejecutado sobre tabla Auditoria (reclamo de espacio).",
                    User.Identity?.Name,
                    "Soporte");

                return Ok(new
                {
                    message = "Espacio liberado. Se ejecutó VACUUM FULL sobre Auditoria.",
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "No se pudo ejecutar VACUUM. Probá desde psql o el panel de la DB.",
                    detail = ex.Message,
                });
            }
        }

        /// <summary>
        /// Configuración de retención automática de auditoría (solo SuperAdmin / soporte).
        /// </summary>
        [HttpGet("audit-retention")]
        public async Task<IActionResult> GetAuditRetention()
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();
            var opts = await _auditRetention.GetAsync();
            return Ok(opts);
        }

        [HttpPut("audit-retention")]
        public async Task<IActionResult> PutAuditRetention([FromBody] AuditRetentionOptions dto)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();
            if (dto == null) return BadRequest(new { message = "Configuración requerida." });

            // Preservar configs por federación si el payload global no las trae.
            var current = await _auditRetention.GetAsync();
            if (dto.Federaciones == null || dto.Federaciones.Count == 0)
            {
                dto.Federaciones = current.Federaciones;
            }

            var saved = await _auditRetention.SaveAsync(dto);
            await _auditService.RegistrarAccionAsync(
                "AUDIT_RETENTION_UPDATE",
                $"Retención auditoría: enabled={saved.Enabled}, days={saved.Days}",
                User.Identity?.Name,
                "Soporte");

            return Ok(saved);
        }

        /// <summary>
        /// Ejecuta purga inmediata de registros más viejos que N días.
        /// </summary>
        [HttpPost("audit-retention/purge")]
        public async Task<IActionResult> PurgeAuditRetention([FromBody] AuditRetentionOptions? dto = null)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();

            var opts = dto ?? await _auditRetention.GetAsync();
            var days = opts.Days > 0 ? opts.Days : 90;
            var deleted = await _auditRetention.PurgeOlderThanAsync(days);

            await _auditService.RegistrarAccionAsync(
                "AUDIT_RETENTION_PURGE",
                $"Purga manual auditoría: deleted={deleted}, days={days}",
                User.Identity?.Name,
                "Soporte");

            return Ok(new { deleted, days, message = $"Se eliminaron {deleted} registro(s) anteriores a {days} días." });
        }

        /// <summary>
        /// Guarda retención automática de una federación (independiente).
        /// </summary>
        [HttpPut("audit-retention/federacion")]
        public async Task<IActionResult> PutFederacionAuditRetention([FromBody] FederacionAuditRetentionOptions dto)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();
            if (dto == null || dto.FederacionId <= 0)
                return BadRequest(new { message = "FederacionId requerido." });

            var saved = await _auditRetention.UpsertFederacionAsync(dto);
            await _auditService.RegistrarAccionAsync(
                "AUDIT_RETENTION_FED_UPDATE",
                $"Retención fed #{saved.FederacionId}: enabled={saved.Enabled}, days={saved.Days}",
                User.Identity?.Name,
                "Soporte");

            return Ok(saved);
        }

        /// <summary>
        /// Purga auditoría de una federación: todo, o rango desde/hasta.
        /// </summary>
        [HttpPost("audit-retention/purge-federacion")]
        public async Task<IActionResult> PurgeFederacionAudit([FromBody] FederacionAuditPurgeRequest dto)
        {
            if (!CanAccessSupportLogs()) return SupportForbidden();
            if (dto == null || dto.FederacionId <= 0)
                return BadRequest(new { message = "FederacionId requerido." });

            if (!dto.DeleteAll && !dto.From.HasValue && !dto.To.HasValue)
                return BadRequest(new { message = "Indicá DeleteAll o un rango From/To." });

            if (!dto.DeleteAll && dto.From.HasValue && dto.To.HasValue && dto.From.Value.Date > dto.To.Value.Date)
                return BadRequest(new { message = "La fecha desde no puede ser posterior a hasta." });

            try
            {
                var deleted = await _auditRetention.PurgeFederacionAsync(dto);
                var detail = dto.DeleteAll
                    ? $"Purga total fed #{dto.FederacionId}: deleted={deleted}"
                    : $"Purga rango fed #{dto.FederacionId}: {dto.From:yyyy-MM-dd}→{dto.To:yyyy-MM-dd}, deleted={deleted}";

                await _auditService.RegistrarAccionAsync(
                    "AUDIT_RETENTION_FED_PURGE",
                    detail,
                    User.Identity?.Name,
                    "Soporte");

                return Ok(new
                {
                    deleted,
                    federacionId = dto.FederacionId,
                    deleteAll = dto.DeleteAll,
                    from = dto.From,
                    to = dto.To,
                    message = dto.DeleteAll
                        ? $"Se eliminaron {deleted} registro(s) de la federación."
                        : $"Se eliminaron {deleted} registro(s) entre {dto.From:dd/MM/yyyy} y {dto.To:dd/MM/yyyy}.",
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// Movimientos de usuarios de la federación (admins de fed y usuarios de sus clubes).
        /// Misma regla que la purga por federación.
        /// </summary>
        private IQueryable<SportTrack_Sigdef.Entidades.Entidades.Auditoria> ApplyFederacionScope(
            IQueryable<SportTrack_Sigdef.Entidades.Entidades.Auditoria> query,
            int federacionId)
        {
            var clubIds = _context.Clubes
                .AsNoTracking()
                .Where(c => c.IdFederacion == federacionId)
                .Select(c => c.IdClub);

            var usernames = _context.Usuarios
                .AsNoTracking()
                .Where(u =>
                    u.IdFederacion == federacionId
                    || (u.IdClub.HasValue && clubIds.Contains(u.IdClub.Value)))
                .Select(u => u.Username)
                .Distinct();

            return query.Where(a => usernames.Contains(a.Usuario));
        }

        private async Task PurgeForbidSchemeNoiseAsync()
        {
            const string marker = "No authentication handler is registered for the scheme";
            var noise = await _context.Auditoria
                .Where(a => a.Accion == "ERROR_FATAL" && a.Detalle != null && a.Detalle.Contains(marker))
                .ToListAsync();

            if (noise.Count == 0) return;

            _context.Auditoria.RemoveRange(noise);
            await _context.SaveChangesAsync();
        }
    }
}

