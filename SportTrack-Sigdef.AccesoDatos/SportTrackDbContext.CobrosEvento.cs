using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;

namespace SportTrack_Sigdef.AccesoDatos
{
    public partial class SportTrackDbContext
    {
        private async Task SincronizarCobrosEventoAsync(CancellationToken ct)
        {
            ChangeTracker.DetectChanges();

            var insEntries = ChangeTracker.Entries<Inscripcion>().ToList();
            var crewEntries = ChangeTracker.Entries<InscripcionTripulante>().ToList();
            var pruebaEntries = ChangeTracker.Entries<EventoPrueba>().ToList();
            var eventoEntries = ChangeTracker.Entries<Evento>().ToList();

            var insCambiadas = insEntries.Where(e =>
                e.State is EntityState.Added or EntityState.Deleted ||
                (e.State == EntityState.Modified &&
                 (Cambio(e, nameof(Inscripcion.IdParticipante)) ||
                  Cambio(e, nameof(Inscripcion.IdEventoPrueba)) ||
                  Cambio(e, nameof(Inscripcion.Estado)) ||
                  Cambio(e, nameof(Inscripcion.Pagado))))).ToList();

            var crewCambiadas = crewEntries.Where(e =>
                e.State is EntityState.Added or EntityState.Deleted ||
                (e.State == EntityState.Modified &&
                 (Cambio(e, nameof(InscripcionTripulante.ParticipanteId)) ||
                  Cambio(e, nameof(InscripcionTripulante.InscripcionId))))).ToList();

            var pruebasCambiadas = pruebaEntries.Where(e =>
                e.State == EntityState.Deleted ||
                (e.State == EntityState.Modified && Cambio(e, nameof(EventoPrueba.IdEvento)))).ToList();

            var eventosPrecio = eventoEntries.Where(e =>
                e.State == EntityState.Modified && Cambio(e, nameof(Evento.PrecioBase))).ToList();

            var cobrosCambiados = ChangeTracker.Entries<CobroEvento>()
                .Where(e => e.State == EntityState.Modified && Cambio(e, nameof(CobroEvento.Pagado)))
                .Select(e => e.Entity)
                .ToHashSet();

            var pagosNuevos = ChangeTracker.Entries<Pago>()
                .Where(e => e.State == EntityState.Added && e.Entity.TipoPago == "InscripcionEvento")
                .Select(e => e.Entity).ToList();
            var pagosEliminados = ChangeTracker.Entries<Pago>()
                .Where(e => e.State == EntityState.Deleted && e.Entity.TipoPago == "InscripcionEvento" && e.Entity.CobroEventoId.HasValue)
                .Select(e => e.Entity).ToList();

            if (insCambiadas.Count == 0 && crewCambiadas.Count == 0 && pruebasCambiadas.Count == 0 &&
                eventosPrecio.Count == 0 && cobrosCambiados.Count == 0 &&
                pagosNuevos.Count == 0 && pagosEliminados.Count == 0)
                return;

            var pruebasCache = new Dictionary<int, EventoPrueba?>();
            async Task<EventoPrueba?> GetPrueba(int id)
            {
                if (id <= 0) return null;
                if (!pruebasCache.TryGetValue(id, out var p))
                {
                    p = await EventoPruebas.FindAsync(new object[] { id }, ct);
                    pruebasCache[id] = p;
                }
                return p;
            }

            var eventosCache = new Dictionary<int, Evento?>();
            async Task<Evento?> GetEvento(int id)
            {
                if (id <= 0) return null;
                if (!eventosCache.TryGetValue(id, out var ev))
                {
                    ev = await Eventos.FindAsync(new object[] { id }, ct);
                    eventosCache[id] = ev;
                }
                return ev;
            }

            async Task<Evento?> EventoDePrueba(int id, EventoPrueba? nav)
            {
                var p = id > 0 ? await GetPrueba(id) : nav;
                p ??= nav;
                if (p == null) return null;
                if (p.IdEvento > 0) return await GetEvento(p.IdEvento);
                return p.Evento;
            }

            async Task<Inscripcion?> GetInscripcion(int id, Inscripcion? nav)
            {
                if (id > 0)
                {
                    var tracked = ChangeTracker.Entries<Inscripcion>()
                        .FirstOrDefault(e => e.Entity.IdInscripcion == id);
                    if (tracked != null) return tracked.Entity;
                    return nav ?? await Inscripciones.FindAsync(new object[] { id }, ct);
                }
                return nav;
            }

            var afectados = new HashSet<Evento>(ReferenceEqualityComparer.Instance);
            void Agregar(Evento? ev)
            {
                if (ev != null && Entry(ev).State != EntityState.Deleted)
                    afectados.Add(ev);
            }

            foreach (var e in insCambiadas)
            {
                Agregar(await EventoDePrueba(e.Entity.IdEventoPrueba, e.Entity.EventoPrueba));
                if (e.State != EntityState.Added)
                {
                    var original = (int)e.Property(i => i.IdEventoPrueba).OriginalValue;
                    Agregar(await EventoDePrueba(original, null));
                }
            }

            foreach (var e in crewCambiadas)
            {
                var ins = await GetInscripcion(e.Entity.InscripcionId, e.Entity.Inscripcion);
                if (ins != null)
                    Agregar(await EventoDePrueba(ins.IdEventoPrueba, ins.EventoPrueba));
            }

            foreach (var e in pruebasCambiadas)
            {
                Agregar(await EventoDePrueba(0, e.Entity));
                if (e.Entity.IdEvento > 0) Agregar(await GetEvento(e.Entity.IdEvento));
                Agregar(await GetEvento((int)e.Property(p => p.IdEvento).OriginalValue));
            }

            foreach (var e in eventosPrecio) Agregar(e.Entity);
            foreach (var c in cobrosCambiados) Agregar(await GetEvento(c.EventoId));

            // Los recibos conservan el vínculo con el evento aunque se elimine una prueba.
            var cobrosPorPago = new List<(Pago Pago, int EventoId, int ParticipanteId)>();
            foreach (var p in pagosNuevos)
            {
                if (p.CobroEvento != null)
                {
                    Agregar(await GetEvento(p.CobroEvento.EventoId));
                    continue;
                }
                if (p.CobroEventoId.HasValue)
                {
                    var c = await CobrosEvento.FindAsync(new object[] { p.CobroEventoId.Value }, ct);
                    if (c != null) Agregar(await GetEvento(c.EventoId));
                    continue;
                }
                if (p.InscripcionId.HasValue && p.ParticipanteId.HasValue)
                {
                    var ins = await GetInscripcion(p.InscripcionId.Value, p.Inscripcion);
                    if (ins == null) continue;
                    var ev = await EventoDePrueba(ins.IdEventoPrueba, ins.EventoPrueba);
                    if (ev == null) continue;
                    Agregar(ev);
                    cobrosPorPago.Add((p, ev.IdEvento, p.ParticipanteId.Value));
                }
            }

            foreach (var p in pagosEliminados)
            {
                var c = await CobrosEvento.FindAsync(new object[] { p.CobroEventoId!.Value }, ct);
                if (c == null) continue;
                Agregar(await GetEvento(c.EventoId));

                var eliminados = pagosEliminados.Select(x => x.Id).ToList();
                var restantes = await Pagos.AsNoTracking()
                    .Where(x => x.CobroEventoId == c.Id && !eliminados.Contains(x.Id))
                    .ToListAsync(ct);
                if (restantes.Count == 0)
                {
                    c.Pagado = false;
                    c.MontoPagado = null;
                    c.FechaPago = null;
                }
                else
                {
                    c.MontoPagado = restantes.Sum(x => x.Monto);
                }
                cobrosCambiados.Add(c);
            }

            foreach (var evento in afectados)
            {
                var eventoId = evento.IdEvento;

                // Pruebas del evento, considerando cambios pendientes.
                var pruebas = new List<EventoPrueba>();
                if (eventoId > 0)
                    pruebas.AddRange(await EventoPruebas.AsNoTracking()
                        .Where(p => p.IdEvento == eventoId).ToListAsync(ct));

                var trackedPruebas = ChangeTracker.Entries<EventoPrueba>().ToList();
                var pruebasIds = new HashSet<int>();
                var pruebasNuevas = new HashSet<EventoPrueba>(ReferenceEqualityComparer.Instance);

                foreach (var p in pruebas)
                {
                    var t = trackedPruebas.FirstOrDefault(e => e.Entity.IdEventoPrueba == p.IdEventoPrueba);
                    if (t == null) pruebasIds.Add(p.IdEventoPrueba);
                    else if (t.State != EntityState.Deleted && t.Entity.IdEvento == eventoId)
                        pruebasIds.Add(p.IdEventoPrueba);
                }
                foreach (var t in trackedPruebas)
                {
                    if (t.State == EntityState.Deleted) continue;
                    var pertenece = t.Entity.IdEvento > 0
                        ? t.Entity.IdEvento == eventoId
                        : ReferenceEquals(t.Entity.Evento, evento);
                    if (!pertenece) continue;
                    if (t.State == EntityState.Added) pruebasNuevas.Add(t.Entity);
                    else pruebasIds.Add(t.Entity.IdEventoPrueba);
                }

                var idsPruebas = pruebasIds.ToList();
                var dbIns = idsPruebas.Count == 0
                    ? new List<Inscripcion>()
                    : await Inscripciones.AsNoTracking()
                        .Where(i => idsPruebas.Contains(i.IdEventoPrueba))
                        .ToListAsync(ct);

                var trackedIns = ChangeTracker.Entries<Inscripcion>().ToList();
                var trackedInsById = trackedIns
                    .Where(e => e.State != EntityState.Added)
                    .GroupBy(e => e.Entity.IdInscripcion)
                    .ToDictionary(g => g.Key, g => g.First());

                var candidatas = new List<Inscripcion>();
                foreach (var i in dbIns)
                {
                    if (trackedInsById.TryGetValue(i.IdInscripcion, out var t))
                        candidatas.Add(t.Entity);
                    else
                        candidatas.Add(i);
                }
                var idsCandidatas = candidatas.Where(i => i.IdInscripcion > 0).Select(i => i.IdInscripcion).ToHashSet();
                foreach (var t in trackedIns)
                {
                    if (t.State == EntityState.Added)
                        candidatas.Add(t.Entity);
                    else if (!idsCandidatas.Contains(t.Entity.IdInscripcion) &&
                             pruebasIds.Contains(t.Entity.IdEventoPrueba))
                        candidatas.Add(t.Entity);
                }

                var activas = new List<Inscripcion>();
                foreach (var i in candidatas)
                {
                    var state = Entry(i).State;
                    if (state == EntityState.Deleted) continue;
                    var pertenece = i.IdEventoPrueba > 0
                        ? pruebasIds.Contains(i.IdEventoPrueba)
                        : i.EventoPrueba != null && pruebasNuevas.Contains(i.EventoPrueba);
                    if (!pertenece) continue;
                    if (i.Estado == EstadoInscripcionEnum.Retirado) continue;
                    activas.Add(i);
                }

                var idsActivas = activas.Where(i => i.IdInscripcion > 0).Select(i => i.IdInscripcion).ToList();
                var dbCrew = idsActivas.Count == 0
                    ? new List<InscripcionTripulante>()
                    : await InscripcionTripulantes.AsNoTracking()
                        .Where(t => idsActivas.Contains(t.InscripcionId))
                        .ToListAsync(ct);

                var trackedCrew = ChangeTracker.Entries<InscripcionTripulante>().ToList();
                var trackedCrewById = trackedCrew
                    .Where(e => e.State != EntityState.Added)
                    .GroupBy(e => e.Entity.Id)
                    .ToDictionary(g => g.Key, g => g.First());

                var crews = new List<InscripcionTripulante>();
                foreach (var t in dbCrew)
                    crews.Add(trackedCrewById.TryGetValue(t.Id, out var tr) ? tr.Entity : t);
                var crewIds = dbCrew.Select(t => t.Id).ToHashSet();
                foreach (var t in trackedCrew)
                {
                    if (t.State == EntityState.Added || !crewIds.Contains(t.Entity.Id))
                        crews.Add(t.Entity);
                }

                // Cada atleta, titular o tripulante, genera un solo cobro por evento.
                var participantes = new Dictionary<int, List<Inscripcion>>();
                var nuevosParticipantes = new List<(Participante Participante, Inscripcion Ins)>();

                void Sumar(int? pid, Participante? participante, Inscripcion i)
                {
                    if (pid.HasValue && pid.Value > 0)
                    {
                        if (!participantes.TryGetValue(pid.Value, out var list))
                            participantes[pid.Value] = list = new List<Inscripcion>();
                        if (!list.Contains(i)) list.Add(i);
                    }
                    else if (participante != null && Entry(participante).State == EntityState.Added)
                    {
                        nuevosParticipantes.Add((participante, i));
                    }
                }

                foreach (var i in activas)
                {
                    Sumar(i.IdParticipante, i.Participante, i);
                    foreach (var t in crews)
                    {
                        if (Entry(t).State == EntityState.Deleted) continue;
                        var corresponde = t.InscripcionId > 0
                            ? t.InscripcionId == i.IdInscripcion
                            : ReferenceEquals(t.Inscripcion, i);
                        if (corresponde) Sumar(t.ParticipanteId, t.Participante, i);
                    }
                }

                var participantesEliminados = ChangeTracker.Entries<Participante>()
                    .Where(e => e.State == EntityState.Deleted)
                    .Select(e => e.Entity.ParticipanteId).ToHashSet();
                foreach (var pid in participantesEliminados) participantes.Remove(pid);

                var cobros = eventoId > 0
                    ? await CobrosEvento.Where(c => c.EventoId == eventoId).ToListAsync(ct)
                    : new List<CobroEvento>();
                foreach (var c in ChangeTracker.Entries<CobroEvento>()
                             .Where(e => e.State == EntityState.Added)
                             .Select(e => e.Entity).ToList())
                {
                    if ((eventoId > 0 && c.EventoId == eventoId) || ReferenceEquals(c.Evento, evento))
                    {
                        if (!cobros.Contains(c)) cobros.Add(c);
                    }
                }

                var precioCambio = eventosPrecio.Any(e => ReferenceEquals(e.Entity, evento));
                var porParticipante = cobros.Where(c => c.ParticipanteId > 0)
                    .GroupBy(c => c.ParticipanteId)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var (pid, lista) in participantes)
                {
                    if (!porParticipante.TryGetValue(pid, out var cobro))
                    {
                        cobro = new CobroEvento
                        {
                            Evento = evento,
                            ParticipanteId = pid,
                            Monto = evento.PrecioBase,
                            FechaGeneracion = DateTime.UtcNow,
                            Activo = true
                        };
                        CobrosEvento.Add(cobro);
                        cobros.Add(cobro);
                        porParticipante[pid] = cobro;

                        // Compatibilidad con inscripciones creadas explícitamente como pagadas.
                        var nuevaPagada = lista.FirstOrDefault(i =>
                            i.IdParticipante == pid && Entry(i).State == EntityState.Added && i.Pagado);
                        if (nuevaPagada != null)
                        {
                            cobro.Pagado = true;
                            cobro.MontoPagado = cobro.Monto;
                            cobro.FechaPago = DateTime.UtcNow;
                        }
                    }
                    else if (!cobro.Activo)
                    {
                        cobro.Activo = true;
                        if (!cobro.Pagado)
                        {
                            cobro.Monto = evento.PrecioBase;
                            cobro.FechaGeneracion = DateTime.UtcNow;
                        }
                    }

                    if (precioCambio && !cobro.Pagado)
                        cobro.Monto = evento.PrecioBase;

                    // Cambios realizados desde los controles anteriores de SportTrack.
                    if (!cobrosCambiados.Contains(cobro))
                    {
                        var legacy = lista.FirstOrDefault(i =>
                        {
                            var en = Entry(i);
                            return i.IdParticipante == pid &&
                                   en.State == EntityState.Modified &&
                                   Cambio(en, nameof(Inscripcion.Pagado)) &&
                                   !Cambio(en, nameof(Inscripcion.IdParticipante)) &&
                                   !Cambio(en, nameof(Inscripcion.IdEventoPrueba));
                        });
                        if (legacy != null && legacy.Pagado != cobro.Pagado)
                        {
                            cobro.Pagado = legacy.Pagado;
                            cobro.MontoPagado = legacy.Pagado ? cobro.Monto : null;
                            cobro.FechaPago = legacy.Pagado ? DateTime.UtcNow : null;
                        }
                    }

                    foreach (var item in cobrosPorPago.Where(x => x.EventoId == eventoId && x.ParticipanteId == pid))
                    {
                        item.Pago.CobroEvento = cobro;
                        cobro.Pagado = true;
                        cobro.MontoPagado = item.Pago.Monto;
                        cobro.FechaPago = item.Pago.FechaPago;
                    }
                }

                foreach (var (participante, ins) in nuevosParticipantes)
                {
                    if (cobros.Any(c => ReferenceEquals(c.Participante, participante))) continue;
                    var cobro = new CobroEvento
                    {
                        Evento = evento,
                        Participante = participante,
                        Monto = evento.PrecioBase,
                        FechaGeneracion = DateTime.UtcNow,
                        Activo = true
                    };
                    CobrosEvento.Add(cobro);
                    cobros.Add(cobro);
                }

                foreach (var c in cobros)
                {
                    if (c.ParticipanteId > 0 && !participantes.ContainsKey(c.ParticipanteId))
                        c.Activo = false;
                }

                // Mantener sincronizado el estado anterior de cada inscripción.
                foreach (var i in activas)
                {
                    if (!i.IdParticipante.HasValue ||
                        !porParticipante.TryGetValue(i.IdParticipante.Value, out var c))
                        continue;
                    if (i.Pagado == c.Pagado) continue;

                    if (Entry(i).State == EntityState.Detached)
                    {
                        var tracked = await Inscripciones.FindAsync(new object[] { i.IdInscripcion }, ct);
                        if (tracked != null) tracked.Pagado = c.Pagado;
                    }
                    else
                    {
                        i.Pagado = c.Pagado;
                    }
                }
            }
        }
    }
}
