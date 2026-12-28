using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SportTrack_Sigdef.Entidades;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;

namespace SportTrack_Sigdef.AccesoDatos
{
    public partial class SportTrackDbContext
    {
        private async Task AplicarVigenciasAsync(CancellationToken ct)
        {
            ChangeTracker.DetectChanges();
            var entries = ChangeTracker.Entries().ToList();

            var pagos = entries
                .Where(e => e.State == EntityState.Added && e.Entity is Pago)
                .Select(e => (Pago)e.Entity)
                .Where(p => p.TipoPago == "ClubAfiliacion" || p.TipoPago == "AtletaAfiliacion")
                .ToList();

            var clubes = entries.Where(e => e.Entity is Club && (e.State == EntityState.Added || e.State == EntityState.Modified)).ToList();
            var atletas = entries.Where(e => e.Entity is AtletaFederacion && (e.State == EntityState.Added || e.State == EntityState.Modified)).ToList();

            var federaciones = new Dictionary<int, Federacion?>();
            async Task<Federacion?> GetFederacion(int? id)
            {
                if (!id.HasValue) return null;
                if (!federaciones.TryGetValue(id.Value, out var f))
                {
                    f = await Federaciones.FindAsync(new object[] { id.Value }, ct);
                    federaciones[id.Value] = f;
                }
                return f;
            }

            var ahora = DateTime.UtcNow;

            var clubesAfectados = new Dictionary<Club, DateTime?>();
            foreach (var e in clubes)
            {
                var c = (Club)e.Entity;
                if (e.State == EntityState.Added)
                {
                    if (c.PagoAfiliacionAlDia) clubesAfectados[c] = ahora;
                    continue;
                }

                var anterior = (bool)e.Property(nameof(Club.PagoAfiliacionAlDia)).OriginalValue!;
                if (!anterior && c.PagoAfiliacionAlDia)
                    clubesAfectados[c] = ahora;
                else if (anterior && !c.PagoAfiliacionAlDia)
                {
                    c.FechaInicioAfiliacion = null;
                    c.FechaVencimientoAfiliacion = null;
                }
            }

            foreach (var p in pagos.Where(p => p.TipoPago == "ClubAfiliacion" && p.ClubId.HasValue))
            {
                var c = await Clubes.FindAsync(new object[] { p.ClubId!.Value }, ct);
                if (c != null) clubesAfectados[c] = p.FechaPago;
            }

            foreach (var (c, fecha) in clubesAfectados)
            {
                var f = await GetFederacion(c.IdFederacion);
                if (f == null && c.Federacion != null) f = c.Federacion;
                var inicio = fecha ?? ahora;
                var anterior = Entry(c).State == EntityState.Added ? null : c.FechaVencimientoAfiliacion;
                c.FechaInicioAfiliacion = inicio;
                c.FechaVencimientoAfiliacion = VigenciaHelper.Calcular(f, true, inicio, anterior);
            }

            var atletasAfectados = new Dictionary<AtletaFederacion, DateTime?>();
            foreach (var e in atletas)
            {
                var a = (AtletaFederacion)e.Entity;
                if (e.State == EntityState.Added)
                {
                    if (a.EstadoPago == EstadoPago.Pagado) atletasAfectados[a] = ahora;
                    continue;
                }

                var anterior = (EstadoPago)e.Property(nameof(AtletaFederacion.EstadoPago)).OriginalValue!;
                if (anterior != EstadoPago.Pagado && a.EstadoPago == EstadoPago.Pagado)
                    atletasAfectados[a] = ahora;
                else if (anterior == EstadoPago.Pagado && a.EstadoPago != EstadoPago.Pagado)
                {
                    a.FechaInicioAfiliacion = null;
                    a.FechaVencimientoAfiliacion = null;
                }
            }

            foreach (var p in pagos.Where(p => p.TipoPago == "AtletaAfiliacion" && p.ParticipanteId.HasValue))
            {
                var a = await AtletasFederados.FindAsync(new object[] { p.ParticipanteId!.Value }, ct);
                if (a != null) atletasAfectados[a] = p.FechaPago;
            }

            foreach (var (a, fecha) in atletasAfectados)
            {
                var fedId = a.IdFederacion;
                if (!fedId.HasValue && a.IdClub.HasValue)
                {
                    var club = await Clubes.FindAsync(new object[] { a.IdClub.Value }, ct);
                    fedId = club?.IdFederacion;
                }
                var f = await GetFederacion(fedId);
                var inicio = fecha ?? ahora;
                var anterior = Entry(a).State == EntityState.Added ? null : a.FechaVencimientoAfiliacion;
                a.FechaInicioAfiliacion = inicio;
                a.FechaVencimientoAfiliacion = VigenciaHelper.Calcular(f, false, inicio, anterior);
            }

            await SincronizarAptosAsync(entries, atletas, ct);
        }

        private async Task SincronizarAptosAsync(List<EntityEntry> entries, List<EntityEntry> atletas, CancellationToken ct)
        {
            var tipo = (int)TipoDocumentoFederacion.AptoMedico;
            var cambiosDocs = entries
                .Where(e => e.Entity is DocumentacionFederacionPersona d && d.TipoDocumento == tipo && d.PersonaId.HasValue
                    && (e.State == EntityState.Added || e.State == EntityState.Deleted))
                .Select(e => ((DocumentacionFederacionPersona)e.Entity).PersonaId!.Value)
                .ToHashSet();

            var personas = new HashSet<int>(cambiosDocs);
            foreach (var e in atletas)
            {
                var a = (AtletaFederacion)e.Entity;
                if (e.State == EntityState.Added)
                {
                    personas.Add(a.ParticipanteId);
                }
                else if (e.State == EntityState.Modified &&
                    (Cambio(e, nameof(AtletaFederacion.FechaVencimientoApto)) ||
                     Cambio(e, nameof(AtletaFederacion.FechaAptoMedico)) ||
                     Cambio(e, nameof(AtletaFederacion.PresentoAptoMedico))))
                {
                    personas.Add(a.ParticipanteId);
                }
            }

            if (personas.Count == 0) return;

            var ids = personas.ToList();
            var docs = await DocumentacionPersonas.AsNoTracking()
                .Where(d => d.PersonaId.HasValue && ids.Contains(d.PersonaId.Value) && d.TipoDocumento == tipo)
                .Select(d => new DocumentacionFederacionPersona
                {
                    Id = d.Id,
                    PersonaId = d.PersonaId,
                    TipoDocumento = d.TipoDocumento,
                    FechaCarga = d.FechaCarga,
                    FechaVencimiento = d.FechaVencimiento
                })
                .ToListAsync(ct);

            foreach (var id in ids)
            {
                var atleta = ChangeTracker.Entries<AtletaFederacion>()
                    .Where(e => e.Entity.ParticipanteId == id)
                    .Select(e => e.Entity)
                    .FirstOrDefault();
                if (atleta == null)
                    atleta = await AtletasFederados.FindAsync(new object[] { id }, ct);
                if (atleta == null || Entry(atleta).State == EntityState.Deleted) continue;

                var tracked = ChangeTracker.Entries<DocumentacionFederacionPersona>()
                    .Where(e => e.Entity.PersonaId == id && e.Entity.TipoDocumento == tipo)
                    .ToList();
                var eliminados = tracked.Where(e => e.State == EntityState.Deleted).Select(e => e.Entity.Id).ToHashSet();
                var actuales = docs.Where(d => d.PersonaId == id && !eliminados.Contains(d.Id)).ToList();

                var nuevos = tracked.Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
                actuales.AddRange(nuevos);

                var ultimo = nuevos.Count > 0
                    ? nuevos.OrderByDescending(d => d.FechaCarga).First()
                    : VigenciaHelper.UltimoApto(actuales);

                if (ultimo != null)
                {
                    atleta.PresentoAptoMedico = true;
                    atleta.FechaAptoMedico = ultimo.FechaCarga;
                    atleta.FechaVencimientoApto = VigenciaHelper.FinApto(ultimo.FechaCarga);
                }
                else if (cambiosDocs.Contains(id))
                {
                    atleta.PresentoAptoMedico = false;
                    atleta.FechaAptoMedico = null;
                    atleta.FechaVencimientoApto = null;
                }
            }
        }

        private static bool Cambio(EntityEntry e, string propiedad)
        {
            var p = e.Property(propiedad);
            return !Equals(p.OriginalValue, p.CurrentValue);
        }

        /// <summary>Marca como vencidas las afiliaciones cuyo último día de vigencia ya pasó.</summary>
        public async Task<int> ExpirarAfiliacionesAsync(CancellationToken ct = default)
        {
            var hoy = VigenciaHelper.Hoy;

            if (!Database.IsRelational())
            {
                var clubesMem = await Clubes.Where(c => c.PagoAfiliacionAlDia && c.FechaVencimientoAfiliacion != null && c.FechaVencimientoAfiliacion < hoy).ToListAsync(ct);
                var atletasMem = await AtletasFederados.Include(a => a.Participante)
                    .Where(a => a.EstadoPago == EstadoPago.Pagado && a.FechaVencimientoAfiliacion != null && a.FechaVencimientoAfiliacion < hoy).ToListAsync(ct);
                foreach (var c in clubesMem)
                {
                    c.PagoAfiliacionAlDia = false;
                    c.EstadoMatricula = EstadoPago.Vencido;
                }
                foreach (var a in atletasMem)
                {
                    a.EstadoPago = EstadoPago.Vencido;
                    if (a.Participante != null) a.Participante.PagoAfiliacionAlDia = false;
                }
                if (clubesMem.Count + atletasMem.Count > 0)
                    await base.SaveChangesAsync(ct);
                return clubesMem.Count + atletasMem.Count;
            }

            var total = 0;
            var strategy = Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await Database.BeginTransactionAsync(ct);

                var clubes = await Clubes
                    .Where(c => c.PagoAfiliacionAlDia && c.FechaVencimientoAfiliacion != null && c.FechaVencimientoAfiliacion < hoy)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(c => c.PagoAfiliacionAlDia, false)
                        .SetProperty(c => c.EstadoMatricula, EstadoPago.Vencido), ct);

                var atletas = await Database.ExecuteSqlInterpolatedAsync($@"
                    WITH vencidos AS (
                        UPDATE federacion.""AtletasFederados""
                        SET ""EstadoPago"" = {(int)EstadoPago.Vencido}
                        WHERE ""EstadoPago"" = {(int)EstadoPago.Pagado}
                          AND ""FechaVencimientoAfiliacion"" IS NOT NULL
                          AND ""FechaVencimientoAfiliacion"" < {hoy}
                        RETURNING ""ParticipanteId""
                    )
                    UPDATE regatas.""Participantes"" p
                    SET ""PagoAfiliacionAlDia"" = FALSE
                    FROM vencidos v
                    WHERE p.""ParticipanteId"" = v.""ParticipanteId""", ct);

                await tx.CommitAsync(ct);
                total = clubes + atletas;
            });
            return total;
        }
    }
}
