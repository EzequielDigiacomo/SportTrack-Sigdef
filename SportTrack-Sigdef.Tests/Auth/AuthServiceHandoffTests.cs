using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Controladores.Audit;
using SportTrack_Sigdef.Controladores.Auth;
using SportTrack_Sigdef.Controladores.Exceptions;
using SportTrack_Sigdef.Controladores.Mappings;
using SportTrack_Sigdef.Entidades.Entidades;

namespace SportTrack_Sigdef.Tests.Auth
{
    public class AuthServiceHandoffTests
    {
        private sealed class FakeTokenService : ITokenService
        {
            public string CreateToken(Usuario usuario) => "token-de-prueba";
            public TimeSpan GetSessionLifetime(Usuario usuario) => TimeSpan.FromHours(1);
        }

        private sealed class FakeAuditService : IAuditService
        {
            public Task RegistrarAccionAsync(string accion, string detalle, string? usuario = null, string modulo = "General", int? idEvento = null, int? idEventoPrueba = null)
                => Task.CompletedTask;

            public Task RegistrarErrorAsync(Exception ex, string modulo = "System", int? idEvento = null, int? idEventoPrueba = null)
                => Task.CompletedTask;
        }

        private static AuthService CreateService(SportTrackDbContext context)
        {
            var mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
            // Mismo SizeLimit que Program.cs: sin Size el Set del handoff tira y el API responde 500.
            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 1024 });
            return new AuthService(context, new FakeTokenService(), mapper, new FakeAuditService(), cache);
        }

        private static SportTrackDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<SportTrackDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            return new SportTrackDbContext(options);
        }

        [Fact]
        public async Task CreateAppHandoff_ConCacheLimitado_DevuelveCodigoYSePuedeCanjear()
        {
            using var context = CreateContext();
            context.Usuarios.Add(new Usuario
            {
                IdUsuario = 1,
                Username = "superadmin.test",
                PasswordHash = "hash",
                Email = "superadmin@test.com",
                RolFederacion = "SuperAdmin",
                EstaActivo = true,
            });
            context.SaveChanges();

            var service = CreateService(context);
            var created = await service.CreateAppHandoffAsync("superadmin.test", "sporttrack");

            Assert.Equal(64, created.Code.Length);
            Assert.Equal("sporttrack", created.Target);

            var session = await service.ExchangeAppHandoffAsync(created.Code);
            Assert.Equal("token-de-prueba", session.Token);
            Assert.Equal("superadmin.test", session.Username);
        }

        [Fact]
        public async Task CreateAppHandoff_PlanSoloSigdef_RechazaSportTrack()
        {
            using var context = CreateContext();
            var plan = new PlanSaaS { Id = 1, Nombre = "SIGDEF Inicial", Precio = 1 };
            var federacion = new Federacion
            {
                IdFederacion = 10,
                Nombre = "Federacion Test",
                Cuit = "20111111112",
                Activo = true,
                PlanSaaSId = 1,
                PlanSaaS = plan,
            };
            context.PlanesSaaS.Add(plan);
            context.Federaciones.Add(federacion);
            context.Usuarios.Add(new Usuario
            {
                IdUsuario = 2,
                Username = "fed.sigdef",
                PasswordHash = "hash",
                Email = "fed@test.com",
                RolFederacion = "Admin",
                EstaActivo = true,
                IdFederacion = 10,
                Federacion = federacion,
            });
            context.SaveChanges();

            var service = CreateService(context);
            var ex = await Assert.ThrowsAsync<BadRequestException>(
                () => service.CreateAppHandoffAsync("fed.sigdef", "sporttrack"));

            Assert.Contains("no incluye acceso a SportTrack", ex.Message);
        }
    }
}
