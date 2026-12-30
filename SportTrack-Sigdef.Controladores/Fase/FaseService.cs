using AutoMapper;
using SportTrack_Sigdef.Controladores.Caching;
using SportTrack_Sigdef.Controladores.Fase.Dtos;
using SportTrack_Sigdef.Controladores.Hubs;
using SportTrack_Sigdef.Controladores.Inscripcion;
using SportTrack_Sigdef.Controladores.Evento;
using SportTrack_Sigdef.Controladores.Fase.Progression;
using SportTrack_Sigdef.Entidades.Entidades;
using Microsoft.AspNetCore.SignalR;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controladores.Fase
{
    public interface IFaseService
    {
        Task<IEnumerable<FaseDto>> GetFasesPorEventoPruebaAsync(int eventoPruebaId, bool bypassCache = false);
        Task<IEnumerable<FaseDto>> GenerarFasesAutoAsync(int eventoPruebaId);
        Task<IEnumerable<FaseDto>> PromoverFasesAsync(int eventoPruebaId);
        Task<FaseDto> IniciarFaseAsync(int id, DateTime? manualStartTime = null);
        Task<FaseDto> FinalizarFaseAsync(int id);
        Task<bool> DeleteFaseAsync(int id);
        Task<FaseDto> ReiniciarFaseAsync(int id, string motivo, string? categoria = null);
        Task<FaseDto> EnviarARevisionAsync(int id);
        Task<IEnumerable<FaseDto>> GetFasesPorEventoAsync(int eventoId, bool bypassCache = false);
        Task BatchUpdateFasesAsync(List<FaseBatchUpdateDto> dto);
        Task<IEnumerable<FaseDto>> GenerarFasesManualAsync(int eventoPruebaId, List<ManualPlacementDto> placements);
        /// <summary>Maratón: una fase "Largada" con todos los inscritos de las EventoPrueba del grupo.</summary>
        Task<IEnumerable<FaseDto>> GenerarLargadaMaratonAsync(IEnumerable<int> eventoPruebaIds);
        Task UpdateResultadoStatusAsync(int resultadoId, string status);
        Task<IEnumerable<ProgressionAuditDto>> GetProgressionAuditAsync(int eventoPruebaId);
        Task<int?> GetEventoIdByFaseIdAsync(int faseId);
    }

    public class FaseService : IFaseService
    {
        private static readonly TimeSpan LiveReadTtl = TimeSpan.FromSeconds(45);

        private readonly IFaseRepository _faseRepository;
        private readonly IEtapaRepository _etapaRepository;
        private readonly IInscripcionRepository _inscripcionRepository;
        private readonly IEventoRepository _eventoRepository;

        private readonly Microsoft.AspNetCore.SignalR.IHubContext<SportTrack_Sigdef.Controladores.Hubs.TimingHub> _hubContext;
        private readonly IMapper _mapper;
        private readonly Audit.IAuditService _auditService;
        private readonly ILiveCacheService _liveCache;

        public FaseService(
            IFaseRepository faseRepository, 
            IEtapaRepository etapaRepository,
            IInscripcionRepository inscripcionRepository, 
            IEventoRepository eventoRepository,
            Microsoft.AspNetCore.SignalR.IHubContext<SportTrack_Sigdef.Controladores.Hubs.TimingHub> hubContext,
            IMapper mapper,
            Audit.IAuditService auditService,
            ILiveCacheService liveCache)
        {
            _faseRepository = faseRepository;
            _etapaRepository = etapaRepository;
            _inscripcionRepository = inscripcionRepository;
            _eventoRepository = eventoRepository;
            _hubContext = hubContext;

            _mapper = mapper;
            _auditService = auditService;
            _liveCache = liveCache;
        }

        public Task<int?> GetEventoIdByFaseIdAsync(int faseId) =>
            _faseRepository.GetEventoIdByFaseIdAsync(faseId);

        public async Task<IEnumerable<FaseDto>> GetFasesPorEventoPruebaAsync(int eventoPruebaId, bool bypassCache = false)
        {
            if (bypassCache)
                _liveCache.Remove(LiveCacheKeys.FasesByEventoPrueba(eventoPruebaId));

            return await _liveCache.GetOrCreateAsync(
                LiveCacheKeys.FasesByEventoPrueba(eventoPruebaId),
                LiveReadTtl,
                async () =>
                {
                    var fases = await _faseRepository.GetByEventoPruebaIdAsync(eventoPruebaId);
                    return _mapper.Map<IEnumerable<FaseDto>>(fases);
                });
        }

        private async Task<IEnumerable<FaseDto>> GetFasesPorEventoPruebaFreshAsync(int eventoPruebaId)
        {
            await InvalidateByEventoPruebaAsync(eventoPruebaId);
            return await GetFasesPorEventoPruebaAsync(eventoPruebaId);
        }

        public async Task<IEnumerable<FaseDto>> GenerarFasesAutoAsync(int eventoPruebaId)
        {
            // Verificación de seguridad: No permitir re-sortear si ya hay resultados oficiales
            var fasesExistentes = await _faseRepository.GetByEventoPruebaIdAsync(eventoPruebaId);
            if (fasesExistentes.Any(f => f.Resultados.Any(r => r.TiempoOficial.HasValue)))
            {
                throw new InvalidOperationException("No se puede volver a sortear una regata que ya tiene resultados oficiales cargados.");
            }

            // 1. LIMPIEZA TOTAL
            await _etapaRepository.DeleteByEventoPruebaIdAsync(eventoPruebaId);
            
            var inscriptos = (await _inscripcionRepository.GetByEventoPruebaIdAsync(eventoPruebaId)).ToList();
            int inscriptosCount = inscriptos.Count;

            if (inscriptosCount == 0) return new List<FaseDto>();

            int numSeries = (int)Math.Ceiling(inscriptosCount / 9.0);
            
            var ep = await _eventoRepository.GetEventoPruebaByIdAsync(eventoPruebaId);
            
            // Asignar Plan de Progresión Automáticamente
            if (ep != null)
            {
                ep.PlanProgresionAsignado = DeterminarPlanProgresion(inscriptosCount);
                await _eventoRepository.UpdateEventoPruebaAsync(ep);
            }

            // ANCLAJE AL PROGRAMA: Usamos la hora programada del evento o de la prueba.
            DateTime nextTime;
            if (ep?.FechaHora != null)
            {
                nextTime = ep.FechaHora;
            }
            else
            {
                var baseDate = ep?.Evento?.Fecha.Date ?? DateTime.UtcNow.Date;
                var horaBase = ep?.Evento?.HoraInicioEvento ?? new TimeSpan(8, 0, 0);
                nextTime = GetUtcTime(baseDate.Add(horaBase), ep?.Evento?.TimeZoneId ?? "America/Argentina/Buenos_Aires");
            }

            if (numSeries <= 1)
            {
                var etapaFinal = new Etapa { 
                    EventoPruebaId = eventoPruebaId, 
                    Nombre = "Finales", 
                    Tipo = SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final, 
                    Orden = 3
                };
                await _etapaRepository.CreateAsync(etapaFinal);

                var faseFinal = new Entidades.Entidades.Fase
                {
                    EtapaId = etapaFinal.Id,
                    NombreFase = "Final A",
                    NumeroFase = 1,
                    Estado = "Programada",
                    FechaHoraProgramada = nextTime
                };

                var priorityLanes = new int[] { 5, 4, 6, 3, 7, 2, 8, 1, 9 };
                int laneIdx = 0;
                foreach (var ins in inscriptos.OrderByDescending(x => x.EsCabezaDeSerie).ThenBy(x => x.IdInscripcion))
                {
                    faseFinal.Resultados.Add(new Entidades.Entidades.Resultado { InscripcionId = ins.IdInscripcion, Carril = priorityLanes[laneIdx++] });
                }

                await _faseRepository.CreateAsync(faseFinal);
            }
            else
            {
                var etapaElim = new Etapa { 
                    EventoPruebaId = eventoPruebaId, 
                    Nombre = "Eliminatorias", 
                    Tipo = SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Eliminatoria, 
                    Orden = 1 
                };
                await _etapaRepository.CreateAsync(etapaElim);

                var series = new List<List<Entidades.Entidades.Inscripcion>>();
                for (int i = 0; i < numSeries; i++) series.Add(new List<Entidades.Entidades.Inscripcion>());

                var queue = inscriptos.OrderByDescending(x => x.EsCabezaDeSerie).ThenBy(x => Guid.NewGuid()).ToList();
                int idx = 0;
                foreach (var ins in queue)
                {
                    series[idx % numSeries].Add(ins);
                    idx++;
                }

                for (int i = 0; i < numSeries; i++)
                {
                    var fase = new Entidades.Entidades.Fase
                    {
                        EtapaId = etapaElim.Id,
                        NombreFase = $"Serie {i + 1}",
                        NumeroFase = i + 1,
                        Estado = "Programada",
                        FechaHoraProgramada = nextTime
                    };

                    var priorityLanes = new int[] { 5, 4, 6, 3, 7, 2, 8, 1, 9 };
                    int laneIdx = 0;
                    foreach (var ins in series[i])
                    {
                        fase.Resultados.Add(new Entidades.Entidades.Resultado { InscripcionId = ins.IdInscripcion, Carril = priorityLanes[laneIdx++] });
                    }

                    await _faseRepository.CreateAsync(fase);
                    nextTime = nextTime.AddMinutes(10);
                }

                await PreGenerarSiguientesEtapasAsync(eventoPruebaId, inscriptosCount, numSeries, nextTime);
            }
            
            // Auditoria
            var eventoIdGen = await _faseRepository.GetEventoIdByEventoPruebaIdAsync(eventoPruebaId);
            await _auditService.RegistrarAccionAsync("GENERATE_HEATS_AUTO", 
                $"Sorteo automático generado para la Prueba ID {eventoPruebaId}. Se crearon {numSeries} series.", null, "Competencia", eventoIdGen, eventoPruebaId);

            return await GetFasesPorEventoPruebaFreshAsync(eventoPruebaId);
        }

        private async Task PreGenerarSiguientesEtapasAsync(int eventoPruebaId, int inscriptosCount, int numSeries, DateTime nextTime)
        {
            int numSemis = GetSemifinalCount(numSeries);
            int numFinales = GetFinalCount(numSeries);

            if (numSemis > 0)
            {
                var etapaSemi = new Etapa { 
                    EventoPruebaId = eventoPruebaId, 
                    Nombre = "Semifinales", 
                    Tipo = SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Semifinal, 
                    Orden = 2 
                };
                await _etapaRepository.CreateAsync(etapaSemi);

                for (int i = 0; i < numSemis; i++)
                {
                    var faseSemi = new Entidades.Entidades.Fase
                    {
                        EtapaId = etapaSemi.Id,
                        NombreFase = numSemis > 1 ? $"Semifinal {i + 1}" : "Semifinal",
                        NumeroFase = i + 1,
                        Estado = "Programada",
                        FechaHoraProgramada = nextTime.AddMinutes(40 + i * 10)
                    };
                    await _faseRepository.CreateAsync(faseSemi);
                }
            }

            var etapaFinal = new Etapa { 
                EventoPruebaId = eventoPruebaId, 
                Nombre = "Finales", 
                Tipo = SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final, 
                Orden = 3 
            };
            await _etapaRepository.CreateAsync(etapaFinal);

            var finalNames = new[] { "Final A", "Final B", "Final C" };
            for (int i = 0; i < numFinales; i++)
            {
                await _faseRepository.CreateAsync(new Entidades.Entidades.Fase
                {
                    EtapaId = etapaFinal.Id,
                    NombreFase = finalNames[i],
                    NumeroFase = i + 1,
                    Estado = "Programada",
                    FechaHoraProgramada = nextTime.AddMinutes(80 + i * 10)
                });
            }
        }
 
        private string DeterminarPlanProgresion(int count)
        {
            return ProgressionPlanRegistry.ResolveDefaultPlan(count);
        }

        private static int GetSemifinalCount(int numHeats) => numHeats switch
        {
            2 => 1,
            3 => 2,
            4 or 5 or 6 => 3,
            7 or 8 => 4,
            _ => Math.Max(1, (int)Math.Ceiling(numHeats / 2.0))
        };

        private static int GetFinalCount(int numHeats) => numHeats switch
        {
            <= 2 => 1,
            3 or 4 => 2,
            _ => 3
        };

        private Entidades.Entidades.Fase CrearFaseConResultados(int etapaId, string nombreFase, int numeroFase, List<Entidades.Entidades.Inscripcion> inscripcionesBase, DateTime? fechaHora = null)
        {
            var fase = new Entidades.Entidades.Fase
            {
                EtapaId = etapaId,
                NombreFase = nombreFase,
                NumeroFase = numeroFase,
                FechaHoraProgramada = fechaHora,
                Estado = "Programada"
            };

            var availableLanes = Enumerable.Range(1, 9).ToList();
            var rng = new Random();

            // 1. Asignar primero a los Cabezas de Serie (prioridad carril 5, luego 4 y 6)
            foreach (var insc in inscripcionesBase.Where(i => i.EsCabezaDeSerie).ToList())
            {
                int carrilAsignado = 0;
                if (availableLanes.Contains(5)) carrilAsignado = 5;
                else if (availableLanes.Contains(4)) carrilAsignado = 4;
                else if (availableLanes.Contains(6)) carrilAsignado = 6;
                else if (availableLanes.Any())
                {
                    int indexItem = rng.Next(availableLanes.Count);
                    carrilAsignado = availableLanes[indexItem];
                }

                if (carrilAsignado > 0)
                {
                    availableLanes.Remove(carrilAsignado);
                    fase.Resultados.Add(new Entidades.Entidades.Resultado
                    {
                        InscripcionId = insc.IdInscripcion,
                        Carril = carrilAsignado,
                        Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente
                    });
                }
            }

            // 2. Asignar al resto de forma aleatoria
            foreach (var insc in inscripcionesBase.Where(i => !i.EsCabezaDeSerie).ToList())
            {
                int carrilAsignado = 0;
                if (availableLanes.Any())
                {
                    int indexItem = rng.Next(availableLanes.Count);
                    carrilAsignado = availableLanes[indexItem];
                    availableLanes.RemoveAt(indexItem);
                }

                fase.Resultados.Add(new Entidades.Entidades.Resultado
                {
                    InscripcionId = insc.IdInscripcion,
                    Carril = carrilAsignado > 0 ? carrilAsignado : null,
                    Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente
                });
            }

            return fase;
        }

        public async Task<IEnumerable<FaseDto>> PromoverFasesAsync(int eventoPruebaId)
        {
            var todasLasFases = (await _faseRepository.GetByEventoPruebaIdAsync(eventoPruebaId)).ToList();
            if (!todasLasFases.Any()) return new List<FaseDto>();

            var etapas = todasLasFases.GroupBy(f => f.EtapaId)
                .Select(g => g.First().Etapa)
                .OrderBy(e => e.Orden)
                .ToList();

            var etapaCandidata = etapas.OrderByDescending(e => e.Orden)
                .Where(e => e.Tipo != SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final)
                .FirstOrDefault(e =>
                {
                    var fasesDeEsaEtapa = todasLasFases.Where(f => f.EtapaId == e.Id);
                    return fasesDeEsaEtapa.Any(f => f.Resultados.Any(r => r.TiempoOficial.HasValue || r.Posicion.HasValue));
                });

            if (etapaCandidata == null)
            {
                etapaCandidata = etapas
                    .Where(e => e.Tipo != SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final)
                    .OrderBy(e => e.Orden)
                    .FirstOrDefault();
            }

            if (etapaCandidata == null)
                throw new InvalidOperationException("No se encontró ninguna etapa con fases para promover.");

            var etapaActual = etapaCandidata;
            var fasesDeLaEtapa = todasLasFases.Where(f => f.EtapaId == etapaActual.Id).ToList();

            var fasesIncompletas = fasesDeLaEtapa
                .Where(f =>
                {
                    var ocupados = f.Resultados.Where(r => r.InscripcionId != null && r.InscripcionId != 0).ToList();
                    if (!ocupados.Any()) return true;
                    var excluidos = new[]
                    {
                        SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Descalificado,
                        SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.DNS,
                        SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.DNF
                    };
                    return !ocupados.All(r =>
                        r.TiempoOficial.HasValue || r.Posicion.HasValue || excluidos.Contains(r.Estado));
                })
                .Select(f => f.NombreFase)
                .ToList();

            if (fasesIncompletas.Any())
            {
                throw new InvalidOperationException(
                    $"No se puede promover la etapa '{etapaActual.Nombre}' porque faltan resultados en: {string.Join(", ", fasesIncompletas)}. " +
                    "Asegúrate de cargar y GUARDAR los tiempos de todas las series.");
            }

            // Solo al promover eliminatorias se resetean etapas futuras sin tiempos guardados.
            // Al promover semifinales hay que conservar Final A (ganadores de serie ya asignados).
            if (etapaActual.Tipo == SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Eliminatoria)
            {
                var etapasAEliminar = etapas
                    .Where(e => e.Orden > etapaActual.Orden)
                    .Where(e => !e.Fases.Any(f => f.Resultados.Any(r => r.TiempoOficial.HasValue)))
                    .ToList();

                foreach (var e in etapasAEliminar)
                    await _etapaRepository.DeleteAsync(e.Id);
            }

            todasLasFases = (await _faseRepository.GetByEventoPruebaIdAsync(eventoPruebaId)).ToList();
            etapas = todasLasFases.GroupBy(f => f.EtapaId).Select(g => g.First().Etapa).OrderBy(e => e.Orden).ToList();
            etapaActual = etapas.First(e => e.Id == etapaActual.Id);
            fasesDeLaEtapa = todasLasFases.Where(f => f.EtapaId == etapaActual.Id).OrderBy(f => f.NumeroFase).ToList();

            var ep = await _eventoRepository.GetEventoPruebaByIdAsync(eventoPruebaId);
            var inscriptos = await _inscripcionRepository.GetByEventoPruebaIdAsync(eventoPruebaId);
            var inscriptosCount = inscriptos.Count();
            var planId = ProgressionEngine.NormalizePlanId(ep?.PlanProgresionAsignado, inscriptosCount);
            var plan = ProgressionPlanRegistry.Get(planId);

            if (ep != null && string.IsNullOrWhiteSpace(ep.PlanProgresionAsignado))
            {
                ep.PlanProgresionAsignado = planId;
                await _eventoRepository.UpdateEventoPruebaAsync(ep);
            }

            var ctx = ProgressionEngine.BuildContext(fasesDeLaEtapa, f => f.Resultados);
            ProgressionResult progression;

            if (etapaActual.Tipo == SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Eliminatoria)
                progression = ProgressionEngine.PromoteFromEliminatoria(plan, ctx);
            else if (etapaActual.Tipo == SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Semifinal)
            {
                progression = ProgressionEngine.PromoteFromSemifinal(plan, ctx);

                var pasesDesdeSemi = progression.AuditTrail.Count(a =>
                    a.Origen.Contains("/SF", StringComparison.OrdinalIgnoreCase));
                var slotsSemiEsperados = plan.SemiToFinalA.Count + plan.SemiToFinalB.Count + plan.SemiToFinalC.Count;
                if (slotsSemiEsperados > 0 && pasesDesdeSemi == 0)
                {
                    throw new InvalidOperationException(
                        "No se pudieron asignar atletas desde Semifinal a Final según el plan. " +
                        "Verificá que la semifinal tenga tiempos oficiales (o posiciones) guardados y volvé a promover.");
                }

                var etapaElim = etapas.FirstOrDefault(e =>
                    e.Tipo == SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Eliminatoria);
                if (etapaElim != null && plan.ElimToFinalA.Count > 0)
                {
                    var fasesElim = todasLasFases
                        .Where(f => f.EtapaId == etapaElim.Id)
                        .OrderBy(f => f.NumeroFase)
                        .ToList();
                    var ctxElim = ProgressionEngine.BuildContext(fasesElim, f => f.Resultados);
                    ProgressionEngine.AppendElimDirectToFinalA(plan, ctxElim, progression);
                }
            }
            else
                throw new InvalidOperationException($"No se puede promover desde la etapa '{etapaActual.Nombre}'.");

            var lastFaseTime = fasesDeLaEtapa.Max(f => f.FechaHoraProgramada) ?? DateTime.UtcNow;
            var nextTime = lastFaseTime.AddMinutes(40);

            await AplicarProgresionIcfAsync(
                eventoPruebaId,
                etapaActual,
                progression,
                nextTime,
                todasLasFases,
                etapas,
                etapaActual.Tipo == SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Eliminatoria);

            var eventoIdPromo = await _faseRepository.GetEventoIdByEventoPruebaIdAsync(eventoPruebaId);
            await _auditService.RegistrarAccionAsync("PROMOTE_STAGE",
                $"Promoción ICF ({planId}) ejecutada para Prueba ID {eventoPruebaId}. Etapa: {etapaActual.Nombre}. " +
                $"Destinos: {string.Join(", ", progression.Destinos.Keys)}",
                null, "Competencia", eventoIdPromo, eventoPruebaId);

            return await GetFasesPorEventoPruebaFreshAsync(eventoPruebaId);
        }

        private async Task AplicarProgresionIcfAsync(
            int eventoPruebaId,
            Etapa etapaActual,
            ProgressionResult progression,
            DateTime nextTime,
            List<Entidades.Entidades.Fase> todasLasFases,
            List<Etapa> etapas,
            bool reemplazarDestinos)
        {
            var destinosOrdenados = progression.Destinos.Keys
                .OrderBy(k => k.StartsWith("SF") ? 0 : 1)
                .ThenBy(k => k)
                .ToList();

            DateTime tempTime = nextTime;
            Etapa? etapaSemi = null;
            Etapa? etapaFinal = null;

            foreach (var destKey in destinosOrdenados)
            {
                var laneMap = progression.Destinos[destKey];
                if (!laneMap.Any()) continue;

                if (destKey.StartsWith("SF"))
                {
                    var sfNum = int.Parse(destKey[2..]);
                    etapaSemi ??= await ObtenerOCrearEtapaAsync(
                        eventoPruebaId, etapas, todasLasFases,
                        SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Semifinal,
                        "Semifinales", etapaActual.Orden + 1);

                    var nombre = laneMap.Count > 0 && progression.Destinos.Keys.Count(k => k.StartsWith("SF")) > 1
                        ? $"Semifinal {sfNum}" : "Semifinal";

                    await ReemplazarFaseConCarrilesAsync(
                        etapaSemi.Id, nombre, sfNum, laneMap, tempTime, todasLasFases);
                    tempTime = tempTime.AddMinutes(10);
                }
                else
                {
                    var finalName = destKey switch { "FA" => "Final A", "FB" => "Final B", "FC" => "Final C", _ => destKey };
                    var finalNum = destKey switch { "FA" => 1, "FB" => 2, "FC" => 3, _ => 1 };

                    etapaFinal ??= await ObtenerOCrearEtapaAsync(
                        eventoPruebaId, etapas, todasLasFases,
                        SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final,
                        "Finales", etapaActual.Orden + (etapaSemi != null ? 2 : 1));

                    if (reemplazarDestinos || destKey != "FA")
                    {
                        await ReemplazarFaseConCarrilesAsync(
                            etapaFinal.Id, finalName, finalNum, laneMap, tempTime, todasLasFases);
                    }
                    else
                    {
                        await FusionarCarrilesEnFaseAsync(
                            etapaFinal.Id, finalName, finalNum, laneMap, tempTime, todasLasFases);
                    }
                    tempTime = tempTime.AddMinutes(10);
                }
            }
        }

        private async Task<Etapa> ObtenerOCrearEtapaAsync(
            int eventoPruebaId,
            List<Etapa> etapas,
            List<Entidades.Entidades.Fase> todasLasFases,
            SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum tipo,
            string nombre,
            int orden)
        {
            var existente = etapas.FirstOrDefault(e => e.Tipo == tipo && e.Orden >= orden);
            if (existente != null) return existente;

            var etapa = new Etapa
            {
                EventoPruebaId = eventoPruebaId,
                Nombre = nombre,
                Tipo = tipo,
                Orden = orden
            };
            await _etapaRepository.CreateAsync(etapa);
            etapas.Add(etapa);
            return etapa;
        }

        private async Task ReemplazarFaseConCarrilesAsync(
            int etapaId,
            string nombreFase,
            int numeroFase,
            Dictionary<int, Entidades.Entidades.Inscripcion> laneMap,
            DateTime? fechaHora,
            List<Entidades.Entidades.Fase> todasLasFases)
        {
            var existente = todasLasFases.FirstOrDefault(f => f.EtapaId == etapaId && f.NombreFase == nombreFase);
            if (existente != null)
            {
                await _faseRepository.DeleteAsync(existente.Id);
                todasLasFases.Remove(existente);
            }

            var fase = CrearFaseConCarriles(etapaId, nombreFase, numeroFase, laneMap, fechaHora);
            await _faseRepository.CreateAsync(fase);
            todasLasFases.Add(fase);
        }

        private async Task FusionarCarrilesEnFaseAsync(
            int etapaId,
            string nombreFase,
            int numeroFase,
            Dictionary<int, Entidades.Entidades.Inscripcion> laneMap,
            DateTime? fechaHora,
            List<Entidades.Entidades.Fase> todasLasFases)
        {
            var existente = todasLasFases.FirstOrDefault(f => f.EtapaId == etapaId && f.NombreFase == nombreFase);

            if (existente == null)
            {
                var fase = CrearFaseConCarriles(etapaId, nombreFase, numeroFase, laneMap, fechaHora);
                await _faseRepository.CreateAsync(fase);
                todasLasFases.Add(fase);
                return;
            }

            // Importante: no usar Update sobre el grafo AsNoTracking de GetByEventoPruebaIdAsync;
            // los Resultado nuevos (carriles 1/8/9 desde semi) no se insertaban.
            await _faseRepository.MergeCarrilesAsync(existente.Id, laneMap);
        }

        private static Entidades.Entidades.Fase CrearFaseConCarriles(
            int etapaId,
            string nombreFase,
            int numeroFase,
            Dictionary<int, Entidades.Entidades.Inscripcion> laneMap,
            DateTime? fechaHora)
        {
            var fase = new Entidades.Entidades.Fase
            {
                EtapaId = etapaId,
                NombreFase = nombreFase,
                NumeroFase = numeroFase,
                FechaHoraProgramada = fechaHora,
                Estado = "Programada"
            };

            foreach (var (carril, insc) in laneMap.OrderBy(x => x.Key))
            {
                fase.Resultados.Add(new Entidades.Entidades.Resultado
                {
                    InscripcionId = insc.IdInscripcion,
                    Carril = carril,
                    Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente
                });
            }

            return fase;
        }

        public async Task<IEnumerable<ProgressionAuditDto>> GetProgressionAuditAsync(int eventoPruebaId)
        {
            var todasLasFases = (await _faseRepository.GetByEventoPruebaIdAsync(eventoPruebaId)).ToList();
            var ep = await _eventoRepository.GetEventoPruebaByIdAsync(eventoPruebaId);
            var inscriptosCount = (await _inscripcionRepository.GetByEventoPruebaIdAsync(eventoPruebaId)).Count();
            var planId = ProgressionEngine.NormalizePlanId(ep?.PlanProgresionAsignado, inscriptosCount);

            var audit = new Dictionary<int, ProgressionAuditDto>();

            foreach (var fase in todasLasFases.Where(f => f.Resultados.Any(r => r.Inscripcion != null)))
            {
                var etapaTipo = fase.Etapa?.Tipo.ToString() ?? "";
                foreach (var res in fase.Resultados.Where(r => r.Inscripcion != null))
                {
                    var inscId = res.InscripcionId;
                    if (!audit.TryGetValue(inscId, out var row))
                    {
                        var p = res.Inscripcion?.Participante;
                        audit[inscId] = new ProgressionAuditDto
                        {
                            Atleta = p != null ? $"{p.Nombre} {p.Apellido}" : $"Inscripción {inscId}",
                            Plan = planId
                        };
                    }

                    var pos = res.Posicion ?? 0;
                    var label = pos > 0
                        ? $"{pos}/{fase.NombreFase} 👉 L{res.Carril}"
                        : $"{fase.NombreFase} 👉 L{res.Carril}";

                    if (etapaTipo.Contains("Eliminatoria", StringComparison.OrdinalIgnoreCase) || fase.NombreFase.StartsWith("Serie"))
                        audit[inscId].Eliminatoria = label;
                    else if (etapaTipo.Contains("Semifinal", StringComparison.OrdinalIgnoreCase))
                        audit[inscId].Semifinal = label;
                    else
                        audit[inscId].Final = label;
                }
            }

            return audit.Values.OrderBy(a => a.Atleta).ToList();
        }
        public async Task<FaseDto> IniciarFaseAsync(int id, DateTime? manualStartTime = null)
        {
            var fase = await _faseRepository.GetByIdAsync(id);
            if (fase == null) throw new KeyNotFoundException("Fase no encontrada");

            // Si el cliente nos manda su hora sincronizada (para evitar latencia de red), la usamos.
            // Si no, usamos la hora actual del servidor.
            fase.FechaHoraInicioReal = manualStartTime ?? DateTime.UtcNow;
            fase.Estado = "En Carrera";
            await _faseRepository.UpdateAsync(fase);

            var scopeStart = await ResolveFaseScopeAsync(fase, id);
            await _auditService.RegistrarAccionAsync("START_RACE", 
                $"Carrera iniciada: {fase.NombreFase} (ID: {id}) a las {fase.FechaHoraInicioReal}", null, "Competencia", scopeStart.EventoId, scopeStart.EventoPruebaId);

            var scope = scopeStart;
            _liveCache.InvalidateFase(id, scope.EventoId, scope.EventoPruebaId);

            await _hubContext.Clients.Group(TimingGroups.Race(id)).SendAsync("RaceStarted", id, fase.FechaHoraInicioReal);
            await BroadcastToEventAndOperatorsAsync(scope.EventoId, "globalRaceStarted", id, fase.FechaHoraInicioReal);

            return _mapper.Map<FaseDto>(fase);
        }

        public async Task<FaseDto> FinalizarFaseAsync(int id)
        {
            var fase = await _faseRepository.GetByIdAsync(id);
            if (fase == null) throw new KeyNotFoundException("Fase no encontrada");

            fase.Estado = "Finalizada";
            fase.FechaHoraFinReal = DateTime.UtcNow;

            // Al finalizar oficialmente, marcamos todos los resultados como Oficiales
            if (fase.Resultados != null && fase.Resultados.Any())
            {
                var excluidos = new[]
                {
                    SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Descalificado,
                    SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.DNS,
                    SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.DNF
                };

                foreach (var res in fase.Resultados.Where(r => excluidos.Contains(r.Estado) || r.TiempoOficial == null))
                {
                    res.Posicion = null;
                }

                // Ordenamos por tiempo para asignar posiciones automáticamente (solo dentro de esta serie)
                var conTiempo = fase.Resultados
                                    .Where(r => r.TiempoOficial != null && !excluidos.Contains(r.Estado))
                                    .OrderBy(r => r.TiempoOficial)
                                    .ToList();

                int pos = 1;
                foreach (var res in conTiempo)
                {
                    res.Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Oficial;
                    res.Posicion = pos++;
                }
            }

            await _faseRepository.UpdateAsync(fase);

            var scopeFinish = await ResolveFaseScopeAsync(fase, id);
            await _auditService.RegistrarAccionAsync("FINISH_RACE", 
                $"Carrera oficializada: {fase.NombreFase} (ID: {id})", null, "Competencia", scopeFinish.EventoId, scopeFinish.EventoPruebaId);

            var scope = scopeFinish;
            _liveCache.InvalidateFase(id, scope.EventoId, scope.EventoPruebaId);

            await _hubContext.Clients.Group(TimingGroups.Race(id)).SendAsync("RaceFinished", id);
            await BroadcastToEventAndOperatorsAsync(scope.EventoId, "globalRaceOfficialized", id);

            return _mapper.Map<FaseDto>(fase);
        }

        public async Task<bool> DeleteFaseAsync(int id)
        {
            var scope = await _faseRepository.GetScopeByFaseIdAsync(id);
            await _faseRepository.DeleteAsync(id);
            _liveCache.InvalidateFase(id, scope.EventoId, scope.EventoPruebaId);
            return true;
        }

        public async Task<FaseDto> ReiniciarFaseAsync(int id, string motivo, string? categoria = null)
        {
            if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 5)
                throw new ArgumentException("Debe indicar un motivo de al menos 5 caracteres para reiniciar la fase.");

            var fase = await _faseRepository.GetByIdAsync(id);
            if (fase == null) throw new KeyNotFoundException("Fase no encontrada");

            var estadoPrevio = fase.Estado;

            // 1. Limpiar tiempos de la fase
            fase.FechaHoraInicioReal = null;
            fase.FechaHoraFinReal = null;
            fase.Estado = "Programada";

            // 2. Limpiar resultados de cada carril pero conservar la inscripción y el carril
            if (fase.Resultados != null)
            {
                foreach (var res in fase.Resultados)
                {
                    res.TiempoOficial = null;
                    res.Posicion = null;
                    res.Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente;
                }
            }

            await _faseRepository.UpdateAsync(fase);

            var categoriaPart = string.IsNullOrWhiteSpace(categoria) ? string.Empty : $"[{categoria.Trim()}] ";
            var detalleAuditoria =
                $"Carrera reiniciada: {fase.NombreFase} (ID: {id}). Estado previo: {estadoPrevio}. " +
                $"Motivo: {categoriaPart}{motivo.Trim()}";

            var scopeReset = await ResolveFaseScopeAsync(fase, id);
            await _auditService.RegistrarAccionAsync("RESET_RACE", detalleAuditoria, null, "Competencia", scopeReset.EventoId, scopeReset.EventoPruebaId);

            var scope = scopeReset;
            _liveCache.InvalidateFase(id, scope.EventoId, scope.EventoPruebaId);

            await _hubContext.Clients.Group(TimingGroups.Race(id)).SendAsync("RaceReset", id);
            if (scope.EventoId.HasValue)
                await _hubContext.Clients.Group(TimingGroups.Event(scope.EventoId.Value)).SendAsync("RaceReset", id);

            return _mapper.Map<FaseDto>(fase);
        }

        public async Task<FaseDto> EnviarARevisionAsync(int id)
        {
            var fase = await _faseRepository.GetByIdAsync(id);
            if (fase == null) throw new KeyNotFoundException("Fase no encontrada");

            fase.Estado = "Pendiente de Validación";
            fase.FechaHoraFinReal = DateTime.UtcNow;

            // Al enviar a revisión, marcamos los resultados como Preliminares
            if (fase.Resultados != null)
            {
                foreach (var res in fase.Resultados)
                {
                    if (res.TiempoOficial != null)
                    {
                        res.Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Preliminar;
                    }
                }
            }

            await _faseRepository.UpdateAsync(fase);
            
            var scopeReview = await ResolveFaseScopeAsync(fase, id);
            await _auditService.RegistrarAccionAsync("REVIEW_RACE", 
                $"Carrera enviada a revisión: {fase.NombreFase} (ID: {id})", null, "Competencia", scopeReview.EventoId, scopeReview.EventoPruebaId);

            Console.WriteLine($"[SignalR-Debug] Emitting GlobalRaceInReview for Fase {fase.Id}: {fase.NombreFase}");

            var scope = scopeReview;
            _liveCache.InvalidateFase(id, scope.EventoId, scope.EventoPruebaId);

            await _hubContext.Clients.Group(TimingGroups.Race(id)).SendAsync("RaceInReview", id);
            await BroadcastToEventAndOperatorsAsync(
                scope.EventoId,
                "globalRaceInReview",
                new { id = fase.Id, nombre = fase.NombreFase });

            return _mapper.Map<FaseDto>(fase);
        }

        public async Task<IEnumerable<FaseDto>> GetFasesPorEventoAsync(int eventoId, bool bypassCache = false)
        {
            if (bypassCache)
                _liveCache.InvalidateEvento(eventoId);

            return await _liveCache.GetOrCreateAsync(
                LiveCacheKeys.FasesByEvento(eventoId),
                LiveReadTtl,
                async () =>
                {
                    var fases = await _faseRepository.GetByEventoIdAsync(eventoId);
                    return _mapper.Map<IEnumerable<FaseDto>>(fases);
                });
        }

        public async Task BatchUpdateFasesAsync(List<FaseBatchUpdateDto> dto)
        {
            var touchedEventos = new HashSet<int>();
            var touchedEventoPruebas = new HashSet<int>();
            var ids = dto.Select(item => item.Id).Distinct().ToList();
            var fases = await _faseRepository.GetByIdsForHorarioAsync(ids);
            var fasesPorId = fases.ToDictionary(f => f.Id);

            foreach (var item in dto)
            {
                if (!fasesPorId.TryGetValue(item.Id, out var fase)) continue;

                // Si el Kind es Utc, lo dejamos como está. 
                // Si es Unspecified (viene del string sin Z), lo tratamos como UTC para no romper la lógica de la BD,
                // pero lo ideal es que el frontend mande el ISO con Z (como acabamos de corregir).
                fase.FechaHoraProgramada = item.FechaHoraProgramada.Kind == DateTimeKind.Utc 
                    ? item.FechaHoraProgramada 
                    : DateTime.SpecifyKind(item.FechaHoraProgramada, DateTimeKind.Utc);

                var eventoId = fase.Etapa?.EventoPrueba?.IdEvento;
                var eventoPruebaId = fase.Etapa?.EventoPruebaId;
                if (eventoId.HasValue) touchedEventos.Add(eventoId.Value);
                if (eventoPruebaId.HasValue) touchedEventoPruebas.Add(eventoPruebaId.Value);
            }

            await _faseRepository.SaveChangesAsync();

            // Sincronizar Armar Schedule (EventoPrueba.FechaHora):
            // - 1 fase tocada de esa prueba → esa hora
            // - varias fases (p.ej. Reprogramar) → la más temprana del bloque
            var updatedByEp = dto
                .GroupBy(item => item.Id)
                .Select(g => g.First())
                .ToDictionary(item => item.Id, item => item.FechaHoraProgramada);

            var fasesPorPrueba = (await _faseRepository.GetHorariosByEventoPruebaIdsAsync(touchedEventoPruebas))
                .GroupBy(f => f.Etapa.EventoPruebaId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var eventoPruebas = (await _eventoRepository.GetEventoPruebasByIdsAsync(touchedEventoPruebas))
                .ToDictionary(ep => ep.IdEventoPrueba);

            foreach (var epId in touchedEventoPruebas)
            {
                if (!fasesPorPrueba.TryGetValue(epId, out var fasesEp)) continue;
                var touchedOfEp = fasesEp.Where(f => updatedByEp.ContainsKey(f.Id)).ToList();
                if (touchedOfEp.Count == 0) continue;

                DateTime nuevaHoraEp;
                if (touchedOfEp.Count == 1)
                {
                    nuevaHoraEp = updatedByEp[touchedOfEp[0].Id];
                }
                else
                {
                    var horarios = fasesEp
                        .Where(f => f.FechaHoraProgramada.HasValue)
                        .Select(f => f.FechaHoraProgramada!.Value)
                        .ToList();
                    if (horarios.Count == 0) continue;
                    nuevaHoraEp = horarios.Min();
                }

                if (nuevaHoraEp.Kind != DateTimeKind.Utc)
                    nuevaHoraEp = DateTime.SpecifyKind(nuevaHoraEp, DateTimeKind.Utc);

                if (!eventoPruebas.TryGetValue(epId, out var ep)) continue;

                ep.FechaHora = nuevaHoraEp;
                _liveCache.InvalidateEventoPrueba(epId, ep.IdEvento);
            }

            if (eventoPruebas.Count > 0)
                await _eventoRepository.SaveChangesAsync();

            foreach (var epId in touchedEventoPruebas)
                _liveCache.Remove(LiveCacheKeys.FasesByEventoPrueba(epId));
            foreach (var evId in touchedEventos)
                _liveCache.InvalidateEvento(evId);
        }

        private DateTime GetUtcTime(DateTime localDateTime, string timeZoneId)
        {
            try
            {
                // Intentar búsqueda estándar
                var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                var unspecified = DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified);
                return TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
            }
            catch
            {
                // Fallback robusto para Argentina (UTC-3) si el servidor no reconoce el TimeZoneId
                if (timeZoneId.Contains("Argentina") || timeZoneId.Contains("Buenos_Aires"))
                {
                    return DateTime.SpecifyKind(localDateTime.AddHours(3), DateTimeKind.Utc);
                }
                // Si todo falla, asumimos que ya es UTC para evitar desvíos indeterminados
                return DateTime.SpecifyKind(localDateTime, DateTimeKind.Utc);
            }
        }

        public async Task<IEnumerable<FaseDto>> GenerarFasesManualAsync(int eventoPruebaId, List<ManualPlacementDto> placements)
        {
            if (placements == null || !placements.Any())
                throw new ArgumentException("Debe proporcionar al menos una ubicación para generar las fases.");

            // Validar que no haya carriles duplicados dentro de la misma serie
            var agrupadoPorSerieCheck = placements.GroupBy(p => p.Serie);
            foreach (var grupo in agrupadoPorSerieCheck)
            {
                var carrilesRepetidos = grupo.GroupBy(p => p.Carril)
                                            .Where(g => g.Count() > 1)
                                            .Select(g => g.Key)
                                            .ToList();
                if (carrilesRepetidos.Any())
                {
                    throw new ArgumentException($"El carril {carrilesRepetidos.First()} está repetido en la Serie {grupo.Key}.");
                }
            }

            // 1. LIMPIEZA TOTAL
            await _etapaRepository.DeleteByEventoPruebaIdAsync(eventoPruebaId);

            var ep = await _eventoRepository.GetEventoPruebaByIdAsync(eventoPruebaId);
            DateTime nextTime;
            if (ep?.FechaHora != null)
            {
                nextTime = ep.FechaHora;
            }
            else
            {
                var baseDate = ep?.Evento?.Fecha.Date ?? DateTime.UtcNow.Date;
                var horaBase = ep?.Evento?.HoraInicioEvento ?? new TimeSpan(8, 0, 0);
                try
                {
                    var tzId = ep?.Evento?.TimeZoneId ?? "America/Argentina/Buenos_Aires";
                    var tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
                    var localDateTime = DateTime.SpecifyKind(baseDate.Add(horaBase), DateTimeKind.Unspecified);
                    nextTime = TimeZoneInfo.ConvertTimeToUtc(localDateTime, tz);
                }
                catch
                {
                    nextTime = DateTime.SpecifyKind(baseDate.Add(horaBase), DateTimeKind.Utc);
                }
            }

            // Asignar Plan de Progresión Automáticamente
            if (ep != null)
            {
                int inscriptosCount = placements.Count;
                ep.PlanProgresionAsignado = DeterminarPlanProgresion(inscriptosCount);
                await _eventoRepository.UpdateEventoPruebaAsync(ep);
            }

            // Determinar cuántas series hay
            var numSeries = placements.Max(p => p.Serie);

            // Crear Etapa de Eliminatorias (o Finales si es solo 1 serie)
            var etapaElim = new Etapa
            {
                EventoPruebaId = eventoPruebaId,
                Nombre = numSeries <= 1 ? "Finales" : "Eliminatorias",
                Tipo = numSeries <= 1 ? SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final : SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Eliminatoria,
                Orden = numSeries <= 1 ? 3 : 1
            };
            await _etapaRepository.CreateAsync(etapaElim);

            // Agrupar placements por serie
            var agrupadoPorSerie = placements.GroupBy(p => p.Serie).OrderBy(g => g.Key);

            foreach (var grupo in agrupadoPorSerie)
            {
                var nroSerie = grupo.Key;
                var fase = new Entidades.Entidades.Fase
                {
                    EtapaId = etapaElim.Id,
                    NombreFase = numSeries <= 1 ? "Final A" : $"Serie {nroSerie}",
                    NumeroFase = nroSerie,
                    Estado = "Programada",
                    FechaHoraProgramada = nextTime
                };

                foreach (var p in grupo)
                {
                    fase.Resultados.Add(new Entidades.Entidades.Resultado
                    {
                        InscripcionId = p.InscripcionId,
                        Carril = p.Carril,
                        Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente
                    });
                }

                await _faseRepository.CreateAsync(fase);
                nextTime = nextTime.AddMinutes(10);
            }

            // Si hay más de una serie, pre-generamos las siguientes etapas vacías (SF/Finales) como en el modo auto
            if (numSeries > 1)
            {
                var inscriptosCount = placements.Count;
                await PreGenerarSiguientesEtapasAsync(eventoPruebaId, inscriptosCount, numSeries, nextTime);
            }

            return await GetFasesPorEventoPruebaFreshAsync(eventoPruebaId);
        }

        /// <summary>
        /// Maratón: limpia etapas de las EventoPrueba del grupo y crea UNA fase "Largada"
        /// con todos los inscritos. Carril = NumeroCompetidor (orden de dorsal).
        /// No genera heats ni progresión de pista.
        /// </summary>
        public async Task<IEnumerable<FaseDto>> GenerarLargadaMaratonAsync(IEnumerable<int> eventoPruebaIds)
        {
            var ids = (eventoPruebaIds ?? Enumerable.Empty<int>())
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (!ids.Any())
                throw new ArgumentException("Debe indicar al menos una EventoPrueba de la largada.");

            var eps = new List<EventoPrueba>();
            foreach (var id in ids)
            {
                var ep = await _eventoRepository.GetEventoPruebaByIdAsync(id);
                if (ep == null)
                    throw new KeyNotFoundException($"EventoPrueba {id} no encontrada.");
                eps.Add(ep);
            }

            if (eps.Select(e => e.IdEvento).Distinct().Count() > 1)
                throw new InvalidOperationException("Todas las pruebas de la largada deben pertenecer al mismo evento.");

            foreach (var id in ids)
            {
                var fasesExistentes = await _faseRepository.GetByEventoPruebaIdAsync(id);
                if (fasesExistentes.Any(f => f.Resultados.Any(r => r.TiempoOficial.HasValue)))
                {
                    throw new InvalidOperationException(
                        "No se puede regenerar una largada de Maratón que ya tiene tiempos oficiales cargados.");
                }
            }

            foreach (var id in ids)
                await _etapaRepository.DeleteByEventoPruebaIdAsync(id);

            var allIns = new List<Entidades.Entidades.Inscripcion>();
            foreach (var id in ids)
                allIns.AddRange(await _inscripcionRepository.GetByEventoPruebaIdAsync(id));

            allIns = allIns
                .GroupBy(i => i.IdInscripcion)
                .Select(g => g.First())
                .ToList();

            if (!allIns.Any())
                return new List<FaseDto>();

            var representative = eps.OrderBy(e => e.FechaHora).ThenBy(e => e.IdEventoPrueba).First();

            DateTime nextTime;
            if (representative.FechaHora != default)
            {
                nextTime = representative.FechaHora;
            }
            else
            {
                var baseDate = representative.Evento?.Fecha.Date ?? DateTime.UtcNow.Date;
                var horaBase = representative.Evento?.HoraInicioEvento ?? new TimeSpan(8, 0, 0);
                nextTime = GetUtcTime(baseDate.Add(horaBase), representative.Evento?.TimeZoneId ?? "America/Argentina/Buenos_Aires");
            }

            // Sin plan de progresión de pista
            representative.PlanProgresionAsignado = null;
            await _eventoRepository.UpdateEventoPruebaAsync(representative);

            var etapa = new Etapa
            {
                EventoPruebaId = representative.IdEventoPrueba,
                Nombre = "Largada",
                Tipo = SportTrack_Sigdef.Entidades.Enums.TipoEtapaEnum.Final,
                Orden = 1
            };
            await _etapaRepository.CreateAsync(etapa);

            var fase = new Entidades.Entidades.Fase
            {
                EtapaId = etapa.Id,
                NombreFase = "Largada",
                NumeroFase = 1,
                Estado = "Programada",
                FechaHoraProgramada = nextTime
            };

            var ordered = allIns
                .OrderBy(i => int.TryParse(i.NumeroCompetidor, out var n) ? n : int.MaxValue)
                .ThenBy(i => i.IdInscripcion)
                .ToList();

            var usedCarriles = new HashSet<int>();
            var fallback = 1;
            foreach (var ins in ordered)
            {
                int carril;
                if (int.TryParse(ins.NumeroCompetidor, out var n) && n > 0 && usedCarriles.Add(n))
                {
                    carril = n;
                }
                else
                {
                    while (!usedCarriles.Add(fallback)) fallback++;
                    carril = fallback;
                    fallback++;
                }

                fase.Resultados.Add(new Entidades.Entidades.Resultado
                {
                    InscripcionId = ins.IdInscripcion,
                    Carril = carril,
                    Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente
                });
            }

            await _faseRepository.CreateAsync(fase);

            var eventoIdMaraton = await _faseRepository.GetEventoIdByEventoPruebaIdAsync(representative.IdEventoPrueba);
            await _auditService.RegistrarAccionAsync(
                "GENERATE_LARGADA_MARATON",
                $"Largada Maratón generada (EP rep {representative.IdEventoPrueba}, {ordered.Count} inscritos, grupo [{string.Join(",", ids)}]).",
                null,
                "Competencia",
                eventoIdMaraton,
                representative.IdEventoPrueba);

            foreach (var id in ids)
                await InvalidateByEventoPruebaAsync(id);

            return await GetFasesPorEventoPruebaFreshAsync(representative.IdEventoPrueba);
        }

        public async Task UpdateResultadoStatusAsync(int resultadoId, string status)
        {
            var res = await _faseRepository.GetResultadoByIdAsync(resultadoId);
            if (res == null) return;

            // Mapeo de strings (DNS, DNF, DSQ) al enum
            if (Enum.TryParse<SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum>(status, true, out var result))
            {
                res.Estado = result;
            }
            else if (status.ToUpper() == "PENDIENTE")
            {
                res.Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente;
            }
            else if (status.ToUpper() == "DSQ")
            {
                res.Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Descalificado;
            }

            await _faseRepository.UpdateResultadoAsync(res);

            var eventoId = await _faseRepository.GetEventoIdByResultadoIdAsync(resultadoId);
            if (res.FaseId > 0)
                _liveCache.InvalidateFase(res.FaseId, eventoId);

            await BroadcastToEventAndOperatorsAsync(eventoId, "GlobalResultStatusUpdated", resultadoId, status);
        }

        private async Task<(int? EventoId, int? EventoPruebaId)> ResolveFaseScopeAsync(
            Entidades.Entidades.Fase fase,
            int faseId)
        {
            var eventoId = fase.Etapa?.EventoPrueba?.IdEvento;
            var eventoPruebaId = fase.Etapa?.EventoPruebaId
                ?? fase.Etapa?.EventoPrueba?.IdEventoPrueba;

            if (eventoId.HasValue && eventoPruebaId.HasValue)
                return (eventoId, eventoPruebaId);

            return await _faseRepository.GetScopeByFaseIdAsync(faseId);
        }

        private async Task BroadcastToEventAndOperatorsAsync(int? eventoId, string method, params object?[] args)
        {
            if (eventoId.HasValue)
                await _hubContext.Clients.Group(TimingGroups.Event(eventoId.Value)).SendCoreAsync(method, args);

            await _hubContext.Clients.Group(TimingGroups.Operators).SendCoreAsync(method, args);
        }

        private async Task InvalidateByEventoPruebaAsync(int eventoPruebaId)
        {
            var ep = await _eventoRepository.GetEventoPruebaByIdAsync(eventoPruebaId);
            _liveCache.InvalidateEventoPrueba(eventoPruebaId, ep?.IdEvento);
        }

    }
}
