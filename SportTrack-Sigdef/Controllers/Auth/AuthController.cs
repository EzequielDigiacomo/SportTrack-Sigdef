using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SportTrack_Sigdef.Controladores.Auth;
using SportTrack_Sigdef.Controladores.Auth.Dtos;
using SportTrack_Sigdef.Controladores.Mensajes;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controllers.Auth
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly IMensajeService _mensajeService;

        public AuthController(IAuthService authService, IMensajeService mensajeService)
        {
            _authService = authService;
            _mensajeService = mensajeService;
        }

        [HttpPost("login")]
        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult<AuthResponseDto>> Login(LoginDto loginDto)
        {
            var clientApp = Request.Headers["X-Client-App"].FirstOrDefault();
            var result = await _authService.LoginAsync(loginDto, clientApp);

            var sessionLifetime = SessionLifetimePolicy.ForRole(result.RolFederacion);
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
                Expires = DateTime.UtcNow.Add(sessionLifetime)
            };

            Response.Cookies.Append("X-Access-Token", result.Token, cookieOptions);
            return Ok(result);
        }

        /// <summary>Crea un código de un solo uso para abrir la otra app con la sesión actual.</summary>
        [HttpPost("handoff")]
        [Authorize]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult<HandoffCreatedDto>> CreateAppHandoff([FromBody] HandoffCreateDto? dto)
        {
            var username = User.Identity?.Name;
            if (string.IsNullOrEmpty(username)) return Unauthorized();

            var result = await _authService.CreateAppHandoffAsync(username, dto?.Target);
            return Ok(result);
        }

        /// <summary>Canjea el código y abre la sesión en la app de destino.</summary>
        [HttpPost("handoff/exchange")]
        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult<AuthResponseDto>> ExchangeAppHandoff([FromBody] HandoffExchangeDto dto)
        {
            var result = await _authService.ExchangeAppHandoffAsync(dto?.Code ?? string.Empty);

            var sessionLifetime = SessionLifetimePolicy.ForRole(result.RolFederacion);
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
                Expires = DateTime.UtcNow.Add(sessionLifetime)
            };

            Response.Cookies.Append("X-Access-Token", result.Token, cookieOptions);
            return Ok(result);
        }

        [HttpPost("logout")]
        [AllowAnonymous]
        public IActionResult Logout()
        {
            Response.Cookies.Delete("X-Access-Token", new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax
            });
            return Ok(new { message = "Sesión cerrada correctamente" });
        }

        /// <summary>
        /// Solicita al Admin de la federación del usuario (MD) que restablezca la contraseña.
        /// </summary>
        [HttpPost("solicitar-reset-password")]
        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult> SolicitarResetPassword([FromBody] SolicitarResetPasswordDto dto)
        {
            var clientApp = Request.Headers["X-Client-App"].FirstOrDefault() ?? "sigdef";
            await _mensajeService.SolicitarResetPasswordAsync(dto?.Username ?? string.Empty, dto?.Nota, clientApp);
            return Ok(new
            {
                message = "Si el usuario existe, se envió un mensaje al administrador de su federación para restablecer la contraseña."
            });
        }

        /// <summary>Alta de usuarios solo desde panel admin (JWT). Nunca SuperAdmin vía API.</summary>
        [HttpPost("register")]
        [Authorize(Roles = AuthRolePolicies.Admins)]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult> Register(RegisterDto registerDto)
        {
            await _authService.RegisterAsync(registerDto);
            return Ok(new { message = "Usuario registrado con éxito" });
        }

        [HttpGet("usuarios")]
        [Authorize]
        public async Task<ActionResult> GetUsuarios()
        {
            var username = User.Identity?.Name;
            var result = await _authService.GetUsuariosAsync(username);
            return Ok(result);
        }

        [HttpPut("usuarios/{id}/password")]
        [Authorize]
        public async Task<ActionResult> UpdatePassword(int id, [FromBody] string newPassword)
        {
            if (!await CanManageUserAsync(id))
                return Forbid();

            await _authService.UpdatePasswordAsync(id, newPassword);
            return Ok(new { message = "Contraseña actualizada con éxito" });
        }

        [HttpPut("usuarios/{id}/perfil")]
        [Authorize]
        public async Task<ActionResult> UpdatePerfil(int id, [FromBody] UpdatePerfilDto dto)
        {
            if (!await CanManageUserAsync(id))
                return Forbid();

            await _authService.UpdatePerfilAsync(id, dto);
            return Ok(new { message = "Perfil actualizado con éxito" });
        }

        [HttpPatch("usuarios/{id}/toggle-activo")]
        [Authorize(Roles = "Admin,SuperAdmin,soporte_tecnico")]
        public async Task<ActionResult> ToggleActivo(int id)
        {
            await _authService.ToggleActivoAsync(id);
            return Ok(new { message = "Estado de cuenta actualizado correctamente" });
        }

        [HttpDelete("usuarios/{id}")]
        [Authorize(Roles = "Admin,SuperAdmin,soporte_tecnico")]
        public async Task<ActionResult> DeleteUsuario(int id)
        {
            var username = User.Identity?.Name;
            await _authService.DeleteUsuarioAsync(id, username);
            return Ok(new { message = "Usuario eliminado correctamente" });
        }

        [HttpGet("me")]
        [Authorize]
        public async Task<ActionResult<UsuarioDto>> GetMe()
        {
            var username = User.Identity?.Name;
            if (string.IsNullOrEmpty(username)) return Unauthorized();

            var clientApp = Request.Headers["X-Client-App"].FirstOrDefault();
            var result = await _authService.GetMeAsync(username, clientApp);
            return Ok(result);
        }

        /// <summary>Self o Admin/SuperAdmin/soporte.</summary>
        private async Task<bool> CanManageUserAsync(int targetUserId)
        {
            var username = User.FindFirstValue(ClaimTypes.Name)
                           ?? User.FindFirstValue(ClaimTypes.NameIdentifier)
                           ?? User.Identity?.Name;
            if (string.IsNullOrEmpty(username)) return false;

            var me = await _authService.GetMeAsync(username);
            if (me.Id == targetUserId) return true;

            var role = (me.RolFederacion ?? "").Trim();
            return role is "Admin" or "SuperAdmin" or "soporte_tecnico";
        }
    }
}
