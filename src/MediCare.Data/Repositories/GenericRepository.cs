using Microsoft.EntityFrameworkCore;

namespace MediCare.Data.Repositories;

public class GenericRepository<T> : IGenericRepository<T> where T : class
{
    protected readonly ApplicationDbContext Db;
    public GenericRepository(ApplicationDbContext db) => Db = db;

    protected DbSet<T> Set => Db.Set<T>();

    public async Task<T?> GetByIdAsync(int id, CancellationToken ct = default) => await Set.FindAsync(new object[] { id }, ct);
    public IQueryable<T> Query(bool tracking = false) => tracking ? Set : Set.AsNoTracking();
    public Task AddAsync(T entity, CancellationToken ct = default) => Set.AddAsync(entity, ct).AsTask();
    public void Update(T entity) => Set.Update(entity);
    public void Remove(T entity) => Set.Remove(entity);
}
