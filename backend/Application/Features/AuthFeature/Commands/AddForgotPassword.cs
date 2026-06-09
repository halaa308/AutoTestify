using Application.Interfaces;
using Application.Interfaces.Identity;
using Application.Setting;
using Domain.Common;
using MediatR;
using Microsoft.AspNetCore.Http;
using System.Security.Cryptography;

namespace Application.Features.AuthFeature.Commands
{
    public record AddForgotPassword(string Email) : IRequest<ResponseHttp>
// la commande "mot de passe oublié" — reçoit juste l'email depuis Angular
{
    public class AddForgotPasswordHandler : IRequestHandler<AddForgotPassword, ResponseHttp>
    // le handler qui exécute la commande
    {
        private readonly IUserRepository _userRepository;
        // pour chercher le user en DB et sauvegarder le token

        private readonly IEmailService _emailService;
        // pour envoyer l'email avec le lien de reset

        public AddForgotPasswordHandler(
            IUserRepository userRepository,
            IEmailService emailService)
        // reçoit les deux par injection de dépendance
        {
            _userRepository = userRepository;
            _emailService = emailService;
        }

        public async Task<ResponseHttp> Handle(AddForgotPassword request, CancellationToken cancellationToken)
        // méthode principale exécutée quand Angular appelle POST /api/Auth/forgot-password
        {
            var user = await _userRepository.GetByEmailAsync(request.Email);
            // cherche le user en DB par son email

            if (user == null || !user.IsActive)
                return new ResponseHttp
                {
                    Status = StatusCodes.Status404NotFound,
                    FailMessages = "No account found with this email address."
                };
            // si le user n'existe pas OU son compte est désactivé → 404
            // on vérifie IsActive aussi — pas de reset pour un compte non vérifié

            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            // génère 64 bytes aléatoires cryptographiquement sécurisés
            // les convertit en Base64 → string difficile à deviner
            // plus sécurisé que Guid car vraiment aléatoire

            user.PasswordResetToken = token;
            // stocke le token dans l'objet user

            user.PasswordResetTokenExpiry = DateTime.UtcNow.AddHours(1);
            // le token expire dans 1h — après, le lien de reset ne marche plus

            await _userRepository.UpdateAsync(user);
            // sauvegarde le token et sa date d'expiration en DB

            await _emailService.SendPasswordResetEmailAsync(user.Email, token);
            // envoie l'email avec le lien de reset qui contient le token
            // contrairement au register, ici on ATTEND que l'email soit envoyé
            // pas de fire and forget — si l'email échoue, on veut le savoir

            return new ResponseHttp
            {
                Status = StatusCodes.Status200OK,
                Resultat = "If this email exists, a reset link has been sent."
            };
            // message volontairement vague — on ne dit pas si l'email existe ou non
            // sécurité : un attaquant ne peut pas savoir quels emails sont enregistrés
        }
    }
  }
}
