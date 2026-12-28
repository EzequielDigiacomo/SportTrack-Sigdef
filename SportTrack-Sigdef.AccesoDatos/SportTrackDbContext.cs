using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;
using System.Collections.Generic;
using System.Reflection.Emit;

namespace SportTrack_Sigdef.AccesoDatos
{
    public partial class SportTrackDbContext : DbContext
    {
        // Hash de la contraseña inicial pública del admin; debe cambiarse en cada despliegue.
        public const string SeedAdminPasswordHash = "$2a$12$6ET.51wRwWnd/mscg3c8l.DcgbMBbQmVSqJ/pHpUcpNAPe4mzxoOS";

        public SportTrackDbContext(DbContextOptions<SportTrackDbContext> options) : base(options)
        {
        }

        // Tablas Maestras
        public DbSet<Sexo> Sexos { get; set; }
        public DbSet<Bote> Botes { get; set; }
        public DbSet<Categoria> Categorias { get; set; }
        public DbSet<Distancia> Distancias { get; set; }
        public DbSet<Club> Clubes { get; set; }
        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<PlanSaaS> PlanesSaaS { get; set; }

        // Tablas de Federaciones (SIGDEF)
        public DbSet<Federacion> Federaciones { get; set; }
        public DbSet<DelegadoFederacionClub> DelegadosClub { get; set; }
        public DbSet<EntrenadorFederacion> Entrenadores { get; set; }
        public DbSet<TutorFederacion> Tutores { get; set; }
        public DbSet<AtletaFederacion> AtletasFederados { get; set; }
        public DbSet<FichajeRevisionHistorial> FichajeRevisionHistorial { get; set; }
        public DbSet<AtletaFederacionTutor> AtletasTutores { get; set; }
        public DbSet<RolFederacion> Roles { get; set; }
        public DbSet<DocumentacionFederacionPersona> DocumentacionPersonas { get; set; }
        public DbSet<PagoFederacionTransaccion> PagosTransacciones { get; set; }
        public DbSet<PeriodoTraspaso> PeriodosTraspaso { get; set; }
        public DbSet<SolicitudTraspaso> SolicitudesTraspaso { get; set; }

        // Tablas Principales
        public DbSet<Evento> Eventos { get; set; }
        public DbSet<Prueba> Pruebas { get; set; }
        public DbSet<EventoPrueba> EventoPruebas { get; set; }
        public DbSet<Participante> Participantes { get; set; }
        public DbSet<Inscripcion> Inscripciones { get; set; }
        public DbSet<InscripcionTripulante> InscripcionTripulantes { get; set; }
        public DbSet<TokenAccesoCambios> TokensAccesoCambios { get; set; }
        public DbSet<Etapa> Etapas { get; set; }
        public DbSet<Fase> Fases { get; set; }
        public DbSet<ReglaProgresion> ReglasProgresion { get; set; }
        public DbSet<Resultado> Resultados { get; set; }
        public DbSet<Penalizacion> Penalizaciones { get; set; }
        public DbSet<Auditoria> Auditoria { get; set; }
        public DbSet<TimingSubmissionOutbox> TimingSubmissionOutbox { get; set; }
        public DbSet<AudiencePeakSnapshot> AudiencePeakSnapshots { get; set; }
        public DbSet<AudienceMonitorSettings> AudienceMonitorSettings { get; set; }
        public DbSet<Pago> Pagos { get; set; }
        public DbSet<CobroEvento> CobrosEvento { get; set; }
        public DbSet<AvisoPago> AvisosPago { get; set; }

        // Mensajería privada
        public DbSet<Hilo> Hilos { get; set; }
        public DbSet<Mensaje> Mensajes { get; set; }
        public DbSet<CampanaEnvio> CampanasEnvio { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configuración para PostgreSQL: Asegurar que todos los DateTime sean tratados como UTC
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?))
                    {
                        property.SetValueConverter(new ValueConverter<DateTime, DateTime>(
                            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
                            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc)
                        ));
                    }
                }
            }

            // ============================================
            // CONFIGURACIÓN DE TABLAS MAESTRAS
            // ============================================

            modelBuilder.Entity<Federacion>(entity => { 
                entity.ToTable("Federaciones", "federacion"); 
                entity.HasKey(e => e.IdFederacion);
                entity.Property(e => e.NombreBeca1).HasMaxLength(60).HasDefaultValue("ENARD");
                entity.Property(e => e.NombreBeca2).HasMaxLength(60).HasDefaultValue("SDN");
                entity.Property(e => e.TarifaAtleta).HasColumnType("numeric(18,2)").HasDefaultValue(0m);
                entity.Property(e => e.TarifaClub).HasColumnType("numeric(18,2)").HasDefaultValue(0m);
                entity.Property(e => e.VigenciaClubCantidad).HasDefaultValue(12);
                entity.Property(e => e.VigenciaClubUnidad).HasMaxLength(10).HasDefaultValue("meses");
                entity.Property(e => e.VigenciaClubDia).HasDefaultValue(31);
                entity.Property(e => e.VigenciaClubMes).HasDefaultValue(12);
                entity.Property(e => e.VigenciaAtletaCantidad).HasDefaultValue(12);
                entity.Property(e => e.VigenciaAtletaUnidad).HasMaxLength(10).HasDefaultValue("meses");
                entity.Property(e => e.VigenciaAtletaDia).HasDefaultValue(31);
                entity.Property(e => e.VigenciaAtletaMes).HasDefaultValue(12);
                
                entity.HasOne(e => e.PlanSaaS)
                    .WithMany(p => p.Federaciones)
                    .HasForeignKey(e => e.PlanSaaSId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<AvisoPago>(entity =>
            {
                entity.ToTable("AvisosPago", "federacion");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.MontoInformado).HasColumnType("numeric(18,2)");
                entity.Property(e => e.AtletasIdsJson).HasDefaultValue("[]");

                entity.HasOne(e => e.Federacion)
                    .WithMany()
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Club)
                    .WithMany()
                    .HasForeignKey(e => e.IdClub)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.IdFederacion, e.Estado, e.FechaEnvio });
                entity.HasIndex(e => new { e.IdClub, e.FechaEnvio });
            });
            modelBuilder.Entity<DelegadoFederacionClub>(entity => {
                entity.ToTable("DelegadosClub", "federacion");
                entity.HasOne(e => e.Federacion)
                    .WithMany(f => f.DelegadosClub)
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.SetNull);
            });
            modelBuilder.Entity<EntrenadorFederacion>(entity => {
                entity.ToTable("Entrenadores", "federacion");
                entity.HasOne(e => e.Federacion)
                    .WithMany(f => f.Entrenadores)
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.SetNull);
            });
            modelBuilder.Entity<TutorFederacion>(entity => { entity.ToTable("Tutores", "federacion"); });
            modelBuilder.Entity<AtletaFederacion>(entity => {
                entity.ToTable("AtletasFederados", "federacion");
                entity.HasOne(e => e.Federacion)
                    .WithMany(f => f.AtletasFederados)
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.SetNull);
            });
            modelBuilder.Entity<AtletaFederacionTutor>(entity => { 
                entity.ToTable("AtletasTutores", "federacion"); 
                entity.HasKey(at => new { at.IdAtleta, at.IdTutor });
            });
            modelBuilder.Entity<RolFederacion>(entity => { entity.ToTable("Roles", "federacion"); });
            modelBuilder.Entity<DocumentacionFederacionPersona>(entity => { entity.ToTable("DocumentacionPersonas", "federacion"); });
            modelBuilder.Entity<FichajeRevisionHistorial>(entity =>
            {
                entity.ToTable("FichajeRevisionHistorial", "federacion");
                entity.HasKey(e => e.Id);
                entity.HasOne(e => e.Atleta)
                    .WithMany(a => a.HistorialFichaje)
                    .HasForeignKey(e => e.ParticipanteId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => e.ParticipanteId);
            });
            modelBuilder.Entity<PagoFederacionTransaccion>(entity => { entity.ToTable("PagosTransacciones", "federacion"); });

            modelBuilder.Entity<PeriodoTraspaso>(entity =>
            {
                entity.ToTable("PeriodosTraspaso", "federacion");
                entity.HasKey(e => e.IdPeriodoTraspaso);
                entity.Property(e => e.Observaciones).HasMaxLength(500);
                entity.HasOne(e => e.Federacion)
                    .WithMany()
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => new { e.IdFederacion, e.Activo, e.FechaInicio, e.FechaFin })
                    .HasDatabaseName("IX_PeriodosTraspaso_Federacion_Activo_Fechas");
            });

            modelBuilder.Entity<SolicitudTraspaso>(entity =>
            {
                entity.ToTable("SolicitudesTraspaso", "federacion");
                entity.HasKey(e => e.IdSolicitudTraspaso);
                entity.Property(e => e.Estado)
                    .HasConversion(new EstadoSolicitudTraspasoEnumConverter())
                    .HasMaxLength(30);
                entity.Property(e => e.MotivoSolicitud).HasMaxLength(500);
                entity.Property(e => e.MotivoRechazo).HasMaxLength(500);
                entity.HasOne(e => e.Federacion)
                    .WithMany()
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Participante)
                    .WithMany()
                    .HasForeignKey(e => e.ParticipanteId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.ClubOrigen)
                    .WithMany()
                    .HasForeignKey(e => e.IdClubOrigen)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.ClubDestino)
                    .WithMany()
                    .HasForeignKey(e => e.IdClubDestino)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.ParticipanteId, e.Estado })
                    .HasDatabaseName("IX_SolicitudesTraspaso_Participante_Estado");
                entity.HasIndex(e => e.IdFederacion)
                    .HasDatabaseName("IX_SolicitudesTraspaso_Federacion");
            });


            // Tabla: Sexo
            modelBuilder.Entity<Sexo>(entity =>
            {
                entity.ToTable("Sexos", "catalogos");

                entity.HasKey(e => e.Id);

                // property removed

                entity.Property(e => e.Nombre)
                    .IsRequired()
                    .HasMaxLength(20);

                entity.HasIndex(e => e.Nombre)
                    .IsUnique()
                    .HasDatabaseName("IX_Sexos_Nombre");
            });

            // Tabla: Bote
            modelBuilder.Entity<Bote>(entity =>
            {
                entity.ToTable("Botes", "catalogos");

                entity.HasKey(e => e.Id);

                // property removed

                entity.Property(e => e.Tipo)
                    .IsRequired()
                    .HasMaxLength(50);

                entity.HasIndex(e => e.Tipo)
                    .IsUnique()
                    .HasDatabaseName("IX_Botes_Tipo");
            });

            // Tabla: Categoria
            modelBuilder.Entity<Categoria>(entity =>
            {
                entity.ToTable("Categorias", "catalogos");

                entity.HasKey(e => e.Id);

                // property removed

                entity.Property(e => e.Nombre)
                    .IsRequired()
                    .HasMaxLength(20);

                entity.Property(e => e.EdadMin)
                    .IsRequired(false);

                entity.Property(e => e.EdadMax)
                    .IsRequired(false);

                entity.HasIndex(e => e.Nombre)
                    .IsUnique()
                    .HasDatabaseName("IX_Categorias_Nombre");
            });

            // Tabla: Distancia
            modelBuilder.Entity<Distancia>(entity =>
            {
                entity.ToTable("Distancias", "catalogos");

                entity.HasKey(e => e.Id);

                // property removed

                // Configurar el enum como int en la BD
                entity.Property(e => e.DistanciaRegata)
                    .IsRequired()
                    .HasConversion<int>();

                // Campo calculado (no se persiste)
                entity.Ignore(e => e.Metros);
                entity.Ignore(e => e.Descripcion);

                // Índice único para la distancia
                entity.HasIndex(e => e.DistanciaRegata)
                    .IsUnique()
                    .HasDatabaseName("IX_Distancias_DistanciaRegata");
            });

            // Tabla: Club
            modelBuilder.Entity<Club>(entity =>
            {
                entity.ToTable("Clubes", "catalogos");
                entity.HasKey(e => e.IdClub);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(100);
                entity.HasIndex(e => e.Nombre).IsUnique().HasDatabaseName("IX_Clubes_Nombre");

                entity.HasOne(e => e.PlanSaaS)
                    .WithMany(p => p.Clubes)
                    .HasForeignKey(e => e.PlanSaaSId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Federacion)
                    .WithMany(f => f.Clubes)
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.Restrict);

            });

            // Tabla: PlanSaaS
            modelBuilder.Entity<PlanSaaS>(entity =>
            {
                entity.ToTable("PlanesSaaS", "catalogos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Precio).HasPrecision(18, 2);
                entity.Property(e => e.DescuentoAnualPorcentaje).HasPrecision(5, 2);
                entity.Property(e => e.PrecioAnual).HasPrecision(18, 2);
                entity.HasIndex(e => e.Nombre).IsUnique().HasDatabaseName("IX_PlanesSaaS_Nombre");
            });

            // Tabla: Usuario
            modelBuilder.Entity<Usuario>(entity =>
            {
                entity.ToTable("Usuarios", "seguridad");
                entity.HasKey(e => e.IdUsuario);
                entity.Property(e => e.Username).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(100);
                entity.Property(e => e.RolFederacion).IsRequired().HasMaxLength(20);
                
                entity.HasOne(e => e.Club)
                    .WithMany(c => c.Usuarios)
                    .HasForeignKey(e => e.IdClub)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Federacion)
                    .WithMany(f => f.Usuarios)
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.Username).IsUnique();
                entity.HasIndex(e => e.Email).IsUnique();
            });

            // ============================================
            // CONFIGURACIÓN DE TABLAS PRINCIPALES
            // ============================================


            // Tabla: Evento
            modelBuilder.Entity<Evento>(entity =>
            {
                entity.ToTable("Eventos", "regatas");

                entity.HasKey(e => e.IdEvento);

                // property removed

                entity.Property(e => e.Nombre)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.Fecha)
                    .IsRequired();

                entity.Property(e => e.Ubicacion)
                    .HasMaxLength(200);

                entity.Property(e => e.Modalidad)
                    .IsRequired()
                    .HasMaxLength(20)
                    .HasDefaultValue("Velocidad");

                // Configurar el enum como string en la BD
                entity.Property(e => e.Estado)
                    .IsRequired()
                    .HasConversion(new EstadoEventoEnumConverter())
                    .HasMaxLength(20)
                    .HasDefaultValue(EstadoEventoEnum.Programada)
                    .HasSentinel(EstadoEventoEnum.Programada);

                entity.Property(e => e.FechaCreacion)
                    .IsRequired()
                    .HasDefaultValueSql("NOW()");

                entity.HasIndex(e => e.Nombre)
                    .HasDatabaseName("IX_Eventos_Nombre");

                entity.HasIndex(e => e.Fecha)
                    .HasDatabaseName("IX_Eventos_Fecha");

                entity.HasIndex(e => e.Estado)
                    .HasDatabaseName("IX_Eventos_Estado");

                // Relación con Club
                entity.HasOne(e => e.Club)
                    .WithMany()
                    .HasForeignKey(e => e.IdClub)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Federacion)
                    .WithMany(f => f.Eventos)
                    .HasForeignKey(e => e.IdFederacion)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.Property(e => e.CambiosDelegadosHabilitados)
                    .HasDefaultValue(true);

            });

            // Tabla: TokenAccesoCambios (links mágicos pre-delegados)
            modelBuilder.Entity<TokenAccesoCambios>(entity =>
            {
                entity.ToTable("TokensAccesoCambios", "regatas");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Token)
                    .IsRequired()
                    .HasMaxLength(64);

                entity.HasIndex(e => e.Token)
                    .IsUnique()
                    .HasDatabaseName("IX_TokensAccesoCambios_Token");

                entity.HasIndex(e => new { e.IdEvento, e.IdClub })
                    .HasDatabaseName("IX_TokensAccesoCambios_Evento_Club");

                entity.Property(e => e.FechaCreacion)
                    .HasDefaultValueSql("NOW()");

                entity.HasOne(e => e.Evento)
                    .WithMany()
                    .HasForeignKey(e => e.IdEvento)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Club)
                    .WithMany()
                    .HasForeignKey(e => e.IdClub)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Tabla: Prueba
            modelBuilder.Entity<Prueba>(entity =>
            {
                entity.ToTable("Pruebas", "regatas");

                entity.HasKey(e => e.IdPrueba);

                // property removed

                entity.Property(e => e.Nombre)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.Descripcion)
                    .HasMaxLength(500);

                // Foreign Keys
                entity.HasOne(e => e.Bote)
                    .WithMany(b => b.Pruebas)
                    .HasForeignKey(e => e.TipoBote)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Pruebas_Botes");

                entity.HasOne(e => e.Categoria)
                    .WithMany(c => c.Pruebas)
                    .HasForeignKey(e => e.CategoriaEdad)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Pruebas_Categorias");

                entity.HasOne(e => e.Distancia)
                    .WithMany(d => d.Pruebas)
                    .HasForeignKey(e => e.DistanciaId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Pruebas_Distancias");

                entity.HasOne(e => e.Sexo)
                    .WithMany(s => s.Pruebas)
                    .HasForeignKey(e => e.SexoCompetencia)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Pruebas_Sexos");

                // Índice único compuesto
                entity.HasIndex(e => new { e.TipoBote, e.CategoriaEdad, e.DistanciaId, e.SexoCompetencia })
                    .IsUnique()
                    .HasDatabaseName("IX_Pruebas_Unica");

                entity.HasIndex(e => e.Nombre)
                    .HasDatabaseName("IX_Pruebas_Nombre");
            });

            // Tabla: EventoPrueba
            modelBuilder.Entity<EventoPrueba>(entity =>
            {
                entity.ToTable("EventoPruebas", "regatas");

                entity.HasKey(e => e.IdEventoPrueba);

                // property removed

                entity.Property(e => e.FechaHora)
                    .IsRequired();

                entity.Property(e => e.MaxParticipantes)
                    .HasDefaultValue(0);

                entity.Property(e => e.Pista)
                    .HasMaxLength(50);

                // Configurar el enum como string en la BD
                entity.Property(e => e.Estado)
                    .IsRequired()
                    .HasConversion(new EstadoEventoEnumConverter())
                    .HasMaxLength(20)
                    .HasDefaultValue(EstadoEventoEnum.Programada)
                    .HasSentinel(EstadoEventoEnum.Programada);

                // Foreign Keys
                entity.HasOne(e => e.Evento)
                    .WithMany(ev => ev.EventoPruebas)
                    .HasForeignKey(e => e.IdEvento)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_EventoPruebas_Eventos");

                entity.HasOne(e => e.Prueba)
                    .WithMany(p => p.EventoPruebas)
                    .HasForeignKey(e => e.IdPrueba)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_EventoPruebas_Pruebas");

                // Índice único que permite varias series (Fases) de una misma prueba en un evento, siempre que tengan distinto horario
                entity.HasIndex(e => new { e.IdEvento, e.IdPrueba, e.FechaHora })
                    .IsUnique()
                    .HasDatabaseName("IX_EventoPruebas_EventoPrueba_Fecha");

                entity.HasIndex(e => e.FechaHora)
                    .HasDatabaseName("IX_EventoPruebas_FechaHora");

                entity.HasIndex(e => e.Estado)
                    .HasDatabaseName("IX_EventoPruebas_Estado");

                entity.HasIndex(e => e.GrupoLargadaId)
                    .HasDatabaseName("IX_EventoPruebas_GrupoLargadaId");
            });

            // Tabla: Participante
            modelBuilder.Entity<Participante>(entity =>
            {
                entity.ToTable("Participantes", "regatas");

                entity.HasKey(e => e.ParticipanteId);

                // property removed

                entity.Property(e => e.Nombre)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.Apellido)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.FechaNacimiento)
                    .IsRequired()
                    .HasColumnType("date");

                entity.Property(e => e.Pais)
                    .HasMaxLength(50);



                entity.Property(e => e.Email)
                    .HasMaxLength(100);

                entity.Property(e => e.Telefono)
                    .HasMaxLength(20);

                entity.Property(e => e.Direccion)
                    .HasMaxLength(200);

                // Campos calculados (no se persisten)
                entity.Ignore(e => e.Edad);

                // Foreign Keys
                entity.HasOne(e => e.Sexo)
                    .WithMany(s => s.Participantes)
                    .HasForeignKey(e => e.SexoId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Participantes_Sexos");

                entity.HasOne(e => e.Categoria)
                    .WithMany(c => c.Participantes)
                    .HasForeignKey(e => e.CategoriaId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Participantes_Categorias");

                // Índices
                entity.HasIndex(e => new { e.Nombre, e.Apellido })
                    .HasDatabaseName("IX_Participantes_NombreApellido");

                // CORRECCIÓN AQUÍ: Cambiado de [Email] a "Email"
                entity.HasIndex(e => e.Email)
                    .IsUnique()
                    .HasDatabaseName("IX_Participantes_Email")
                    .HasFilter("\"Email\" IS NOT NULL"); // CORREGIDO

                entity.HasOne(e => e.Club)
                    .WithMany(c => c.Participantes)
                    .HasForeignKey(e => e.IdClub)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Participantes_Clubes");

                entity.HasIndex(e => e.IdClub)
                    .HasDatabaseName("IX_Participantes_ClubId");

                entity.HasIndex(e => e.Pais)
                    .HasDatabaseName("IX_Participantes_Pais");

                entity.HasIndex(e => e.SexoId)
                    .HasDatabaseName("IX_Participantes_SexoId");

                entity.HasIndex(e => e.Documento)
                    .IsUnique()
                    .HasDatabaseName("IX_Participantes_Documento")
                    .HasFilter("\"Documento\" IS NOT NULL AND \"Documento\" <> ''");
            });

            // Tabla: Inscripcion
            modelBuilder.Entity<Inscripcion>(entity =>
            {
                entity.ToTable("Inscripciones", "regatas");
                entity.HasKey(e => e.IdInscripcion);
                entity.Property(e => e.IdInscripcion).ValueGeneratedOnAdd();
                entity.Property(e => e.FechaInscripcion).IsRequired().HasDefaultValueSql("NOW()");
                entity.Property(e => e.NumeroCompetidor).IsRequired().HasMaxLength(20);
                entity.Property(e => e.EsCabezaDeSerie).IsRequired().HasDefaultValue(false);

                // Configurar el enum como string en la BD
                entity.Property(e => e.Estado)
                    .IsRequired()
                    .HasConversion(new EstadoInscripcionEnumConverter())
                    .HasMaxLength(20)
                    .HasDefaultValue(EstadoInscripcionEnum.Inscrito)
                    .HasSentinel(EstadoInscripcionEnum.Inscrito);

                // Foreign Keys
                entity.HasOne(e => e.EventoPrueba)
                    .WithMany(ep => ep.Inscripciones)
                    .HasForeignKey(e => e.IdEventoPrueba)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Inscripciones_EventoPruebas");

                entity.HasOne(e => e.Participante)
                    .WithMany(p => p.Inscripciones)
                    .HasForeignKey(e => e.IdParticipante)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired(false)
                    .HasConstraintName("FK_Inscripciones_Participantes");

                // Quitamos el IsUnique porque un numero de dorsal puede repetirse a lo largo de las distintas series/eventos
                entity.HasIndex(e => e.NumeroCompetidor).HasDatabaseName("IX_Inscripciones_NumeroCompetidor");
                entity.HasIndex(e => e.Estado).HasDatabaseName("IX_Inscripciones_Estado");
                entity.HasIndex(e => e.FechaInscripcion).HasDatabaseName("IX_Inscripciones_FechaInscripcion");
                entity.HasIndex(e => e.IdParticipante).HasDatabaseName("IX_Inscripciones_ParticipanteId");
            });

            // Tabla: InscripcionTripulante
            modelBuilder.Entity<InscripcionTripulante>(entity =>
            {
                entity.ToTable("InscripcionTripulantes", "regatas");

                entity.HasKey(e => e.Id);

                // property removed

                entity.Property(e => e.PosicionEnBote)
                    .IsRequired(false);

                // Foreign Keys
                entity.HasOne(e => e.Inscripcion)
                    .WithMany(i => i.Tripulantes)
                    .HasForeignKey(e => e.InscripcionId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_InscripcionTripulantes_Inscripciones");

                entity.HasOne(e => e.Participante)
                    .WithMany()
                    .HasForeignKey(e => e.ParticipanteId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_InscripcionTripulantes_Participantes");

                // Índices
                entity.HasIndex(e => new { e.InscripcionId, e.ParticipanteId })
                    .IsUnique()
                    .HasDatabaseName("IX_InscripcionTripulantes_Unica");
            });

            // Tabla: Etapa
            modelBuilder.Entity<Etapa>(entity =>
            {
                entity.ToTable("Etapas", "regatas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(50);
                
                entity.HasOne(e => e.EventoPrueba)
                    .WithMany(ep => ep.Etapas)
                    .HasForeignKey(e => e.EventoPruebaId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Etapas_EventoPruebas");
            });

            // Tabla: Fase
            modelBuilder.Entity<Fase>(entity =>
            {
                entity.ToTable("Fases", "regatas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.NombreFase).IsRequired().HasMaxLength(50);
                entity.Property(e => e.NumeroFase).IsRequired();
                entity.Property(e => e.FechaHoraProgramada).IsRequired(false);
                entity.Property(e => e.Estado).IsRequired().HasMaxLength(50);
                
                entity.HasOne(e => e.Etapa)
                    .WithMany(et => et.Fases)
                    .HasForeignKey(e => e.EtapaId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Fases_Etapas");
            });

            // Tabla: ReglaProgresion
            modelBuilder.Entity<ReglaProgresion>(entity =>
            {
                entity.ToTable("ReglasProgresion", "regatas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();

                entity.HasOne(e => e.EventoPrueba)
                    .WithMany(ep => ep.ReglasProgresion)
                    .HasForeignKey(e => e.EventoPruebaId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_ReglasProgresion_EventoPruebas");

                entity.HasOne(e => e.EtapaOrigen)
                    .WithMany(et => et.ReglasComoOrigen)
                    .HasForeignKey(e => e.EtapaOrigenId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_ReglasProgresion_Etapas_Origen");

                entity.HasOne(e => e.EtapaDestino)
                    .WithMany(et => et.ReglasComoDestino)
                    .HasForeignKey(e => e.EtapaDestinoId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_ReglasProgresion_Etapas_Destino");
            });

            // Tabla: Resultado
            modelBuilder.Entity<Resultado>(entity =>
            {
                entity.ToTable("Resultados", "regatas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                
                entity.Property(e => e.TiempoOficial).HasColumnType("interval");
                entity.Property(e => e.Puntos).HasPrecision(10, 2);
                entity.Property(e => e.VelocidadMedia).HasPrecision(10, 2);
                
                entity.Property(e => e.Estado)
                    .IsRequired()
                    .HasConversion(new EstadoResultadoEnumConverter())
                    .HasMaxLength(20)
                    .HasDefaultValue(EstadoResultadoEnum.Pendiente)
                    .HasSentinel(EstadoResultadoEnum.Pendiente);

                entity.Property(e => e.Observaciones).HasColumnType("text");
                entity.Property(e => e.FechaRegistro).IsRequired().HasDefaultValueSql("NOW()");

                entity.HasOne(e => e.Fase)
                    .WithMany(m => m.Resultados)
                    .HasForeignKey(e => e.FaseId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Resultados_Fases");

                entity.HasOne(e => e.Inscripcion)
                    .WithMany(i => i.Resultados)
                    .HasForeignKey(e => e.InscripcionId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Resultados_Inscripciones");
                    
                entity.HasIndex(e => new { e.FaseId, e.Carril }).HasDatabaseName("IX_Resultados_Carril");
            });

            // Tabla: Penalizacion
            modelBuilder.Entity<Penalizacion>(entity =>
            {
                entity.ToTable("Penalizaciones", "regatas");

                entity.HasKey(e => e.Id);

                // property removed

                // Configurar enums como strings en la BD
                entity.Property(e => e.TipoPenalizacion)
                    .IsRequired()
                    .HasConversion<string>()
                    .HasMaxLength(50);

                entity.Property(e => e.Severidad)
                    .IsRequired()
                    .HasConversion<string>()
                    .HasMaxLength(20);

                entity.Property(e => e.Descripcion)
                    .HasColumnType("text");

                entity.Property(e => e.TiempoPenalizacion)
                    .HasColumnType("interval");

                entity.Property(e => e.FechaRegistro)
                    .IsRequired()
                    .HasDefaultValueSql("NOW()");

                entity.Property(e => e.JuezAsignado)
                    .HasMaxLength(100);

                // Foreign Key
                entity.HasOne(e => e.Resultado)
                    .WithMany(r => r.Penalizaciones)
                    .HasForeignKey(e => e.ResultadoId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Penalizaciones_Resultados");

                // Índices
                entity.HasIndex(e => e.ResultadoId)
                    .HasDatabaseName("IX_Penalizaciones_ResultadoId");

                entity.HasIndex(e => new { e.ResultadoId, e.TipoPenalizacion })
                    .HasDatabaseName("IX_Penalizaciones_ResultadoTipo");

                entity.HasIndex(e => e.Severidad)
                    .HasDatabaseName("IX_Penalizaciones_Severidad");

                entity.HasIndex(e => e.JuezAsignado)
                    .HasDatabaseName("IX_Penalizaciones_JuezAsignado");

                entity.HasIndex(e => e.TipoPenalizacion)
                    .HasDatabaseName("IX_Penalizaciones_TipoPenalizacion");
            });

            // Tabla: Pago
            modelBuilder.Entity<Pago>(entity =>
            {
                entity.ToTable("Pagos", "regatas");

                entity.HasKey(e => e.Id);

                // property removed

                entity.Property(e => e.TipoPago)
                    .IsRequired()
                    .HasMaxLength(50);

                entity.Property(e => e.Referencia)
                    .HasMaxLength(100);

                entity.Property(e => e.RegistradoPor)
                    .HasMaxLength(100);

                entity.Property(e => e.Notas)
                    .HasMaxLength(500);

                entity.Property(e => e.Monto)
                    .HasPrecision(18, 2);

                entity.Property(e => e.FechaPago)
                    .IsRequired()
                    .HasDefaultValueSql("NOW()");

                // Foreign Keys
                entity.HasOne(e => e.Club)
                    .WithMany()
                    .HasForeignKey(e => e.ClubId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .HasConstraintName("FK_Pagos_Clubes");

                entity.HasOne(e => e.Participante)
                    .WithMany()
                    .HasForeignKey(e => e.ParticipanteId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .HasConstraintName("FK_Pagos_Participantes");

                entity.HasOne(e => e.Inscripcion)
                    .WithMany()
                    .HasForeignKey(e => e.InscripcionId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .HasConstraintName("FK_Pagos_Inscripciones");
            });

            modelBuilder.Entity<CobroEvento>(entity =>
            {
                entity.ToTable("CobrosEvento", "regatas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Monto).HasPrecision(18, 2);
                entity.Property(e => e.MontoPagado).HasPrecision(18, 2);
                entity.Property(e => e.Pagado).IsConcurrencyToken();
                entity.HasIndex(e => new { e.EventoId, e.ParticipanteId }).IsUnique();
                entity.HasOne(e => e.Evento).WithMany().HasForeignKey(e => e.EventoId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Participante).WithMany().HasForeignKey(e => e.ParticipanteId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Pago>(entity =>
            {
                entity.HasOne(e => e.CobroEvento).WithMany().HasForeignKey(e => e.CobroEventoId).OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<AudiencePeakSnapshot>(entity =>
            {
                entity.ToTable("AudiencePeakSnapshots");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.CapturedAtUtc).IsRequired();
                entity.Property(e => e.TopEventoNombre).HasMaxLength(200);
                entity.HasIndex(e => e.CapturedAtUtc).HasDatabaseName("IX_AudiencePeakSnapshots_CapturedAtUtc");
                entity.HasIndex(e => new { e.IsPeakRecord, e.TotalConnections })
                    .HasDatabaseName("IX_AudiencePeakSnapshots_Peak_Total");
            });

            modelBuilder.Entity<TimingSubmissionOutbox>(entity =>
            {
                entity.ToTable("TimingSubmissionOutbox");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Username).HasMaxLength(100).IsRequired();
                entity.Property(e => e.PayloadJson).IsRequired();
                entity.HasIndex(e => new { e.FaseId, e.Username })
                    .IsUnique()
                    .HasDatabaseName("IX_TimingSubmissionOutbox_Fase_Username");
                entity.HasIndex(e => new { e.Username, e.ExpiresAtUtc })
                    .HasDatabaseName("IX_TimingSubmissionOutbox_Username_Expires");
            });

            modelBuilder.Entity<AudienceMonitorSettings>(entity =>
            {
                entity.ToTable("AudienceMonitorSettings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PresetId).IsRequired().HasMaxLength(40);
                entity.Property(e => e.PlanLabel).IsRequired().HasMaxLength(120);
                entity.Property(e => e.SoftCapacity).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
            });

            // ============================================
            // MENSAJERÍA PRIVADA
            // ============================================

            modelBuilder.Entity<Hilo>(entity =>
            {
                entity.ToTable("Hilos", "comunicacion");
                entity.HasKey(e => e.IdHilo);
                entity.Property(e => e.Asunto).IsRequired().HasMaxLength(300);
                entity.Property(e => e.SistemaOrigen).IsRequired().HasMaxLength(20)
                    .HasDefaultValue(MensajeriaSistemaOrigen.SportTrack);
                entity.Property(e => e.CreadoEn).IsRequired();
                entity.Property(e => e.UltimoMensajeEn).IsRequired();
                entity.HasIndex(e => e.UltimoMensajeEn).HasDatabaseName("IX_Hilos_UltimoMensajeEn");
                entity.HasIndex(e => e.IdCampana).HasDatabaseName("IX_Hilos_IdCampana");
                entity.HasIndex(e => e.SistemaOrigen).HasDatabaseName("IX_Hilos_SistemaOrigen");

                entity.HasOne(e => e.Campana)
                    .WithMany(c => c.Hilos)
                    .HasForeignKey(e => e.IdCampana)
                    .OnDelete(DeleteBehavior.SetNull)
                    .HasConstraintName("FK_Hilos_Campanas");
            });

            modelBuilder.Entity<CampanaEnvio>(entity =>
            {
                entity.ToTable("CampanasEnvio", "comunicacion");
                entity.HasKey(e => e.IdCampana);
                entity.Property(e => e.Asunto).IsRequired().HasMaxLength(300);
                entity.Property(e => e.Cuerpo).IsRequired();
                entity.Property(e => e.TipoCampana).IsRequired().HasMaxLength(50);
                entity.Property(e => e.SistemaOrigen).IsRequired().HasMaxLength(20)
                    .HasDefaultValue(MensajeriaSistemaOrigen.SportTrack);
                entity.Property(e => e.EnviadoEn).IsRequired();

                entity.HasOne(e => e.Remitente)
                    .WithMany()
                    .HasForeignKey(e => e.RemitenteId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Campanas_Remitente");

                entity.HasIndex(e => e.RemitenteId).HasDatabaseName("IX_Campanas_RemitenteId");
                entity.HasIndex(e => e.EnviadoEn).HasDatabaseName("IX_Campanas_EnviadoEn");
                entity.HasIndex(e => e.SistemaOrigen).HasDatabaseName("IX_Campanas_SistemaOrigen");
            });

            modelBuilder.Entity<Mensaje>(entity =>
            {
                entity.ToTable("Mensajes", "comunicacion");
                entity.HasKey(e => e.IdMensaje);
                entity.Property(e => e.Cuerpo).IsRequired();
                entity.Property(e => e.EnviadoEn).IsRequired();

                entity.HasOne(e => e.Hilo)
                    .WithMany(h => h.Mensajes)
                    .HasForeignKey(e => e.HiloId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .HasConstraintName("FK_Mensajes_Hilos");

                entity.HasOne(e => e.Remitente)
                    .WithMany()
                    .HasForeignKey(e => e.RemitenteId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Mensajes_Remitente");

                entity.HasOne(e => e.Destinatario)
                    .WithMany()
                    .HasForeignKey(e => e.DestinatarioId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName("FK_Mensajes_Destinatario");

                entity.HasIndex(e => e.HiloId).HasDatabaseName("IX_Mensajes_HiloId");
                entity.HasIndex(e => e.DestinatarioId).HasDatabaseName("IX_Mensajes_DestinatarioId");
                entity.HasIndex(e => new { e.DestinatarioId, e.LeidoEn }).HasDatabaseName("IX_Mensajes_Destinatario_Leido");
            });

            // ============================================
            // SEED DATA PARA TABLAS MAESTRAS
            // ============================================

            modelBuilder.Entity<Sexo>().HasData(
                new Sexo { Id = 1, Nombre = "Masculino" },
                new Sexo { Id = 2, Nombre = "Femenino" },
                new Sexo { Id = 3, Nombre = "Mixto" }
            );

            modelBuilder.Entity<Bote>().HasData(
                new Bote { Id = 1, Tipo = "Kayak Individual" },
                new Bote { Id = 2, Tipo = "Kayak Doble" },
                new Bote { Id = 3, Tipo = "Kayak Cuadruple" },
                new Bote { Id = 4, Tipo = "Canoa Individual" },
                new Bote { Id = 5, Tipo = "Canoa Doble" },
                new Bote { Id = 6, Tipo = "Canoa Cuadruple" }
            );

            modelBuilder.Entity<Categoria>().HasData(
                new Categoria { Id = 1, Nombre = "Pre-Infantil", EdadMin = 8, EdadMax = 10 },
                new Categoria { Id = 2, Nombre = "Infantil", EdadMin = 11, EdadMax = 12 },
                new Categoria { Id = 3, Nombre = "Menor", EdadMin = 13, EdadMax = 14 },
                new Categoria { Id = 4, Nombre = "Cadete", EdadMin = 15, EdadMax = 16 },
                new Categoria { Id = 5, Nombre = "Junior", EdadMin = 17, EdadMax = 18 },
                new Categoria { Id = 6, Nombre = "Sub-23", EdadMin = 19, EdadMax = 23 },
                new Categoria { Id = 7, Nombre = "Senior", EdadMin = 19, EdadMax = 39 },
                new Categoria { Id = 8, Nombre = "Master A", EdadMin = 40, EdadMax = 49 },
                new Categoria { Id = 9, Nombre = "Master B", EdadMin = 50, EdadMax = 59 },
                new Categoria { Id = 10, Nombre = "Master C", EdadMin = 60, EdadMax = 80 },
                new Categoria { Id = 11, Nombre = "Control", EdadMin = 0, EdadMax = 99 }
            );

            modelBuilder.Entity<Distancia>().HasData(
                new Distancia { Id = 1, DistanciaRegata = DistanciaRegataEnum.Metros200, GapSugerido = 5 },
                new Distancia { Id = 2, DistanciaRegata = DistanciaRegataEnum.Metros350, GapSugerido = 5 },
                new Distancia { Id = 3, DistanciaRegata = DistanciaRegataEnum.Metros400, GapSugerido = 5 },
                new Distancia { Id = 4, DistanciaRegata = DistanciaRegataEnum.Metros450, GapSugerido = 5 },
                new Distancia { Id = 5, DistanciaRegata = DistanciaRegataEnum.Metros500, GapSugerido = 7 },
                new Distancia { Id = 6, DistanciaRegata = DistanciaRegataEnum.Metros1000, GapSugerido = 10 },
                new Distancia { Id = 7, DistanciaRegata = DistanciaRegataEnum.Metros1500, GapSugerido = 10 },
                new Distancia { Id = 8, DistanciaRegata = DistanciaRegataEnum.Metros2000, GapSugerido = 10 },
                new Distancia { Id = 9, DistanciaRegata = DistanciaRegataEnum.Metros3000, GapSugerido = 15 },
                new Distancia { Id = 10, DistanciaRegata = DistanciaRegataEnum.Metros5000, GapSugerido = 15 },
                new Distancia { Id = 17, DistanciaRegata = DistanciaRegataEnum.Metros6000, GapSugerido = 15 },
                new Distancia { Id = 11, DistanciaRegata = DistanciaRegataEnum.Metros10000, GapSugerido = 20 },
                new Distancia { Id = 12, DistanciaRegata = DistanciaRegataEnum.Metros12000, GapSugerido = 20 },
                new Distancia { Id = 13, DistanciaRegata = DistanciaRegataEnum.Metros15000, GapSugerido = 25 },
                new Distancia { Id = 14, DistanciaRegata = DistanciaRegataEnum.Metros18000, GapSugerido = 25 },
                new Distancia { Id = 15, DistanciaRegata = DistanciaRegataEnum.Metros22000, GapSugerido = 30 },
                new Distancia { Id = 16, DistanciaRegata = DistanciaRegataEnum.Metros30000, GapSugerido = 40 }
            );

            // Planes SaaS — descuento anual default ~16.67% (equivalente a 10× mensual)
            modelBuilder.Entity<PlanSaaS>().HasData(
                new PlanSaaS { Id = 1, Nombre = "SIGDEF (S)", Precio = 50, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 500, MaxAtletas = 200, MaxTorneosActivos = -1, ResultadosTiempoReal = false, ExportacionExcel = false, ExportacionPdf = true, SoportePrioritario = false, AccesoDashboardClub = false, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 2, Nombre = "SIGDEF (M)", Precio = 120, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 1200, MaxAtletas = 400, MaxTorneosActivos = -1, ResultadosTiempoReal = false, ExportacionExcel = false, ExportacionPdf = true, SoportePrioritario = false, AccesoDashboardClub = true, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 3, Nombre = "SIGDEF (L)", Precio = 250, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 2500, MaxAtletas = -1, MaxTorneosActivos = -1, ResultadosTiempoReal = false, ExportacionExcel = true, ExportacionPdf = true, SoportePrioritario = true, AccesoDashboardClub = true, PermitirCargaImagenes = true },
                new PlanSaaS { Id = 4, Nombre = "SportTrack (S)", Precio = 40, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 400, MaxAtletas = 200, MaxTorneosActivos = -1, ResultadosTiempoReal = false, ExportacionExcel = false, ExportacionPdf = true, SoportePrioritario = false, AccesoDashboardClub = false, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 5, Nombre = "SportTrack (M)", Precio = 90, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 900, MaxAtletas = 400, MaxTorneosActivos = -1, ResultadosTiempoReal = true, ExportacionExcel = false, ExportacionPdf = true, SoportePrioritario = false, AccesoDashboardClub = false, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 6, Nombre = "SportTrack (L)", Precio = 190, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 1900, MaxAtletas = -1, MaxTorneosActivos = -1, ResultadosTiempoReal = true, ExportacionExcel = true, ExportacionPdf = true, SoportePrioritario = true, AccesoDashboardClub = false, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 7, Nombre = "Pack Dúo (S)", Precio = 75, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 750, MaxAtletas = 200, MaxTorneosActivos = -1, ResultadosTiempoReal = false, ExportacionExcel = true, ExportacionPdf = true, SoportePrioritario = true, AccesoDashboardClub = false, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 8, Nombre = "Pack Dúo (M)", Precio = 170, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 1700, MaxAtletas = 400, MaxTorneosActivos = -1, ResultadosTiempoReal = true, ExportacionExcel = true, ExportacionPdf = true, SoportePrioritario = true, AccesoDashboardClub = true, PermitirCargaImagenes = false },
                new PlanSaaS { Id = 9, Nombre = "Pack Dúo (L)", Precio = 350, DescuentoAnualPorcentaje = 16.67m, PrecioAnual = 3500, MaxAtletas = -1, MaxTorneosActivos = -1, ResultadosTiempoReal = true, ExportacionExcel = true, ExportacionPdf = true, SoportePrioritario = true, AccesoDashboardClub = true, PermitirCargaImagenes = true }
            );

            // Usuario inicial administrador
            modelBuilder.Entity<Usuario>().HasData(
                new Usuario { 
                    IdUsuario = 1, 
                    Username = "admin", 
                    PasswordHash = SeedAdminPasswordHash,
                    Email = "admin@sporttrack.com", 
                    RolFederacion = "SuperAdmin",
                    FechaCreacion = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    EstaActivo = true
                }
            );
        }

        public class EstadoEventoEnumConverter : ValueConverter<EstadoEventoEnum, string>
        {
            public EstadoEventoEnumConverter()
                : base(
                    v => v.ToString(),
                    v => (EstadoEventoEnum)Enum.Parse(typeof(EstadoEventoEnum), v)
                )
            { }
        }

        public class EstadoInscripcionEnumConverter : ValueConverter<EstadoInscripcionEnum, string>
        {
            public EstadoInscripcionEnumConverter()
                : base(
                    v => v.ToString(),
                    v => (EstadoInscripcionEnum)Enum.Parse(typeof(EstadoInscripcionEnum), v)
                )
            { }
        }

        public class EstadoResultadoEnumConverter : ValueConverter<EstadoResultadoEnum, string>
        {
            public EstadoResultadoEnumConverter()
                : base(
                    v => v.ToString(),
                    v => (EstadoResultadoEnum)Enum.Parse(typeof(EstadoResultadoEnum), v)
                )
            { }
        }

        public class EstadoSolicitudTraspasoEnumConverter : ValueConverter<EstadoSolicitudTraspaso, string>
        {
            public EstadoSolicitudTraspasoEnumConverter()
                : base(
                    v => v.ToString(),
                    v => (EstadoSolicitudTraspaso)Enum.Parse(typeof(EstadoSolicitudTraspaso), v)
                )
            { }
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            // Actualizar automáticamente las fechas de actualización
            var entries = ChangeTracker
                .Entries()
                .Where(e => e.Entity is Resultado &&
                    (e.State == EntityState.Modified));

            foreach (var entityEntry in entries)
            {
                ((Resultado)entityEntry.Entity).FechaActualizacion = DateTime.UtcNow;
            }

            return GuardarConVigenciasAsync(cancellationToken);
        }

        private async Task<int> GuardarConVigenciasAsync(CancellationToken cancellationToken)
        {
            await AplicarVigenciasAsync(cancellationToken);
            await SincronizarCobrosEventoAsync(cancellationToken);
            return await base.SaveChangesAsync(cancellationToken);
        }
    }
}
