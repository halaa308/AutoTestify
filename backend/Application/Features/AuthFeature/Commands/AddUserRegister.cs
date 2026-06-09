public record AddUserRegister(
    string FirstName,
    string LastName,
    string Email,
    string Password) : IRequest<ResponseHttp>
// la commande du register — reçoit les 4 champs du formulaire d'inscription depuis Angular
// IRequest<ResponseHttp> = retourne toujours un ResponseHttp
{
    public class AddUserRegisterHandler : IRequestHandler<AddUserRegister, ResponseHttp>
    // le handler qui exécute la commande
    {
        private readonly IUserRepository _userRepository;
        // pour accéder à la DB (vérifier si email existe, créer le user)

        private readonly IEmailService _emailService;
        // pour envoyer l'email de vérification après le register

        public AddUserRegisterHandler(IUserRepository userRepository, IEmailService emailService)
        // reçoit les deux par injection de dépendance automatiquement
        {
            _userRepository = userRepository;
            _emailService = emailService;
        }

        public async Task<ResponseHttp> Handle(AddUserRegister request, CancellationToken cancellationToken)
        // méthode principale exécutée quand Angular appelle POST /api/Auth/register
        {
            try
            {
                if (request is null)
                    return new ResponseHttp
                    {
                        FailMessages = "Requête invalide.",
                        Status = StatusCodes.Status400BadRequest
                    };
                // sécurité de base — si la requête est complètement vide → 400

                if (string.IsNullOrWhiteSpace(request.Email))
                    return new ResponseHttp
                    {
                        FailMessages = "L'adresse e-mail est requise.",
                        Status = StatusCodes.Status400BadRequest
                    };
                // si l'email est vide ou juste des espaces → 400

                if (string.IsNullOrWhiteSpace(request.Password))
                    return new ResponseHttp
                    {
                        FailMessages = "Le mot de passe est requis.",
                        Status = StatusCodes.Status400BadRequest
                    };
                // si le mot de passe est vide → 400

                if (await _userRepository.ExistsAsync(request.Email))
                    return new ResponseHttp
                    {
                        FailMessages = "Un utilisateur avec cet email existe déjà.",
                        Status = StatusCodes.Status400BadRequest
                    };
                // va vérifier en DB si cet email est déjà utilisé
                // si oui → 400, on ne peut pas créer deux comptes avec le même email

                var verificationToken = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                // génère un token aléatoire unique — deux Guid concaténés = 64 caractères
                // ce token sera envoyé par email pour que l'user confirme son compte

                var user = new User
                {
                    Id = Guid.NewGuid(),
                    // génère un nouvel identifiant unique pour ce user

                    FirstName = request.FirstName,
                    LastName = request.LastName,
                    Email = request.Email,
                    // copie les infos du formulaire dans l'objet User

                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                    // hash le mot de passe avec BCrypt avant de le stocker
                    // on ne stocke JAMAIS le mot de passe en clair

                    IsActive = false,
                    // le compte est désactivé par défaut
                    // il ne peut pas se connecter tant qu'il n'a pas vérifié son email

                    EmailVerificationToken = verificationToken,
                    // stocke le token de vérification dans le user

                    EmailVerificationTokenExpiry = DateTime.UtcNow.AddHours(24)
                    // le token expire dans 24h — après, le lien de vérification ne marche plus
                };

                await _userRepository.CreateWithDefaultRoleAsync(user);
                // insère le user en DB ET lui assigne le rôle "Viewer" automatiquement

                _ = Task.Run(async () =>
                {
                    try { await _emailService.SendVerificationEmailAsync(request.Email, verificationToken); }
                    catch { /* Log silently in production */ }
                }, CancellationToken.None);
                // envoie l'email de vérification en arrière-plan (fire and forget)
                // le _ = veut dire "on ignore le résultat, on n'attend pas"
                // si l'envoi d'email échoue, le register n'échoue pas pour autant
                // l'user est déjà créé en DB, il pourra redemander l'email plus tard

                return new ResponseHttp
                {
                    Resultat = "Registration successful! Please check your email to verify your account.",
                    Status = StatusCodes.Status200OK
                };
                // tout s'est bien passé → 200 avec un message de succès
                // on ne retourne pas de JWT ici — l'user doit d'abord vérifier son email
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