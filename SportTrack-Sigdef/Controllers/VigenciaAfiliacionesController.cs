using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Entidades;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;
using System.Security.Claims;

namespace SportTrack_Sigdef.Controllers
{
    public class ReglaVigenciaDto
    {
        public int Modo { get; set; }
        public int Cantidad { get; set; } = 12;
        public string Unidad { get; set; } = "meses";
        public int Dia { get; set; } = 31;
        public int Mes { get; set; } = 12;
    }

    public class VigenciaAfiliacionesDto
    {
        public ReglaVigenciaDto? Club { get; set; }
        public ReglaVigenciaDto? Atleta { get; set; }
        public bool AplicarAExistentes { get; set; }
    }

    [ApiController]
    [Route("api/Federaciones/{id:int}/vigencia-afiliaciones")]
    [Authorize]
    public class VigenciaAfiliacionesController : ControllerBase
    {
        private readonly SportTrackDbContext _context;

        public VigenciaAfiliacionesController(SportTrackDbContext context)
        {
            _context = context;
        }

        private async Task<bool> PuedeAccederAsync(int id, bool escritura)
        {
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "";
            if (role == "SuperAdmin") return true;
            if (!escritura && role == "soporte_tecnico") return true;
            if (escritura && role != "Admin") return false;

            if (int.TryParse(User.FindFirst("FederacionId")?.Value, out var fedId) && fedId > 0)
                return fedId == id;

            if (int.TryParse(User.FindFirst("ClubId")?.Value, out var clubId) && clubId > 0)
                return await _context.Clubes.AnyAsync(c => c.IdClub == clubId && c.IdFederacion == id);

            return false;
        }

        [HttpGet]
        public async Task<IActionResult> Get(int id)
        {
            if (!await PuedeAccederAsync(id, false)) return Forbid();
            var f = await _context.Federaciones.AsNoTracking().FirstOrDefaultAsync(x => x.IdFederacion == id);
            if (f == null) return NotFound();
            return Ok(Map(f));
        }

        [HttpPut]
        [Authorize(Roles = "SuperAdmin,Admin")]
        public async Task<IActionResult> Put(int id, [FromBody] VigenciaAfiliacionesDto dto)
        {
            if (!await PuedeAccederAsync(id, true)) return Forbid();
            if (dto?.Club == null || dto.Atleta == null)
                return BadRequest(new { message = "Indicá la vigencia de clubes y de atletas." });

            var error = Validar(dto.Club) ?? Validar(dto.Atleta);
            if (error != null) return BadRequest(new { message = error });

            var f = await _context.Federaciones.FirstOrDefaultAsync(x => x.IdFederacion == id);
            if (f == null) return NotFound();

            f.VigenciaClubModo = dto.Club.Modo;
            f.VigenciaClubCantidad = dto.Club.Cantidad;
            f.VigenciaClubUnidad = dto.Club.Unidad;
            f.VigenciaClubDia = dto.Club.Dia;
            f.VigenciaClubMes = dto.Club.Mes;

            f.VigenciaAtletaModo = dto.Atleta.Modo;
            f.VigenciaAtletaCantidad = dto.Atleta.Cantidad;
            f.VigenciaAtletaUnidad = dto.Atleta.Unidad;
            f.VigenciaAtletaDia = dto.Atleta.Dia;
            f.VigenciaAtletaMes = dto.Atleta.Mes;

            if (dto.AplicarAExistentes)
            {
                var ahora = DateTime.UtcNow;
                var clubes = await _context.Clubes
                    .Where(c => c.IdFederacion == id && c.PagoAfiliacionAlDia)
                    .ToListAsync();
                var atletas = await _context.AtletasFederados
                    .Where(a => (a.IdFederacion == id || (a.IdFederacion == null && a.Club != null && a.Club.IdFederacion == id))
                        && a.EstadoPago == EstadoPago.Pagado)
                    .ToListAsync();

                var clubIds = clubes.Select(c => c.IdClub).ToList();
                var atletaIds = atletas.Select(a => a.ParticipanteId).ToList();

                var ultimosClubes = await _context.Pagos.AsNoTracking()
                    .Where(p => p.TipoPago == "ClubAfiliacion" && p.ClubId.HasValue && clubIds.Contains(p.ClubId.Value))
                    .GroupBy(p => p.ClubId!.Value)
                    .Select(g => new { Id = g.Key, Fecha = g.Max(p => p.FechaPago) })
                    .ToDictionaryAsync(x => x.Id, x => x.Fecha);

                var ultimosAtletas = await _context.Pagos.AsNoTracking()
                    .Where(p => p.TipoPago == "AtletaAfiliacion" && p.ParticipanteId.HasValue && atletaIds.Contains(p.ParticipanteId.Value))
                    .GroupBy(p => p.ParticipanteId!.Value)
                    .Select(g => new { Id = g.Key, Fecha = g.Max(p => p.FechaPago) })
                    .ToDictionaryAsync(x => x.Id, x => x.Fecha);

                foreach (var c in clubes)
                {
                    var inicio = c.FechaInicioAfiliacion
                        ?? (ultimosClubes.TryGetValue(c.IdClub, out var pago) ? pago : ahora);
                    c.FechaInicioAfiliacion = inicio;
                    c.FechaVencimientoAfiliacion = VigenciaHelper.Calcular(f, true, inicio);
                }

                foreach (var a in atletas)
                {
                    var inicio = a.FechaInicioAfiliacion
                        ?? (ultimosAtletas.TryGetValue(a.ParticipanteId, out var pago) ? pago : ahora);
                    a.FechaInicioAfiliacion = inicio;
                    a.FechaVencimientoAfiliacion = VigenciaHelper.Calcular(f, false, inicio);
                }
            }

            await _context.SaveChangesAsync();
            if (dto.AplicarAExistentes)
                await _context.ExpirarAfiliacionesAsync();

            return Ok(Map(f));
        }

        private static string? Validar(ReglaVigenciaDto r)
        {
            if (r.Modo < 0 || r.Modo > 2) return "Tipo de vigencia inválido.";
            if (r.Unidad != "dias" && r.Unidad != "meses" && r.Unidad != "anios")
                return "Unidad de vigencia inválida.";

            var max = r.Unidad == "dias" ? 3650 : r.Unidad == "meses" ? 120 : 10;
            if (r.Cantidad < 1 || r.Cantidad > max)
                return $"La cantidad debe estar entre 1 y {max}.";

            if (r.Mes < 1 || r.Mes > 12 || r.Dia < 1 || r.Dia > DateTime.DaysInMonth(2024, r.Mes))
                return "La fecha anual de vencimiento no es válida.";

            return null;
        }

        private static object Map(Federacion f) => new
        {
            club = new ReglaVigenciaDto
            {
                Modo = f.VigenciaClubModo,
                Cantidad = f.VigenciaClubCantidad,
                Unidad = f.VigenciaClubUnidad,
                Dia = f.VigenciaClubDia,
                Mes = f.VigenciaClubMes
            },
            atleta = new ReglaVigenciaDto
            {
                Modo = f.VigenciaAtletaModo,
                Cantidad = f.VigenciaAtletaCantidad,
                Unidad = f.VigenciaAtletaUnidad,
                Dia = f.VigenciaAtletaDia,
                Mes = f.VigenciaAtletaMes
            }
        };
    }
}
