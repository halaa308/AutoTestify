using Domain.Common;

namespace Domain.Entities.Identity
{
    public class UserRole : Entity   // herite de entity (id , createdd date , etc pour ne pas les reecrire )
    {
        public Guid UserId { get; set; }
        public User User { get; set; } = null!;

        public Guid RoleId { get; set; }
        public Role Role { get; set; } = null!;   // EF Core va remplir ça, fais-moi confiance 
    }
}