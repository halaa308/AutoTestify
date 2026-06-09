public class UserRepository : GenericRepository<User>, IUserRepository
// classe concrète qui hérite de GenericRepository (méthodes de base gratuites)
// et implémente IUserRepository (toutes les méthodes spécifiques à User)
{
    private readonly TestAutoumatisationContext _context;
    // le contexte EF Core — c'est lui qui fait le lien avec la base de données

    public UserRepository(TestAutoumatisationContext context) : base(context)
    // constructeur — reçoit le contexte par injection de dépendance
    // : base(context) = le passe aussi au parent GenericRepository
    {
        _context = context;
        // on garde une copie locale pour utiliser dans les méthodes ci-dessous
    }

    // ============================================================
    // AUTH
    // ============================================================

public async Task<User> CreateAsync(User user)
// fonction qui reçoit un User, le sauvegarde en DB, et le renvoie
{
    await _context.Users.AddAsync(user);
    // "mets ce user dans la liste à sauvegarder" (pas encore en DB)

    await _context.SaveChangesAsync();
    // "ok maintenant sauvegarde vraiment" → envoie le INSERT en DB

    return user;
    // renvoie le user (maintenant il a un vrai ID venant de la DB)
}

    public async Task<User> CreateWithDefaultRoleAsync(User user)
    // pareil que CreateAsync mais assigne aussi le rôle "Viewer" automatiquement
    {
        await _context.Users.AddAsync(user);
        // ajoute le user en mémoire EF

        var viewerRole = await _context.Roles.FirstOrDefaultAsync(r => r.Name == "Viewer");
        // cherche le rôle "Viewer" en DB — retourne null s'il n'existe pas

        if (viewerRole != null)
        // sécurité : on ne crée le lien que si le rôle "Viewer" existe vraiment
        {
            var userRole = new UserRole
            {
                Id = Guid.NewGuid(),   // nouvel identifiant unique
                UserId = user.Id,      // lien vers ce user
                RoleId = viewerRole.Id // lien vers le rôle Viewer
            };
            // crée la ligne de liaison dans la table UserRoles

            await _context.UserRoles.AddAsync(userRole);
            // ajoute la liaison en mémoire EF

            user.UserRoles.Add(userRole);
            // ajoute aussi dans l'objet user en mémoire pour qu'il soit complet
        }

        await _context.SaveChangesAsync();
        // envoie tout en DB en une seule fois : le user ET la liaison UserRole

        return await _context.Users
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .FirstAsync(u => u.Id == user.Id);
        // recharge le user depuis la DB avec ses rôles inclus
        // pour retourner un objet complet avec Role.Name accessible
    }

    public async Task<bool> ExistsAsync(string email)
    // vérifie si un email est déjà utilisé — retourne true ou false
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        // si email vide ou null → false directement sans aller en DB

        var normalized = email.ToLowerInvariant();
        // met en minuscules pour comparer sans tenir compte de la casse
        // "Ahmed@Gmail.com" et "ahmed@gmail.com" = pareil

        return await _context.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == normalized);
        // retourne true si au moins un user avec cet email existe en DB
    }

    public async Task<User?> GetByEmailAsync(string email)
    // cherche un user par email — retourne null si pas trouvé
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        // si email vide → null directement

        var normalized = email.ToLowerInvariant();
        // normalise en minuscules pour la comparaison

        return await _context.Users
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            // charge aussi les UserRoles ET les objets Role à l'intérieur
            // pour pouvoir accéder à user.UserRoles[0].Role.Name après
            .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == normalized);
            // retourne le premier user trouvé ou null
    }

    public async Task UpdateAsync(User user)
    // sauvegarde les modifications d'un user en DB
    {
        _context.Users.Update(user);
        // marque le user comme modifié dans EF Core

        await _context.SaveChangesAsync();
        // envoie le UPDATE SQL en DB
    }

    // ============================================================
    // USER OPERATIONS
    // ============================================================

    public async Task<List<User>> GetAllUsersAsync()
    // retourne tous les users de la DB dans une liste
    {
        return await _context.Users
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            // charge les rôles de chaque user
            .ToListAsync();
            // exécute le SELECT et retourne une liste
    }

    public async Task<User?> GetUserByIdAsync(Guid id)
    // cherche un user par son Id — retourne null si pas trouvé
    {
        return await _context.Users
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == id);
            // retourne le user dont l'Id correspond ou null
    }

    public async Task<List<User>> SearchUsersAsync(string keyword)
    // cherche des users par prénom, nom ou email
    {
        var baseQuery = _context.Users
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .Where(u => !u.UserRoles.Any(ur => ur.Role.Name == "Admin"));
            // exclut les Admins — ils ne doivent pas apparaître dans les dropdowns

        if (string.IsNullOrWhiteSpace(keyword))
            return await baseQuery.ToListAsync();
            // si pas de mot-clé → retourne tous les users non-Admin

        keyword = keyword.ToLower();
        // normalise le mot-clé en minuscules

        return await baseQuery
            .Where(u =>
                (u.FirstName != null && u.FirstName.ToLower().Contains(keyword)) ||
                (u.LastName != null  && u.LastName.ToLower().Contains(keyword))  ||
                (u.Email != null     && u.Email.ToLower().Contains(keyword)))
                // filtre : prénom OU nom OU email contient le mot-clé
            .ToListAsync();
    }

    public async Task UpdateUserAsync(User user)
    // sauvegarde les modifications générales du profil d'un user
    {
        _context.Users.Update(user);
        await _context.SaveChangesAsync();
        // même logique que UpdateAsync — dédié aux modifications de profil
    }

    public async Task UpdateUserRolesAsync(Guid id, List<string> roles)
    // remplace complètement les rôles d'un user par une nouvelle liste
    {
        var user = await _context.Users
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Id == id);
            // charge le user avec ses rôles actuels

        if (user != null)
        {
            _context.UserRoles.RemoveRange(user.UserRoles);
            // supprime TOUS les rôles actuels du user d'un coup

            foreach (var roleName in roles)
            // boucle sur la nouvelle liste de rôles à assigner
            {
                var role = await _context.Roles.FirstOrDefaultAsync(r => r.Name == roleName);
                // cherche chaque rôle en DB par son nom

                if (role != null)
                {
                    user.UserRoles.Add(new UserRole
                    {
                        UserId = user.Id,
                        RoleId = role.Id
                    });
                    // crée la nouvelle liaison user-rôle
                }
            }

            await _context.SaveChangesAsync();
            // envoie toutes les modifications en DB en une seule fois
        }
    }

    public async Task ToggleUserStatusAsync(Guid id)
    // active ou désactive un user — bascule IsActive entre true et false
    {
        var user = await GetUserByIdAsync(id);
        // récupère le user par son Id

        if (user != null)
        {
            user.IsActive = !user.IsActive;
            // si c'était true → false, si c'était false → true

            await _context.SaveChangesAsync();
            // sauvegarde le changement en DB
        }
    }

    public async Task<User?> GetByVerificationTokenAsync(string token)
    // trouve le user qui possède ce token de vérification email
    {
        return await _context.Users
            .FirstOrDefaultAsync(u => u.EmailVerificationToken == token);
            // retourne le user dont le token correspond ou null
    }

    public async Task<User?> GetByRefreshTokenAsync(string hashedRefreshToken)
    // trouve le user qui possède ce refresh token hashé ET dont le token n'est pas expiré
    {
        return await _context.Users
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            // charge les rôles pour pouvoir générer le nouveau JWT après
            .FirstOrDefaultAsync(u =>
                u.RefreshToken == hashedRefreshToken &&
                // vérifie que le token correspond
                u.RefreshTokenExpiryTime > DateTime.UtcNow);
                // ET que la date d'expiration est dans le futur
                // les deux conditions doivent être vraies en même temps
    }
}