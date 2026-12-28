using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Controladores.Audit;
using SportTrack_Sigdef.Controladores.Documentacion;
using SportTrack_Sigdef.Controladores.Exceptions;
using SportTrack_Sigdef.Controladores.Pago.Dtos;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controladores.Pago
{
    public class PagoService : IPagoService
    {
        private readonly SportTrackDbContext _context;
        private readonly IAuditService _auditService;
        private readonly Cloudinary? _cloudinary;
        private readonly bool _cloudinaryConfigured;
        private readonly string _cloudName;
        private readonly ILogger<PagoService> _logger;

        public PagoService(
            SportTrackDbContext context,
            IAuditService auditService,
            IOptions<CloudinarySettings> cloudinaryOptions,
            ILogger<PagoService> logger)
        {
            _context = context;
            _auditService = auditService;
            _logger = logger;

            var settings = cloudinaryOptions?.Value ?? new CloudinarySettings();
            _cloudName = settings.CloudName?.Trim() ?? string.Empty;
            _cloudinaryConfigured =
                !string.IsNullOrWhiteSpace(settings.CloudName)
                && !string.IsNullOrWhiteSpace(settings.ApiKey)
                && !string.IsNullOrWhiteSpace(settings.ApiSecret);

            if (_cloudinaryConfigured)
            {
                _cloudinary = new Cloudinary(new Account(settings.CloudName, settings.ApiKey, settings.ApiSecret));
                _cloudinary.Api.Secure = true;
            }
        }

        public async Task<IEnumerable<PagoDto>> GetHistorialPagosAsync(int? fedId, string? role)
        {
            var query = _context.Pagos
                .Include(p => p.Club)
                .Include(p => p.Participante)
                    .ThenInclude(pa => pa.Club)
                .Include(p => p.Participante)
                    .ThenInclude(pa => pa.AtletaFederacion)
                        .ThenInclude(af => af.Club)
                .Include(p => p.CobroEvento)
                    .ThenInclude(c => c!.Evento)
                .Include(p => p.Inscripcion)
                    .ThenInclude(i => i.EventoPrueba)
                        .ThenInclude(ep => ep.Evento)
                .Include(p => p.Inscripcion)
                    .ThenInclude(i => i.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(pr => pr.Categoria)
                .Include(p => p.Inscripcion)
                    .ThenInclude(i => i.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(pr => pr.Bote)
                .Include(p => p.Inscripcion)
                    .ThenInclude(i => i.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(pr => pr.Distancia)
                .AsQueryable();

            if (role == "Admin" && fedId.HasValue)
            {
                // 1. Pagos de clubes hijos de la federación
                // 2. Pagos de atletas federados en esa federación (o club de la federación)
                // 3. Inscripciones en eventos de la federación
                query = query.Where(p =>
                    (p.Club != null && p.Club.IdFederacion == fedId.Value) ||
                    (p.ParticipanteId != null && _context.AtletasFederados.Any(af =>
                        af.ParticipanteId == p.ParticipanteId && af.IdFederacion == fedId.Value)) ||
                    (p.Participante != null && p.Participante.Club != null && p.Participante.Club.IdFederacion == fedId.Value) ||
                    (p.Inscripcion != null && p.Inscripcion.EventoPrueba != null && p.Inscripcion.EventoPrueba.Evento != null && p.Inscripcion.EventoPrueba.Evento.IdFederacion == fedId.Value) ||
                    (p.CobroEvento != null && p.CobroEvento.Evento.IdFederacion == fedId.Value)
                );
            }
            else if (role != "SuperAdmin" && role != "soporte_tecnico")
            {
                // Otros roles menores (como Club Admin) solo ven los pagos de su propio Club y Atletas
                if (fedId.HasValue)
                {
                    query = query.Where(p =>
                        p.ClubId == fedId.Value ||
                        (p.Participante != null && p.Participante.IdClub == fedId.Value) ||
                        (p.Inscripcion != null && p.Inscripcion.Participante != null && p.Inscripcion.Participante.IdClub == fedId.Value)
                    );
                }
                else
                {
                    return Enumerable.Empty<PagoDto>();
                }
            }

            var pagos = await query
                .OrderByDescending(p => p.FechaPago)
                .ToListAsync();

            return pagos.Select(p => new PagoDto
            {
                Id = p.Id,
                TipoPago = p.TipoPago,
                ClubId = p.ClubId,
                ClubNombre = p.Club?.Nombre,
                ParticipanteId = p.ParticipanteId,
                ParticipanteNombre = p.Participante != null ? $"{p.Participante.Nombre} {p.Participante.Apellido}" : null,
                ParticipanteClubId = p.Participante?.AtletaFederacion != null
                    ? p.Participante.AtletaFederacion.IdClub
                    : p.Participante?.IdClub,
                ParticipanteClubNombre = p.Participante?.AtletaFederacion != null
                    ? p.Participante.AtletaFederacion.Club?.Nombre
                    : p.Participante?.Club?.Nombre,
                InscripcionId = p.InscripcionId,
                EventoNombre = p.CobroEvento?.Evento?.Nombre ?? p.Inscripcion?.EventoPrueba?.Evento?.Nombre,
                PruebaNombre = p.Inscripcion?.EventoPrueba?.Prueba != null 
                    ? $"{p.Inscripcion.EventoPrueba.Prueba.Categoria?.Nombre} {p.Inscripcion.EventoPrueba.Prueba.Bote?.Tipo} {p.Inscripcion.EventoPrueba.Prueba.Distancia?.Descripcion}".Trim()
                    : null,
                Monto = p.Monto,
                FechaPago = p.FechaPago,
                Referencia = p.Referencia,
                RegistradoPor = p.RegistradoPor,
                Notas = p.Notas,
                AvisoPagoId = p.AvisoPagoId,
                ComprobanteUrl = p.ComprobanteUrl,
                ComprobanteNombre = p.ComprobanteNombre
            });
        }

        public async Task<PagoDto> RegistrarPagoAsync(RegistrarPagoDto dto, string registradoPor)
        {
            var pago = new Entidades.Entidades.Pago
            {
                TipoPago = dto.TipoPago,
                Monto = dto.Monto,
                Referencia = dto.Referencia,
                Notas = dto.Notas,
                RegistradoPor = registradoPor,
                FechaPago = DateTime.UtcNow
            };

            string detalleAuditoria = "";

            if (dto.TipoPago == "ClubAfiliacion")
            {
                if (!dto.ClubId.HasValue) throw new BadRequestException("ClubId es requerido para afiliación de club");
                var club = await _context.Clubes.FindAsync(dto.ClubId.Value);
                if (club == null) throw new NotFoundException($"Club con ID {dto.ClubId.Value} no encontrado");
                
                club.PagoAfiliacionAlDia = true;
                club.SolicitudPagoPendiente = false;
                pago.ClubId = club.IdClub;
                detalleAuditoria = $"Pago de afiliación anual de Club '{club.Nombre}' registrado por ${dto.Monto} (Ref: {dto.Referencia}).";
            }
            else if (dto.TipoPago == "AtletaAfiliacion")
            {
                if (!dto.ParticipanteId.HasValue) throw new BadRequestException("ParticipanteId es requerido para afiliación de atleta");
                var atleta = await _context.Participantes.FindAsync(dto.ParticipanteId.Value);
                if (atleta == null) throw new NotFoundException($"Atleta con ID {dto.ParticipanteId.Value} no encontrado");

                atleta.PagoAfiliacionAlDia = true;
                pago.ParticipanteId = atleta.ParticipanteId;

                var atletaFed = await _context.AtletasFederados.FindAsync(atleta.ParticipanteId);
                if (atletaFed != null)
                {
                    atletaFed.EstadoPago = EstadoPago.Pagado;
                }

                detalleAuditoria = $"Pago de afiliación de Atleta '{atleta.Nombre} {atleta.Apellido}' registrado por ${dto.Monto} (Ref: {dto.Referencia}).";
            }
            else if (dto.TipoPago == "InscripcionEvento")
            {
                if (!dto.InscripcionId.HasValue) throw new BadRequestException("InscripcionId es requerido para pago de inscripción");
                var inscripcion = await _context.Inscripciones
                    .Include(i => i.Participante)
                    .Include(i => i.EventoPrueba)
                        .ThenInclude(ep => ep.Evento)
                    .FirstOrDefaultAsync(i => i.IdInscripcion == dto.InscripcionId.Value);
                if (inscripcion == null) throw new NotFoundException($"Inscripción con ID {dto.InscripcionId.Value} no encontrada");

                var eventoCobroId = inscripcion.EventoPrueba.IdEvento;
                var cobro = inscripcion.IdParticipante.HasValue
                    ? await _context.CobrosEvento.FirstOrDefaultAsync(c =>
                        c.EventoId == eventoCobroId && c.ParticipanteId == inscripcion.IdParticipante.Value)
                    : null;
                if (cobro != null)
                {
                    if (cobro.Pagado)
                        throw new BadRequestException("Este atleta ya tiene abonada la inscripción a este evento.");
                    if (!cobro.Activo)
                        throw new BadRequestException("La inscripción del atleta a este evento fue cancelada.");
                    if (dto.Monto != cobro.Monto)
                        throw new BadRequestException($"El monto de inscripción al evento es {FormatMoneyAr(cobro.Monto)}.");
                    cobro.Pagado = true;
                    cobro.MontoPagado = dto.Monto;
                    cobro.FechaPago = pago.FechaPago;
                    pago.CobroEvento = cobro;
                }

                await ApplyPagoToEventoParticipanteAsync(inscripcion, pagado: true);
                pago.InscripcionId = inscripcion.IdInscripcion;
                pago.ParticipanteId = inscripcion.IdParticipante;
                string atletaName = inscripcion.Participante != null ? $"{inscripcion.Participante.Nombre} {inscripcion.Participante.Apellido}" : "Atleta";
                string eventoName = inscripcion.EventoPrueba?.Evento?.Nombre ?? "Evento";
                detalleAuditoria = $"Pago de inscripción de {atletaName} al evento '{eventoName}' registrado por ${dto.Monto} (Ref: {dto.Referencia}).";
            }
            else
            {
                throw new BadRequestException($"Tipo de pago '{dto.TipoPago}' inválido");
            }

            _context.Pagos.Add(pago);
            await _context.SaveChangesAsync();

            await _auditService.RegistrarAccionAsync("REGISTRAR_PAGO", detalleAuditoria, registradoPor, "Pagos");

            // Cargar datos para retornar DTO completo
            var pagoCargado = await _context.Pagos
                .Include(p => p.Club)
                .Include(p => p.Participante)
                .Include(p => p.Inscripcion)
                    .ThenInclude(i => i.EventoPrueba)
                        .ThenInclude(ep => ep.Evento)
                .FirstOrDefaultAsync(p => p.Id == pago.Id);

            return new PagoDto
            {
                Id = pago.Id,
                TipoPago = pago.TipoPago,
                ClubId = pago.ClubId,
                ClubNombre = pagoCargado?.Club?.Nombre,
                ParticipanteId = pago.ParticipanteId,
                ParticipanteNombre = pagoCargado?.Participante != null ? $"{pagoCargado.Participante.Nombre} {pagoCargado.Participante.Apellido}" : null,
                InscripcionId = pago.InscripcionId,
                EventoNombre = pagoCargado?.Inscripcion?.EventoPrueba?.Evento?.Nombre,
                Monto = pago.Monto,
                FechaPago = pago.FechaPago,
                Referencia = pago.Referencia,
                RegistradoPor = pago.RegistradoPor,
                Notas = pago.Notas
            };
        }

        public async Task<bool> ToggleClubPagoStatusAsync(int clubId, bool alDia)
        {
            var club = await _context.Clubes.FindAsync(clubId);
            if (club == null) throw new NotFoundException($"Club con ID {clubId} no encontrado");

            club.PagoAfiliacionAlDia = alDia;
            if (alDia)
            {
                club.SolicitudPagoPendiente = false;
            }
            _context.Clubes.Update(club);
            var result = await _context.SaveChangesAsync() > 0;

            if (result)
            {
                string estadoStr = alDia ? "Al Día" : "Deudor";
                await _auditService.RegistrarAccionAsync("TOGGLE_PAGO_CLUB", $"Se cambió el estado de afiliación del Club '{club.Nombre}' a '{estadoStr}'", null, "Pagos");
            }

            return result;
        }

        public async Task<bool> SetSolicitudPagoPendienteAsync(int clubId, bool pendiente)
        {
            var club = await _context.Clubes.FindAsync(clubId);
            if (club == null) throw new NotFoundException($"Club con ID {clubId} no encontrado");

            club.SolicitudPagoPendiente = pendiente;
            _context.Clubes.Update(club);
            return await _context.SaveChangesAsync() > 0;
        }

        public async Task<bool> ToggleAtletaPagoStatusAsync(int participanteId, bool alDia)
        {
            var atleta = await _context.Participantes.FindAsync(participanteId);
            if (atleta == null) throw new NotFoundException($"Atleta con ID {participanteId} no encontrado");

            atleta.PagoAfiliacionAlDia = alDia;
            _context.Participantes.Update(atleta);

            var atletaFed = await _context.AtletasFederados.FindAsync(participanteId);
            if (atletaFed != null)
            {
                atletaFed.EstadoPago = alDia ? EstadoPago.Pagado : EstadoPago.Pendiente;
            }

            var result = await _context.SaveChangesAsync() > 0;

            if (result)
            {
                string estadoStr = alDia ? "Al Día" : "Deudor";
                await _auditService.RegistrarAccionAsync("TOGGLE_PAGO_ATLETA", $"Se cambió el estado de afiliación del Atleta '{atleta.Nombre} {atleta.Apellido}' a '{estadoStr}'", null, "Pagos");
            }

            return result;
        }

        public async Task<bool> ToggleInscripcionPagoStatusAsync(int inscripcionId, bool pagado)
        {
            var inscripcion = await _context.Inscripciones
                .Include(i => i.Participante)
                .Include(i => i.EventoPrueba)
                    .ThenInclude(ep => ep.Evento)
                .FirstOrDefaultAsync(i => i.IdInscripcion == inscripcionId);
            if (inscripcion == null) throw new NotFoundException($"Inscripción con ID {inscripcionId} no encontrada");

            if (inscripcion.IdParticipante.HasValue)
            {
                var eventoId = inscripcion.EventoPrueba.IdEvento;
                var cobro = await _context.CobrosEvento.FirstOrDefaultAsync(c =>
                    c.EventoId == eventoId && c.ParticipanteId == inscripcion.IdParticipante.Value);
                if (cobro != null && cobro.Pagado != pagado)
                {
                    if (!pagado && await _context.Pagos.AnyAsync(p => p.CobroEventoId == cobro.Id))
                        throw new BadRequestException("El cobro tiene un recibo registrado. Eliminá el recibo desde el historial para volver a dejarlo pendiente.");
                    cobro.Pagado = pagado;
                    cobro.MontoPagado = pagado ? cobro.Monto : null;
                    cobro.FechaPago = pagado ? DateTime.UtcNow : null;
                }
            }

            await ApplyPagoToEventoParticipanteAsync(inscripcion, pagado);
            var result = await _context.SaveChangesAsync() > 0;

            if (result)
            {
                string estadoStr = pagado ? "Pagado" : "Pendiente";
                string atletaName = inscripcion.Participante != null ? $"{inscripcion.Participante.Nombre} {inscripcion.Participante.Apellido}" : "Atleta";
                string eventoName = inscripcion.EventoPrueba?.Evento?.Nombre ?? "Evento";
                await _auditService.RegistrarAccionAsync("TOGGLE_PAGO_INSCRIPCION", $"Se cambió el estado de pago de inscripción de '{atletaName}' al evento '{eventoName}' a '{estadoStr}'", null, "Pagos");
            }

            return result;
        }

        /// <summary>
        /// El cobro es por atleta y evento: todas las pruebas de ese participante
        /// en el mismo evento quedan con el mismo estado de pago.
        /// </summary>
        private async Task ApplyPagoToEventoParticipanteAsync(Entidades.Entidades.Inscripcion inscripcion, bool pagado)
        {
            var participanteId = inscripcion.IdParticipante;
            var eventoId = inscripcion.EventoPrueba?.IdEvento ?? 0;

            if (eventoId == 0)
            {
                eventoId = await _context.EventoPruebas
                    .Where(ep => ep.IdEventoPrueba == inscripcion.IdEventoPrueba)
                    .Select(ep => ep.IdEvento)
                    .FirstOrDefaultAsync();
            }

            if (!participanteId.HasValue || eventoId == 0)
            {
                inscripcion.Pagado = pagado;
                return;
            }

            var related = await _context.Inscripciones
                .Where(i => i.IdParticipante == participanteId.Value && i.EventoPrueba.IdEvento == eventoId)
                .ToListAsync();

            if (related.Count == 0)
            {
                inscripcion.Pagado = pagado;
                return;
            }

            foreach (var item in related)
                item.Pagado = pagado;
        }

        public async Task<bool> EliminarPagoAsync(int pagoId, string eliminadoPor)
        {
            var pago = await _context.Pagos
                .Include(p => p.Club)
                .Include(p => p.Participante)
                .FirstOrDefaultAsync(p => p.Id == pagoId);

            if (pago == null) throw new NotFoundException($"Pago con ID {pagoId} no encontrado");

            var detalle =
                $"Se eliminó el recibo #{pago.Id} ({pago.TipoPago}) por ${pago.Monto}" +
                (pago.Club != null ? $" — Club '{pago.Club.Nombre}'" : "") +
                (pago.Participante != null ? $" — Atleta '{pago.Participante.Nombre} {pago.Participante.Apellido}'" : "") +
                $" (Ref: {pago.Referencia}).";

            _context.Pagos.Remove(pago);
            var result = await _context.SaveChangesAsync() > 0;

            if (result)
            {
                await _auditService.RegistrarAccionAsync("ELIMINAR_PAGO", detalle, eliminadoPor, "Pagos");
            }

            return result;
        }

        public async Task<int> EliminarPagosAsync(IEnumerable<int> pagoIds, string eliminadoPor)
        {
            var ids = pagoIds?.Distinct().ToList() ?? new List<int>();
            if (ids.Count == 0) return 0;

            var pagos = await _context.Pagos
                .Where(p => ids.Contains(p.Id))
                .ToListAsync();

            if (pagos.Count == 0) return 0;

            _context.Pagos.RemoveRange(pagos);
            await _context.SaveChangesAsync();

            await _auditService.RegistrarAccionAsync(
                "ELIMINAR_PAGOS",
                $"Se eliminaron {pagos.Count} recibo(s): {string.Join(", ", pagos.Select(p => $"#{p.Id}"))}.",
                eliminadoPor,
                "Pagos");

            return pagos.Count;
        }

        // ============================================================
        // AVISOS DE PAGO (CLUB -> FEDERACIÓN)
        // ============================================================

        private static string EstadoAvisoLabel(int estado) => estado switch
        {
            0 => "Pendiente",
            1 => "Aprobado",
            2 => "Rechazado",
            _ => "Pendiente"
        };

        private static List<int> ParseAtletasIds(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<int>();
            try
            {
                return (JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>())
                    .Where(id => id > 0)
                    .Distinct()
                    .ToList();
            }
            catch
            {
                return new List<int>();
            }
        }

        private static string NormalizeSistemaOrigen(string? raw)
        {
            var v = (raw ?? string.Empty).Trim().ToLowerInvariant();
            return v == MensajeriaSistemaOrigen.SportTrack
                ? MensajeriaSistemaOrigen.SportTrack
                : MensajeriaSistemaOrigen.Sigdef;
        }

        private static string FormatMoneyAr(decimal amount) =>
            amount.ToString("C2", CultureInfo.GetCultureInfo("es-AR"));

        private async Task<List<AvisoPagoDto>> HydrateAvisosAsync(List<AvisoPago> avisos)
        {
            if (avisos.Count == 0) return new List<AvisoPagoDto>();

            var idsByAviso = avisos.ToDictionary(a => a.Id, a => ParseAtletasIds(a.AtletasIdsJson));
            var allAtletaIds = idsByAviso.Values.SelectMany(x => x).Distinct().ToList();

            var participantes = allAtletaIds.Count == 0
                ? new Dictionary<int, (string Nombre, string Dni)>()
                : await _context.Participantes
                    .AsNoTracking()
                    .Where(p => allAtletaIds.Contains(p.ParticipanteId))
                    .Select(p => new { p.ParticipanteId, p.Nombre, p.Apellido, p.Dni })
                    .ToDictionaryAsync(
                        p => p.ParticipanteId,
                        p => (Nombre: $"{p.Nombre} {p.Apellido}".Trim(), Dni: p.Dni ?? string.Empty));

            var estadosByAtleta = allAtletaIds.Count == 0
                ? new Dictionary<int, int>()
                : await _context.AtletasFederados
                    .AsNoTracking()
                    .Where(af => allAtletaIds.Contains(af.ParticipanteId))
                    .Select(af => new { af.ParticipanteId, af.EstadoPago })
                    .ToDictionaryAsync(af => af.ParticipanteId, af => (int)af.EstadoPago);

            return avisos.Select(a =>
            {
                var ids = idsByAviso[a.Id];
                var atletasList = ids.Select(pid =>
                {
                    participantes.TryGetValue(pid, out var pInfo);
                    estadosByAtleta.TryGetValue(pid, out var est);
                    return new AvisoPagoAtletaDto
                    {
                        ParticipanteId = pid,
                        NombreCompleto = string.IsNullOrWhiteSpace(pInfo.Nombre) ? $"Atleta #{pid}" : pInfo.Nombre,
                        Documento = pInfo.Dni ?? string.Empty,
                        EstadoPagoActual = est
                    };
                }).ToList();

                return new AvisoPagoDto
                {
                    Id = a.Id,
                    IdFederacion = a.IdFederacion,
                    IdClub = a.IdClub,
                    ClubNombre = a.Club?.Nombre ?? $"Club #{a.IdClub}",
                    EnviadoPor = a.EnviadoPor,
                    IncluyeAfiliacionClub = a.IncluyeAfiliacionClub,
                    Atletas = atletasList,
                    CantidadAtletas = atletasList.Count,
                    MontoInformado = a.MontoInformado,
                    MedioPago = a.MedioPago,
                    Referencia = a.Referencia,
                    Notas = a.Notas,
                    Estado = a.Estado,
                    EstadoLabel = EstadoAvisoLabel(a.Estado),
                    FechaEnvio = a.FechaEnvio,
                    FechaRevision = a.FechaRevision,
                    RevisadoPor = a.RevisadoPor,
                    MotivoRechazo = a.MotivoRechazo,
                    ComprobanteUrl = a.ComprobanteUrl,
                    ComprobanteNombre = a.ComprobanteNombre,
                    ComprobanteContentType = a.ComprobanteContentType
                };
            }).ToList();
        }

        public async Task<IEnumerable<AvisoPagoDto>> GetAvisosPagoAsync(int? fedId, int? clubId, string? role)
        {
            var query = _context.AvisosPago
                .AsNoTracking()
                .Include(a => a.Club)
                .AsQueryable();

            if (string.Equals(role, "Club", StringComparison.OrdinalIgnoreCase))
            {
                if (!clubId.HasValue || clubId.Value <= 0)
                    return Enumerable.Empty<AvisoPagoDto>();

                query = query.Where(a => a.IdClub == clubId.Value);
            }
            else if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                if (!fedId.HasValue || fedId.Value <= 0)
                    return Enumerable.Empty<AvisoPagoDto>();

                query = query.Where(a => a.IdFederacion == fedId.Value);
            }
            else if (fedId.HasValue && fedId.Value > 0)
            {
                query = query.Where(a => a.IdFederacion == fedId.Value);
            }

            var avisos = await query
                .OrderBy(a => a.Estado == 0 ? 0 : 1)
                .ThenByDescending(a => a.FechaEnvio)
                .Take(200)
                .ToListAsync();

            return await HydrateAvisosAsync(avisos);
        }

        public async Task<AvisoPagoDto> CrearAvisoPagoAsync(
            CrearAvisoPagoDto dto,
            int clubId,
            int? usuarioId,
            string username,
            string sistemaOrigen,
            IFormFile? comprobante = null)
        {
            if (dto == null) throw new BadRequestException("Datos del aviso requeridos.");

            if (comprobante != null)
            {
                try
                {
                    FileUploadRules.Validate(comprobante);
                }
                catch (ArgumentException ex)
                {
                    throw new BadRequestException(ex.Message);
                }
            }

            var club = await _context.Clubes
                .Include(c => c.Federacion)
                .FirstOrDefaultAsync(c => c.IdClub == clubId);

            if (club == null) throw new NotFoundException($"Club con ID {clubId} no encontrado.");
            if (!club.IdFederacion.HasValue || club.IdFederacion.Value <= 0)
                throw new BadRequestException("El club no tiene una federación asociada.");

            var atletasIds = (dto.AtletasIds ?? new List<int>())
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (!dto.IncluyeAfiliacionClub && atletasIds.Count == 0)
                throw new BadRequestException("Seleccioná al menos un atleta adeudado o la afiliación anual del club.");

            if (dto.MontoInformado <= 0)
                throw new BadRequestException("Indicá un monto abonado mayor a 0.");

            var medioPago = (dto.MedioPago ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(medioPago))
                throw new BadRequestException("Indicá el medio de pago utilizado.");
            if (medioPago.Length > 80) medioPago = medioPago[..80];

            var referencia = (dto.Referencia ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(referencia))
                throw new BadRequestException("Indicá la referencia o número de comprobante.");
            if (referencia.Length > 120) referencia = referencia[..120];

            var notas = string.IsNullOrWhiteSpace(dto.Notas) ? null : dto.Notas.Trim();
            if (notas != null && notas.Length > 1000) notas = notas[..1000];

            // Verificar que los atletas pertenezcan al club
            var atletasDelClub = new List<(int Id, string Nombre, string Apellido, string NombreCompleto, string Dni)>();
            if (atletasIds.Count > 0)
            {
                var found = await _context.AtletasFederados
                    .AsNoTracking()
                    .Include(af => af.Participante)
                    .Where(af => atletasIds.Contains(af.ParticipanteId) && af.IdClub == clubId)
                    .Select(af => new
                    {
                        af.ParticipanteId,
                        Nombre = af.Participante != null ? af.Participante.Nombre : "",
                        Apellido = af.Participante != null ? af.Participante.Apellido : "",
                        Dni = af.Participante != null ? af.Participante.Dni : ""
                    })
                    .ToListAsync();

                if (found.Count != atletasIds.Count)
                    throw new BadRequestException("Alguno de los atletas seleccionados no pertenece a tu club.");

                atletasDelClub = found
                    .Select(x => (
                        x.ParticipanteId,
                        x.Nombre ?? string.Empty,
                        x.Apellido ?? string.Empty,
                        $"{x.Nombre} {x.Apellido}".Trim(),
                        x.Dni ?? string.Empty))
                    .ToList();
            }

            // Resolver IdUsuario del remitente si no vino en el parámetro
            int? remitenteUsuarioId = usuarioId;
            if (!remitenteUsuarioId.HasValue && !string.IsNullOrWhiteSpace(username))
            {
                remitenteUsuarioId = await _context.Usuarios
                    .AsNoTracking()
                    .Where(u => u.Username == username)
                    .Select(u => (int?)u.IdUsuario)
                    .FirstOrDefaultAsync();
            }

            var ahora = DateTime.UtcNow;
            var solicitudClubPrevia = club.SolicitudPagoPendiente;
            var aviso = new AvisoPago
            {
                IdFederacion = club.IdFederacion.Value,
                IdClub = club.IdClub,
                EnviadoPorUsuarioId = remitenteUsuarioId,
                EnviadoPor = string.IsNullOrWhiteSpace(username) ? club.Nombre : username,
                IncluyeAfiliacionClub = dto.IncluyeAfiliacionClub,
                AtletasIdsJson = JsonSerializer.Serialize(atletasIds),
                MontoInformado = dto.MontoInformado,
                MedioPago = medioPago,
                Referencia = referencia,
                Notas = notas,
                Estado = 0,
                FechaEnvio = ahora
            };

            _context.AvisosPago.Add(aviso);

            if (dto.IncluyeAfiliacionClub)
            {
                club.SolicitudPagoPendiente = true;
            }

            await _context.SaveChangesAsync();

            if (comprobante != null)
            {
                try
                {
                    var upload = await UploadComprobanteAsync(comprobante, aviso, club, atletasDelClub, ahora);
                    aviso.ComprobanteUrl = upload.Url;
                    aviso.ComprobantePublicId = upload.PublicId;
                    aviso.ComprobanteNombre = upload.Nombre;
                    aviso.ComprobanteContentType = upload.ContentType;
                    await _context.SaveChangesAsync();
                }
                catch
                {
                    _context.AvisosPago.Remove(aviso);
                    club.SolicitudPagoPendiente = solicitudClubPrevia;
                    await _context.SaveChangesAsync();
                    throw;
                }
            }

            // Enviar mensaje interno automático a los Admin de la federación
            if (remitenteUsuarioId.HasValue)
            {
                var admins = await _context.Usuarios
                    .AsNoTracking()
                    .Where(u => u.EstaActivo
                        && u.RolFederacion == "Admin"
                        && u.IdFederacion == club.IdFederacion.Value
                        && u.IdUsuario != remitenteUsuarioId.Value)
                    .ToListAsync();

                if (admins.Count > 0)
                {
                    var sistema = NormalizeSistemaOrigen(sistemaOrigen);
                    var asunto = $"Aviso de pago #{aviso.Id} — {club.Nombre}";
                    if (asunto.Length > 150) asunto = asunto[..150];

                    var sb = new StringBuilder();
                    sb.AppendLine($"El club «{club.Nombre}» informó un pago para su corroboración:");
                    sb.AppendLine();
                    sb.AppendLine($"• Monto abonado: {FormatMoneyAr(aviso.MontoInformado)}");
                    sb.AppendLine($"• Medio de pago: {aviso.MedioPago}");
                    sb.AppendLine($"• Referencia / Comprobante: {aviso.Referencia}");
                    if (!string.IsNullOrWhiteSpace(aviso.ComprobanteNombre))
                        sb.AppendLine($"• Comprobante adjunto: {aviso.ComprobanteNombre}");
                    if (aviso.IncluyeAfiliacionClub)
                        sb.AppendLine("• Incluye: Afiliación anual del club");
                    if (atletasDelClub.Count > 0)
                    {
                        sb.AppendLine($"• Atletas incluidos ({atletasDelClub.Count}):");
                        foreach (var a in atletasDelClub.Take(35))
                        {
                            var dniPart = string.IsNullOrWhiteSpace(a.Dni) ? "" : $" (DNI {a.Dni})";
                            sb.AppendLine($"   - {a.NombreCompleto}{dniPart}");
                        }
                        if (atletasDelClub.Count > 35)
                            sb.AppendLine($"   ... y {atletasDelClub.Count - 35} atleta(s) más.");
                    }
                    if (!string.IsNullOrWhiteSpace(aviso.Notas))
                    {
                        sb.AppendLine();
                        sb.AppendLine($"Detalle del club: {aviso.Notas}");
                    }
                    sb.AppendLine();
                    sb.Append("Ingresá a Pagos → Avisos de clubes para corroborarlo y aprobar todos los estados en un clic.");

                    var cuerpo = sb.ToString();
                    if (cuerpo.Length > 2000) cuerpo = cuerpo[..1997] + "...";

                    foreach (var admin in admins)
                    {
                        var hilo = new Hilo
                        {
                            Asunto = asunto,
                            SistemaOrigen = sistema,
                            CreadoEn = ahora,
                            UltimoMensajeEn = ahora
                        };
                        var mensaje = new Mensaje
                        {
                            Hilo = hilo,
                            RemitenteId = remitenteUsuarioId.Value,
                            DestinatarioId = admin.IdUsuario,
                            Cuerpo = cuerpo,
                            EnviadoEn = ahora
                        };
                        _context.Hilos.Add(hilo);
                        _context.Mensajes.Add(mensaje);
                    }
                    await _context.SaveChangesAsync();
                }
            }

            await _auditService.RegistrarAccionAsync(
                "AVISO_PAGO_ENVIADO",
                $"Club '{club.Nombre}' envió aviso de pago #{aviso.Id} por {FormatMoneyAr(aviso.MontoInformado)} ({aviso.MedioPago}, Ref: {aviso.Referencia}) — {atletasIds.Count} atleta(s)" +
                (aviso.IncluyeAfiliacionClub ? " + afiliación club" : "") +
                (!string.IsNullOrWhiteSpace(aviso.ComprobanteNombre) ? " (con comprobante adjunto)." : "."),
                username,
                "Pagos");

            aviso.Club = club;
            var hydrated = await HydrateAvisosAsync(new List<AvisoPago> { aviso });
            return hydrated[0];
        }

        private async Task<(string Url, string? PublicId, string Nombre, string ContentType)> UploadComprobanteAsync(
            IFormFile file,
            AvisoPago aviso,
            Entidades.Entidades.Club club,
            List<(int Id, string Nombre, string Apellido, string NombreCompleto, string Dni)> atletas,
            DateTime ahora)
        {
            var nombreOriginal = Path.GetFileName(file.FileName ?? "comprobante");
            if (nombreOriginal.Length > 260) nombreOriginal = nombreOriginal[..260];
            var contentType = string.IsNullOrWhiteSpace(file.ContentType)
                ? "application/octet-stream"
                : file.ContentType.Trim();
            if (contentType.Length > 100) contentType = contentType[..100];

            if (!_cloudinaryConfigured || _cloudinary == null)
            {
                _logger.LogWarning(
                    "Upload comprobante SIN Cloudinary (fallback BD). avisoId={AvisoId} clubId={ClubId}",
                    aviso.Id, club.IdClub);

                await using var ms = new MemoryStream();
                await file.CopyToAsync(ms);
                var base64 = Convert.ToBase64String(ms.ToArray());
                return ($"data:{contentType};base64,{base64}", null, nombreOriginal, contentType);
            }

            var (folder, publicIdValue, tags) = BuildComprobanteCloudinaryPath(aviso, club, atletas, ahora);
            var contextDict = new StringDictionary
            {
                { "aviso_id", aviso.Id.ToString(CultureInfo.InvariantCulture) },
                { "federacion_id", aviso.IdFederacion.ToString(CultureInfo.InvariantCulture) },
                { "club_id", aviso.IdClub.ToString(CultureInfo.InvariantCulture) },
                { "monto", aviso.MontoInformado.ToString("0.00", CultureInfo.InvariantCulture) },
                { "medio_pago", aviso.MedioPago },
                { "referencia", aviso.Referencia },
                { "incluye_club", aviso.IncluyeAfiliacionClub ? "true" : "false" },
                { "atletas_count", atletas.Count.ToString(CultureInfo.InvariantCulture) }
            };
            if (atletas.Count > 0)
            {
                contextDict["atletas_ids"] = string.Join(",", atletas.Take(50).Select(a => a.Id));
            }

            await using var stream = file.OpenReadStream();
            string urlArchivo;
            string? publicId;

            if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                var imageParams = new ImageUploadParams
                {
                    File = new FileDescription(nombreOriginal, stream),
                    Folder = folder,
                    PublicId = publicIdValue,
                    Tags = tags,
                    Context = contextDict
                };
                var imageResult = await _cloudinary.UploadAsync(imageParams);
                if (imageResult.Error != null)
                    throw new InvalidOperationException($"Cloudinary: {imageResult.Error.Message}");

                urlArchivo = imageResult.SecureUrl?.ToString() ?? imageResult.Url?.ToString()
                    ?? throw new InvalidOperationException("Cloudinary no devolvió URL.");
                publicId = imageResult.PublicId;
            }
            else
            {
                var rawParams = new RawUploadParams
                {
                    File = new FileDescription(nombreOriginal, stream),
                    Folder = folder,
                    PublicId = publicIdValue,
                    Tags = tags,
                    Context = contextDict
                };
                var rawResult = await _cloudinary.UploadAsync(rawParams);
                if (rawResult.Error != null)
                    throw new InvalidOperationException($"Cloudinary: {rawResult.Error.Message}");

                urlArchivo = rawResult.SecureUrl?.ToString() ?? rawResult.Url?.ToString()
                    ?? throw new InvalidOperationException("Cloudinary no devolvió URL.");
                publicId = rawResult.PublicId;
            }

            _logger.LogInformation(
                "Upload comprobante Cloudinary OK. cloud={CloudName} folder={Folder} publicId={PublicId} avisoId={AvisoId}",
                _cloudName, folder, publicId, aviso.Id);

            return (urlArchivo, publicId, nombreOriginal, contentType);
        }

        /// <summary>
        /// Opción A — Carpetas bajo sigdef/{federacion}/{club}/pagos/:
        /// - Solo club: sigdef/fed-.../club-.../pagos/afiliacion-club/{anio}/aviso-{id}_{fecha}_afiliacion-club
        /// - Individual (1 atleta): sigdef/fed-.../club-.../pagos/individual/persona-{id}-{apellido-nombre}/aviso-{id}_{fecha}
        /// - Grupal / Total (2+ atletas o atletas + club): sigdef/fed-.../club-.../pagos/grupales/{anio}/aviso-{id}_{fecha}_{N}-atletas
        /// </summary>
        private static (string Folder, string PublicId, string Tags) BuildComprobanteCloudinaryPath(
            AvisoPago aviso,
            Entidades.Entidades.Club club,
            List<(int Id, string Nombre, string Apellido, string NombreCompleto, string Dni)> atletas,
            DateTime ahora)
        {
            var fed = club.Federacion;
            var fedSegment = fed != null
                ? $"fed-{fed.IdFederacion}-{Slug(fed.Sigla ?? fed.Nombre)}"
                : $"fed-{aviso.IdFederacion}";

            var clubSegment = $"club-{club.IdClub}-{Slug(club.Siglas ?? club.Nombre)}";
            var timestamp = ahora.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            var anio = ahora.Year.ToString(CultureInfo.InvariantCulture);

            var tags = new List<string>
            {
                "comprobante",
                $"fed-{aviso.IdFederacion}",
                $"club-{club.IdClub}",
                $"aviso-{aviso.Id}"
            };

            if (atletas.Count == 0 && aviso.IncluyeAfiliacionClub)
            {
                tags.Add("afiliacion-club");
                return (
                    $"sigdef/{fedSegment}/{clubSegment}/pagos/afiliacion-club/{anio}",
                    $"aviso-{aviso.Id}_{timestamp}_afiliacion-club",
                    string.Join(",", tags));
            }

            if (atletas.Count == 1 && !aviso.IncluyeAfiliacionClub)
            {
                var atleta = atletas[0];
                var personaLabel = $"{atleta.Apellido}-{atleta.Nombre}".Trim('-');
                var personaSegment = $"persona-{atleta.Id}-{Slug(personaLabel)}";
                tags.Add("individual");
                tags.Add($"persona-{atleta.Id}");
                return (
                    $"sigdef/{fedSegment}/{clubSegment}/pagos/individual/{personaSegment}",
                    $"aviso-{aviso.Id}_{timestamp}",
                    string.Join(",", tags));
            }

            tags.Add("grupal");
            if (aviso.IncluyeAfiliacionClub) tags.Add("afiliacion-club");
            foreach (var a in atletas.Take(20))
            {
                tags.Add($"persona-{a.Id}");
            }

            var suffix = aviso.IncluyeAfiliacionClub
                ? $"club+{atletas.Count}-atletas"
                : $"{atletas.Count}-atletas";

            return (
                $"sigdef/{fedSegment}/{clubSegment}/pagos/grupales/{anio}",
                $"aviso-{aviso.Id}_{timestamp}_{suffix}",
                string.Join(",", tags));
        }

        private static string Slug(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "sin-nombre";

            var normalized = value.Trim().ToLowerInvariant()
                .Replace('á', 'a').Replace('à', 'a').Replace('ä', 'a').Replace('â', 'a')
                .Replace('é', 'e').Replace('è', 'e').Replace('ë', 'e').Replace('ê', 'e')
                .Replace('í', 'i').Replace('ì', 'i').Replace('ï', 'i').Replace('î', 'i')
                .Replace('ó', 'o').Replace('ò', 'o').Replace('ö', 'o').Replace('ô', 'o')
                .Replace('ú', 'u').Replace('ù', 'u').Replace('ü', 'u').Replace('û', 'u')
                .Replace('ñ', 'n').Replace('ç', 'c');

            var sb = new StringBuilder(normalized.Length);
            var lastWasDash = false;

            foreach (var ch in normalized)
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
                {
                    sb.Append(ch);
                    lastWasDash = false;
                }
                else if (ch is ' ' or '_' or '-' or '.')
                {
                    if (!lastWasDash && sb.Length > 0)
                    {
                        sb.Append('-');
                        lastWasDash = true;
                    }
                }
            }

            var slug = sb.ToString().Trim('-');
            if (string.IsNullOrEmpty(slug)) return "sin-nombre";
            return slug.Length <= 40 ? slug : slug[..40].TrimEnd('-');
        }

        public async Task<AvisoPagoDto> AprobarAvisoPagoAsync(
            int avisoId,
            int? scopedFedId,
            bool isGlobalAdmin,
            string revisadoPor,
            int? revisorUsuarioId,
            string sistemaOrigen)
        {
            var aviso = await _context.AvisosPago
                .Include(a => a.Club)
                .Include(a => a.Federacion)
                .FirstOrDefaultAsync(a => a.Id == avisoId);

            if (aviso == null) throw new NotFoundException($"Aviso de pago #{avisoId} no encontrado.");
            if (!isGlobalAdmin && (!scopedFedId.HasValue || aviso.IdFederacion != scopedFedId.Value))
                throw new UnauthorizedException("No tenés permisos para aprobar avisos de otra federación.");
            if (aviso.Estado != 0)
                throw new BadRequestException("Este aviso de pago ya fue revisado anteriormente.");

            var ahora = DateTime.UtcNow;
            var atletasIds = ParseAtletasIds(aviso.AtletasIdsJson);
            var notasBase = $"Medio: {aviso.MedioPago} | Aviso #{aviso.Id}" +
                (string.IsNullOrWhiteSpace(aviso.Notas) ? "" : $" — {aviso.Notas}");

            // Calcular reparto de montos para que los recibos sumen exactamente MontoInformado
            decimal montoClub = 0m;
            decimal montoRestanteAtletas = aviso.MontoInformado;

            if (aviso.IncluyeAfiliacionClub)
            {
                if (atletasIds.Count == 0)
                {
                    montoClub = aviso.MontoInformado;
                    montoRestanteAtletas = 0m;
                }
                else
                {
                    var tarifaClub = aviso.Federacion?.TarifaClub ?? 0m;
                    if (tarifaClub > 0m && tarifaClub < aviso.MontoInformado)
                    {
                        montoClub = tarifaClub;
                        montoRestanteAtletas = aviso.MontoInformado - tarifaClub;
                    }
                    else
                    {
                        montoClub = Math.Round(aviso.MontoInformado / (atletasIds.Count + 1), 2);
                        montoRestanteAtletas = aviso.MontoInformado - montoClub;
                    }
                }

                if (aviso.Club != null)
                {
                    aviso.Club.PagoAfiliacionAlDia = true;
                    aviso.Club.EstadoMatricula = EstadoPago.Pagado;
                    aviso.Club.SolicitudPagoPendiente = false;
                }

                _context.Pagos.Add(new Entidades.Entidades.Pago
                {
                    TipoPago = "ClubAfiliacion",
                    ClubId = aviso.IdClub,
                    Monto = montoClub,
                    Referencia = aviso.Referencia,
                    Notas = notasBase,
                    RegistradoPor = revisadoPor,
                    FechaPago = ahora,
                    AvisoPagoId = aviso.Id,
                    ComprobanteUrl = aviso.ComprobanteUrl,
                    ComprobanteNombre = aviso.ComprobanteNombre
                });
            }

            if (atletasIds.Count > 0)
            {
                var participantes = await _context.Participantes
                    .Where(p => atletasIds.Contains(p.ParticipanteId))
                    .ToListAsync();
                var atletasFed = await _context.AtletasFederados
                    .Where(af => atletasIds.Contains(af.ParticipanteId))
                    .ToListAsync();

                foreach (var p in participantes)
                {
                    p.PagoAfiliacionAlDia = true;
                }
                foreach (var af in atletasFed)
                {
                    af.EstadoPago = EstadoPago.Pagado;
                }

                var montoUnitario = Math.Round(montoRestanteAtletas / atletasIds.Count, 2);
                decimal acumulado = 0m;

                for (int i = 0; i < atletasIds.Count; i++)
                {
                    var pid = atletasIds[i];
                    var montoItem = (i == atletasIds.Count - 1)
                        ? Math.Max(0m, montoRestanteAtletas - acumulado)
                        : montoUnitario;
                    acumulado += montoItem;

                    _context.Pagos.Add(new Entidades.Entidades.Pago
                    {
                        TipoPago = "AtletaAfiliacion",
                        ClubId = aviso.IdClub,
                        ParticipanteId = pid,
                        Monto = montoItem,
                        Referencia = aviso.Referencia,
                        Notas = notasBase,
                        RegistradoPor = revisadoPor,
                        FechaPago = ahora,
                        AvisoPagoId = aviso.Id,
                        ComprobanteUrl = aviso.ComprobanteUrl,
                        ComprobanteNombre = aviso.ComprobanteNombre
                    });
                }
            }

            aviso.Estado = 1;
            aviso.FechaRevision = ahora;
            aviso.RevisadoPor = revisadoPor;
            aviso.MotivoRechazo = null;

            await _context.SaveChangesAsync();

            // Notificar al club por mensajería interna
            await NotificarResultadoAvisoAlClubAsync(
                aviso,
                aprobado: true,
                motivoRechazo: null,
                revisadoPor: revisadoPor,
                revisorUsuarioId: revisorUsuarioId,
                cantidadAtletas: atletasIds.Count,
                sistemaOrigen: sistemaOrigen);

            await _auditService.RegistrarAccionAsync(
                "AVISO_PAGO_APROBADO",
                $"Se aprobó el aviso de pago #{aviso.Id} de '{aviso.Club?.Nombre ?? $"Club #{aviso.IdClub}"}' por {FormatMoneyAr(aviso.MontoInformado)} (Ref: {aviso.Referencia}). " +
                $"Se marcaron como pagados {atletasIds.Count} atleta(s)" + (aviso.IncluyeAfiliacionClub ? " y la afiliación del club." : "."),
                revisadoPor,
                "Pagos");

            var hydrated = await HydrateAvisosAsync(new List<AvisoPago> { aviso });
            return hydrated[0];
        }

        public async Task<AvisoPagoDto> RechazarAvisoPagoAsync(
            int avisoId,
            string motivo,
            int? scopedFedId,
            bool isGlobalAdmin,
            string revisadoPor,
            int? revisorUsuarioId,
            string sistemaOrigen)
        {
            var motivoClean = (motivo ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(motivoClean))
                throw new BadRequestException("Indicá el motivo del rechazo para avisarle al club.");
            if (motivoClean.Length > 500) motivoClean = motivoClean[..500];

            var aviso = await _context.AvisosPago
                .Include(a => a.Club)
                .FirstOrDefaultAsync(a => a.Id == avisoId);

            if (aviso == null) throw new NotFoundException($"Aviso de pago #{avisoId} no encontrado.");
            if (!isGlobalAdmin && (!scopedFedId.HasValue || aviso.IdFederacion != scopedFedId.Value))
                throw new UnauthorizedException("No tenés permisos para rechazar avisos de otra federación.");
            if (aviso.Estado != 0)
                throw new BadRequestException("Este aviso de pago ya fue revisado anteriormente.");

            aviso.Estado = 2;
            aviso.FechaRevision = DateTime.UtcNow;
            aviso.RevisadoPor = revisadoPor;
            aviso.MotivoRechazo = motivoClean;

            if (aviso.IncluyeAfiliacionClub && aviso.Club != null)
            {
                var hayOtroPendiente = await _context.AvisosPago
                    .AnyAsync(a => a.Id != aviso.Id
                        && a.IdClub == aviso.IdClub
                        && a.IncluyeAfiliacionClub
                        && a.Estado == 0);
                if (!hayOtroPendiente)
                    aviso.Club.SolicitudPagoPendiente = false;
            }

            await _context.SaveChangesAsync();

            var atletasIds = ParseAtletasIds(aviso.AtletasIdsJson);
            await NotificarResultadoAvisoAlClubAsync(
                aviso,
                aprobado: false,
                motivoRechazo: motivoClean,
                revisadoPor: revisadoPor,
                revisorUsuarioId: revisorUsuarioId,
                cantidadAtletas: atletasIds.Count,
                sistemaOrigen: sistemaOrigen);

            await _auditService.RegistrarAccionAsync(
                "AVISO_PAGO_RECHAZADO",
                $"Se rechazó el aviso de pago #{aviso.Id} de '{aviso.Club?.Nombre ?? $"Club #{aviso.IdClub}"}' (Ref: {aviso.Referencia}). Motivo: {motivoClean}",
                revisadoPor,
                "Pagos");

            var hydrated = await HydrateAvisosAsync(new List<AvisoPago> { aviso });
            return hydrated[0];
        }

        private async Task NotificarResultadoAvisoAlClubAsync(
            AvisoPago aviso,
            bool aprobado,
            string? motivoRechazo,
            string revisadoPor,
            int? revisorUsuarioId,
            int cantidadAtletas,
            string sistemaOrigen)
        {
            int? remitenteId = revisorUsuarioId;
            if (!remitenteId.HasValue && !string.IsNullOrWhiteSpace(revisadoPor))
            {
                remitenteId = await _context.Usuarios
                    .AsNoTracking()
                    .Where(u => u.Username == revisadoPor)
                    .Select(u => (int?)u.IdUsuario)
                    .FirstOrDefaultAsync();
            }
            if (!remitenteId.HasValue) return;

            var destinatarios = new List<int>();
            if (aviso.EnviadoPorUsuarioId.HasValue && aviso.EnviadoPorUsuarioId.Value != remitenteId.Value)
            {
                destinatarios.Add(aviso.EnviadoPorUsuarioId.Value);
            }
            else
            {
                destinatarios = await _context.Usuarios
                    .AsNoTracking()
                    .Where(u => u.EstaActivo
                        && u.IdClub == aviso.IdClub
                        && u.IdUsuario != remitenteId.Value)
                    .Select(u => u.IdUsuario)
                    .ToListAsync();
            }

            if (destinatarios.Count == 0) return;

            var sistema = NormalizeSistemaOrigen(sistemaOrigen);
            var ahora = DateTime.UtcNow;
            var asunto = aprobado
                ? $"Pago aprobado — Aviso #{aviso.Id} (Ref: {aviso.Referencia})"
                : $"Aviso de pago #{aviso.Id} rechazado (Ref: {aviso.Referencia})";
            if (asunto.Length > 150) asunto = asunto[..150];

            var cuerpo = aprobado
                ? $"La federación corroboró y aprobó tu aviso de pago #{aviso.Id} por {FormatMoneyAr(aviso.MontoInformado)} ({aviso.MedioPago}, Ref: {aviso.Referencia}).\n\n" +
                  $"Estados actualizados a Pagado: {cantidadAtletas} atleta(s)" +
                  (aviso.IncluyeAfiliacionClub ? " y la afiliación anual del club." : ".")
                : $"La federación no pudo aprobar tu aviso de pago #{aviso.Id} por {FormatMoneyAr(aviso.MontoInformado)} (Ref: {aviso.Referencia}).\n\n" +
                  $"Motivo: {motivoRechazo}\n\nPodés revisar los datos y enviar un nuevo aviso desde Pagos.";

            foreach (var destId in destinatarios.Distinct())
            {
                var hilo = new Hilo
                {
                    Asunto = asunto,
                    SistemaOrigen = sistema,
                    CreadoEn = ahora,
                    UltimoMensajeEn = ahora
                };
                var mensaje = new Mensaje
                {
                    Hilo = hilo,
                    RemitenteId = remitenteId.Value,
                    DestinatarioId = destId,
                    Cuerpo = cuerpo,
                    EnviadoEn = ahora
                };
                _context.Hilos.Add(hilo);
                _context.Mensajes.Add(mensaje);
            }

            await _context.SaveChangesAsync();
        }
    }
}
