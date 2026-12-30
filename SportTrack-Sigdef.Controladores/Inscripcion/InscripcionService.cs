using AutoMapper;
using SportTrack_Sigdef.Controladores.Inscripcion.Dtos;
using SportTrack_Sigdef.Controladores.Inscripcion;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SportTrack_Sigdef.Controladores.Exceptions;

namespace SportTrack_Sigdef.Controladores.Inscripcion
{
    public class InscripcionService : IInscripcionService
    {
        private readonly IInscripcionRepository _inscripcionRepository;
        private readonly IMapper _mapper;
        private readonly Audit.IAuditService _auditService;

        public InscripcionService(IInscripcionRepository inscripcionRepository, IMapper mapper, Audit.IAuditService auditService)
        {
            _inscripcionRepository = inscripcionRepository;
            _mapper = mapper;
            _auditService = auditService;
        }

        public async Task<IEnumerable<InscripcionDto>> GetAllInscripcionesAsync()
        {
            var inscripciones = await _inscripcionRepository.GetAllAsync();
            return _mapper.Map<IEnumerable<InscripcionDto>>(inscripciones);
        }

        public async Task<InscripcionDto> GetInscripcionByIdAsync(int id)
        {
            var inscripcion = await _inscripcionRepository.GetByIdAsync(id);
            if (inscripcion == null)
                throw new NotFoundException($"Inscripción con ID {id} no encontrada");

            return _mapper.Map<InscripcionDto>(inscripcion);
        }

        public async Task<InscripcionDto> CreateInscripcionAsync(InscripcionCreateDto inscripcionDto)
        {
            if (inscripcionDto.EventoPruebaId <= 0)
                throw new BadRequestException("Debe indicar la prueba del evento (eventoPruebaId).");

            if (!inscripcionDto.ParticipanteId.HasValue || inscripcionDto.ParticipanteId <= 0)
                throw new BadRequestException("Debe indicar el participante titular de la inscripción.");

            // Si no viene Nº, usar el id del atleta titular (dato único estable; evita placeholders tipo BOTE-xxxx).
            if (string.IsNullOrWhiteSpace(inscripcionDto.NumeroCompetidor))
                inscripcionDto.NumeroCompetidor = inscripcionDto.ParticipanteId.Value.ToString();

            var inscripcion = _mapper.Map<Entidades.Entidades.Inscripcion>(inscripcionDto);
            var createdInscripcion = await _inscripcionRepository.CreateAsync(inscripcion);
            
            // Recargamos para incluir los datos relacionados (Participante) en el DTO de salida
            var result = await _inscripcionRepository.GetByIdAsync(createdInscripcion.IdInscripcion);
            
            // Auditoria
            var eventoIdIns = result.EventoPrueba?.IdEvento;
            var epId = result.IdEventoPrueba;
            await _auditService.RegistrarAccionAsync("CREATE_INSCRIPTION", 
                $"Nueva inscripción: {result.Participante?.Nombre} {result.Participante?.Apellido} (ID: {result.IdInscripcion})", null, "Inscripciones", eventoIdIns, epId);

            return _mapper.Map<InscripcionDto>(result);
        }

        public async Task<InscripcionDto> UpdateInscripcionAsync(int id, InscripcionUpdateDto inscripcionDto)
        {
            var existingInscripcion = await _inscripcionRepository.GetByIdAsync(id);
            if (existingInscripcion == null)
                throw new NotFoundException($"Inscripción con ID {id} no encontrada");

            // Patch manual: solo sobrescribir los campos que vienen con valor
            if (inscripcionDto.EventoPruebaId.HasValue)
                existingInscripcion.IdEventoPrueba = inscripcionDto.EventoPruebaId.Value;

            if (inscripcionDto.NumeroCompetidor != null)
                existingInscripcion.NumeroCompetidor = inscripcionDto.NumeroCompetidor;

            if (existingInscripcion.IdParticipante.HasValue && existingInscripcion.IdParticipante > 0)
            {
                await _inscripcionRepository.ValidarReglasInscripcionAsync(
                    existingInscripcion.IdEventoPrueba,
                    existingInscripcion.IdParticipante.Value);
            }

            var updatedInscripcion = await _inscripcionRepository.UpdateAsync(existingInscripcion);
            
            // Auditoria
            var eventoIdUpd = updatedInscripcion.EventoPrueba?.IdEvento ?? existingInscripcion.EventoPrueba?.IdEvento;
            await _auditService.RegistrarAccionAsync("UPDATE_INSCRIPTION", 
                $"Inscripción actualizada (ID: {id}, Carril: {updatedInscripcion.NumeroCompetidor})", null, "Inscripciones", eventoIdUpd, updatedInscripcion.IdEventoPrueba);

            return _mapper.Map<InscripcionDto>(updatedInscripcion);
        }

        public async Task<bool> DeleteInscripcionAsync(int id, bool allowWhenClosed = false)
        {
            var inscripcion = await _inscripcionRepository.GetByIdAsync(id);
            if (inscripcion == null)
                throw new NotFoundException($"Inscripción con ID {id} no encontrada");

            if (!allowWhenClosed)
            {
                var evento = inscripcion.EventoPrueba?.Evento;
                if (evento != null && !EventoPermiteModificarInscripciones(evento))
                    throw new BadRequestException("Las inscripciones están cerradas para este evento. No se puede eliminar la inscripción.");
            }

            var res = await _inscripcionRepository.DeleteAsync(id);
            
            // Auditoria
            if (res) {
                var eventoIdDel = inscripcion.EventoPrueba?.IdEvento;
                await _auditService.RegistrarAccionAsync("DELETE_INSCRIPTION", 
                    $"Inscripción eliminada (ID: {id})", null, "Inscripciones", eventoIdDel, inscripcion.IdEventoPrueba);
            }

            return res;
        }

        private static bool EventoPermiteModificarInscripciones(SportTrack_Sigdef.Entidades.Entidades.Evento evento)
        {
            if (!evento.InscripcionesHabilitadas)
                return false;

            if (evento.Estado != EstadoEventoEnum.Programada)
                return false;

            if (evento.FechaFinInscripciones.HasValue && DateTime.UtcNow > evento.FechaFinInscripciones.Value)
                return false;

            return true;
        }

        public async Task<int> GetCountByEventoPruebaIdAsync(int eventoPruebaId)
        {
            return await _inscripcionRepository.CountByEventoPruebaIdAsync(eventoPruebaId);
        }

        public async Task<IEnumerable<InscripcionDto>> GetInscripcionesByEventoPruebaIdAsync(int eventoPruebaId)
        {
            var inscripciones = await _inscripcionRepository.GetByEventoPruebaIdAsync(eventoPruebaId);
            return _mapper.Map<IEnumerable<InscripcionDto>>(inscripciones);
        }
        public async Task<IEnumerable<InscripcionDto>> GetInscripcionesByEventoAndClubAsync(int eventoId, int clubId)
        {
            var inscripciones = await _inscripcionRepository.GetByEventoAndClubAsync(eventoId, clubId);
            return _mapper.Map<IEnumerable<InscripcionDto>>(inscripciones);
        }

        public async Task<bool> ToggleEsCabezaDeSerieAsync(int id)
        {
            var inscripcion = await _inscripcionRepository.GetByIdAsync(id);
            if (inscripcion == null) throw new NotFoundException($"Inscripción {id} no encontrada");

            // Si se intenta activar (pasar de false a true)
            if (!inscripcion.EsCabezaDeSerie)
            {
                var inscripcionesEnPrueba = await _inscripcionRepository.GetByEventoPruebaIdAsync(inscripcion.IdEventoPrueba);
                var totalInscritos = inscripcionesEnPrueba.Count();
                var actualSeeds = inscripcionesEnPrueba.Count(i => i.EsCabezaDeSerie);

                var maxSeedsAllowed = (int)Math.Ceiling(totalInscritos / 9.0);

                if (actualSeeds >= maxSeedsAllowed)
                {
                    throw new BadRequestException($"Límite de cabezas de serie alcanzado. Máximo permitido: {maxSeedsAllowed} para {totalInscritos} atletas.");
                }
            }

            inscripcion.EsCabezaDeSerie = !inscripcion.EsCabezaDeSerie;
            await _inscripcionRepository.UpdateAsync(inscripcion);
            
            // Auditoria
            await _auditService.RegistrarAccionAsync("TOGGLE_SEED", 
                $"Cabeza de serie {(inscripcion.EsCabezaDeSerie ? "activado" : "desactivado")} para Inscripción {id}", null, "Inscripciones");

            return true;
        }

        public async Task<InscripcionDto> UpdateTripulacionAsync(
            int id,
            InscripcionTripulacionUpdateDto dto,
            int? clubScope,
            bool bypassDeadline,
            bool requireSameClub)
        {
            if (dto == null || dto.ParticipanteId <= 0)
                throw new BadRequestException("Debe indicar el participante titular.");

            var inscripcion = await _inscripcionRepository.GetByIdAsync(id);
            if (inscripcion == null)
                throw new NotFoundException($"Inscripción con ID {id} no encontrada");

            var evento = inscripcion.EventoPrueba?.Evento
                ?? throw new BadRequestException("La inscripción no tiene evento asociado.");

            if (!bypassDeadline && !EventoCambiosPolicy.PermiteCambiosDelegados(evento))
                throw new BadRequestException("La ventana de cambios de tripulación está cerrada para este evento.");

            if (bypassDeadline && !EventoCambiosPolicy.PermiteLiveOpsAdmin(evento))
                throw new BadRequestException("El evento no admite cambios en vivo (cancelado).");

            var clubInscripcion = ResolveClubId(inscripcion);
            if (clubScope.HasValue)
            {
                if (!clubInscripcion.HasValue || clubInscripcion.Value != clubScope.Value)
                    throw new UnauthorizedAccessException("No podés modificar inscripciones de otro club.");
            }

            var nuevoTitular = await _inscripcionRepository.GetParticipanteAsync(dto.ParticipanteId)
                ?? throw new NotFoundException($"Participante {dto.ParticipanteId} no encontrado");

            if (requireSameClub && clubInscripcion.HasValue && nuevoTitular.IdClub != clubInscripcion.Value)
                throw new BadRequestException("El titular debe pertenecer al mismo club de la inscripción.");

            var tripulantesNorm = NormalizeTripulantes(dto.ParticipanteId, dto.Tripulantes);
            var allIds = new List<int> { dto.ParticipanteId };
            allIds.AddRange(tripulantesNorm.Select(t => t.ParticipanteId));
            if (allIds.Distinct().Count() != allIds.Count)
                throw new BadRequestException("Hay atletas duplicados en la tripulación.");

            await ValidarCambioTripulacionAsync(
                inscripcion,
                allIds,
                new Dictionary<int, List<int>> { [inscripcion.IdInscripcion] = allIds });

            foreach (var pid in allIds)
            {
                var p = pid == dto.ParticipanteId
                    ? nuevoTitular
                    : await _inscripcionRepository.GetParticipanteAsync(pid)
                        ?? throw new NotFoundException($"Participante {pid} no encontrado");

                if (requireSameClub && clubInscripcion.HasValue && p.IdClub != clubInscripcion.Value)
                    throw new BadRequestException($"El atleta {p.Nombre} {p.Apellido} no pertenece al club de la inscripción.");

                await _inscripcionRepository.ValidarReglasInscripcionAsync(inscripcion.IdEventoPrueba, pid);
            }

            var oldTitular = inscripcion.Participante != null
                ? $"{inscripcion.Participante.Nombre} {inscripcion.Participante.Apellido}".Trim()
                : $"#{inscripcion.IdParticipante}";
            var oldCrew = string.Join(", ",
                inscripcion.Tripulantes
                    .Where(t => t.Participante != null)
                    .Select(t => $"{t.Participante!.Nombre} {t.Participante.Apellido}".Trim()));

            await _inscripcionRepository.ReplaceTripulacionAsync(
                inscripcion,
                dto.ParticipanteId,
                tripulantesNorm.Select(t => (t.ParticipanteId, t.PosicionEnBote)));

            var result = await _inscripcionRepository.GetByIdAsync(id);
            var newTitularName = result?.Participante != null
                ? $"{result.Participante.Nombre} {result.Participante.Apellido}".Trim()
                : $"#{dto.ParticipanteId}";
            var newCrew = string.Join(", ",
                (result?.Tripulantes ?? Array.Empty<Entidades.Entidades.InscripcionTripulante>())
                    .Where(t => t.Participante != null)
                    .Select(t => $"{t.Participante!.Nombre} {t.Participante.Apellido}".Trim()));

            await _auditService.RegistrarAccionAsync(
                "CREW_UPDATE",
                $"Tripulación insc. {id}: salió [{oldTitular}; {oldCrew}] → entró [{newTitularName}; {newCrew}]",
                null,
                "Inscripciones",
                evento.IdEvento,
                inscripcion.IdEventoPrueba);

            return _mapper.Map<InscripcionDto>(result!);
        }

        public async Task<IEnumerable<InscripcionDto>> UpdateTripulacionesAsync(
            InscripcionTripulacionLoteDto dto,
            int? clubScope,
            bool bypassDeadline,
            bool requireSameClub)
        {
            var items = (dto?.Botes ?? new List<InscripcionTripulacionLoteItemDto>())
                .Where(b => b != null && b.InscripcionId > 0)
                .GroupBy(b => b.InscripcionId)
                .Select(g => g.First())
                .ToList();

            if (items.Count == 0)
                throw new BadRequestException("Debe indicar al menos un bote.");

            var preparados = new List<(Entidades.Entidades.Inscripcion Inscripcion, int TitularId, List<InscripcionTripulanteCreateDto> Tripulantes, List<int> AllIds)>();
            int? eventoPruebaId = null;
            Entidades.Entidades.Evento? evento = null;

            foreach (var item in items)
            {
                if (item.ParticipanteId <= 0)
                    throw new BadRequestException("Debe indicar el participante titular.");

                var inscripcion = await _inscripcionRepository.GetByIdAsync(item.InscripcionId)
                    ?? throw new NotFoundException($"Inscripción con ID {item.InscripcionId} no encontrada");

                eventoPruebaId ??= inscripcion.IdEventoPrueba;
                if (inscripcion.IdEventoPrueba != eventoPruebaId)
                    throw new BadRequestException("El intercambio tiene que ser entre botes de la misma prueba.");

                evento ??= inscripcion.EventoPrueba?.Evento
                    ?? throw new BadRequestException("La inscripción no tiene evento asociado.");

                if (!bypassDeadline && !EventoCambiosPolicy.PermiteCambiosDelegados(evento))
                    throw new BadRequestException("La ventana de cambios de tripulación está cerrada para este evento.");

                if (bypassDeadline && !EventoCambiosPolicy.PermiteLiveOpsAdmin(evento))
                    throw new BadRequestException("El evento no admite cambios en vivo (cancelado).");

                var clubInscripcion = ResolveClubId(inscripcion);
                if (clubScope.HasValue && (!clubInscripcion.HasValue || clubInscripcion.Value != clubScope.Value))
                    throw new UnauthorizedAccessException("No podés modificar inscripciones de otro club.");

                var tripulantesNorm = NormalizeTripulantes(item.ParticipanteId, item.Tripulantes);
                var allIds = new List<int> { item.ParticipanteId };
                allIds.AddRange(tripulantesNorm.Select(t => t.ParticipanteId));
                if (allIds.Distinct().Count() != allIds.Count)
                    throw new BadRequestException("Hay atletas duplicados en la tripulación.");

                foreach (var pid in allIds)
                {
                    var p = await _inscripcionRepository.GetParticipanteAsync(pid)
                        ?? throw new NotFoundException($"Participante {pid} no encontrado");
                    if (requireSameClub && clubInscripcion.HasValue && p.IdClub != clubInscripcion.Value)
                        throw new BadRequestException($"El atleta {p.Nombre} {p.Apellido} no pertenece al club de la inscripción.");
                    await _inscripcionRepository.ValidarReglasInscripcionAsync(inscripcion.IdEventoPrueba, pid);
                }

                preparados.Add((inscripcion, item.ParticipanteId, tripulantesNorm, allIds));
            }

            var propuestos = preparados.ToDictionary(p => p.Inscripcion.IdInscripcion, p => p.AllIds);
            foreach (var prep in preparados)
                await ValidarCambioTripulacionAsync(prep.Inscripcion, prep.AllIds, propuestos);

            await _inscripcionRepository.ReplaceTripulacionesAsync(
                preparados.Select(p => (
                    p.Inscripcion,
                    p.TitularId,
                    p.Tripulantes.Select(t => (t.ParticipanteId, t.PosicionEnBote)))));

            await _auditService.RegistrarAccionAsync(
                "CREW_SWAP",
                $"Tripulaciones actualizadas en lote: {string.Join(", ", preparados.Select(p => p.Inscripcion.IdInscripcion))}",
                null,
                "Inscripciones",
                evento?.IdEvento,
                eventoPruebaId);

            var resultados = new List<InscripcionDto>();
            foreach (var prep in preparados)
            {
                var refreshed = await _inscripcionRepository.GetByIdAsync(prep.Inscripcion.IdInscripcion);
                resultados.Add(_mapper.Map<InscripcionDto>(refreshed!));
            }
            return resultados;
        }

        private async Task ValidarCambioTripulacionAsync(
            Entidades.Entidades.Inscripcion inscripcion,
            List<int> nuevosIds,
            Dictionary<int, List<int>> propuestos)
        {
            var actuales = IdsTripulacion(inscripcion);
            if (nuevosIds.Count != actuales.Count)
                throw new BadRequestException("El bote tiene que quedar completo, con la misma cantidad de atletas.");

            var enPrueba = (await _inscripcionRepository.GetByEventoPruebaIdAsync(inscripcion.IdEventoPrueba)).ToList();
            var ocupacionFinal = new Dictionary<int, int>();

            foreach (var otra in enPrueba)
            {
                var ids = propuestos.TryGetValue(otra.IdInscripcion, out var propuesto)
                    ? propuesto
                    : IdsTripulacion(otra);

                foreach (var pid in ids)
                {
                    if (ocupacionFinal.TryGetValue(pid, out var inscPrevia) && inscPrevia != otra.IdInscripcion)
                        throw new BadRequestException("Un atleta no puede quedar en dos botes de la misma prueba.");
                    ocupacionFinal[pid] = otra.IdInscripcion;
                }
            }

            foreach (var otra in enPrueba)
            {
                if (propuestos.ContainsKey(otra.IdInscripcion)) continue;
                var antes = IdsTripulacion(otra);
                foreach (var pid in nuevosIds)
                {
                    if (antes.Contains(pid))
                        throw new BadRequestException("Ese atleta ya pertenece a otro bote inscripto. Para moverlo hay que intercambiarlo y completar los dos botes.");
                }
            }
        }

        private static List<int> IdsTripulacion(Entidades.Entidades.Inscripcion inscripcion)
        {
            var ids = new List<int>();
            if (inscripcion.IdParticipante.HasValue && inscripcion.IdParticipante.Value > 0)
                ids.Add(inscripcion.IdParticipante.Value);

            foreach (var t in inscripcion.Tripulantes.OrderBy(t => t.PosicionEnBote ?? int.MaxValue))
            {
                if (t.ParticipanteId > 0 && !ids.Contains(t.ParticipanteId))
                    ids.Add(t.ParticipanteId);
            }
            return ids;
        }

        private static int? ResolveClubId(Entidades.Entidades.Inscripcion inscripcion)
        {
            if (inscripcion.Participante?.IdClub != null)
                return inscripcion.Participante.IdClub;

            var fromCrew = inscripcion.Tripulantes
                .FirstOrDefault(t => t.Participante?.IdClub != null)?.Participante?.IdClub;
            return fromCrew;
        }

        /// <summary>
        /// Acepta tripulantes con o sin el titular duplicado; excluye al titular de la lista de Tripulantes.
        /// </summary>
        private static List<InscripcionTripulanteCreateDto> NormalizeTripulantes(
            int titularId,
            ICollection<InscripcionTripulanteCreateDto> tripulantes)
        {
            var list = (tripulantes ?? Array.Empty<InscripcionTripulanteCreateDto>())
                .Where(t => t != null && t.ParticipanteId > 0 && t.ParticipanteId != titularId)
                .GroupBy(t => t.ParticipanteId)
                .Select(g => g.First())
                .ToList();

            var pos = 2;
            foreach (var t in list)
            {
                if (!t.PosicionEnBote.HasValue || t.PosicionEnBote < 2)
                    t.PosicionEnBote = pos;
                pos++;
            }

            return list;
        }

        public async Task<IEnumerable<RegistroInscripcionDto>> GetRegistroInscripcionesAsync(
            int? clubScope,
            int? federacionScope,
            int? eventoId,
            int? clubIdFilter,
            int? participanteId,
            string? busqueda)
        {
            var inscripciones = await _inscripcionRepository.GetRegistroAsync(
                clubScope,
                federacionScope,
                eventoId,
                clubIdFilter,
                participanteId,
                busqueda);

            return inscripciones.Select(MapToRegistroDto);
        }

        private static RegistroInscripcionDto MapToRegistroDto(Entidades.Entidades.Inscripcion i)
        {
            var prueba = i.EventoPrueba?.Prueba;
            var pruebaNombre = prueba != null
                ? $"{prueba.Categoria?.Nombre} {prueba.Bote?.Tipo} {prueba.Distancia?.Descripcion} {prueba.Sexo?.Nombre}".Trim()
                : string.Empty;

            return new RegistroInscripcionDto
            {
                Id = i.IdInscripcion,
                ParticipanteId = i.IdParticipante ?? 0,
                ParticipanteNombre = i.Participante != null
                    ? $"{i.Participante.Nombre} {i.Participante.Apellido}".Trim()
                    : string.Empty,
                ParticipanteDocumento = i.Participante?.Documento,
                ClubId = i.Participante?.IdClub,
                ClubNombre = i.Participante?.Club?.Nombre,
                EventoId = i.EventoPrueba?.IdEvento ?? 0,
                EventoNombre = i.EventoPrueba?.Evento?.Nombre ?? string.Empty,
                EventoPruebaId = i.IdEventoPrueba,
                PruebaNombre = pruebaNombre,
                FechaInscripcion = i.FechaInscripcion,
                FechaInicioEvento = i.EventoPrueba?.Evento?.FechaInicio,
                FechaFinEvento = i.EventoPrueba?.Evento?.FechaFin,
                Estado = i.Estado.ToString(),
                Pagado = i.Pagado,
                TripulantesNombres = i.Tripulantes
                    .Where(t => t.Participante != null)
                    .Select(t => $"{t.Participante!.Nombre} {t.Participante.Apellido}".Trim())
                    .ToList()
            };
        }
    }
}
