# ── Stage 1: Build ────────────────────────────────────────────────────────
# Image complète avec le SDK .NET 8 — nécessaire pour compiler
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build

# Dossier de travail dans le conteneur
WORKDIR /src

# Copie uniquement les .csproj en premier — optimisation du cache Docker :
# si les dépendances n'ont pas changé, le restore n'est pas rejoué
COPY API/API.csproj         API/
COPY Application/Application.csproj Application/
COPY Domain/Domain.csproj   Domain/
COPY Persistance/Persistance.csproj Persistance/

# Télécharge les dépendances NuGet
RUN dotnet restore API/API.csproj

# Copie tout le code source maintenant que les dépendances sont en cache
COPY . .
# Compile et publie en mode Release — --no-restore évite un double téléchargement
RUN dotnet publish API/API.csproj -c Release -o /app/publish --no-restore

# ── Stage 2: Runtime ──────────────────────────────────────────────────────
# Image légère sans SDK (~200 MB de moins) — contient uniquement l'ASP.NET runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0

# Dossier de travail dans le conteneur final
WORKDIR /app

# Récupère uniquement les binaires publiés depuis le stage 1 — le code source ne part pas en prod
COPY --from=build /app/publish .

# Port exposé par l'API (doit correspondre à ASPNETCORE_URLS dans docker-compose)
EXPOSE 5288

# Commande de démarrage de l'API
ENTRYPOINT ["dotnet", "API.dll"]