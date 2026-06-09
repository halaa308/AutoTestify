
//Réserver certaines pages aux administrateurs.




import { inject } from '@angular/core';
import { Router, CanActivateFn } from '@angular/router';
import { AuthService } from '../services/auth.service';
import { map } from 'rxjs/operators';

/**
 * AdminGuard
 * ----------
 * Vérifie que l'utilisateur est authentifié.
 * Prévu pour vérifier également le rôle Admin.
 */
export const adminGuard: CanActivateFn = (route, state) => {

  const authService = inject(AuthService);
  const router = inject(Router);

  return authService.isAuthenticated$.pipe(

    map(isAuthenticated => {

      // Vérification de la connexion
      // et de la validité du token
      if (!isAuthenticated || authService.isTokenExpired()) {

        // Redirection vers Login
        router.navigate(['/login']);
        return false;
      }

      /**
       * Vérification du rôle Admin
       * non encore implémentée.
       *
       * Exemple futur :
       *
       * if (!authService.hasRole('Admin')) {
       *   return false;
       * }
       */

      return true;
    })
  );
};