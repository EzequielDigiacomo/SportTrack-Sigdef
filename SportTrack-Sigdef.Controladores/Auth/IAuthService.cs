using SportTrack_Sigdef.Controladores.Auth.Dtos;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controladores.Auth
{
    public interface IAuthService
    {
        Task<AuthResponseDto> LoginAsync(LoginDto loginDto, string? clientApp = null);
        Task<HandoffCreatedDto> CreateAppHandoffAsync(string username, string? target);
        Task<AuthResponseDto> ExchangeAppHandoffAsync(string code);
        Task<bool> RegisterAsync(RegisterDto registerDto);
        Task<bool> UserExistsAsync(string username);
        Task<System.Collections.Generic.IEnumerable<UsuarioDto>> GetUsuariosAsync(string? requesterUsername = null);
        Task<bool> UpdatePasswordAsync(int id, string newPassword);
        Task<UsuarioDto> GetMeAsync(string username, string? clientApp = null);
        Task<bool> ToggleActivoAsync(int id);
        Task<bool> UpdatePerfilAsync(int id, UpdatePerfilDto dto);
        Task<bool> DeleteUsuarioAsync(int id, string? requesterUsername = null);
    }
}
