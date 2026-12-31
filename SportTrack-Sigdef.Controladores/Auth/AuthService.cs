using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SportTrack_Sigdef.AccesoDatos;
using SportTrack_Sigdef.Controladores.Auth.Dtos;
using SportTrack_Sigdef.Controladores.SaaS;
using SportTrack_Sigdef.Controladores.SaaS.Dtos;
using SportTrack_Sigdef.Controladores.Exceptions;
using SportTrack_Sigdef.Entidades.Entidades;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace SportTrack_Sigdef.Controladores.Auth
{
    public class AuthService : IAuthService
    {
        private const int MaxIntentosFallidos = 5;
        private const int MinutosBloqueoTemporal = 15;
        private const int HandoffTtlSeconds = 90;
        private static readonly object HandoffLock = new();

        private readonly SportTrackDbContext _context;
        private readonly ITokenService _tokenService;
        private readonly IMapper _mapper;
        private readonly Audit.IAuditService _auditService;
        private readonly IMemoryCache _cache;

        public AuthService(
            SportTrackDbContext context,
            ITokenService tokenService,
            IMapper mapper,
            Audit.IAuditService auditService,
            IMemoryCache cache)
        {
            _context = context;
            _tokenService = tokenService;
            _mapper = mapper;
            _auditService = auditService;
            _cache = cache;
        }

        public async Task<AuthResponseDto> LoginAsync(LoginDto loginDto, string? clientApp = null)
        {
            var cleanUsername = loginDto.Username.Trim().ToLower();
            var cleanPassword = loginDto.Password.Trim();

            Console.WriteLine($"--- INTENTO DE LOGIN: {cleanUsername} ---");

            var user = await _context.Usuarios
                .Include(u => u.Federacion)
                    .ThenInclude(f => f.PlanSaaS)
                .Include(u => u.Club)
                    .ThenInclude(c => c.Federacion)
                .Include(u => u.Club)
                    .ThenInclude(c => c.PlanSaaS)
                .FirstOrDefaultAsync(u => u.Username == cleanUsername);

            if (user == null) 
            {
                Console.WriteLine($"USUARIO NO ENCONTRADO: {cleanUsername}");
                await _auditService.RegistrarAccionAsync("LOGIN_FAILED", $"Intento fallido: Usuario '{cleanUsername}' no encontrado.", cleanUsername, "Auth");
                throw new UnauthorizedException("Usuario o contraseña incorrectos.");
            }

            Console.WriteLine($"USUARIO ENCONTRADO. Verificando hash para: {cleanUsername}");

            if (user.BloqueadoHasta.HasValue && user.BloqueadoHasta.Value > DateTime.UtcNow)
            {
                var minutosRestantes = (int)Math.Ceiling((user.BloqueadoHasta.Value - DateTime.UtcNow).TotalMinutes);
                await _auditService.RegistrarAccionAsync("LOGIN_BLOCKED", $"Acceso rechazado: cuenta '{cleanUsername}' bloqueada temporalmente por intentos fallidos.", cleanUsername, "Auth");
                var minutosLabel = minutosRestantes == 1 ? "1 minuto" : $"{minutosRestantes} minutos";
                throw new UnauthorizedException($"Tu cuenta está bloqueada temporalmente por demasiados intentos fallidos. Probá de nuevo en {minutosLabel}.");
            }

            var passwordValid = false;
            if (!string.IsNullOrEmpty(user.PasswordHash))
            {
                try
                {
                    passwordValid = BCrypt.Net.BCrypt.Verify(cleanPassword, user.PasswordHash);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Hash inválido para {cleanUsername}: {ex.Message}");
                }
            }

            if (!passwordValid)
            {
                user.IntentosFallidos++;
                var intentosRestantes = MaxIntentosFallidos - user.IntentosFallidos;
                
                if (intentosRestantes <= 0)
                {
                    user.BloqueadoHasta = DateTime.UtcNow.AddMinutes(MinutosBloqueoTemporal);
                    user.IntentosFallidos = 0;
                    _context.Usuarios.Update(user);
                    await _context.SaveChangesAsync();
                    
                    await _auditService.RegistrarAccionAsync("ACCOUNT_LOCKED", $"Cuenta '{cleanUsername}' bloqueada {MinutosBloqueoTemporal} minutos por {MaxIntentosFallidos} intentos fallidos.", cleanUsername, "Auth");
                    throw new UnauthorizedException($"Tu cuenta quedó bloqueada {MinutosBloqueoTemporal} minutos por demasiados intentos fallidos. Si no recordás la contraseña, pedile al administrador que te la reinicie.");
                }

                _context.Usuarios.Update(user);
                await _context.SaveChangesAsync();

                Console.WriteLine($"CONTRASEÑA INCORRECTA para: {cleanUsername}. Quedan {intentosRestantes} intentos.");
                await _auditService.RegistrarAccionAsync("LOGIN_FAILED", $"Contraseña incorrecta para '{cleanUsername}'. Quedan {intentosRestantes} intentos.", cleanUsername, "Auth");
                var intentosLabel = intentosRestantes == 1 ? "1 intento" : $"{intentosRestantes} intentos";
                throw new UnauthorizedException($"Contraseña incorrecta. Te quedan {intentosLabel} antes de que se bloquee la cuenta.");
            }

            // Si el login fue exitoso, reseteamos el contador
            if (user.IntentosFallidos > 0 || user.BloqueadoHasta.HasValue)
            {
                user.IntentosFallidos = 0;
                user.BloqueadoHasta = null;
                _context.Usuarios.Update(user);
                await _context.SaveChangesAsync();
            }

            // Verificar que la cuenta esté habilitada
            if (!user.EstaActivo)
            {
                Console.WriteLine($"CUENTA DESHABILITADA: {cleanUsername}");
                await _auditService.RegistrarAccionAsync("LOGIN_BLOCKED", $"Acceso bloqueado: cuenta '{cleanUsername}' está deshabilitada.", cleanUsername, "Auth");
                throw new UnauthorizedException("Tu cuenta está bloqueada. Pedile al administrador que la habilite.");
            }

            // SaaS Enforcement: Verificar si la entidad está activa y pagos
            // Club afiliado hereda estado SaaS de la federación padre.
            if (user.RolFederacion != "SuperAdmin" && (user.Club != null || user.Federacion != null))
            {
                var fedScope = user.Federacion ?? user.Club?.Federacion;
                bool activo = fedScope?.Activo ?? user.Club?.Activo ?? true;
                bool bloqueado = fedScope?.BloqueadaPorFaltaDePago ?? user.Club?.BloqueadoPorFaltaDePago ?? false;
                DateTime? vencimiento = fedScope?.FechaVencimientoPlan ?? user.Club?.FechaVencimientoPlan;
                string nombreInst = fedScope?.Nombre ?? user.Club?.Nombre ?? "";

                if (!activo)
                {
                    Console.WriteLine($"ENTIDAD SUSPENDIDA: {nombreInst} para usuario {cleanUsername}");
                    await _auditService.RegistrarAccionAsync("LOGIN_BLOCKED", $"Acceso bloqueado: '{nombreInst}' está suspendida.", cleanUsername, "Auth");
                    throw new UnauthorizedException("El acceso de tu federación está deshabilitado. Contactá al administrador del sistema.");
                }

                if (bloqueado)
                {
                    Console.WriteLine($"ENTIDAD BLOQUEADA POR PAGO: {nombreInst} para usuario {cleanUsername}");
                    await _auditService.RegistrarAccionAsync("LOGIN_BLOCKED", $"Acceso bloqueado: '{nombreInst}' está bloqueada por falta de pago.", cleanUsername, "Auth");
                    throw new UnauthorizedException("El acceso de tu federación está bloqueado por falta de pago. Regularizá la situación para volver a ingresar.");
                }

                if (vencimiento.HasValue && vencimiento.Value.Date < DateTime.UtcNow.Date)
                {
                    Console.WriteLine($"ENTIDAD VENCIDA: {nombreInst} para usuario {cleanUsername}");
                    await _auditService.RegistrarAccionAsync("LOGIN_BLOCKED", $"Acceso bloqueado: la suscripción de '{nombreInst}' se encuentra vencida.", cleanUsername, "Auth");
                    throw new UnauthorizedException("La suscripción de tu federación venció. Renová el plan desde el panel del SuperAdmin para volver a ingresar.");
                }
            }

            TenantScopeHelper.EnsureJudgeHasFederation(user.RolFederacion, user.IdFederacion);

            Console.WriteLine($"LOGIN EXITOSO: {cleanUsername}");

            var response = await BuildSessionResponseAsync(user, clientApp);
            await _auditService.RegistrarAccionAsync("LOGIN_SUCCESS", $"Usuario '{user.Username}' inició sesión correctamente.", user.Username, "Auth");

            return response;
        }

        public async Task<HandoffCreatedDto> CreateAppHandoffAsync(string username, string? target)
        {
            var cleanTarget = NormalizeHandoffTarget(target);
            var user = await LoadUserForSessionAsync(username);
            if (user == null)
                throw new UnauthorizedException("Tu sesión expiró. Volvé a iniciar sesión.");

            if (cleanTarget == "sporttrack")
                await EnsureCanEnterSportTrackAsync(user);
            else
                await EnsureCanEnterSigdefAsync(user);

            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            // El cache global tiene SizeLimit: cada entrada debe declarar Size o Set lanza y el handoff responde 500.
            _cache.Set(
                HandoffCacheKey(code),
                new HandoffTicket(user.Username, cleanTarget),
                new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(HandoffTtlSeconds),
                    Size = 1
                });

            return new HandoffCreatedDto
            {
                Code = code,
                ExpiresInSeconds = HandoffTtlSeconds,
                Target = cleanTarget
            };
        }

        public async Task<AuthResponseDto> ExchangeAppHandoffAsync(string code)
        {
            var cleanCode = (code ?? string.Empty).Trim().ToLowerInvariant();
            if (cleanCode.Length != 64)
                throw new UnauthorizedException("El acceso entre sistemas venció. Volvé a intentarlo.");

            HandoffTicket? ticket;
            lock (HandoffLock)
            {
                if (!_cache.TryGetValue(HandoffCacheKey(cleanCode), out ticket) || ticket == null || string.IsNullOrWhiteSpace(ticket.Username))
                    throw new UnauthorizedException("El acceso entre sistemas venció. Volvé a intentarlo.");

                _cache.Remove(HandoffCacheKey(cleanCode));
            }

            var user = await LoadUserForSessionAsync(ticket.Username);
            if (user == null || !user.EstaActivo)
                throw new UnauthorizedException("Tu sesión expiró. Volvé a iniciar sesión.");

            var response = await BuildSessionResponseAsync(user, ticket.Target);
            var destino = ticket.Target == "sigdef" ? "SIGDEF" : "SportTrack";
            var origen = ticket.Target == "sigdef" ? "SportTrack" : "SIGDEF";
            await _auditService.RegistrarAccionAsync(
                "APP_HANDOFF",
                $"Usuario '{user.Username}' ingresó a {destino} desde {origen}.",
                user.Username,
                "Auth");

            return response;
        }

        public async Task<bool> RegisterAsync(RegisterDto registerDto)
        {
            var username = (registerDto.Username ?? string.Empty).ToLower().Trim();
            if (string.IsNullOrWhiteSpace(username))
                throw new BadRequestException("El nombre de usuario es obligatorio.");

            var rol = (registerDto.RolFederacion ?? "Club").Trim();

            if (string.Equals(rol, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
                throw new BadRequestException("No se puede crear un SuperAdmin desde la API.");

            if (!AuthRolePolicies.RegisterableRoles.Any(r =>
                    string.Equals(r, rol, StringComparison.OrdinalIgnoreCase)))
            {
                throw new BadRequestException(
                    $"Rol no permitido: '{rol}'. Roles válidos: {string.Join(", ", AuthRolePolicies.RegisterableRoles)}.");
            }

            // Normalizar casing al catálogo
            rol = AuthRolePolicies.RegisterableRoles.First(r =>
                string.Equals(r, rol, StringComparison.OrdinalIgnoreCase));

            var isClubRole = string.Equals(rol, "Club", StringComparison.OrdinalIgnoreCase);

            if (isClubRole && (!registerDto.ClubId.HasValue || registerDto.ClubId.Value <= 0))
                throw new BadRequestException("Un usuario con rol Club debe estar vinculado a un club.");

            int? clubId = registerDto.ClubId is > 0 ? registerDto.ClubId : null;
            int? federacionId = registerDto.FederacionId is > 0 ? registerDto.FederacionId : null;

            // Siempre alinear IdFederacion con el club (fuente de verdad)
            if (clubId.HasValue)
            {
                var club = await _context.Clubes.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.IdClub == clubId.Value)
                    ?? throw new BadRequestException($"El club con ID {clubId} no existe.");

                if (!club.IdFederacion.HasValue)
                    throw new BadRequestException("El club debe pertenecer a una federación.");

                federacionId = club.IdFederacion;
            }

            if (isClubRole && !federacionId.HasValue)
                throw new BadRequestException("No se pudo resolver la federación del club para el login.");

            if (PlanSaaSAccessHelper.IsJudgeRole(rol) && !federacionId.HasValue)
                throw new BadRequestException("Un usuario juez debe estar vinculado a una federación.");

            // Enforcement: Club / jueces según plan de la federación destino
            if (federacionId.HasValue &&
                (isClubRole || PlanSaaSAccessHelper.IsJudgeRole(rol)))
            {
                var federacion = await _context.Federaciones.AsNoTracking()
                    .Include(f => f.PlanSaaS)
                    .FirstOrDefaultAsync(f => f.IdFederacion == federacionId.Value)
                    ?? throw new BadRequestException($"La federación con ID {federacionId} no existe.");

                if (federacion.PlanSaaS == null)
                    throw new BadRequestException("La federación no tiene un plan SaaS asignado.");

                var planDto = PlanSaaSAccessHelper.FromEntity(federacion.PlanSaaS);
                if (!PlanSaaSAccessHelper.CanCreateRole(planDto, rol))
                {
                    if (isClubRole)
                        throw new BadRequestException(
                            $"El plan '{planDto.Nombre}' no incluye dashboard/login Club. Actualizá a Profesional o superior.");
                    throw new BadRequestException(
                        $"El plan '{planDto.Nombre}' no incluye consolas de juez (Largador/Cronometrista/Juez de Control/Control técnico). Requiere Ecosistema SportTrack o Pack Dúo.");
                }
            }

            var dni = string.IsNullOrWhiteSpace(registerDto.Dni) ? null : registerDto.Dni.Trim();
            var email = (registerDto.Email ?? string.Empty).Trim();
            var dniDigits = string.IsNullOrEmpty(dni)
                ? null
                : new string(dni.Where(char.IsDigit).ToArray());

            // Reutilizar usuario: mismo username, mismo DNI, misma persona (Participante) o mismo email de esa persona
            var existing = await ResolveReusableUsuarioAsync(username, dni, dniDigits, email, isClubRole);

            if (existing != null)
            {
                // Nunca degradar Admin / SuperAdmin / soporte a Club
                if (AuthRolePolicies.IsPrivilegedRole(existing.RolFederacion))
                {
                    throw new BadRequestException(
                        "Ese DNI o email pertenece a una cuenta de administración y no se puede usar para login Club/delegado. Usá otra persona o contactá soporte.");
                }

                if (!isClubRole)
                    throw new BadRequestException("El nombre de usuario o DNI ya está registrado.");

                existing.RolFederacion = rol;
                existing.IdClub = clubId;
                existing.IdFederacion = federacionId;
                existing.Nombre = registerDto.Nombre ?? existing.Nombre;
                existing.Apellido = registerDto.Apellido ?? existing.Apellido;
                existing.Telefono = registerDto.Telefono ?? existing.Telefono;
                if (!string.IsNullOrEmpty(dni))
                    existing.Dni = dniDigits ?? dni;
                // Mismo email de la misma persona: se mantiene / actualiza sin conflicto
                if (!string.IsNullOrWhiteSpace(email)
                    && !string.Equals(existing.Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    var emailTakenByOther = await _context.Usuarios.AnyAsync(u =>
                        u.IdUsuario != existing.IdUsuario
                        && u.Email != null
                        && u.Email.ToLower() == email.ToLower());
                    if (emailTakenByOther)
                        throw new BadRequestException("Ya existe otro usuario con ese email. Usá otro email.");
                    existing.Email = email;
                }

                await LinkParticipanteIfNeededAsync(existing, dniDigits ?? dni);
                await EnsureDelegadoClubAsync(existing.ParticipanteId, federacionId, clubId);

                await _context.SaveChangesAsync();
                await _auditService.RegistrarAccionAsync("REGISTER_USER_REUSE",
                    $"Usuario existente '{existing.Username}' reutilizado como Club (ClubId: {existing.IdClub}, FedId: {existing.IdFederacion})",
                    null, "Auth");
                return true;
            }

            if (!string.IsNullOrWhiteSpace(email))
            {
                var emailExists = await _context.Usuarios.AnyAsync(u =>
                    u.Email != null && u.Email.ToLower() == email.ToLower());
                if (emailExists)
                    throw new BadRequestException("Ya existe un usuario con ese email. Usá otro email.");
            }

            var user = _mapper.Map<Usuario>(registerDto);
            user.Username = username;
            user.RolFederacion = rol;
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(registerDto.Password);
            user.IdClub = isClubRole ? clubId : null;
            user.IdFederacion = federacionId;
            user.Email = string.IsNullOrWhiteSpace(email) ? $"{username}@sigdef.local" : email;
            user.Dni = dniDigits ?? dni;
            user.Nombre = registerDto.Nombre;
            user.Apellido = registerDto.Apellido;
            user.Telefono = registerDto.Telefono;

            await LinkParticipanteIfNeededAsync(user, dniDigits ?? dni);

            _context.Usuarios.Add(user);
            var res = await _context.SaveChangesAsync() > 0;

            if (res)
            {
                await EnsureDelegadoClubAsync(user.ParticipanteId, federacionId, clubId);
                await _context.SaveChangesAsync();

                await _auditService.RegistrarAccionAsync("REGISTER_USER",
                    $"Nuevo usuario registrado: '{user.Username}' (Rol: {user.RolFederacion}, ClubId: {user.IdClub}, FedId: {user.IdFederacion})", null, "Auth");
            }

            return res;
        }

        /// <summary>
        /// Localiza un usuario reutilizable al crear login Club/delegado: username, DNI o email de la misma persona.
        /// </summary>
        private async Task<Usuario?> ResolveReusableUsuarioAsync(
            string username,
            string? dni,
            string? dniDigits,
            string email,
            bool isClubRole)
        {
            var existing = await _context.Usuarios
                .FirstOrDefaultAsync(u =>
                    u.Username == username
                    || (!string.IsNullOrEmpty(dni) && u.Dni == dni)
                    || (!string.IsNullOrEmpty(dniDigits) && u.Dni == dniDigits));

            if (existing != null)
                return existing;

            // Usuario vinculado al Participante con ese documento
            if (!string.IsNullOrEmpty(dniDigits) || !string.IsNullOrEmpty(dni))
            {
                var participanteId = await _context.Participantes.AsNoTracking()
                    .Where(p => p.Documento == dni
                        || p.Documento == dniDigits
                        || (p.Documento != null
                            && p.Documento.Replace(".", "").Replace("-", "").Replace(" ", "") == dniDigits))
                    .Select(p => (int?)p.ParticipanteId)
                    .FirstOrDefaultAsync();

                if (participanteId.HasValue)
                {
                    existing = await _context.Usuarios
                        .FirstOrDefaultAsync(u => u.ParticipanteId == participanteId.Value);
                    if (existing != null)
                        return existing;
                }
            }

            // Mismo email + misma persona: reutilizar al asignar delegado sobre entrenador
            if (isClubRole && !string.IsNullOrWhiteSpace(email))
            {
                var byEmail = await _context.Usuarios
                    .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == email.ToLower());

                if (byEmail == null)
                    return null;

                var emailDniDigits = string.IsNullOrWhiteSpace(byEmail.Dni)
                    ? null
                    : new string(byEmail.Dni.Where(char.IsDigit).ToArray());

                // Mismo DNI en usuario / username
                if (!string.IsNullOrEmpty(dniDigits)
                    && (
                        string.Equals(emailDniDigits, dniDigits, StringComparison.Ordinal)
                        || string.Equals(byEmail.Username, username, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(byEmail.Username, dniDigits, StringComparison.OrdinalIgnoreCase)
                    ))
                {
                    return byEmail;
                }

                // Misma ficha Participante (por id o por email+documento de la persona)
                if (!string.IsNullOrEmpty(dniDigits))
                {
                    var persona = await _context.Participantes.AsNoTracking()
                        .Where(p => p.Documento == dni
                            || p.Documento == dniDigits
                            || (p.Documento != null
                                && p.Documento.Replace(".", "").Replace("-", "").Replace(" ", "") == dniDigits))
                        .Select(p => new { p.ParticipanteId, p.Email, p.Documento })
                        .FirstOrDefaultAsync();

                    if (persona != null)
                    {
                        if (byEmail.ParticipanteId == persona.ParticipanteId)
                            return byEmail;

                        var personaEmail = (persona.Email ?? string.Empty).Trim();
                        if (!string.IsNullOrEmpty(personaEmail)
                            && string.Equals(personaEmail, email, StringComparison.OrdinalIgnoreCase))
                        {
                            // Email de la persona = email del usuario → misma persona (entrenador → delegado)
                            return byEmail;
                        }

                        // Usuario sin DNI cargado: si no tiene otro DNI distinto, vincular/reusar
                        if (string.IsNullOrEmpty(emailDniDigits)
                            && (!byEmail.ParticipanteId.HasValue
                                || byEmail.ParticipanteId == persona.ParticipanteId))
                        {
                            return byEmail;
                        }
                    }
                }
            }

            return null;
        }

        private async Task LinkParticipanteIfNeededAsync(Usuario user, string? dni)
        {
            if (user.ParticipanteId.HasValue || string.IsNullOrWhiteSpace(dni))
                return;

            var digits = new string(dni.Where(char.IsDigit).ToArray());
            var participante = await _context.Participantes
                .FirstOrDefaultAsync(p =>
                    p.Documento == dni
                    || p.Documento == digits
                    || (p.Documento != null
                        && p.Documento.Replace(".", "").Replace("-", "").Replace(" ", "") == digits));

            if (participante != null)
                user.ParticipanteId = participante.ParticipanteId;
        }

        private async Task EnsureDelegadoClubAsync(int? participanteId, int? federacionId, int? clubId)
        {
            if (!participanteId.HasValue || participanteId.Value <= 0)
                return;

            var exists = await _context.DelegadosClub
                .AnyAsync(d => d.IdParticipante == participanteId.Value);
            if (exists)
                return;

            // Rol 3 = Delegado Club (catálogo habitual)
            var rolId = await _context.Roles
                .Where(r => r.IdRol == 3)
                .Select(r => (int?)r.IdRol)
                .FirstOrDefaultAsync()
                ?? await _context.Roles.Select(r => r.IdRol).FirstOrDefaultAsync();

            if (rolId <= 0)
                return;

            _context.DelegadosClub.Add(new DelegadoFederacionClub
            {
                IdParticipante = participanteId.Value,
                IdRol = rolId,
                IdFederacion = federacionId,
                ClubIdClub = clubId
            });
        }

        public async Task<bool> UserExistsAsync(string username)
        {
            return await _context.Usuarios.AnyAsync(u => u.Username == username.ToLower());
        }

        public async Task<System.Collections.Generic.IEnumerable<UsuarioDto>> GetUsuariosAsync(string? requesterUsername = null)
        {
            var query = _context.Usuarios
                .Include(u => u.Federacion)
                .Include(u => u.Club)
                    .ThenInclude(c => c.Federacion)
                .AsQueryable();

            if (!string.IsNullOrEmpty(requesterUsername))
            {
                var requester = await _context.Usuarios.FirstOrDefaultAsync(u => u.Username == requesterUsername.ToLower());
                if (requester != null && requester.RolFederacion == "Admin" && requester.IdFederacion.HasValue)
                {
                    // Un Admin de Federación solo ve:
                    // 1. Usuarios de su propia Federación
                    // 2. Usuarios de sus Clubes Afiliados
                    // 3. SuperAdmin (para mensajería)
                    var fedId = requester.IdFederacion.Value;
                    query = query.Where(u =>
                        u.IdFederacion == fedId
                        || (u.Club != null && u.Club.IdFederacion == fedId)
                        || u.RolFederacion == "SuperAdmin");
                }
                else if (requester != null && requester.RolFederacion != "SuperAdmin" && requester.RolFederacion != "soporte_tecnico")
                {
                    // Club: ve usuarios de su club + Admins de su federación (para mensajería)
                    if (string.Equals(requester.RolFederacion, "Club", StringComparison.OrdinalIgnoreCase))
                    {
                        var clubFedId = requester.IdFederacion
                            ?? (requester.IdClub.HasValue
                                ? (await _context.Clubes.AsNoTracking()
                                    .Where(c => c.IdClub == requester.IdClub.Value)
                                    .Select(c => c.IdFederacion)
                                    .FirstOrDefaultAsync())
                                : null);

                        query = query.Where(u =>
                            (requester.IdClub.HasValue && u.IdClub == requester.IdClub)
                            || (clubFedId.HasValue
                                && u.RolFederacion == "Admin"
                                && u.IdFederacion == clubFedId.Value));
                    }
                    else if (requester.IdClub.HasValue)
                        query = query.Where(u => u.IdClub == requester.IdClub);
                    else if (requester.IdFederacion.HasValue)
                        query = query.Where(u => u.IdFederacion == requester.IdFederacion);
                    else
                        query = query.Where(u => u.IdUsuario == requester.IdUsuario);
                }
            }

            var usuarios = await query.ToListAsync();
            return _mapper.Map<System.Collections.Generic.IEnumerable<UsuarioDto>>(usuarios);
        }

        public async Task<bool> UpdatePasswordAsync(int id, string newPassword)
        {
            var user = await _context.Usuarios.FindAsync(id);
            if (user == null)
            {
                throw new NotFoundException($"Usuario con ID {id} no encontrado");
            }

            // Restablecer la contraseña también desbloquea la cuenta (bloqueo temporal por
            // intentos fallidos o deshabilitación previa), para que la contraseña nueva sirva enseguida.
            var estabaDeshabilitada = !user.EstaActivo;

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.IntentosFallidos = 0;
            user.BloqueadoHasta = null;
            user.EstaActivo = true;
            _context.Usuarios.Update(user);

            var guardado = await _context.SaveChangesAsync() > 0;

            if (guardado)
            {
                await _auditService.RegistrarAccionAsync(
                    "PASSWORD_RESET",
                    estabaDeshabilitada
                        ? $"Contraseña restablecida para '{user.Username}' (rol: {user.RolFederacion}) y cuenta habilitada nuevamente."
                        : $"Contraseña restablecida para '{user.Username}' (rol: {user.RolFederacion}).",
                    null,
                    "Auth");
            }

            return guardado;
        }

        public async Task<UsuarioDto> GetMeAsync(string username, string? clientApp = null)
        {
            var user = await _context.Usuarios
                .Include(u => u.Federacion)
                    .ThenInclude(f => f!.PlanSaaS)
                .Include(u => u.Club)
                    .ThenInclude(c => c!.PlanSaaS)
                .Include(u => u.Club)
                    .ThenInclude(c => c!.Federacion)
                        .ThenInclude(f => f!.PlanSaaS)
                .FirstOrDefaultAsync(u => u.Username == username.ToLower());

            if (user == null) throw new NotFoundException("Usuario no encontrado");

            // SaaS Enforcement en tiempo real
            if (user.RolFederacion != "SuperAdmin" && (user.Club != null || user.Federacion != null))
            {
                var fedScope = user.Federacion ?? user.Club?.Federacion;
                bool activo = fedScope?.Activo ?? user.Club?.Activo ?? true;
                bool bloqueado = fedScope?.BloqueadaPorFaltaDePago ?? user.Club?.BloqueadoPorFaltaDePago ?? false;
                DateTime? vencimiento = fedScope?.FechaVencimientoPlan ?? user.Club?.FechaVencimientoPlan;

                if (!activo)
                {
                    throw new UnauthorizedException("El acceso de tu institución ha sido suspendido.");
                }

                if (bloqueado || (vencimiento.HasValue && vencimiento.Value.Date < DateTime.UtcNow.Date))
                {
                    throw new UnauthorizedException("La suscripción de tu institución ha vencido o está bloqueada por falta de pago.");
                }
            }

            var response = _mapper.Map<UsuarioDto>(user);

            PlanSaaS? planSaaSAsignado = await ResolvePlanForUserAsync(user);

            if (user.Federacion != null)
            {
                response.FechaVencimientoPlan = user.Federacion.FechaVencimientoPlan;
            }
            else if (user.Club?.Federacion != null)
            {
                response.FechaVencimientoPlan = user.Club.Federacion.FechaVencimientoPlan;
                response.FrecuenciaPago = user.Club.FrecuenciaPago;
            }
            else if (user.Club != null)
            {
                response.FrecuenciaPago = user.Club.FrecuenciaPago;
                response.FechaVencimientoPlan = user.Club.FechaVencimientoPlan;
            }

            if (planSaaSAsignado != null)
            {
                response.Plan = PlanSaaSAccessHelper.FromEntity(planSaaSAsignado);
            }

            if (string.Equals(clientApp, "sigdef", StringComparison.OrdinalIgnoreCase)
                && user.RolFederacion != "SuperAdmin"
                && (user.Club != null || user.Federacion != null)
                && (response.Plan == null || !response.Plan.AccesoSigdef))
            {
                var planNombre = response.Plan?.Nombre ?? "sin plan asignado";
                throw new UnauthorizedException(
                    $"Tu plan actual ({planNombre}) no incluye acceso al sistema SIGDEF. Actualizá a un plan SIGDEF o Pack Dúo.");
            }

            if (string.Equals(clientApp, "sporttrack", StringComparison.OrdinalIgnoreCase)
                && user.RolFederacion != "SuperAdmin"
                && (user.Club != null || user.Federacion != null)
                && (response.Plan == null || !response.Plan.AccesoSportTrack))
            {
                var planNombre = response.Plan?.Nombre ?? "sin plan asignado";
                throw new UnauthorizedException(
                    $"Tu plan actual ({planNombre}) no incluye acceso al sistema SportTrack. Actualizá a un plan SportTrack o Pack Dúo.");
            }

            return response;
        }

        public async Task<bool> ToggleActivoAsync(int id)
        {
            var user = await _context.Usuarios.FindAsync(id);
            if (user == null)
                throw new NotFoundException($"Usuario con ID {id} no encontrado");

            user.EstaActivo = !user.EstaActivo;
            if (user.EstaActivo)
            {
                user.IntentosFallidos = 0;
                user.BloqueadoHasta = null;
            }
            _context.Usuarios.Update(user);
            var result = await _context.SaveChangesAsync() > 0;

            var accion = user.EstaActivo ? "USUARIO_HABILITADO" : "USUARIO_DESHABILITADO";
            await _auditService.RegistrarAccionAsync(accion,
                $"Cuenta '{user.Username}' (RolFederacion: {user.RolFederacion}) {(user.EstaActivo ? "habilitada" : "deshabilitada")} por administrador.",
                null, "Auth");

            return result;
        }

        public async Task<bool> UpdatePerfilAsync(int id, UpdatePerfilDto dto)
        {
            var user = await _context.Usuarios.FindAsync(id);
            if (user == null)
            {
                throw new NotFoundException($"Usuario con ID {id} no encontrado");
            }

            user.Nombre = dto.Nombre;
            user.Apellido = dto.Apellido;
            user.Dni = dto.Dni;
            user.Telefono = dto.Telefono;
            if (!string.IsNullOrEmpty(dto.Email))
            {
                user.Email = dto.Email;
            }

            _context.Usuarios.Update(user);
            var result = await _context.SaveChangesAsync() > 0;

            await _auditService.RegistrarAccionAsync("UPDATE_PROFILE", 
                $"Perfil actualizado para el usuario '{user.Username}'", null, "Auth");

            return result;
        }

        public async Task<bool> DeleteUsuarioAsync(int id, string? requesterUsername = null)
        {
            var user = await _context.Usuarios
                .Include(u => u.Club)
                .FirstOrDefaultAsync(u => u.IdUsuario == id);

            if (user == null)
                throw new NotFoundException($"Usuario con ID {id} no encontrado");

            if (string.Equals(user.RolFederacion, "SuperAdmin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(user.RolFederacion, "soporte_tecnico", StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException("No se puede eliminar una cuenta de administración del sistema.");
            }

            Usuario? requester = null;
            if (!string.IsNullOrWhiteSpace(requesterUsername))
            {
                requester = await _context.Usuarios
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Username == requesterUsername.Trim().ToLower());
            }

            if (requester != null && requester.IdUsuario == id)
                throw new BadRequestException("No podés eliminar tu propia cuenta desde este panel.");

            if (requester != null)
            {
                var requesterRole = requester.RolFederacion ?? string.Empty;

                if (string.Equals(requesterRole, "Admin", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(user.RolFederacion, "Admin", StringComparison.OrdinalIgnoreCase))
                        throw new BadRequestException("Un administrador de federación no puede eliminar otra cuenta Admin.");

                    var targetFedId = user.IdFederacion ?? user.Club?.IdFederacion;
                    if (!requester.IdFederacion.HasValue
                        || !targetFedId.HasValue
                        || requester.IdFederacion.Value != targetFedId.Value)
                    {
                        throw new UnauthorizedException("No tenés permiso para eliminar usuarios de otra federación.");
                    }
                }
                else if (!string.Equals(requesterRole, "SuperAdmin", StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(requesterRole, "soporte_tecnico", StringComparison.OrdinalIgnoreCase))
                {
                    throw new UnauthorizedException("No tenés permiso para eliminar usuarios.");
                }
            }

            var username = user.Username;
            var rol = user.RolFederacion;

            try
            {
                _context.Usuarios.Remove(user);
                var result = await _context.SaveChangesAsync() > 0;

                if (result)
                {
                    await _auditService.RegistrarAccionAsync("DELETE_USER",
                        $"Usuario eliminado: '{username}' (Rol: {rol}, Id: {id})",
                        requesterUsername, "Auth");
                }

                return result;
            }
            catch (DbUpdateException)
            {
                throw new BadRequestException(
                    "No se pudo eliminar el usuario porque tiene registros asociados en el sistema.");
            }
        }

        private sealed record HandoffTicket(string Username, string Target);

        private static string HandoffCacheKey(string code) => $"auth-handoff:{code}";

        private static string NormalizeHandoffTarget(string? target)
        {
            var clean = (target ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(clean))
                return "sporttrack";
            if (clean is "sporttrack" or "sigdef")
                return clean;

            throw new BadRequestException("El destino del acceso directo no es válido.");
        }

        private async Task<Usuario?> LoadUserForSessionAsync(string username)
        {
            var cleanUsername = (username ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(cleanUsername))
                return null;

            return await _context.Usuarios
                .Include(u => u.Federacion)
                    .ThenInclude(f => f!.PlanSaaS)
                .Include(u => u.Club)
                    .ThenInclude(c => c!.Federacion)
                        .ThenInclude(f => f!.PlanSaaS)
                .Include(u => u.Club)
                    .ThenInclude(c => c!.PlanSaaS)
                .FirstOrDefaultAsync(u => u.Username == cleanUsername);
        }

        private async Task EnsureCanEnterSportTrackAsync(Usuario user)
        {
            if (!user.EstaActivo)
                throw new UnauthorizedException("Tu cuenta está bloqueada. Pedile al administrador que la habilite.");

            if (user.RolFederacion != "SuperAdmin" && (user.Club != null || user.Federacion != null))
            {
                var fedScope = user.Federacion ?? user.Club?.Federacion;
                bool activo = fedScope?.Activo ?? user.Club?.Activo ?? true;
                bool bloqueado = fedScope?.BloqueadaPorFaltaDePago ?? user.Club?.BloqueadoPorFaltaDePago ?? false;
                DateTime? vencimiento = fedScope?.FechaVencimientoPlan ?? user.Club?.FechaVencimientoPlan;

                if (!activo)
                    throw new UnauthorizedException("El acceso de tu federación está deshabilitado. Contactá al administrador del sistema.");
                if (bloqueado)
                    throw new UnauthorizedException("El acceso de tu federación está bloqueado por falta de pago. Regularizá la situación para volver a ingresar.");
                if (vencimiento.HasValue && vencimiento.Value.Date < DateTime.UtcNow.Date)
                    throw new UnauthorizedException("La suscripción de tu federación venció. Renová el plan desde el panel del SuperAdmin para volver a ingresar.");
            }

            var plan = await ResolvePlanForUserAsync(user);
            var planDto = plan != null ? PlanSaaSAccessHelper.FromEntity(plan) : null;
            if (user.RolFederacion != "SuperAdmin"
                && (user.Club != null || user.Federacion != null)
                && (planDto == null || !planDto.AccesoSportTrack))
            {
                var planNombre = planDto?.Nombre ?? "sin plan asignado";
                throw new BadRequestException(
                    $"Tu plan actual ({planNombre}) no incluye acceso a SportTrack. Necesitás un plan SportTrack o Pack Dúo.");
            }
        }

        private async Task EnsureCanEnterSigdefAsync(Usuario user)
        {
            if (!user.EstaActivo)
                throw new UnauthorizedException("Tu cuenta está bloqueada. Pedile al administrador que la habilite.");

            var rol = (user.RolFederacion ?? string.Empty).Trim();
            var puedeUsarSigdef = rol is "SuperAdmin" or "Admin" or "Federacion" or "Club";
            if (!puedeUsarSigdef)
                throw new BadRequestException("Tu usuario no tiene un panel en SIGDEF.");

            if (user.RolFederacion != "SuperAdmin" && (user.Club != null || user.Federacion != null))
            {
                var fedScope = user.Federacion ?? user.Club?.Federacion;
                bool activo = fedScope?.Activo ?? user.Club?.Activo ?? true;
                bool bloqueado = fedScope?.BloqueadaPorFaltaDePago ?? user.Club?.BloqueadoPorFaltaDePago ?? false;
                DateTime? vencimiento = fedScope?.FechaVencimientoPlan ?? user.Club?.FechaVencimientoPlan;

                if (!activo)
                    throw new UnauthorizedException("El acceso de tu federación está deshabilitado. Contactá al administrador del sistema.");
                if (bloqueado)
                    throw new UnauthorizedException("El acceso de tu federación está bloqueado por falta de pago. Regularizá la situación para volver a ingresar.");
                if (vencimiento.HasValue && vencimiento.Value.Date < DateTime.UtcNow.Date)
                    throw new UnauthorizedException("La suscripción de tu federación venció. Renová el plan desde el panel del SuperAdmin para volver a ingresar.");
            }

            var plan = await ResolvePlanForUserAsync(user);
            var planDto = plan != null ? PlanSaaSAccessHelper.FromEntity(plan) : null;
            if (user.RolFederacion != "SuperAdmin"
                && (user.Club != null || user.Federacion != null)
                && (planDto == null || !planDto.AccesoSigdef))
            {
                var planNombre = planDto?.Nombre ?? "sin plan asignado";
                throw new BadRequestException(
                    $"Tu plan actual ({planNombre}) no incluye acceso a SIGDEF. Necesitás un plan SIGDEF o Pack Dúo.");
            }
        }

        private async Task<AuthResponseDto> BuildSessionResponseAsync(Usuario user, string? clientApp)
        {
            var response = _mapper.Map<AuthResponseDto>(user);
            var planSaaSAsignado = await ResolvePlanForUserAsync(user);

            if (planSaaSAsignado != null)
                response.Plan = PlanSaaSAccessHelper.FromEntity(planSaaSAsignado);

            if (string.Equals(clientApp, "sigdef", StringComparison.OrdinalIgnoreCase)
                && user.RolFederacion != "SuperAdmin"
                && (user.Club != null || user.Federacion != null)
                && (response.Plan == null || !response.Plan.AccesoSigdef))
            {
                var planNombre = response.Plan?.Nombre ?? "sin plan asignado";
                throw new UnauthorizedException(
                    $"Tu plan actual ({planNombre}) no incluye acceso al sistema SIGDEF. Actualizá a un plan SIGDEF o Pack Dúo.");
            }

            if (string.Equals(clientApp, "sporttrack", StringComparison.OrdinalIgnoreCase)
                && user.RolFederacion != "SuperAdmin"
                && (user.Club != null || user.Federacion != null)
                && (response.Plan == null || !response.Plan.AccesoSportTrack))
            {
                var planNombre = response.Plan?.Nombre ?? "sin plan asignado";
                throw new UnauthorizedException(
                    $"Tu plan actual ({planNombre}) no incluye acceso al sistema SportTrack. Actualizá a un plan SportTrack o Pack Dúo.");
            }

            if (user.Federacion != null)
            {
                response.FechaVencimientoPlan = user.Federacion.FechaVencimientoPlan;
            }
            else if (user.Club?.Federacion != null)
            {
                response.FechaVencimientoPlan = user.Club.Federacion.FechaVencimientoPlan;
                response.FrecuenciaPago = user.Club.FrecuenciaPago;
            }
            else if (user.Club != null)
            {
                response.FrecuenciaPago = user.Club.FrecuenciaPago;
                response.FechaVencimientoPlan = user.Club.FechaVencimientoPlan;
            }

            response.Token = _tokenService.CreateToken(user);
            return response;
        }

        /// <summary>
        /// Plan SaaS siempre vive en la federación.
        /// Admin → plan de su federación. Club → plan de la federación a la que pertenece.
        /// </summary>
        private async Task<PlanSaaS?> ResolvePlanForUserAsync(Usuario user)
        {
            int? federacionId = user.IdFederacion
                ?? user.Federacion?.IdFederacion
                ?? user.Club?.IdFederacion;

            if (!federacionId.HasValue && user.IdClub.HasValue)
            {
                var club = user.Club ?? await _context.Clubes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.IdClub == user.IdClub.Value);
                federacionId = club?.IdFederacion;
            }

            if (!federacionId.HasValue)
                return null;

            var fed = (user.Federacion?.IdFederacion == federacionId.Value ? user.Federacion : null)
                ?? (user.Club?.Federacion?.IdFederacion == federacionId.Value ? user.Club.Federacion : null)
                ?? await _context.Federaciones
                    .Include(f => f.PlanSaaS)
                    .FirstOrDefaultAsync(f => f.IdFederacion == federacionId.Value);

            if (fed?.PlanSaaS != null)
                return fed.PlanSaaS;

            if (fed?.PlanSaaSId is int planId)
                return await _context.PlanesSaaS.FindAsync(planId);

            return null;
        }
    }
}
