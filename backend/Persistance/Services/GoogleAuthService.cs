using System.Net.Http.Json;
using System.Text.Json;
using Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Services
{
    public class GoogleAuthService : IGoogleAuthService
// même principe que GitHub mais Google est plus simple
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public GoogleAuthService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public async Task<OAuthUserInfo?> GetUserFromCodeAsync(string code, string redirectUri)
    {
        // ======= ÉTAPE 1 : échanger le code contre un access_token =======

        var tokenResponse = await _http.PostAsJsonAsync(
            "https://oauth2.googleapis.com/token",
            new
            {
                code,
                client_id     = _config["OAuth:Google:ClientId"],
                client_secret = _config["OAuth:Google:ClientSecret"],
                redirect_uri  = redirectUri,
                grant_type    = "authorization_code"
                // dit à Google qu'on échange un code contre un token
            }
        );
        // envoie le code à Google et récupère un access_token en retour

        if (!tokenResponse.IsSuccessStatusCode) return null;
        // si Google répond avec une erreur → null

        var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
        var tokenData = JsonDocument.Parse(tokenJson).RootElement;

        if (!tokenData.TryGetProperty("access_token", out var accessTokenEl))
            return null;
        // si pas d'access_token dans la réponse → null

        var accessToken = accessTokenEl.GetString();
        // extrait l'access_token

        // ======= ÉTAPE 2 : récupérer le profil utilisateur =======

        var profileRequest = new HttpRequestMessage(HttpMethod.Get,
            "https://www.googleapis.com/oauth2/v2/userinfo");
        // prépare la requête vers l'API Google

        profileRequest.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        // ajoute l'access_token dans le header

        var profileResponse = await _http.SendAsync(profileRequest);
        if (!profileResponse.IsSuccessStatusCode) return null;

        var profileJson = await profileResponse.Content.ReadAsStringAsync();
        var profile = JsonDocument.Parse(profileJson).RootElement;
        // parse le profil JSON retourné par Google

        return new OAuthUserInfo
        {
            Email      = profile.GetProperty("email").GetString() ?? "",
            // Google retourne toujours l'email — pas besoin d'appel supplémentaire

            FirstName  = profile.TryGetProperty("given_name", out var fn)
                            ? fn.GetString() ?? "" : "",
            // Google retourne le prénom directement dans given_name

            LastName   = profile.TryGetProperty("family_name", out var ln)
                            ? ln.GetString() ?? "" : "",
            // Google retourne le nom directement dans family_name
            // pas besoin de Split comme GitHub

            ProviderId = profile.GetProperty("id").GetString() ?? ""
            // identifiant Google de l'utilisateur
        };
    }
  }
}