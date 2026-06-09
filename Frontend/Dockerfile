# ── Stage 1: Build ────────────────────────────────────────────────────────
# Image Node 20 alpine — légère, suffisante pour compiler Angular
FROM node:20-alpine AS build

# Dossier de travail dans le conteneur
WORKDIR /app

# Copie uniquement les fichiers de dépendances en premier — optimisation cache :
# npm install n'est rejoué que si package.json ou package-lock.json changent
COPY package.json package-lock.json ./
# Installation propre des dépendances (plus strict que npm install)
RUN npm ci --legacy-peer-deps

# Copie le reste du code source maintenant que les dépendances sont en cache
COPY . .
# Compile l'application Angular en mode production (minification, tree-shaking)
RUN npm run build -- --configuration production

# ── Stage 2: Serve ────────────────────────────────────────────────────────
# Image nginx ultra-légère (~20 MB) — sert les fichiers statiques compilés
FROM nginx:1.27-alpine

# Supprime la page par défaut de nginx pour la remplacer par l'app Angular
RUN rm -rf /usr/share/nginx/html/*

# Récupère uniquement le build Angular depuis le stage 1 — pas de Node en prod
# Angular 17+ génère les fichiers dans dist/<projectName>/browser
COPY --from=build /app/dist/frontend/browser /usr/share/nginx/html

# Remplace la config nginx par défaut par la nôtre (proxy API, routes Angular)
COPY nginx.conf /etc/nginx/conf.d/default.conf

# Port HTTP standard
EXPOSE 80

# Lance nginx en mode foreground — nécessaire pour que Docker détecte l'arrêt du process
CMD ["nginx", "-g", "daemon off;"]