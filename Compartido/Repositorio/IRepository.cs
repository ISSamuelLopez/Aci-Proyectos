using System.Linq.Expressions;

namespace Compartido.Repositorio
{
    public interface IRepository<T> where T : class
    {
        Task<IEnumerable<T>> IncludingAsync(Expression<Func<T, bool>> filter, params Expression<Func<T, object>>[] includeProperties);

        IQueryable<T> Table { get; }
        IQueryable<T> TableTracking { get; }

        Task<IEnumerable<T>> IncludingAsync(params Expression<Func<T, object>>[] includeProperties);
        Task<IEnumerable<T>> IncludingAsync(Expression<Func<T, bool>> filter, Func<IQueryable<T>, IOrderedQueryable<T>> orderBy, params Expression<Func<T, object>>[] includeProperties);
        //Task<IEnumerable<T>> IncludingAsync(Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null,params Expression<Func<T, object>>[] includeProperties);
        Task<IEnumerable<T>> WhereAsync(Expression<Func<T, bool>> predicate);
        Task<IEnumerable<T>> WhereAsync(Expression<Func<T, bool>> predicate,
                                              Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!,
                                              int? take = null);
        Task<T> FindByIdAsync(int id);
        Task<IEnumerable<T>> GetAllAsync(Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!);

        Task<IEnumerable<T>> GetAllAsync(int? take = null);
        Task<Entidades.PagedResult<T>> GetAllPaginationWithTotalsAsync(int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!);
        Task<Entidades.PagedResult<T>> GetAllPaginationWithTotalsAsync(Expression<Func<T, bool>> predicate, int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!);
        Task<Entidades.PagedResult<T>> GetAllPaginationWithTotalsAsync(Expression<Func<T, bool>> predicate, int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!, params Expression<Func<T, object>>[] includes);
        Task<IEnumerable<T>> GetAllPaginationAsync(int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!);
        Task<IEnumerable<T>> GetAllAsync();
        Task<T> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate);
        Task<T> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, params Expression<Func<T, object>>[] includes);
        Task<T> FirstOrDefaultAsync();
        Task<T> LastOrDefaultAsync(Expression<Func<T, bool>> predicate);
        Task<T> LastOrDefaultAsync();
        Task<int> CountAsync(Expression<Func<T, bool>> predicate);
        Task<int> CountAsync();
        Task<decimal> SumAsync(Expression<Func<T, decimal>> selector);
        Task AddRangeAsync(IEnumerable<T> entities);
        Task<T> AddAsync(T entity);
        Task UpdateRangeAsync(IEnumerable<T> entities, IEnumerable<T> oldEntities = null);
        Task UpdateAsync(T entity, T old = null);
        Task RemoveAsync(T entity);
        Task RemoveRange(IEnumerable<T> entities);

        //Task ExecuteTransactionAsync(Func<Task> action);

    }
}
