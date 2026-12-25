using GymManagment.Busniess.Entitys;
using Microsoft.EntityFrameworkCore;
using GymDbContext = GymManagment.DataAccess.AppDpContext.AppDpContext;
namespace GymManagment.DataAccess.Repository.Class
{
    public class MemberRepo : Repository<Member>
    {
        private readonly GymDbContext _db;

        public MemberRepo(GymDbContext db) : base(db)
        {
            _db = db;
        }

        public Task<Member?> GetWithDetails(int id, CancellationToken ct = default)
        {
            return _db.Set<Member>()
                .Include(m => m.healthRecord)
                .Include(m => m.memberShips)
                .FirstOrDefaultAsync(m => m.Id == id, ct);
        }
    }
}