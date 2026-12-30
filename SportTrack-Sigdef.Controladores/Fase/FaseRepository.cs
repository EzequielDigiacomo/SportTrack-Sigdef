using Microsoft.EntityFrameworkCore;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Entidades.Entidades;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controladores.Fase
{
    public interface IFaseRepository
    {
        Task<IEnumerable<Entidades.Entidades.Fase>> GetByEventoPruebaIdAsync(int eventoPruebaId);
        Task<Entidades.Entidades.Fase?> GetByIdAsync(int id);
        Task<List<Entidades.Entidades.Fase>> GetByIdsForHorarioAsync(IReadOnlyCollection<int> ids);
        Task<List<Entidades.Entidades.Fase>> GetHorariosByEventoPruebaIdsAsync(IReadOnlyCollection<int> eventoPruebaIds);
        Task SaveChangesAsync();
        Task<Entidades.Entidades.Fase> CreateAsync(Entidades.Entidades.Fase fase);
        Task<IEnumerable<Entidades.Entidades.Fase>> CreateManyAsync(IEnumerable<Entidades.Entidades.Fase> fases);
        Task DeleteByEventoPruebaIdAsync(int eventoPruebaId);
        Task DeleteAsync(int id);
        Task<Entidades.Entidades.Fase> UpdateAsync(Entidades.Entidades.Fase fase);
        /// <summary>
        /// Fusiona asignaciones de carril en una fase ya existente (p. ej. completar Final A
        /// con pases de semifinal sin borrar los pases directos de eliminatoria).
        /// Usa entidades tracked para que los Resultado nuevos se inserten correctamente.
        /// </summary>
        Task MergeCarrilesAsync(int faseId, Dictionary<int, Entidades.Entidades.Inscripcion> laneMap);
        Task<IEnumerable<Entidades.Entidades.Fase>> GetByEventoIdAsync(int eventoId);
        Task<SportTrack_Sigdef.Entidades.Entidades.Resultado?> GetResultadoByIdAsync(int id);
        Task UpdateResultadoAsync(SportTrack_Sigdef.Entidades.Entidades.Resultado resultado);
        Task<int?> GetEventoIdByFaseIdAsync(int faseId);
        Task<int?> GetEventoIdByResultadoIdAsync(int resultadoId);
        Task<int?> GetEventoIdByEventoPruebaIdAsync(int eventoPruebaId);
        Task<(int? EventoId, int? EventoPruebaId)> GetScopeByFaseIdAsync(int faseId);
    }

    public class FaseRepository : IFaseRepository
    {
        private readonly SportTrackDbContext _context;

        public FaseRepository(SportTrackDbContext context)
        {
            _context = context;
        }

        public async Task<IEnumerable<Entidades.Entidades.Fase>> GetByEventoPruebaIdAsync(int eventoPruebaId)
        {
            return await _context.Fases
                .AsNoTracking()
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(p => p.Categoria)
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(p => p.Bote)
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(p => p.Distancia)
                .Include(f => f.Resultados)
                    .ThenInclude(r => r.Inscripcion)
                        .ThenInclude(i => i.Participante)
                            .ThenInclude(p => p.Club)
                .Include(f => f.Resultados)
                    .ThenInclude(r => r.Inscripcion)
                        .ThenInclude(i => i.Tripulantes)
                            .ThenInclude(t => t.Participante)
                .Where(f => f.Etapa.EventoPruebaId == eventoPruebaId)
                .OrderBy(f => f.Etapa.Orden)
                .ThenBy(f => f.NumeroFase)
                .ToListAsync();
        }

        public async Task<List<Entidades.Entidades.Fase>> GetByIdsForHorarioAsync(IReadOnlyCollection<int> ids)
        {
            if (ids == null || ids.Count == 0) return new List<Entidades.Entidades.Fase>();
            return await _context.Fases
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                .Where(f => ids.Contains(f.Id))
                .ToListAsync();
        }

        public async Task<List<Entidades.Entidades.Fase>> GetHorariosByEventoPruebaIdsAsync(IReadOnlyCollection<int> eventoPruebaIds)
        {
            if (eventoPruebaIds == null || eventoPruebaIds.Count == 0) return new List<Entidades.Entidades.Fase>();
            return await _context.Fases
                .AsNoTracking()
                .Include(f => f.Etapa)
                .Where(f => eventoPruebaIds.Contains(f.Etapa.EventoPruebaId))
                .ToListAsync();
        }

        public Task SaveChangesAsync() => _context.SaveChangesAsync();

        public async Task<Entidades.Entidades.Fase?> GetByIdAsync(int id)
        {
            return await _context.Fases
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Inscripciones)
                .Include(f => f.Etapa)
                .Include(f => f.Resultados)
                    .ThenInclude(r => r.Inscripcion)
                        .ThenInclude(i => i.Participante)
                .FirstOrDefaultAsync(f => f.Id == id);
        }

        public async Task<Entidades.Entidades.Fase> CreateAsync(Entidades.Entidades.Fase fase)
        {
            _context.Fases.Add(fase);
            await _context.SaveChangesAsync();
            return fase;
        }

        public async Task<IEnumerable<Entidades.Entidades.Fase>> CreateManyAsync(IEnumerable<Entidades.Entidades.Fase> fases)
        {
            _context.Fases.AddRange(fases);
            await _context.SaveChangesAsync();
            return fases;
        }

        public async Task DeleteByEventoPruebaIdAsync(int eventoPruebaId)
        {
            var fases = await _context.Fases.Where(f => f.Etapa.EventoPruebaId == eventoPruebaId).ToListAsync();
            _context.Fases.RemoveRange(fases);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var f = await _context.Fases.FirstOrDefaultAsync(x => x.Id == id);
            if (f != null) {
                _context.Fases.Remove(f);
                await _context.SaveChangesAsync();
            }
        }
        public async Task<Entidades.Entidades.Fase> UpdateAsync(Entidades.Entidades.Fase fase)
        {
            _context.Fases.Update(fase);
            await _context.SaveChangesAsync();
            return fase;
        }

        public async Task MergeCarrilesAsync(int faseId, Dictionary<int, Entidades.Entidades.Inscripcion> laneMap)
        {
            var fase = await _context.Fases
                .Include(f => f.Resultados)
                .FirstOrDefaultAsync(f => f.Id == faseId)
                ?? throw new KeyNotFoundException($"Fase {faseId} no encontrada");

            foreach (var (carril, insc) in laneMap)
            {
                var resExistente = fase.Resultados.FirstOrDefault(r => r.Carril == carril);
                if (resExistente != null)
                {
                    resExistente.InscripcionId = insc.IdInscripcion;
                    resExistente.TiempoOficial = null;
                    resExistente.Posicion = null;
                    resExistente.Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente;
                }
                else
                {
                    fase.Resultados.Add(new Entidades.Entidades.Resultado
                    {
                        FaseId = faseId,
                        InscripcionId = insc.IdInscripcion,
                        Carril = carril,
                        Estado = SportTrack_Sigdef.Entidades.Enums.EstadoResultadoEnum.Pendiente
                    });
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task<IEnumerable<Entidades.Entidades.Fase>> GetByEventoIdAsync(int eventoId)
        {
            // Lectura Live: sin Inscripciones de EventoPrueba (CantidadInscritos no es crítico aquí).
            return await _context.Fases
                .AsNoTracking()
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(p => p.Categoria)
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(p => p.Bote)
                .Include(f => f.Etapa)
                    .ThenInclude(e => e.EventoPrueba)
                        .ThenInclude(ep => ep.Prueba)
                            .ThenInclude(p => p.Distancia)
                .Include(f => f.Resultados)
                    .ThenInclude(r => r.Inscripcion)
                        .ThenInclude(i => i.Participante)
                            .ThenInclude(p => p.Club)
                .Include(f => f.Resultados)
                    .ThenInclude(r => r.Inscripcion)
                        .ThenInclude(i => i.Tripulantes)
                            .ThenInclude(t => t.Participante)
                .Where(f => f.Etapa.EventoPrueba.IdEvento == eventoId)
                // Horario real de la serie (permite reordenar tras editar horas en Start List)
                .OrderBy(f => f.FechaHoraProgramada)
                .ThenBy(f => f.Etapa.EventoPrueba.FechaHora)
                .ThenBy(f => f.Etapa.Orden)
                .ThenBy(f => f.NumeroFase)
                .ToListAsync();
        }

        public async Task<SportTrack_Sigdef.Entidades.Entidades.Resultado?> GetResultadoByIdAsync(int id)
        {
            return await _context.Resultados.FirstOrDefaultAsync(r => r.Id == id);
        }

        public async Task UpdateResultadoAsync(SportTrack_Sigdef.Entidades.Entidades.Resultado resultado)
        {
            _context.Resultados.Update(resultado);
            await _context.SaveChangesAsync();
        }

        public async Task<int?> GetEventoIdByFaseIdAsync(int faseId)
        {
            return await _context.Fases
                .AsNoTracking()
                .Where(f => f.Id == faseId)
                .Select(f => (int?)f.Etapa.EventoPrueba.IdEvento)
                .FirstOrDefaultAsync();
        }

        public async Task<int?> GetEventoIdByResultadoIdAsync(int resultadoId)
        {
            return await _context.Resultados
                .AsNoTracking()
                .Where(r => r.Id == resultadoId)
                .Select(r => (int?)r.Fase.Etapa.EventoPrueba.IdEvento)
                .FirstOrDefaultAsync();
        }

        public async Task<int?> GetEventoIdByEventoPruebaIdAsync(int eventoPruebaId)
        {
            return await _context.EventoPruebas
                .AsNoTracking()
                .Where(ep => ep.IdEventoPrueba == eventoPruebaId)
                .Select(ep => (int?)ep.IdEvento)
                .FirstOrDefaultAsync();
        }

        public async Task<(int? EventoId, int? EventoPruebaId)> GetScopeByFaseIdAsync(int faseId)
        {
            var row = await _context.Fases
                .AsNoTracking()
                .Where(f => f.Id == faseId)
                .Select(f => new
                {
                    EventoId = (int?)f.Etapa.EventoPrueba.IdEvento,
                    EventoPruebaId = (int?)f.Etapa.EventoPruebaId
                })
                .FirstOrDefaultAsync();

            return row is null ? (null, null) : (row.EventoId, row.EventoPruebaId);
        }
    }
}
