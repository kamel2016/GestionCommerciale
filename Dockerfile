# Image de l'application GestionCommerciale (S19).
# Construction : docker build -t gestioncommerciale .
# Variables à donner au conteneur (jamais dans ce fichier) : voir docs/exploitation/installation.md, partie « Docker / Render ».

# --- Étape 1 : compilation et publication de l'APPLICATION SEULE (le projet de tests n'entre pas dans l'image) ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY GestionCommerciale/GestionCommerciale.csproj GestionCommerciale/
RUN dotnet restore GestionCommerciale/GestionCommerciale.csproj
COPY GestionCommerciale/ GestionCommerciale/
# S25 : scripts SQL relus, embarqués dans l'application pour initialiser une base vide (Render).
COPY docs/migration-postgresql-initiale.sql docs/
COPY docs/migrations/ docs/migrations/
RUN dotnet publish GestionCommerciale/GestionCommerciale.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# --- Étape 2 : image d'exécution ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
# Aucun paquet système à ajouter : QuestPDF embarque ses polices (Lato) dans les PDF [vérifié : facture produite dans ce conteneur].
WORKDIR /app
COPY --from=build /app/publish .

# Réglages par défaut, modifiables au lancement :
# - port 8080 (celui des images .NET 8 ; un hébergeur peut en imposer un autre par la variable PORT) ;
# - environnement Production ;
# - fuseau horaire de la Tunisie pour les dates des documents.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    TZ=Africa/Tunis
EXPOSE 8080

# Compte sans droits d'administration, fourni par l'image .NET.
USER app
# Contrôle de santé : l'adresse /sante répond « ok » si l'application et sa base répondent (à déclarer chez l'hébergeur).
ENTRYPOINT ["dotnet", "GestionCommerciale.dll"]
