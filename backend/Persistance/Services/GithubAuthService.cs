using System.Text.Json;
using Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Persistance.Services
{
    public class GithubAuthService : IGithubAuthService
// implémente IGithubAuthService — contient la méthode pour récupérer le profil GitHub
{
    private readonly HttpClient _http;
    // pour faire des appels HTTP vers l'API GitHub

    private readonly IConfiguration _config;
    // pour lire client_id et client_secret depuis appsettings.json

    public GithubAuthService(HttpClient http, IConfiguration config)
    // reçoit les deux par injection de dépendance
    {
        _http = http;
        _config = config;
    }

    public async Task<OAuthUserInfo?> GetUserFromCodeAsync(string code, string redirectUri)
    // reçoit le code envoyé par Angular et retourne le profil GitHub
    {
        // ======= ÉTAPE 1 : échanger le code contre un access_token =======

        var tokenPayload = new Dictionary<string, string>
        {
            { "code",          code },
            // le code temporaire reçu depuis Angular

            { "client_id",     _config["OAuth:Github:ClientId"]! },
            // identifiant de notre app GitHub — lu depuis appsettings.json

            { "client_secret", _config["OAuth:Github:ClientSecret"]! },
            // clé secrète de notre app GitHub — lu depuis appsettings.json

            { "redirect_uri",  redirectUri }
            // l'URL vers laquelle GitHub redirige après connexion
        };

        var tokenRequest = new HttpRequestMessage(HttpMethod.Post,
            "https://github.com/login/oauth/access_token");
        // prépare la requête POST vers GitHub

        tokenRequest.Content = new FormUrlEncodedContent(tokenPayload);
        // met le payload dans le corps de la requête

        tokenRequest.Headers.Add("Accept", "application/json");
        // dit à GitHub de répondre en JSON

        var tokenResponse = await _http.SendAsync(tokenRequest);
        // envoie la requête à GitHub

        if (!tokenResponse.IsSuccessStatusCode) return null;
        // si GitHub répond avec une erreur → on retourne null

        var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
        // lit la réponse de GitHub en string

        var tokenData = JsonDocument.Parse(tokenJson).RootElement;
        // parse le JSON pour pouvoir lire les propriétés

        if (!tokenData.TryGetProperty("access_token", out var accessTokenEl))
            return null;
        // si pas d'access_token dans la réponse → quelque chose a mal tourné → null

        var accessToken = accessTokenEl.GetString();
        // extrait la valeur de l'access_token

        // ======= ÉTAPE 2 : récupérer le profil utilisateur =======

        var profileRequest = new HttpRequestMessage(HttpMethod.Get,
            "https://api.github.com/user");
        // prépare la requête GET vers l'API GitHub

        profileRequest.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        // ajoute l'access_token dans le header pour s'authentifier

        profileRequest.Headers.Add("User-Agent", "AutoTestify");
        // GitHub exige un User-Agent sinon il refuse la requête

        var profileResponse = await _http.SendAsync(profileRequest);
        // envoie la requête à GitHub

        if (!profileResponse.IsSuccessStatusCode) return null;
        // si erreur → null

        var profileJson = await profileResponse.Content.ReadAsStringAsync();
        var profile = JsonDocument.Parse(profileJson).RootElement;
        // parse le profil JSON retourné par GitHub

        // ======= ÉTAPE 3 : récupérer l'email =======

        var email = profile.TryGetProperty("email", out var emailEl)
            ? emailEl.GetString() ?? "" : "";
        // essaie de lire l'email depuis le profil
        // GitHub peut retourner null si l'email est privé

        if (string.IsNullOrEmpty(email))
        // si l'email est vide → l'user a mis son email en privé sur GitHub
        {
            var emailRequest = new HttpRequestMessage(HttpMethod.Get,
                "https://api.github.com/user/emails");
            // fait un deuxième appel vers /user/emails pour récupérer les emails

            emailRequest.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            emailRequest.Headers.Add("User-Agent", "AutoTestify");
            // même headers que la requête profil

            var emailResponse = await _http.SendAsync(emailRequest);

            if (emailResponse.IsSuccessStatusCode)
            {
                var emailJson = await emailResponse.Content.ReadAsStringAsync();
                var emailArray = JsonDocument.Parse(emailJson).RootElement;

                foreach (var e in emailArray.EnumerateArray())
                // boucle sur la liste des emails de l'utilisateur
                {
                    if (e.TryGetProperty("primary", out var primary) &&
                        primary.GetBoolean() &&
                        e.TryGetProperty("email", out var emailProp))
                    // cherche l'email marqué primary: true — c'est l'email principal
                    {
                        email = emailProp.GetString() ?? "";
                        break;
                        // on a trouvé l'email principal → on arrête la boucle
                    }
                }
            }
        }

        // ======= ÉTAPE 4 : parser le nom =======

        var fullName = profile.TryGetProperty("name", out var nameEl)
            ? nameEl.GetString() ?? "" : "";
        // lit le nom complet — GitHub retourne un seul champ "name"
        // contrairement à Google qui retourne given_name et family_name séparés

        var nameParts = fullName.Split(' ', 2);
        // découpe "Mohamed Ali" en ["Mohamed", "Ali"]
        // le 2 limite à 2 parties maximum

        var firstName = nameParts.Length > 0 ? nameParts[0] : "";
        // première partie = prénom
        var lastName  = nameParts.Length > 1 ? nameParts[1] : "";
        // deuxième partie = nom — vide si l'user n'a qu'un seul mot dans son nom

        var providerId = profile.TryGetProperty("id", out var idEl)
            ? idEl.GetInt64().ToString() : "";
        // récupère l'identifiant GitHub de l'utilisateur

        return new OAuthUserInfo
        {
            Email      = email,
            FirstName  = firstName,
            LastName   = lastName,
            ProviderId = providerId
        };
        // retourne le profil complet — utilisé dans AddGithubCallback pour créer ou connecter le user
    }
  }
}