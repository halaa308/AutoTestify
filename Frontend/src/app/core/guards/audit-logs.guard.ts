//Sécuriser les journaux d'audit.



import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

/**
 * AuditLogsGuard
 * ----------------
 * Autorise uniquement les utilisateurs
 * ayant la permission de consulter
 * les journaux d'audit.
 */
export const auditLogsGuard: CanActivateFn = () => {

  const authService = inject(AuthService);
  const router = inject(Router);

  // Vérification de la permission
  if (authService.canViewAuditLogs()) {
    return true;
  }

  // Redirection si accès interdit
  return router.parseUrl('/dashboard');
};