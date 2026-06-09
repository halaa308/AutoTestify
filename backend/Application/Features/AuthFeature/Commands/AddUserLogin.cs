using Application.Features.UserFeature.Dtos;
using Application.Interfaces.Identity;
using Application.Setting;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Application.Features.UserFeature.Commands
{
   public record AddUserLogin(string Email, string Password) : IRequest<ResponseHttp>
// la commande du login — reçoit email + password depuis Angular
// IRequest<ResponseHttp> = MediatR, elle retourne toujours un ResponseHttp
{
    public class AddUserLoginHandler : IRequestHandler<AddUserLogin, ResponseHttp>
    // le handler = celui qui exécute la commande
    // IRequestHandler<AddUserLogin, ResponseHttp> = "je traite AddUserLogin et retourne ResponseHttp"
    {
        private readonly IUserRepository _userRepository;
        // pour accéder à la DB (chercher le user, le mettre à jour)

        private readonly IConfiguration _configuration;
        // pour lire les valeurs de appsettings.json (clé JWT, durée d'expiration...)

        public AddUserLoginHandler(IUserRepository userRepository, IConfiguration configuration)
        // constructeur — reçoit les deux par injection de dépendance automatiquement
        {
            _userRepository = userRepository;
            _configuration = configuration;
        }

        public async Task<ResponseHttp> Handle(AddUserLogin request, CancellationToken cancellationToken)
        // méthode principale exécutée quand Angular appelle POST /api/Auth/login
        {
            try
            {
                var user = await _userRepository.GetByEmailAsync(request.Email);
                // cherche le user en DB par son email

                if (user == null)
                    return new ResponseHttp
                    {
                        FailMessages = "Email ou mot de passe invalide.",
                        Status = StatusCodes.Status401Unauthorized
                    };
                // si aucun user trouvé → 401, on ne dit pas "email inexistant"
                // pour ne pas donner d'info à un attaquant

                if (!user.IsActive)
                    return new ResponseHttp
                    {
                        FailMessages = "Please verify your email address before logging in.",
                        Status = StatusCodes.Status403Forbidden
                    };
                // si le user n'a pas encore vérifié son email → 403, connexion refusée

                if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                    return new ResponseHttp
                    {
                        FailMessages = "Email ou mot de passe invalide.",
                        Status = StatusCodes.Status401Unauthorized
                    };
                // compare le mot de passe tapé avec le hash stocké en DB
                // si ça ne correspond pas → 401
                // même message que "user == null" pour ne pas donner d'info

                var roleName = user.UserRoles.FirstOrDefault()?.Role?.Name ?? "Viewer";
                // récupère le nom du rôle du user (ex: "Admin", "Viewer")
                // ?? "Viewer" = si pas de rôle trouvé, on met "Viewer" par défaut

                var claims = new[]
                {
                    new Claim(ClaimTypes.Name, user.Email),
                    // met l'email dans le JWT
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    // met l'Id du user dans le JWT
                    new Claim(ClaimTypes.Role, roleName)
                    // met le rôle dans le JWT — évite une requête DB à chaque endpoint
                };

                var key = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!));
                // lit la clé secrète depuis appsettings.json et la convertit en bytes
                // cette clé sert à signer le JWT pour qu'on ne puisse pas le falsifier

                var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
                // définit l'algorithme de signature : HMAC-SHA256

                var expirationMinutes = int.TryParse(
                    _configuration["Jwt:AccessTokenExpirationMinutes"], out var mins) ? mins : 60;
                // lit la durée d'expiration depuis appsettings.json
                // si la valeur n'existe pas ou n'est pas un nombre → 60 minutes par défaut

                var token = new JwtSecurityToken(
                    issuer: _configuration["Jwt:Issuer"],
                    // qui a émis le token (ton serveur)
                    audience: _configuration["Jwt:Audience"],
                    // pour qui est ce token (ton frontend Angular)
                    claims: claims,
                    // les infos qu'on met dedans (email, id, rôle)
                    expires: DateTime.UtcNow.AddMinutes(expirationMinutes),
                    // date d'expiration du token
                    signingCredentials: creds
                    // signature pour garantir que personne n'a modifié le token
                );

                var tokenString = new JwtSecurityTokenHandler().WriteToken(token);
                // convertit l'objet token en string JWT (ex: "eyJhbGci...")
                // c'est ce string qu'Angular va stocker et envoyer dans chaque requête

                var refreshToken = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                // génère un refresh token aléatoire — deux Guid concaténés = 64 caractères
                // ce token servira à renouveler le JWT quand il expire

                var hashedRefresh = Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(refreshToken)));
                // hash le refresh token avec SHA256 avant de le stocker en DB
                // si quelqu'un vole la DB, il ne peut pas utiliser le refresh token

                var refreshExpiryDays = int.TryParse(
                    _configuration["Jwt:RefreshTokenExpirationDays"], out var days) ? days : 7;
                // lit la durée d'expiration du refresh token depuis appsettings.json
                // par défaut 7 jours

                user.RefreshToken = hashedRefresh;
                // sauvegarde le hash du refresh token dans l'objet user

                user.RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(refreshExpiryDays);
                // sauvegarde la date d'expiration du refresh token

                await _userRepository.UpdateAsync(user);
                // envoie le UPDATE en DB pour sauvegarder le refresh token

                return new ResponseHttp
                {
                    Resultat = new
                    {
                        user = UserDTO.FromEntity(user),
                        // le user sans PasswordHash ni RefreshToken — version propre
                        token = tokenString,
                        // le JWT à envoyer dans chaque requête
                        refreshToken = refreshToken
                        // le refresh token en clair — Angular le stocke pour renouveler le JWT
                        // on envoie la version en clair, pas le hash
                    },
                    Status = StatusCodes.Status200OK
                };
            }
            catch (Exception ex)
            {
                return new ResponseHttp
                {
                    FailMessages = ex.Message,
                    Status = StatusCodes.Status400BadRequest
                };
                // si une erreur inattendue arrive → 400 avec le message d'erreur
            }
        }
    }
}