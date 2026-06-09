//Protéger les pages nécessitant une authentification.



import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

/**
 * AuthGuard
 * ----------
 * Vérifie que l'utilisateur est connecté
 * et que son token JWT est encore valide.
 */
export const authGuard: CanActivateFn = (route, state) => {

  // Injection des dépendances
  const authService = inject(AuthService);
  const router = inject(Router);

  // Récupération du token JWT stocké localement
  const token = authService.getAccessToken();

  // Vérification de son expiration
  const expired = authService.isTokenExpired();

  // Si un token existe et qu'il est valide
  if (token && !expired) {
    return true; // accès autorisé
  }

  // Sinon redirection vers la page de connexion
  return router.parseUrl('/auth/login');
};