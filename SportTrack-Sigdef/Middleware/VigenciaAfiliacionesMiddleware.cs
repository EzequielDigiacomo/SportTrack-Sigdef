using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Entidades;

namespace SportTrack_Sigdef.Middleware
{
    public class VigenciaAfiliacionesMiddleware
    {
        private static readonly SemaphoreSlim Lock = new(1, 1);
        private static DateTime _ultimaEjecucion = DateTime.MinValue;
        private static DateTime _ultimoDia = DateTime.MinValue;

        private readonly RequestDelegate _next;
        private readonly ILogger<VigenciaAfiliacionesMiddleware> _logger;

        public VigenciaAfiliacionesMiddleware(RequestDelegate next, ILogger<VigenciaAfiliacionesMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public static async Task EjecutarSiCorrespondeAsync(SportTrackDbContext context, CancellationToken ct = default)
        {
            if (!Corresponde()) return;
            await Lock.WaitAsync(ct);
            try
            {
                if (!Corresponde()) return;
                await context.ExpirarAfiliacionesAsync(ct);
                _ultimaEjecucion = DateTime.UtcNow;
                _ultimoDia = VigenciaHelper.Hoy;
            }
            finally
            {
                Lock.Release();
            }
        }

        private static bool Corresponde() =>
            _ultimoDia != VigenciaHelper.Hoy || DateTime.UtcNow - _ultimaEjecucion >= TimeSpan.FromMinutes(1);

        public async Task InvokeAsync(HttpContext http, SportTrackDbContext context)
        {
            if (http.Request.Path.StartsWithSegments("/api") && http.User.Identity?.IsAuthenticated == true && Corresponde())
            {
                try
                {
                    await EjecutarSiCorrespondeAsync(context, http.RequestAborted);
                }
                catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al actualizar vencimientos de afiliaciones.");
                }
            }

            await _next(http);
        }
    }

    public class VigenciaAfiliacionesBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<VigenciaAfiliacionesBackgroundService> _logger;

        public VigenciaAfiliacionesBackgroundService(IServiceScopeFactory scopeFactory, ILogger<VigenciaAfiliacionesBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var context = scope.ServiceProvider.GetRequiredService<SportTrackDbContext>();
                    await VigenciaAfiliacionesMiddleware.EjecutarSiCorrespondeAsync(context, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al actualizar vencimientos de afiliaciones.");
                }

                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }
}
