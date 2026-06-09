using Application.Interfaces;
using Domain.Entities.Scenarios;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Persistance.Data;

namespace Persistance.Repositories
{
    public class ScenarioRepository : GenericRepository<Scenario>, IScenarioRepository
// hérite de GenericRepository pour les méthodes de base (Add, Delete, GetById...)
// et implémente IScenarioRepository pour les méthodes spécifiques aux scénarios
{
    public ScenarioRepository(TestAutoumatisationContext context) : base(context)
    // passe le contexte au parent GenericRepository
    {
    }

    public IQueryable<Scenario> GetQueryable()
    // retourne un IQueryable — une requête pas encore exécutée
    // utile quand on veut ajouter des filtres supplémentaires avant d'aller en DB
    {
        return _context.Scenarios
            .AsQueryable()
            .AsNoTracking();
            // lecture seule — plus rapide car EF ne suit pas les changements
    }

    public async Task<Scenario?> GetWithStepsAsync(Guid scenarioId, CancellationToken cancellationToken)
    // retourne un scénario avec ses étapes (steps) incluses
    {
        return await _context.Scenarios
            .AsNoTracking()
            .Include(s => s.Steps
                .Where(step => !step.IsDeleted)
                .OrderBy(step => step.DisplayOrder))
                // charge uniquement les steps non supprimés, triés par ordre d'affichage
            .FirstOrDefaultAsync(s => s.Id == scenarioId && !s.IsDeleted, cancellationToken);
            // retourne le scénario ou null si pas trouvé
    }

    public async Task<Tag> GetOrCreateTagAsync(string tagName, Guid projectId, CancellationToken ct)
    // cherche un tag existant, le crée s'il n'existe pas — évite les doublons
    {
        if (string.IsNullOrWhiteSpace(tagName))
            throw new ArgumentException("Tag name cannot be empty");
            // tag vide → exception directe

        var normalized = tagName.Trim().ToLower();
        // normalise le nom pour comparer sans tenir compte de la casse ni des espaces

        var existingTag = await _context.Tags
            .FirstOrDefaultAsync(t => t.Name.ToLower() == normalized && t.ProjectId == projectId, ct);
            // cherche si ce tag existe déjà dans ce projet

        if (existingTag != null)
            return existingTag;
            // tag trouvé → on le retourne directement sans en créer un nouveau

        var newTag = new Tag
        {
            Id        = Guid.NewGuid(),
            Name      = tagName.Trim(),
            ProjectId = projectId
        };
        // crée un nouveau tag

        await _context.Tags.AddAsync(newTag, ct);
        // ajoute le tag en mémoire EF — SaveChanges sera appelé plus tard

        return newTag;
    }

    public async Task<IReadOnlyList<Scenario>> GetByFeatureIdAsync(Guid featureId, CancellationToken ct = default)
    // retourne tous les scénarios d'une feature spécifique
    {
        return await _context.Scenarios
            .AsNoTracking()
            .Where(s => s.FeatureId == featureId && !s.IsDeleted)
            // filtre par feature et exclut les supprimés
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Scenario>> GetByProjectIdAsync(Guid projectId, CancellationToken ct = default)
    // retourne tous les scénarios d'un projet — la hiérarchie est Project → Module → Feature → Scenario
    {
        return await _context.Scenarios
            .AsNoTracking()
            .Include(s => s.Feature)
                .ThenInclude(f => f.Module)
                // charge Feature et Module pour pouvoir filtrer par ProjectId
            .Where(s => s.Feature.Module.ProjectId == projectId && !s.IsDeleted)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Scenario>> SearchAsync(Guid projectId, string? searchTerm, ScenarioStatus? status, CancellationToken ct = default)
    // cherche des scénarios par mot-clé et/ou statut dans un projet
    {
        var query = _context.Scenarios
            .AsNoTracking()
            .Include(s => s.Feature)
                .ThenInclude(f => f.Module)
            .Where(s => s.Feature.Module.ProjectId == projectId && !s.IsDeleted);
            // base : tous les scénarios non supprimés de ce projet

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var searchLower = searchTerm.ToLower();
            query = query.Where(s =>
                s.Title.ToLower().Contains(searchLower) ||
                s.Description.ToLower().Contains(searchLower));
                // filtre par titre OU description contenant le mot-clé
        }

        if (status.HasValue)
        {
            query = query.Where(s => s.Status == status.Value);
            // filtre par statut si fourni (ex: Draft, Active, Archived...)
        }

        return await query.ToListAsync(ct);
        // exécute la requête finale en DB avec tous les filtres appliqués
    }

    public async Task<Scenario?> GetWithVersionsAsync(Guid id, CancellationToken ct = default)
    // retourne un scénario avec son historique de versions
    {
        return await _context.Scenarios
            .AsNoTracking()
            .Include(s => s.Versions)
            // charge toutes les versions du scénario
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);
    }

    public async Task<Scenario?> GetFullAsync(Guid id, CancellationToken ct = default)
    // retourne un scénario complet avec TOUTES ses relations chargées
    // utilisé quand on a besoin de tout : steps, tags, versions, résultats...
    {
        return await _context.Scenarios
            .AsNoTracking()
            .Include(s => s.Steps.Where(step => !step.IsDeleted))
            // steps non supprimés
            .Include(s => s.Versions.Where(v => !v.IsDeleted))
            // versions non supprimées
            .Include(s => s.ScenarioTags.Where(st => !st.IsDeleted))
                .ThenInclude(st => st.Tag)
            // tags non supprimés avec les objets Tag inclus
            .Include(s => s.Feature)
                .ThenInclude(f => f.Module)
                    .ThenInclude(m => m.Project)
            // remonte toute la hiérarchie : Feature → Module → Project
            .Include(s => s.TestResults)
            // résultats des tests exécutés
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);
    }

    public async Task<Scenario?> GetForUpdateAsync(Guid id, CancellationToken ct = default)
    // retourne un scénario pour modification — sans AsNoTracking pour que EF suive les changements
    {
        return await _context.Scenarios
            .Include(s => s.Steps.Where(step => !step.IsDeleted))
            .Include(s => s.Feature)
                .ThenInclude(f => f.Module)
            // pas de AsNoTracking ici — EF doit suivre les modifications pour SaveChanges
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);
    }

    public async Task<IReadOnlyList<Scenario>> GetAllByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    // retourne plusieurs scénarios à partir d'une liste d'IDs
    {
        return await _context.Scenarios
            .Where(s => ids.Contains(s.Id) && !s.IsDeleted)
            // filtre : l'Id est dans la liste ET non supprimé
            .ToListAsync(ct);
    }

    public async Task<Scenario?> GetByIdWithIncludes(
        Guid id,
        Func<IQueryable<Scenario>, IQueryable<Scenario>> include,
        CancellationToken cancellationToken)
    // version flexible — l'appelant décide lui-même quels Include charger
    // utile quand on ne veut pas créer une nouvelle méthode pour chaque combinaison d'includes
    {
        IQueryable<Scenario> query = _context.Scenarios;

        query = include(query);
        // applique les includes passés en paramètre par l'appelant

        return await query
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, cancellationToken);
    }
  }
}