import { Injectable, inject } from '@angular/core';
import { Observable, map, forkJoin, of, catchError } from 'rxjs';
import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import {
  DashboardData,
  DashboardSummary,
  DashboardSummaryDto,
  ExecutionTrend,
  ExecutionTrendsDto,
  ProjectStatisticsDto,
  TestDistribution,
  RecentActivity,
  AIAlert,
  GlobalStatus,
  PagedAuditLogsResponse
} from '../models/dashboard.model';

@Injectable({
  providedIn: 'root'
  // ce service est créé une seule fois et disponible partout dans l'app
})
export class DashboardService {
  private authService = inject(AuthService);
  // pour accéder à l'utilisateur connecté (son id, son nom, son email...)

  constructor(private apiService: ApiService) { }
  // apiService = l'outil qui fait tous les appels HTTP vers le backend C#

  // ============================================================
  // APPELS API → C#
  // ============================================================

  getActiveProjects(): Observable<{ id: string; name: string }[]> {
  // récupère la liste des projets actifs de l'utilisateur connecté
    const userId = this.authService.getCurrentUserId();
    // récupère l'id de l'utilisateur connecté depuis le token JWT

    if (!userId) {
      return of([]);
      // si personne n'est connecté → retourne liste vide sans appeler le backend
    }

    return this.apiService.get<any>('projet', {
      userId: userId,
      pageNumber: 1,
      pageSize: 100
      // demande les 100 premiers projets de cet utilisateur
    }).pipe(
      map(response => {
        const projects = response.resultat.items || [];
        // récupère la liste des projets dans la réponse (ou liste vide si null)

        return projects
          .filter((p: any) => p.isActive && !p.isDeleted)
          // garde seulement les projets actifs et non supprimés

          .map((p: any) => ({
            id: p.id,
            name: p.name
            // retourne seulement id et nom — on n'a pas besoin du reste
          }));
      }),
      catchError(error => {
        console.error('Error fetching projects:', error);
        return of([]);
        // si erreur réseau → retourne liste vide sans crasher l'app
      })
    );
  }

  getDashboardData(projectId?: string): Observable<DashboardData> {
  // charge TOUTES les données du dashboard en un seul appel
    return forkJoin({
      summary: this.getDashboardSummary(),
      projects: this.getActiveProjects(),
      auditLogs: this.getAuditLogs(1, 5)
      // lance ces 3 appels API EN MÊME TEMPS et attend que tous finissent
    }).pipe(
      map(({ summary, projects, auditLogs }) => {

        const selectedProjectId = projectId || (projects.length > 0 ? projects[0].id : null);
        // si aucun projet sélectionné → prend le premier de la liste par défaut

        const data: DashboardData = {
          user: {
            name: this.getUserName(),
            // nom de l'utilisateur connecté (calculé localement, pas depuis C#)
            greeting: this.getGreeting()
            // "Good morning" / "Good afternoon" / "Good evening" selon l'heure
          },
          summary: this.transformSummary(summary),
          // transforme les chiffres bruts du backend en format lisible pour l'UI

          executionTrends: [],
          // vide ici — sera chargé séparément pour ne pas bloquer l'affichage initial

          distribution: this.getDistributionFromSummary(summary),
          // calcule passed / failed / total pour le graphique donut

          recentActivities: this.transformAuditLogsToActivities(auditLogs.items),
          // convertit les logs bruts en activités lisibles ("Created Project", "2 mins ago"...)

          aiAlerts: this.generateAIAlerts(summary),
          // génère des alertes basées sur les données (taux d'échec, tests en attente...)

          globalStatus: this.getGlobalStatus(),
          // statut des serveurs — hardcodé pour l'instant (pas encore de vrai endpoint C#)

          lastUpdated: new Date(),
          // heure de la dernière mise à jour du dashboard

          availableProjects: projects,
          // liste des projets pour le sélecteur en haut du dashboard

          selectedProjectId: selectedProjectId
          // projet actuellement sélectionné
        };
        return data;
      })
    );
  }

  loadExecutionTrends(projectId: string, days: number = 14): Observable<ExecutionTrend[]> {
  // charge les tendances d'exécution pour un projet donné sur X jours
    return this.getExecutionTrends(projectId, days).pipe(
      map(dto => this.transformTrends(dto))
      // transforme les données brutes en format utilisable par le graphique
    );
  }

  getDashboardSummary(): Observable<DashboardSummaryDto> {
  // → appelle GET /api/dashboard/summary côté C#
    return this.apiService.get<DashboardSummaryDto>('dashboard/summary').pipe(
      map(response => response.resultat)
      // extrait seulement la partie "resultat" de la réponse
    );
  }

  getAuditLogs(page: number = 1, pageSize: number = 50): Observable<PagedAuditLogsResponse> {
  // → appelle GET /api/dashboard/audit-logs?page=1&pageSize=50 côté C#
    return this.apiService.get<PagedAuditLogsResponse>(`dashboard/audit-logs`, { page, pageSize }).pipe(
      map(response => response.resultat)
    );
  }

  getExecutionTrends(projectId: string, days: number = 14): Observable<ExecutionTrendsDto> {
  // → appelle GET /api/dashboard/projects/{id}/trends?days=14 côté C#
    return this.apiService.get<ExecutionTrendsDto>(`dashboard/projects/${projectId}/trends`, { days }).pipe(
      map(response => response.resultat)
    );
  }

  // ============================================================
  // CALCULS LOCAUX (pas d'appel C#, tout se passe dans Angular)
  // ============================================================

  private getUserName(): string {
  // essaie de récupérer le nom de l'utilisateur connecté dans cet ordre :
    const user = this.authService.getCurrentUser();
    if (user) {
      if (user.fullName) return user.fullName;
      // 1. nom complet s'il existe

      if (user.firstName && user.lastName) return `${user.firstName} ${user.lastName}`;
      // 2. prénom + nom

      if (user.firstName) return user.firstName;
      // 3. prénom seul

      if (user.email) return user.email.split('@')[0];
      // 4. partie avant le @ de l'email (ex: "ahmed" depuis "ahmed@gmail.com")
    }
    return 'User';
    // 5. dernier recours si rien n'est disponible
  }

  private getGreeting(): string {
  // retourne le bon message selon l'heure de la journée
    const hour = new Date().getHours();
    if (hour < 12) return 'Good morning';   // 0h → 11h
    if (hour < 17) return 'Good afternoon'; // 12h → 16h
    return 'Good evening';                  // 17h → 23h
  }

  private transformSummary(dto: DashboardSummaryDto): DashboardSummary {
  // convertit les données brutes du backend en format structuré pour les cartes du dashboard
    const passed = Math.round(dto.totalExecutions * (dto.overallPassRate / 100));
    const failed = dto.totalExecutions - passed;
    // calcule le nombre de tests réussis et échoués à partir du taux de réussite

    return {
      totalProjects: {
        value: dto.totalProjects,
        active: dto.activeProjects,
        change: 2,        // hardcodé — pas encore calculé dynamiquement
        trend: 'up'
      },
      totalScenarios: {
        value: dto.totalScenarios,
        change: 12,       // hardcodé
        trend: 'up'
      },
      totalExecutions: {
        value: dto.totalExecutions,
        pending: dto.pendingExecutions,
        change: dto.totalExecutions > 0 ? 15 : 0,
        trend: dto.totalExecutions > 0 ? 'up' : 'neutral'
        // si aucune exécution → tendance neutre
      },
      passedRuns: {
        count: passed,
        percentage: Math.round(dto.overallPassRate),
        trend: dto.overallPassRate >= 85 ? 'up' : dto.overallPassRate >= 70 ? 'stable' : 'down'
        // vert si > 85% | jaune si > 70% | rouge sinon
      },
      failedRuns: {
        count: failed,
        percentage: Math.round(100 - dto.overallPassRate),
        hasFailures: failed > 0
        // true s'il y a au moins un test échoué
      },
      pendingRuns: {
        count: dto.pendingExecutions,
        isUrgent: dto.pendingExecutions > 5
        // true si plus de 5 tests en attente → affiche une alerte urgente
      }
    };
  }

  private transformTrends(dto: ExecutionTrendsDto): ExecutionTrend[] {
  // convertit les données de tendance brutes en format utilisable par le graphique
    return dto.dataPoints.map(point => {
      const date = new Date(point.date);
      const dayName = date.toLocaleDateString('en-US', { weekday: 'short' });
      // ex: "Mon", "Tue", "Wed"...
      const dayNum = date.getDate();
      // ex: 1, 2, 3...

      return {
        date: `${dayName} ${dayNum}`,
        // ex: "Mon 12" — format affiché sur l'axe X du graphique
        totalExecutions: point.totalExecutions,
        passed: point.passed,
        failed: point.failed,
        passRate: point.passRate
      };
    });
  }

  private getDistributionFromSummary(dto: DashboardSummaryDto): TestDistribution {
  // calcule la distribution passed/failed/skipped pour le graphique donut
    const passed = Math.round(dto.totalExecutions * (dto.overallPassRate / 100));
    const failed = dto.totalExecutions - passed;

    return {
      passed,
      failed,
      skipped: dto.pendingExecutions,
      // les tests en attente sont considérés comme "skipped" dans le donut
      total: dto.totalExecutions + dto.pendingExecutions
    };
  }

  private transformAuditLogsToActivities(auditLogs: any[]): RecentActivity[] {
  // convertit les logs bruts en activités lisibles pour la section "Recent Activity"
    return auditLogs.slice(0, 5).map(log => ({
    // prend seulement les 5 premiers logs
      id: log.id,
      type: this.getActivityType(log.action),
      // convertit "Created" → 'success', "Deleted" → 'warning', etc.
      title: this.formatAuditTitle(log),
      // ex: "Created Project"
      description: this.formatAuditDescription(log),
      // ex: "2 mins ago • 192.168.1.1"
      timestamp: new Date(log.timestamp),
      user: log.userId
    }));
  }

  private getActivityType(action: string): 'success' | 'warning' | 'error' | 'info' {
  // convertit l'action en couleur/icône pour l'UI
    switch (action.toLowerCase()) {
      case 'created': return 'success'; // vert
      case 'updated': return 'info';    // bleu
      case 'deleted': return 'warning'; // orange
      case 'failed':  return 'error';   // rouge
      default:        return 'info';    // bleu par défaut
    }
  }

  private formatAuditTitle(log: any): string {
    return `${log.action} ${log.entityType}`;
    // ex: "Created Project" ou "Deleted User"
  }

  private formatAuditDescription(log: any): string {
    const timeAgo = this.getTimeAgo(new Date(log.timestamp));
    return `${timeAgo} • ${log.ipAddress}`;
    // ex: "2 mins ago • 192.168.1.1"
  }

  private getTimeAgo(date: Date): string {
  // convertit une date en texte relatif lisible
    const seconds = Math.floor((new Date().getTime() - date.getTime()) / 1000);
    // calcule le nombre de secondes écoulées depuis cette date

    if (seconds < 60)   return `${seconds} seconds ago`;
    if (seconds < 3600) return `${Math.floor(seconds / 60)} mins ago`;
    if (seconds < 86400) return `${Math.floor(seconds / 3600)} hours ago`;
    return `${Math.floor(seconds / 86400)} days ago`;
  }

  private generateAIAlerts(dto: DashboardSummaryDto): AIAlert[] {
  // génère des alertes automatiques basées sur les données reçues du backend
    const alerts: AIAlert[] = [];

    if (dto.overallPassRate < 85) {
      alerts.push({
        id: '1',
        severity: 'critical', // rouge
        title: 'Critical',
        message: `Pass rate is below 85% (currently ${dto.overallPassRate.toFixed(1)}%). Immediate attention required.`,
        actionLabel: 'View Failed Tests',
        actionType: 'view-failures',
        icon: 'warning'
      });
      // alerte rouge : trop de tests qui échouent
    }

    if (dto.pendingExecutions > 10) {
      alerts.push({
        id: '2',
        severity: 'warning', // orange
        title: 'Pending Executions',
        message: `${dto.pendingExecutions} test executions are pending. Consider scaling resources.`,
        actionLabel: 'Manage Queue',
        actionType: 'manage-queue',
        icon: 'schedule'
      });
      // alerte orange : trop de tests en attente
    }

    alerts.push({
      id: '3',
      severity: 'info', // bleu
      title: 'Optimization Suggestion',
      message: `With ${dto.totalScenarios} scenarios and ${dto.activeProjects} active projects, optimizing test suites could improve efficiency.`,
      actionLabel: 'Learn More',
      actionType: 'optimize',
      icon: 'auto_awesome'
    });
    // suggestion bleue : toujours affichée peu importe les données

    return alerts;
  }

  getProjectComparisonData(projects: { id: string; name: string }[]): Observable<ProjectStatisticsDto[]> {
  // charge les statistiques de chaque projet pour le graphique de comparaison
    if (!projects || projects.length === 0) return of([]);
    // si pas de projets → retourne liste vide

    const requests = projects.slice(0, 5).map(p =>
    // prend maximum 5 projets pour ne pas surcharger
      this.apiService.get<ProjectStatisticsDto>(`dashboard/projects/${p.id}/statistics`).pipe(
        // → appelle GET /api/dashboard/projects/{id}/statistics pour chaque projet
        map(response => response.resultat),
        catchError(() => of(null))
        // si un projet échoue → retourne null sans bloquer les autres
      )
    );

    return forkJoin(requests).pipe(
    // attend que TOUS les appels soient terminés
      map(results => results.filter((r): r is ProjectStatisticsDto => r !== null))
      // supprime les projets qui ont échoué (null) de la liste finale
    );
  }

  private getGlobalStatus(): GlobalStatus {
  // retourne le statut des serveurs — HARDCODÉ pour l'instant (TODO: vrai endpoint)
    return {
      latency: 24,    // ms — valeur fixe, pas réelle
      uptime: 99.98,  // % — valeur fixe, pas réelle
      regions: [
        {
          name: 'Primary Server',
          status: 'active',
          latency: 18,
          position: { x: 33, y: 25 }
          // position sur la carte du monde affichée dans le dashboard
        },
        {
          name: 'Backup Server',
          status: 'active',
          latency: 24,
          position: { x: 50, y: 30 }
        }
      ]
    };
  }
}