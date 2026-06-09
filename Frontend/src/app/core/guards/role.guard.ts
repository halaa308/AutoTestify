//Contrôle d'accès basé sur le rôle.



import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

/**
 * RoleGuard
 * ----------
 * Vérifie que l'utilisateur possède
 * le rôle Admin.
 */
export const roleGuard: CanActivateFn = () => {

  const authService = inject(AuthService);
  const router = inject(Router);

  // Vérification du rôle
  if (authService.hasRole('Admin')) {
    return true;
  }

  // Accès refusé
  return router.parseUrl('/dashboard');
};