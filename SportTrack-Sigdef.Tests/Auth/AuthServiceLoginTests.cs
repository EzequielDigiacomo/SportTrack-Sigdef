using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Controladores.Audit;
using SportTrack_Sigdef.Controladores.Auth;
using SportTrack_Sigdef.Controladores.Auth.Dtos;
using SportTrack_Sigdef.Controladores.Exceptions;
using SportTrack_Sigdef.Controladores.Mappings;
using SportTrack_Sigdef.Entidades.Entidades;

namespace SportTrack_Sigdef.Tests.Auth
{
    public class AuthServiceLoginTests
    {
        private const string Username = "superadmin.test";
        private const string Password = "ClaveCorrecta123";

        private sealed class FakeTokenService : ITokenService
        {
            public string CreateToken(Usuario usuario) => "token-de-prueba";
            public TimeSpan GetSessionLifetime(Usuario usuario) => TimeSpan.FromHours(1);
        }

        private sealed class FakeAuditService : IAuditService
        {
            public List<string> Acciones { get; } = new();

            public Task RegistrarAccionAsync(string accion, string detalle, string? usuario = null, string modulo = "General", int? idEvento = null, int? idEventoPrueba = null)
            {
                Acciones.Add(accion);
                return Task.CompletedTask;
            }

            public Task RegistrarErrorAsync(Exception ex, string modulo = "System", int? idEvento = null, int? idEventoPrueba = null)
                => Task.CompletedTask;
        }

        private static (AuthService Service, SportTrackDbContext Context, FakeAuditService Audit) CreateService()
        {
            var options = new DbContextOptionsBuilder<SportTrackDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var context = new SportTrackDbContext(options);

            context.Usuarios.Add(new Usuario
            {
                IdUsuario = 100,
                Username = Username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, workFactor: 4),
                Email = "superadmin@test.com",
                RolFederacion = "SuperAdmin",
                EstaActivo = true,
            });
            context.SaveChanges();

            var mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
            var audit = new FakeAuditService();
            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 1024 });
            var service = new AuthService(context, new FakeTokenService(), mapper, audit, cache);
            return (service, context, audit);
        }

        private static Task<AuthResponseDto> Login(AuthService service, string password)
            => service.LoginAsync(new LoginDto { Username = Username, Password = password });

        private static Usuario GetUser(SportTrackDbContext context)
            => context.Usuarios.AsNoTracking().Single(u => u.Username == Username);

        [Fact]
        public async Task Login_ConPasswordCorrecta_DevuelveToken()
        {
            var (service, _, _) = CreateService();

            var response = await Login(service, Password);

            Assert.Equal("token-de-prueba", response.Token);
        }

        [Fact]
        public async Task Login_ConPasswordIncorrecta_IncrementaIntentos()
        {
            var (service, context, _) = CreateService();

            await Assert.ThrowsAsync<UnauthorizedException>(() => Login(service, "mala"));

            var user = GetUser(context);
            Assert.Equal(1, user.IntentosFallidos);
            Assert.Null(user.BloqueadoHasta);
        }

        [Fact]
        public async Task Login_QuintoIntentoFallido_BloqueaTemporalmenteSinDesactivar()
        {
            var (service, context, audit) = CreateService();

            for (var i = 0; i < 5; i++)
            {
                await Assert.ThrowsAsync<UnauthorizedException>(() => Login(service, "mala"));
            }

            var user = GetUser(context);
            Assert.True(user.EstaActivo);
            Assert.Equal(0, user.IntentosFallidos);
            Assert.NotNull(user.BloqueadoHasta);
            Assert.InRange(user.BloqueadoHasta!.Value, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(16));
            Assert.Contains("ACCOUNT_LOCKED", audit.Acciones);
        }

        [Fact]
        public async Task Login_DuranteBloqueo_RechazaInclusoConPasswordCorrecta()
        {
            var (service, context, _) = CreateService();
            var user = context.Usuarios.Single(u => u.Username == Username);
            user.BloqueadoHasta = DateTime.UtcNow.AddMinutes(10);
            context.SaveChanges();

            var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => Login(service, Password));

            Assert.Contains("bloqueada temporalmente", ex.Message);
        }

        [Fact]
        public async Task Login_BloqueoVencido_PermiteEntrarYLimpiaBloqueo()
        {
            var (service, context, _) = CreateService();
            var user = context.Usuarios.Single(u => u.Username == Username);
            user.BloqueadoHasta = DateTime.UtcNow.AddMinutes(-1);
            user.IntentosFallidos = 3;
            context.SaveChanges();

            await Login(service, Password);

            var actualizado = GetUser(context);
            Assert.Null(actualizado.BloqueadoHasta);
            Assert.Equal(0, actualizado.IntentosFallidos);
        }

        [Fact]
        public async Task UpdatePassword_QuitaElBloqueo()
        {
            var (service, context, _) = CreateService();
            var user = context.Usuarios.Single(u => u.Username == Username);
            user.BloqueadoHasta = DateTime.UtcNow.AddMinutes(10);
            context.SaveChanges();

            await service.UpdatePasswordAsync(user.IdUsuario, "NuevaClave456");

            var response = await Login(service, "NuevaClave456");
            Assert.Equal("token-de-prueba", response.Token);
        }
    }
}
