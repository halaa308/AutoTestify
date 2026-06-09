using Application.Interfaces;
using Domain.Common;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Infrastructure.Services
{
    public class EmailService : IEmailService
// implémente IEmailService — contient les deux méthodes d'envoi d'email
{
    private readonly EmailSettings _settings;
    // contient les infos SMTP : host, port, email expéditeur, mot de passe...

    public EmailService(IOptions<EmailSettings> settings)
    // reçoit la config email depuis appsettings.json par injection de dépendance
    {
        _settings = settings.Value;
        // .Value extrait l'objet EmailSettings depuis le wrapper IOptions
    }

    public async Task SendPasswordResetEmailAsync(string toEmail, string resetToken)
    // envoie l'email de reset mot de passe
    {
        var encodedToken = Uri.EscapeDataString(resetToken);
        // encode le token pour l'URL — ex: "+" devient "%2B" sinon le token est corrompu

        var resetLink = $"{_settings.FrontendBaseUrl}/auth/reset-password?token={encodedToken}";
        // construit le lien complet que l'user va cliquer dans son email

        var message = new MimeMessage();
        // crée un nouvel email vide

        message.From.Add(new MailboxAddress(_settings.SenderName, _settings.SenderEmail));
        // définit l'expéditeur : nom + email

        message.To.Add(MailboxAddress.Parse(toEmail));
        // définit le destinataire

        message.Subject = "Reset your AutoTestify password";
        // sujet de l'email

        message.Body = new TextPart("html")
        {
            Text = $@"
            <div style='font-family:sans-serif;max-width:500px;margin:auto;padding:24px;'>
                <h2 style='color:#6366f1;'>Password Reset Request</h2>
                <p>We received a request to reset your password for your AutoTestify account.</p>
                <p>Click the button below to set a new password.
                   This link expires in <strong>1 hour</strong>.</p>
                <a href='{resetLink}'
                   style='display:inline-block;padding:12px 28px;background:#6366f1;color:#fff;
                          border-radius:8px;text-decoration:none;font-weight:bold;margin:20px 0;'>
                    Reset Password
                </a>
                <p style='color:#64748b;font-size:.875rem;'>
                    If you didn't request this, you can safely ignore this email.
                </p>
                <hr style='border:none;border-top:1px solid #e2e8f0;margin:24px 0;'/>
                <small style='color:#94a3b8;'>AutoTestify — Precision Architect Automation</small>
            </div>"
        };
        // corps de l'email en HTML avec le bouton et le lien de reset
        // expire dans 1h comme défini dans AddForgotPassword

        using var smtp = new SmtpClient();
        // crée le client SMTP — using = fermé automatiquement après utilisation

        await smtp.ConnectAsync(_settings.SmtpHost, _settings.SmtpPort, SecureSocketOptions.StartTls);
        // se connecte au serveur SMTP avec chiffrement StartTLS

        await smtp.AuthenticateAsync(_settings.SenderEmail, _settings.Password);
        // s'authentifie avec l'email et mot de passe de l'expéditeur

        await smtp.SendAsync(message);
        // envoie l'email

        await smtp.DisconnectAsync(true);
        // se déconnecte proprement du serveur SMTP
    }

    public async Task SendVerificationEmailAsync(string toEmail, string verificationToken)
    // envoie l'email de vérification après register
    {
        var encodedToken = Uri.EscapeDataString(verificationToken);
        // encode le token pour l'URL

        var verifyLink = $"{_settings.FrontendBaseUrl}/auth/verify-email-confirm?token={encodedToken}";
        // construit le lien de vérification que l'user va cliquer

        var message = new MimeMessage();
        // crée un nouvel email vide

        message.From.Add(new MailboxAddress(_settings.SenderName, _settings.SenderEmail));
        // définit l'expéditeur

        message.To.Add(MailboxAddress.Parse(toEmail));
        // définit le destinataire

        message.Subject = "Verify your AutoTestify email address";
        // sujet de l'email

        message.Body = new TextPart("html")
        {
            Text = $@"
            <div style='font-family:sans-serif;max-width:500px;margin:auto;padding:24px;'>
                <h2 style='color:#6366f1;'>Verify your email address</h2>
                <p>Thanks for signing up for AutoTestify! Please confirm your email address
                   to activate your account.</p>
                <p>Click the button below. This link expires in <strong>24 hours</strong>.</p>
                <a href='{verifyLink}'
                   style='display:inline-block;padding:12px 28px;background:#6366f1;color:#fff;
                          border-radius:8px;text-decoration:none;font-weight:bold;margin:20px 0;'>
                    Verify Email
                </a>
                <p style='color:#64748b;font-size:.875rem;'>
                    If you didn't create an account, you can safely ignore this email.
                </p>
                <hr style='border:none;border-top:1px solid #e2e8f0;margin:24px 0;'/>
                <small style='color:#94a3b8;'>AutoTestify — Precision Architect Automation</small>
            </div>"
        };
        // corps HTML avec le bouton de vérification — expire dans 24h

        using var smtp = new SmtpClient();
        // crée le client SMTP

        await smtp.ConnectAsync(_settings.SmtpHost, _settings.SmtpPort, SecureSocketOptions.StartTls);
        // se connecte au serveur SMTP avec chiffrement StartTLS

        await smtp.AuthenticateAsync(_settings.SenderEmail, _settings.Password);
        // s'authentifie avec l'email et mot de passe de l'expéditeur

        await smtp.SendAsync(message);
        // envoie l'email

        await smtp.DisconnectAsync(true);
        // se déconnecte proprement du serveur SMTP
    }
  }
}