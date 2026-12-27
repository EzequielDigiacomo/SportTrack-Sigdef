using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Entidades.DTOs.DelegadoFederacionClub;
using SportTrack_Sigdef.Entidades.DTOs.Participante;
using SportTrack_Sigdef.Entidades.DTOs.RolFederacion;
using SportTrack_Sigdef.Entidades.DTOs.Federacion;
using SportTrack_Sigdef.Entidades.DTOs.Club;
using SportTrack_Sigdef.Entidades.Entidades;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SportTrack_Sigdef.Controladores.Federaciones;

namespace SportTrack_Sigdef.Controladores.Services
{
    public class DelegadoClubServices : IDelegadoClubServices
    {
        private readonly SportTrackDbContext _context;
        private readonly ITenantProvider _tenantProvider;
        private readonly SportTrack_Sigdef.Controladores.Audit.IAuditService _auditService;

        public DelegadoClubServices(
            SportTrackDbContext context,
            ITenantProvider tenantProvider,
            SportTrack_Sigdef.Controladores.Audit.IAuditService auditService)
        {
            _context = context;
            _tenantProvider = tenantProvider;
            _auditService = auditService;
        }

        public async Task<ActionResult<IEnumerable<DelegadoClubDto>>> GetDelegadosClub()
        {
            try
            {
                var query = _context.DelegadosClub
                    .Include(d => d.Participante)
                    .Include(d => d.RolFederacion)
                    .Include(d => d.Federacion)
                    .Include(d => d.Club)
                    .AsQueryable();

                var fedId = _tenantProvider.GetFederacionId();
                if (fedId.HasValue)
                {
                    query = query.Where(d => d.IdFederacion == fedId.Value);
                }

                var clubId = _tenantProvider.GetClubId();
                if (clubId.HasValue)
                {
                    query = query.Where(d => d.ClubIdClub == clubId.Value);
                }

                var delegados = await query
                    .Select(d => new DelegadoClubDto
                    {
                        ParticipanteId = d.IdParticipante ?? 0,
                        IdRol = d.IdRol,
                        IdFederacion = d.IdFederacion,
                        IdClub = d.ClubIdClub ?? 0,
                        Nombre = d.Participante.Nombre,
                        Apellido = d.Participante.Apellido,
                        NombrePersona = d.Participante.Nombre + " " + d.Participante.Apellido,
                        TipoRol = d.RolFederacion.Tipo,
                        NombreFederacion = d.Federacion.Nombre,
                        NombreClub = d.Club.Nombre,
                        Documento = d.Participante.Documento,
                        Email = d.Participante.Email,
                        Telefono = d.Participante.Telefono
                    })
                    .ToListAsync();

                return new OkObjectResult(delegados);
            }
            catch (Exception)
            {
                return new StatusCodeResult(500);
            }
        }

        public async Task<ActionResult<DelegadoClubDetailDto>> GetDelegadoClub(int id)
        {
            try
            {
                var delegado = await _context.DelegadosClub
                    .Include(d => d.Participante)
                    .Include(d => d.RolFederacion)
                    .Include(d => d.Federacion)
                    .Include(d => d.Club)
                    .Where(d => d.IdParticipante == id)
                    .Select(d => new DelegadoClubDetailDto
                    {
                        ParticipanteId = d.IdParticipante ?? 0,
                        IdRol = d.IdRol,
                        IdFederacion = d.IdFederacion,
                        IdClub = d.ClubIdClub ?? null,
                        Participante = new PersonaDto
                        {
                            ParticipanteId = d.Participante.ParticipanteId,
                            Nombre = d.Participante.Nombre,
                            Apellido = d.Participante.Apellido,
                            Documento = d.Participante.Documento,
                            FechaNacimiento = d.Participante.FechaNacimiento,
                            Email = d.Participante.Email,
                            Telefono = d.Participante.Telefono,
                            Direccion = d.Participante.Direccion,
                        },
                        RolFederacion = new RolDto
                        {
                            IdRol = d.RolFederacion.IdRol,
                            Tipo = d.RolFederacion.Tipo
                        },
                        Federacion = new FederacionDto
                        {
                            IdFederacion = d.Federacion.IdFederacion,
                            Nombre = d.Federacion.Nombre,
                            Cuit = d.Federacion.Cuit,
                            Email = d.Federacion.Email,
                            Telefono = d.Federacion.Telefono
                        },
                        Club = d.Club != null ? new ClubDto
                        {
                            IdClub = d.Club.IdClub,
                            Nombre = d.Club.Nombre,
                            Direccion = d.Club.Direccion,
                            Telefono = d.Club.Telefono,
                            Siglas = d.Club.Siglas
                        } : null
                    })
                    .FirstOrDefaultAsync();

                if (delegado == null)
                {
                    return new NotFoundResult();
                }

                return new OkObjectResult(delegado);
            }
            catch (Exception ex)
            {
                return new ObjectResult(new { error = ex.Message, inner = ex.InnerException?.Message }) { StatusCode = 500 };
            }
        }

        public async Task<ActionResult<IEnumerable<DelegadoClubDto>>> GetDelegadosPorFederacion(int idFederacion)
        {
            try
            {
                var delegados = await _context.DelegadosClub
                    .Include(d => d.Participante)
                    .Include(d => d.RolFederacion)
                    .Include(d => d.Federacion)
                    .Include(d => d.Club)
                    .Where(d => d.IdFederacion == idFederacion)
                    .Select(d => new DelegadoClubDto
                    {
                        ParticipanteId = d.IdParticipante ?? 0,
                        IdRol = d.IdRol,
                        IdFederacion = d.IdFederacion,
                        IdClub = d.ClubIdClub ?? 0,
                        Nombre = d.Participante.Nombre,
                        Apellido = d.Participante.Apellido,
                        NombrePersona = d.Participante.Nombre + " " + d.Participante.Apellido,
                        TipoRol = d.RolFederacion.Tipo,
                        NombreFederacion = d.Federacion.Nombre,
                        NombreClub = d.Club.Nombre,
                        Documento = d.Participante.Documento,
                        Email = d.Participante.Email,
                        Telefono = d.Participante.Telefono
                    })
                    .ToListAsync();

                return new OkObjectResult(delegados);
            }
            catch (Exception)
            {
                return new StatusCodeResult(500);
            }
        }

        public async Task<ActionResult<DelegadoClubDto>> PostDelegadoClub(DelegadoClubCreateDto delegadoClubCreateDto)
        {
            try
            {
                if (!delegadoClubCreateDto.ParticipanteId.HasValue || delegadoClubCreateDto.ParticipanteId.Value <= 0)
                {
                    return new BadRequestObjectResult(new { message = "Falta el identificador de la persona." });
                }

                var personaExists = await _context.Participantes.AnyAsync(p => p.ParticipanteId == delegadoClubCreateDto.ParticipanteId);
                if (!personaExists)
                {
                    return new BadRequestObjectResult(new { message = "No se encontró la persona. Buscá por DNI o creala primero." });
                }

                var rolExists = await _context.Roles.AnyAsync(r => r.IdRol == delegadoClubCreateDto.IdRol);
                if (!rolExists)
                {
                    return new BadRequestObjectResult(new { message = "El rol indicado no es válido." });
                }

                if (delegadoClubCreateDto.IdFederacion.HasValue && delegadoClubCreateDto.IdFederacion.Value > 0)
                {
                    var federacionExists = await _context.Federaciones.AnyAsync(f => f.IdFederacion == delegadoClubCreateDto.IdFederacion.Value);
                    if (!federacionExists)
                    {
                        return new BadRequestObjectResult(new { message = "Federación no encontrada." });
                    }
                }

                if (delegadoClubCreateDto.IdClub.HasValue && delegadoClubCreateDto.IdClub.Value > 0)
                {
                    var clubExists = await _context.Clubes.AnyAsync(c => c.IdClub == delegadoClubCreateDto.IdClub.Value);
                    if (!clubExists)
                    {
                        return new BadRequestObjectResult(new { message = "Club no encontrado." });
                    }
                }

                var delegadoExists = await _context.DelegadosClub.AnyAsync(d => d.IdParticipante == delegadoClubCreateDto.ParticipanteId);
                if (delegadoExists)
                {
                    return new BadRequestObjectResult(new
                    {
                        message = "Esta persona ya figura como delegado. Podés editarla desde el listado."
                    });
                }

                var delegadoClub = new DelegadoFederacionClub
                {
                    IdParticipante = delegadoClubCreateDto.ParticipanteId,
                    IdRol = delegadoClubCreateDto.IdRol,
                    IdFederacion = delegadoClubCreateDto.IdFederacion,
                    ClubIdClub = delegadoClubCreateDto.IdClub
                };

                _context.DelegadosClub.Add(delegadoClub);
                await _context.SaveChangesAsync();

                await _context.Entry(delegadoClub)
                    .Reference(d => d.Participante)
                    .LoadAsync();
                await _context.Entry(delegadoClub)
                    .Reference(d => d.RolFederacion)
                    .LoadAsync();
                await _context.Entry(delegadoClub)
                    .Reference(d => d.Federacion)
                    .LoadAsync();
                await _context.Entry(delegadoClub)
                    .Reference(d => d.Club)
                    .LoadAsync();

                var nombreDelegado = $"{delegadoClub.Participante.Nombre} {delegadoClub.Participante.Apellido}".Trim();
                await _auditService.RegistrarAccionAsync(
                    "CREATE_DELEGATE",
                    $"Delegado creado: {nombreDelegado} (Club: {delegadoClub.Club?.Nombre ?? "N/A"})",
                    null,
                    "Delegados");

                var delegadoClubDto = new DelegadoClubDto
                {
                    ParticipanteId = delegadoClub.IdParticipante ?? 0,
                    IdRol = delegadoClub.IdRol,
                    IdFederacion = delegadoClub.IdFederacion,
                    IdClub = delegadoClub.ClubIdClub ?? 0,
                    NombrePersona = delegadoClub.Participante.Nombre + " " + delegadoClub.Participante.Apellido,
                    TipoRol = delegadoClub.RolFederacion?.Tipo ?? "Delegado",
                    NombreFederacion = delegadoClub.Federacion?.Nombre ?? "N/A",
                    NombreClub = delegadoClub.Club?.Nombre ?? "Agente Libre"
                };

                var result = new ObjectResult(delegadoClubDto)
                {
                    StatusCode = 201
                };
                return result;
            }
            catch (DbUpdateException)
            {
                return new ObjectResult(new
                {
                    message = "No se pudo guardar el delegado. Si la persona ya es entrenador, debería poder ser delegado también: verificá DNI y club."
                })
                { StatusCode = 500 };
            }
            catch (Exception)
            {
                return new ObjectResult(new { message = "Ocurrió un error al crear el delegado." }) { StatusCode = 500 };
            }
        }

        public async Task<IActionResult> PutDelegadoClub(int id, DelegadoClubCreateDto delegadoClubCreateDto)
        {
            try
            {
                if (id != delegadoClubCreateDto.ParticipanteId)
                {
                    return new BadRequestResult();
                }

                var delegadoClub = await _context.DelegadosClub.FindAsync(id);
                if (delegadoClub == null)
                {
                    return new NotFoundResult();
                }

                var rolExists = await _context.Roles.AnyAsync(r => r.IdRol == delegadoClubCreateDto.IdRol);
                if (!rolExists)
                {
                    return new BadRequestResult();
                }

                if (delegadoClubCreateDto.IdFederacion.HasValue && delegadoClubCreateDto.IdFederacion.Value > 0)
                {
                    var federacionExists = await _context.Federaciones.AnyAsync(f => f.IdFederacion == delegadoClubCreateDto.IdFederacion.Value);
                    if (!federacionExists)
                    {
                        return new BadRequestObjectResult(new { message = "Federación no encontrada." });
                    }
                }

                if (delegadoClubCreateDto.IdClub.HasValue && delegadoClubCreateDto.IdClub.Value > 0)
                {
                    var clubExists = await _context.Clubes.AnyAsync(c => c.IdClub == delegadoClubCreateDto.IdClub.Value);
                    if (!clubExists)
                    {
                        return new BadRequestObjectResult(new { message = "Club no encontrado." });
                    }
                }

                delegadoClub.IdRol = delegadoClubCreateDto.IdRol;
                delegadoClub.IdFederacion = delegadoClubCreateDto.IdFederacion;
                delegadoClub.ClubIdClub = delegadoClubCreateDto.IdClub;

                await _context.SaveChangesAsync();

                return new NoContentResult();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!await DelegadoClubExistsAsync(id))
                {
                    return new NotFoundResult();
                }
                else
                {
                    throw;
                }
            }
            catch (Exception ex)
            {
                return new ObjectResult(new { error = ex.Message, inner = ex.InnerException?.Message }) { StatusCode = 500 };
            }
        }

        public async Task<IActionResult> DeleteDelegadoClub(int id)
        {
            try
            {
                var delegadoClub = await _context.DelegadosClub.FindAsync(id);
                if (delegadoClub == null)
                {
                    return new NotFoundResult();
                }

                _context.DelegadosClub.Remove(delegadoClub);
                await _context.SaveChangesAsync();

                return new NoContentResult();
            }
            catch (DbUpdateException)
            {
                return new StatusCodeResult(500);
            }
            catch (Exception)
            {
                return new StatusCodeResult(500);
            }
        }

        private async Task<bool> DelegadoClubExistsAsync(int id)
        {
            return await _context.DelegadosClub.AnyAsync(e => e.IdParticipante == id);
        }
    }
}
