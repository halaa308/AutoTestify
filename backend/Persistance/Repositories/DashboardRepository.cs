// Repository implementation for Dashboard.
// This is the most complex repository because it queries ACROSS multiple tables
// (Projects, Scenarios, TestExecutions, TestResults, AuditLogs) to aggregate statistics.
//
// Unlike NLP repositories that extend GenericRepository<T>,
// this one directly uses the DbContext to query multiple DbSets.

using Application.Features.DashboardFeature.Dtos;
using Application.Interfaces;
using Domain.Common;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Persistance.Data;

namespace Persistance.Repositories
{
    /// <summary>
    /// Concrete repository for dashboard data aggregation.
    /// Reads from multiple database tables to compute statistics.
    /// All queries are read-only (AsNoTracking) for performance.
    /// </summary>
    public class DashboardRepository : IDashboardRepository
    // implémente IDashboardRepository — lit et agrège des données depuis plusieurs tables
    // contrairement aux autres repos, il n'hérite pas de GenericRepository
    // parce qu'il ne gère pas une seule table, il lit plusieurs tables en même temps
    {
        private readonly TestAutoumatisationContext _context;
        // le contexte EF Core — donne accès à toutes les tables de la DB

        public DashboardRepository(TestAutoumatisationContext context)
        // reçoit le contexte par injection de dépendance
        {
            _context = context;
        }

        // ============================================================
        // ALIMENTE :
        // → les 6. cartes en haut du dashboard
        //   (Total Projects / Total Scenarios / Total Executions / Pass Rate)
        // → le donut "Distribution" (chiffre 61 + segments bleu/rose/gris)
        // → les alertes AI (rouge si passRate < 85%, orange si pending > 10)
        // TRAJET : GetSummaryAsync → DashboardSummaryDto
        //        → transformSummary()          → cartes
        //        → getDistributionFromSummary() → donut
        //        → generateAIAlerts()           → alertes AI
        // ============================================================
        public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken)
        {
            var totalProjects = await _context.Projects
                .AsNoTracking()
                .CountAsync(p => !p.IsDeleted, cancellationToken);
                // → carte "Total Projects" (chiffre principal)

            var activeProjects = await _context.Projects
                .AsNoTracking()
                .CountAsync(p => p.IsActive && !p.IsDeleted, cancellationToken);
                // → carte "Total Projects" (sous-titre "X active")

            var totalScenarios = await _context.Scenarios
                .AsNoTracking()
                .CountAsync(s => !s.IsDeleted, cancellationToken);
                // → carte "Total Scenarios"

            var totalExecutions = await _context.TestExecutions
                .AsNoTracking()
                .CountAsync(e => !e.IsDeleted, cancellationToken);
                // → carte "Total Executions"
                // → chiffre "61" au centre du donut

            var pendingExecutions = await _context.TestExecutions
                .AsNoTracking()
                .CountAsync(e => !e.IsDeleted &&
                    (e.Status == ExecutionStatus.Pending || e.Status == ExecutionStatus.Running),
                    cancellationToken);
                // → carte "Pending Executions"
                // → segment GRIS (SKIPPED) du donut
                // → si > 10 → alerte AI orange "Pending Executions"

            var totalResults = await _context.TestResults
                .AsNoTracking()
                .CountAsync(r => !r.IsDeleted, cancellationToken);
                // → dénominateur du calcul du pass rate

            var passedResults = await _context.TestResults
                .AsNoTracking()
                .CountAsync(r => !r.IsDeleted && r.Status == TestStatus.Passed, cancellationToken);
                // → segment BLEU (PASSED) du donut
                // → numérateur du pass rate

            // totalResults - passedResults = failedResults implicite
            // → segment ROSE (FAILED) du donut (calculé côté Angular dans getDistributionFromSummary)

            var overallPassRate = totalResults > 0
                ? Math.Round((double)passedResults / totalResults * 100, 2)
                : 0;
                // → carte "Pass Rate" (le pourcentage affiché)
                // → si < 85% → alerte AI rouge "Critical"

            return new DashboardSummaryDto
            {
                TotalProjects     = totalProjects,     // → carte "Total Projects"
                ActiveProjects    = activeProjects,    // → sous-titre carte "Total Projects"
                TotalScenarios    = totalScenarios,    // → carte "Total Scenarios"
                TotalExecutions   = totalExecutions,   // → carte "Total Executions" + "61" donut
                PendingExecutions = pendingExecutions, // → carte "Pending" + segment gris donut
                OverallPassRate   = overallPassRate    // → carte "Pass Rate" + alertes AI
            };
        }

        // ============================================================
        // ALIMENTE :
        // → le radar "Project Comparison" (un losange coloré par projet)
        // TRAJET : getProjectComparisonData() → GetProjectStatisticsAsync()
        //        → ProjectComparisonChartComponent
        // appelé 5 fois en parallèle via forkJoin (un appel par projet)
        // ============================================================
        public async Task<ProjectStatisticsDto?> GetProjectStatisticsAsync(Guid projectId, CancellationToken cancellationToken)
        {
            var project = await _context.Projects
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == projectId && !p.IsDeleted, cancellationToken);
                // → vérifie que le projet existe

            if (project == null) return null;
            // → ce projet n'apparaît pas dans le radar

            var totalScenarios = await _context.Scenarios
                .AsNoTracking()
                .CountAsync(s => !s.IsDeleted && s.Feature!.Module!.ProjectId == projectId, cancellationToken);
                // → axe "Scenarios" du radar (sommet droit)
                // la hiérarchie est : Project → Module → Feature → Scenario

            var executionQuery = _context.TestExecutions
                .AsNoTracking()
                .Where(e => !e.IsDeleted && e.Scenario!.Feature!.Module!.ProjectId == projectId);
                // prépare la requête — pas encore exécutée en DB (IQueryable)

            var totalExecutions = await executionQuery.CountAsync(cancellationToken);
            // → axe "Executions" du radar (sommet bas)

            var executionIdsQuery = executionQuery.Select(e => e.Id);
            // sous-requête SQL des IDs — utilisée dans les COUNT suivants

            var passedTests = await _context.TestResults
                .AsNoTracking()
                .CountAsync(r => !r.IsDeleted
                    && r.Status == TestStatus.Passed
                    && executionIdsQuery.Contains(r.ExecutionId), cancellationToken);
                // → calcul du passRate pour l'axe "Pass Rate" du radar

            var failedTests = await _context.TestResults
                .AsNoTracking()
                .CountAsync(r => !r.IsDeleted
                    && r.Status == TestStatus.Failed
                    && executionIdsQuery.Contains(r.ExecutionId), cancellationToken);

            var totalTests = passedTests + failedTests;

            var passRate = totalTests > 0
                ? Math.Round((double)passedTests / totalTests * 100, 2)
                : 0;
                // → axe "Pass Rate" du radar (sommet haut)

            var executionMeta = await executionQuery
                .Select(e => new { e.StartedAt, e.Duration })
                .ToListAsync(cancellationToken);
                // charge uniquement les deux colonnes nécessaires

            var avgExecutionTime = executionMeta
                .Where(e => e.Duration.HasValue)
                .Select(e => e.Duration!.Value.TotalSeconds)
                .DefaultIfEmpty(0)
                .Average();
                // → axe "Speed" du radar (sommet gauche)
                // DefaultIfEmpty(0) évite une exception si liste vide

            var lastExecutionDate = executionMeta
                .OrderByDescending(e => e.StartedAt)
                .Select(e => (DateTime?)e.StartedAt)
                .FirstOrDefault();
                // → tooltip au survol du radar

            return new ProjectStatisticsDto
            {
                ProjectId            = projectId,
                ProjectName          = project.Name,                    // → légende colorée sous le radar
                TotalScenarios       = totalScenarios,                  // → axe "Scenarios"
                TotalExecutions      = totalExecutions,                 // → axe "Executions"
                PassedTests          = passedTests,
                FailedTests          = failedTests,
                PassRate             = passRate,                        // → axe "Pass Rate"
                AverageExecutionTime = Math.Round(avgExecutionTime, 2), // → axe "Speed"
                LastExecutionDate    = lastExecutionDate                // → tooltip radar
            };
        }

        // ============================================================
        // ALIMENTE :
        // → graphique en barres "Test Executions" (barres vert/rouge par jour)
        // → courbe "Pass Rate Trend" (ligne bleue + "60%" en haut à droite)
        // → heatmap "Weekly Activity" (cases Low/Medium/High par jour)
        // TRAJET : loadExecutionTrends() → GetExecutionTrendsAsync()
        //        → transformTrends() → ExecutionTrendsChartComponent
        //                            → PassRateTrendChartComponent
        //                            → WeeklyActivityChartComponent
        // ============================================================
        public async Task<ExecutionTrendsDto> GetExecutionTrendsAsync(Guid projectId, int days, CancellationToken cancellationToken)
        {
            var startDate = DateTime.UtcNow.AddDays(-days).Date;
            // → "Performance over last 14 days" affiché sous le titre

            var executionsInRange = await _context.TestExecutions
                .AsNoTracking()
                .Where(e => !e.IsDeleted
                    && e.StartedAt >= startDate
                    && e.Scenario!.Feature!.Module!.ProjectId == projectId)
                .Select(e => new { e.Id, Date = e.StartedAt.Date })
                .ToListAsync(cancellationToken);
                // → filtre selon le projet choisi dans le dropdown "PROJECT:"
                // charge uniquement Id et Date — très léger

            if (!executionsInRange.Any())
            {
                return new ExecutionTrendsDto
                {
                    ProjectId  = projectId,
                    Days       = days,
                    DataPoints = Enumerable.Range(0, days)
                        .Select(offset => new TrendDataPointDto
                        {
                            Date            = startDate.AddDays(offset),
                            TotalExecutions = 0,
                            Passed          = 0,
                            Failed          = 0,
                            PassRate        = 0
                        }).ToList()
                };
                // → barres vides Mon 18 → Sat 30 dans "Test Executions"
                // → ligne plate à 0% Mon 18 → Sat 30 dans "Pass Rate Trend"
                // → cases grises (Low) dans "Weekly Activity"
            }

            var executionIdsList = executionsInRange.Select(e => e.Id).ToList();
            // liste des IDs pour filtrer les résultats

            var results = await _context.TestResults
                .AsNoTracking()
                .Where(r => !r.IsDeleted && executionIdsList.Contains(r.ExecutionId))
                .Select(r => new { r.ExecutionId, r.Status })
                .ToListAsync(cancellationToken);
                // → source des couleurs vert/rouge des barres
                // deux colonnes seulement — très optimisé

            var grouped = executionsInRange
                .GroupBy(e => e.Date)
                // groupe les exécutions par jour
                .Select(group =>
                {
                    var dayExecutionIds = group.Select(e => e.Id).ToHashSet();
                    // IDs des exécutions de ce jour

                    var dayResults      = results.Where(r => dayExecutionIds.Contains(r.ExecutionId)).ToList();
                    // résultats qui appartiennent aux exécutions de ce jour

                    var passedForDay = dayResults.Count(r => r.Status == TestStatus.Passed);
                    // → partie VERTE de la barre du jour dans "Test Executions"

                    var failedForDay = dayResults.Count(r => r.Status == TestStatus.Failed);
                    // → partie ROUGE de la barre du jour dans "Test Executions"

                    var totalForDay  = dayResults.Count;

                    return new TrendDataPointDto
                    {
                        Date            = group.Key,
                        // → label axe X "Mon 18", "Tue 19"... dans les 3 composants

                        TotalExecutions = group.Count(),
                        // → hauteur totale de la barre (ex: 5 le Sun 31)
                        // → intensité de la case dans "Weekly Activity" (Low/Medium/High)

                        Passed          = passedForDay,
                        // → portion verte de la barre "Test Executions"

                        Failed          = failedForDay,
                        // → portion rouge de la barre "Test Executions"

                        PassRate        = totalForDay > 0
                            ? Math.Round((double)passedForDay / totalForDay * 100, 2)
                            : 0
                        // → position du point bleu sur "Pass Rate Trend"
                        // → le "60%" rouge en haut à droite de "Pass Rate Trend"
                    };
                })
                .OrderBy(dp => dp.Date)
                .ToList();

            var allDates = Enumerable.Range(0, days)
                .Select(offset => startDate.AddDays(offset))
                .ToList();
                // → génère les 14 dates pour l'axe X des 3 composants

            var dataPoints = allDates.Select(date =>
            {
                var existing = grouped.FirstOrDefault(dp => dp.Date.Date == date.Date);
                return existing ?? new TrendDataPointDto
                {
                    Date            = date,
                    TotalExecutions = 0,
                    Passed          = 0,
                    Failed          = 0,
                    PassRate        = 0
                };
                // → garantit un point par jour
                // → sans ça les jours sans données disparaissent du graphique
            }).ToList();

            return new ExecutionTrendsDto
            {
                ProjectId  = projectId,
                Days       = days,       // → "Performance over last 14 days"
                DataPoints = dataPoints  // → tous les points des 3 composants
            };
        }

        // ============================================================
        // ALIMENTE :
        // → la section "Recent Activity" (liste des 5 dernières actions)
        // TRAJET : getAuditLogs(1, 5) → GetAuditLogsAsync()
        //        → transformAuditLogsToActivities() → RecentActivityComponent
        // appelé avec page=1, pageSize=5 dans getDashboardData()
        // ============================================================
        public async Task<PagedList<AuditLogDto>> GetAuditLogsAsync(int page, int pageSize, CancellationToken cancellationToken)
        {
            var totalCount = await _context.AuditLogs
                .AsNoTracking()
                .CountAsync(a => !a.IsDeleted, cancellationToken);
                // → calcule le nombre total de pages pour la pagination

            var logs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a => !a.IsDeleted)
                .OrderByDescending(a => a.Timestamp)
                // → le plus récent en premier dans "Recent Activity"
                .Skip((page - 1) * pageSize)
                // → saute les pages précédentes (ex: page 2, pageSize 5 → Skip(5))
                .Take(pageSize)
                // → prend seulement 5 logs (pageSize=5 dans getDashboardData)
                .Select(a => new AuditLogDto
                {
                    Id         = a.Id,
                    UserId     = a.UserId,      // → nom/email dans "Recent Activity"
                    Action     = a.Action,      // → "Created" → vert / "Deleted" → orange / "Failed" → rouge
                    EntityType = a.EntityType,  // → "Created Project", "Deleted User"...
                    EntityId   = a.EntityId,
                    OldValues  = a.OldValues,
                    NewValues  = a.NewValues,
                    Timestamp  = a.Timestamp,   // → "2 mins ago", "1 hour ago", "3 days ago"
                    IpAddress  = a.IpAddress    // → "192.168.1.1" sous chaque activité
                })
                // projette directement en DTO — charge uniquement les colonnes nécessaires
                .ToListAsync(cancellationToken);

            return new PagedList<AuditLogDto>(logs, totalCount, page, pageSize);
            // → enveloppe la liste avec les métadonnées de pagination :
            // page courante, total de pages, hasNext, hasPrevious
        }
    }
}