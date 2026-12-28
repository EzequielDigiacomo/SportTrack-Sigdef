using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Controladores.Audit;
using SportTrack_Sigdef.Controladores.Caching;
using SportTrack_Sigdef.Entidades;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;
using System.Security.Claims;

namespace SportTrack_Sigdef.Controllers.Pagos
{
    public class CobrarEventosDto
    {
        public List<int> Ids { get; set; } = new();
        public string? Referencia { get; set; }
        public string? Notas { get; set; }
    }

    public class EstadoCobrosEventosDto
    {
        public List<int> Ids { get; set; } = new();
        public bool Pagado { get; set; }
    }

    public class ConfigurarCobroEventoDto
    {
        public decimal PrecioBase { get; set; }
        public DateTime? FechaLimitePago { get; set; }
    }

    [ApiController]
    [Route("api/pagos/eventos")]
    [Authorize]
    public class PagosEventosController : ControllerBase
    {
        private readonly SportTrackDbContext _context;
        private readonly IAuditService _audit;
        private readonly ILiveCacheService _cache;

        public PagosEventosController(SportTrackDbContext context, IAuditService audit, ILiveCacheService cache)
        {
            _context = context;
            _audit = audit;
            _cache = cache;
        }

        private string Role => User.FindFirst(ClaimTypes.Role)?.Value ?? "";
        private string Username => User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.Identity?.Name ?? "System";
        private int ClaimInt(string name) => int.TryParse(User.FindFirst(name)?.Value, out var v) ? v : 0;
        private bool Global => Role == "SuperAdmin" || Role == "soporte_tecnico";

        private static int? EventoFederacion(Evento e) => e.IdFederacion ?? e.Club?.IdFederacion;

        private static int? ClubDe(Participante p) =>
            p.AtletaFederacion != null ? p.AtletaFederacion.IdClub : p.IdClub;

        private static int? FederacionDe(Participante p)
        {
            if (p.AtletaFederacion != null)
                return p.AtletaFederacion.IdFederacion ?? p.AtletaFederacion.Club?.IdFederacion ?? p.Club?.IdFederacion;
            return p.Club?.IdFederacion;
        }

        private bool PuedeGestionar(Evento e)
        {
            if (Role == "SuperAdmin") return true;
            if (Role == "Admin")
            {
                var fed = ClaimInt("FederacionId");
                return fed > 0 && EventoFederacion(e) == fed;
            }
            if (Role == "Club")
            {
                var club = ClaimInt("ClubId");
                return club > 0 && e.IdClub == club;
            }
            return false;
        }

        private bool PuedeVer(Evento e, Participante? p, int? idFederacion = null)
        {
            if (Global && !(idFederacion > 0)) return true;

            if (Global || Role == "Admin" || Role == "Federacion")
            {
                var fed = Global ? idFederacion!.Value : ClaimInt("FederacionId");
                if (fed <= 0) return false;
                return EventoFederacion(e) == fed || (p != null && FederacionDe(p) == fed);
            }

            var club = ClaimInt("ClubId");
            if (Role == "Atleta")
            {
                var username = Username;
                return p != null && _context.Usuarios.Any(u => u.Username == username && u.ParticipanteId == p.ParticipanteId);
            }
            if (club > 0)
                return e.IdClub == club || (p != null && (ClubDe(p) == club || p.IdClub == club));

            return false;
        }

        private static string Dia(DateTime d) => d.ToString("yyyy-MM-dd");

        public static DateTime Limite(Evento e) => (e.FechaLimitePago ?? e.FechaFin ?? e.Fecha).Date;

        private static string Estado(CobroEvento c)
        {
            if (c.Pagado) return "pagado";
            if (!c.Activo || c.Evento.Estado == EstadoEventoEnum.Cancelado) return "cancelado";
            if (c.Monto <= 0) return "gratuito";
            return VigenciaHelper.Hoy > Limite(c.Evento) ? "vencido" : "pendiente";
        }

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] int? idFederacion = null)
        {
            var query = _context.CobrosEvento.AsNoTracking()
                .Include(c => c.Evento).ThenInclude(e => e.Club)
                .Include(c => c.Participante).ThenInclude(p => p.Club)
                .Include(c => c.Participante).ThenInclude(p => p.AtletaFederacion).ThenInclude(a => a!.Club)
                .Where(c => c.Activo || c.Pagado);

            // Acotar en la base de datos antes de aplicar los permisos.
            if ((Global && idFederacion > 0) || Role == "Admin" || Role == "Federacion")
            {
                var fed = Global ? idFederacion!.Value : ClaimInt("FederacionId");
                query = query.Where(c =>
                    (c.Evento.IdFederacion ?? (c.Evento.Club != null ? c.Evento.Club.IdFederacion : null)) == fed ||
                    (c.Participante.AtletaFederacion != null
                        ? (c.Participante.AtletaFederacion.IdFederacion
                           ?? (c.Participante.AtletaFederacion.Club != null ? c.Participante.AtletaFederacion.Club.IdFederacion : null)
                           ?? (c.Participante.Club != null ? c.Participante.Club.IdFederacion : null))
                        : (c.Participante.Club != null ? c.Participante.Club.IdFederacion : null)) == fed);
            }
            else if (!Global)
            {
                var club = ClaimInt("ClubId");
                if (Role == "Atleta")
                {
                    var username = Username;
                    var pid = await _context.Usuarios.Where(u => u.Username == username)
                        .Select(u => u.ParticipanteId).FirstOrDefaultAsync();
                    query = query.Where(c => pid != null && c.ParticipanteId == pid);
                }
                else if (club > 0)
                {
                    query = query.Where(c => c.Evento.IdClub == club ||
                        c.Participante.IdClub == club ||
                        (c.Participante.AtletaFederacion != null && c.Participante.AtletaFederacion.IdClub == club));
                }
                else
                {
                    return Forbid();
                }
            }

            var cobros = await query.AsSplitQuery().ToListAsync();
            if (Role != "Atleta")
                cobros = cobros.Where(c => PuedeVer(c.Evento, c.Participante, idFederacion)).ToList();

            var eventoIds = cobros.Select(c => c.EventoId).Distinct().ToList();
            var participanteIds = cobros.Select(c => c.ParticipanteId).Distinct().ToList();

            var inscripciones = await _context.Inscripciones.AsNoTracking()
                .Where(i => eventoIds.Contains(i.EventoPrueba.IdEvento) &&
                            i.Estado != EstadoInscripcionEnum.Retirado &&
                            ((i.IdParticipante != null && participanteIds.Contains(i.IdParticipante.Value)) ||
                             i.Tripulantes.Any(t => participanteIds.Contains(t.ParticipanteId))))
                .Select(i => new
                {
                    i.IdInscripcion,
                    i.EventoPrueba.IdEvento,
                    i.IdParticipante,
                    Prueba = i.EventoPrueba.Prueba.Nombre,
                    Categoria = i.EventoPrueba.Prueba.Categoria != null ? i.EventoPrueba.Prueba.Categoria.Nombre : null,
                    Bote = i.EventoPrueba.Prueba.Bote != null ? i.EventoPrueba.Prueba.Bote.Tipo : null,
                    Tripulantes = i.Tripulantes.Select(t => t.ParticipanteId).ToList()
                })
                .AsSplitQuery()
                .ToListAsync();

            var pruebasPorAtleta = new Dictionary<(int, int), List<string>>();
            foreach (var i in inscripciones)
            {
                var nombre = string.Join(" ", new[] { i.Categoria, i.Bote }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (string.IsNullOrWhiteSpace(nombre)) nombre = i.Prueba;
                var ids = i.Tripulantes.ToList();
                if (i.IdParticipante.HasValue) ids.Add(i.IdParticipante.Value);
                foreach (var pid in ids.Distinct())
                {
                    var key = (i.IdEvento, pid);
                    if (!pruebasPorAtleta.TryGetValue(key, out var list))
                        pruebasPorAtleta[key] = list = new List<string>();
                    list.Add(nombre);
                }
            }

            var eventos = await _context.Eventos.AsNoTracking()
                .Include(e => e.Club)
                .Where(e => eventoIds.Contains(e.IdEvento) ||
                            Role == "SuperAdmin" || Role == "soporte_tecnico" ||
                            (Role == "Admin" &&
                             (e.IdFederacion ?? (e.Club != null ? e.Club.IdFederacion : null)) == ClaimInt("FederacionId")) ||
                            (Role == "Club" && e.IdClub != null && e.IdClub == ClaimInt("ClubId")))
                .ToListAsync();

            eventos = eventos.Where(e =>
                eventoIds.Contains(e.IdEvento) ||
                (Role != "Atleta" && PuedeVer(e, null, idFederacion))).ToList();

            return Ok(new
            {
                eventos = eventos.OrderByDescending(e => e.Fecha).Select(e => new
                {
                    id = e.IdEvento,
                    nombre = e.Nombre,
                    fecha = Dia(e.Fecha),
                    fechaFin = Dia(e.FechaFin ?? e.Fecha),
                    precioBase = e.PrecioBase,
                    fechaLimitePago = Dia(Limite(e)),
                    fechaLimitePagoPersonalizada = e.FechaLimitePago.HasValue ? Dia(e.FechaLimitePago.Value) : null,
                    puedeGestionar = PuedeGestionar(e)
                }),
                cobros = cobros
                    .OrderByDescending(c => c.Evento.Fecha)
                    .ThenBy(c => c.Participante.Apellido)
                    .ThenBy(c => c.Participante.Nombre)
                    .Select(c =>
                    {
                        var p = c.Participante;
                        var club = p.AtletaFederacion != null ? p.AtletaFederacion.Club : p.Club;
                        pruebasPorAtleta.TryGetValue((c.EventoId, c.ParticipanteId), out var pruebas);
                        var estado = Estado(c);
                        return new
                        {
                            id = c.Id,
                            eventoId = c.EventoId,
                            eventoNombre = c.Evento.Nombre,
                            fechaEvento = Dia(c.Evento.Fecha),
                            participanteId = c.ParticipanteId,
                            participanteNombre = $"{p.Nombre} {p.Apellido}".Trim(),
                            nombre = p.Nombre,
                            apellido = p.Apellido,
                            documento = p.Documento,
                            clubId = ClubDe(p),
                            clubNombre = club?.Nombre ?? "Agente Libre",
                            monto = c.Monto,
                            montoPagado = c.MontoPagado,
                            pagado = c.Pagado,
                            activo = c.Activo,
                            estado,
                            fechaGeneracion = c.FechaGeneracion,
                            fechaPago = c.FechaPago,
                            fechaLimitePago = Dia(Limite(c.Evento)),
                            pruebas = pruebas ?? new List<string>(),
                            puedeGestionar = PuedeGestionar(c.Evento)
                        };
                    })
            });
        }

        private async Task<(List<CobroEvento> Cobros, IActionResult? Error)> CargarAsync(List<int>? ids)
        {
            var unicos = (ids ?? new List<int>()).Distinct().ToList();
            if (unicos.Count == 0)
                return (new(), BadRequest(new { message = "Seleccioná al menos un cobro." }));
            if (unicos.Count > 2000)
                return (new(), BadRequest(new { message = "Seleccioná hasta 2000 cobros por operación." }));

            var cobros = await _context.CobrosEvento
                .Include(c => c.Evento).ThenInclude(e => e.Club)
                .Include(c => c.Participante)
                .Where(c => unicos.Contains(c.Id))
                .ToListAsync();

            if (cobros.Count != unicos.Count)
                return (cobros, NotFound(new { message = "Alguno de los cobros ya no existe. Actualizá la información." }));
            if (cobros.Any(c => !PuedeGestionar(c.Evento)))
                return (cobros, Forbid());
            return (cobros, null);
        }

        [HttpPost("cobrar")]
        public async Task<IActionResult> Cobrar([FromBody] CobrarEventosDto dto)
        {
            var (cobros, error) = await CargarAsync(dto.Ids);
            if (error != null) return error;

            var referencia = string.IsNullOrWhiteSpace(dto.Referencia) ? null : dto.Referencia.Trim();
            var notas = string.IsNullOrWhiteSpace(dto.Notas) ? null : dto.Notas.Trim();
            if (referencia?.Length > 100)
                return BadRequest(new { message = "La referencia admite hasta 100 caracteres." });
            if (notas?.Length > 500)
                return BadRequest(new { message = "Las notas admiten hasta 500 caracteres." });

            foreach (var c in cobros)
            {
                var estado = Estado(c);
                if (estado != "pendiente" && estado != "vencido")
                    return Conflict(new { message = $"El cobro de {c.Participante.Nombre} {c.Participante.Apellido} para {c.Evento.Nombre} ya no está pendiente. Actualizá la información." });
            }

            var ahora = DateTime.UtcNow;
            var pagos = new List<Pago>();
            foreach (var c in cobros)
            {
                var inscripcionId = await _context.Inscripciones
                    .Where(i => i.EventoPrueba.IdEvento == c.EventoId &&
                                (i.IdParticipante == c.ParticipanteId ||
                                 i.Tripulantes.Any(t => t.ParticipanteId == c.ParticipanteId)))
                    .OrderBy(i => i.IdInscripcion)
                    .Select(i => (int?)i.IdInscripcion)
                    .FirstOrDefaultAsync();

                c.Pagado = true;
                c.MontoPagado = c.Monto;
                c.FechaPago = ahora;

                var pago = new Pago
                {
                    TipoPago = "InscripcionEvento",
                    ParticipanteId = c.ParticipanteId,
                    InscripcionId = inscripcionId,
                    CobroEventoId = c.Id,
                    CobroEvento = c,
                    Monto = c.Monto,
                    Referencia = referencia,
                    Notas = notas,
                    RegistradoPor = Username,
                    FechaPago = ahora
                };
                _context.Pagos.Add(pago);
                pagos.Add(pago);
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(new { message = "Otro usuario actualizó uno de estos cobros. Actualizá la información." });
            }

            foreach (var c in cobros)
            {
                await _audit.RegistrarAccionAsync("REGISTRAR_PAGO",
                    $"Pago de inscripción de {c.Participante.Nombre} {c.Participante.Apellido} al evento '{c.Evento.Nombre}' por ${c.Monto}.",
                    Username, "Pagos", c.EventoId);
            }

            return Ok(new { recibos = pagos.Select(p => p.Id), total = pagos.Sum(p => p.Monto) });
        }

        [HttpPut("estado")]
        public async Task<IActionResult> CambiarEstado([FromBody] EstadoCobrosEventosDto dto)
        {
            var (cobros, error) = await CargarAsync(dto.Ids);
            if (error != null) return error;

            if (cobros.Any(c => !c.Activo || c.Evento.Estado == EstadoEventoEnum.Cancelado || c.Monto <= 0))
                return BadRequest(new { message = "Hay cobros cancelados o gratuitos que no se pueden modificar." });

            var cambiados = cobros.Where(c => c.Pagado != dto.Pagado).ToList();
            if (!dto.Pagado && cambiados.Count > 0)
            {
                var ids = cambiados.Select(c => c.Id).ToList();
                if (await _context.Pagos.AnyAsync(p => p.CobroEventoId != null && ids.Contains(p.CobroEventoId.Value)))
                    return BadRequest(new { message = "El cobro tiene un recibo registrado. Eliminá el recibo desde el historial para volver a dejarlo pendiente." });
            }

            foreach (var c in cambiados)
            {
                c.Pagado = dto.Pagado;
                c.MontoPagado = dto.Pagado ? c.Monto : null;
                c.FechaPago = dto.Pagado ? DateTime.UtcNow : null;
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict(new { message = "Otro usuario actualizó uno de estos cobros. Actualizá la información." });
            }

            foreach (var c in cambiados)
            {
                await _audit.RegistrarAccionAsync("TOGGLE_PAGO_INSCRIPCION",
                    $"Cobro de {c.Participante.Nombre} {c.Participante.Apellido} para el evento '{c.Evento.Nombre}': {(c.Pagado ? "Pagado" : "Pendiente")}.",
                    Username, "Pagos", c.EventoId);
            }
            return NoContent();
        }

        [HttpPut("{eventoId:int}/configuracion")]
        public async Task<IActionResult> Configurar(int eventoId, [FromBody] ConfigurarCobroEventoDto dto)
        {
            var evento = await _context.Eventos.Include(e => e.Club).FirstOrDefaultAsync(e => e.IdEvento == eventoId);
            if (evento == null) return NotFound(new { message = "Evento no encontrado." });
            if (!PuedeGestionar(evento)) return Forbid();
            if (dto.PrecioBase < 0 || dto.PrecioBase > 100000000)
                return BadRequest(new { message = "El costo de inscripción debe estar entre 0 y 100.000.000." });

            evento.PrecioBase = Math.Round(dto.PrecioBase, 2);
            evento.FechaLimitePago = dto.FechaLimitePago.HasValue
                ? DateTime.SpecifyKind(dto.FechaLimitePago.Value.Date, DateTimeKind.Utc)
                : null;
            evento.FechaActualizacion = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            _cache.InvalidateEvento(eventoId);

            await _audit.RegistrarAccionAsync("UPDATE_EVENT",
                $"Cobro del evento '{evento.Nombre}': ${evento.PrecioBase} por atleta. Límite de pago: {Dia(Limite(evento))}.",
                Username, "Eventos", eventoId);
            return NoContent();
        }
    }
}
