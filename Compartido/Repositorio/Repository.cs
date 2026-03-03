
using Compartido.Datos;
using Microsoft.EntityFrameworkCore;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;

namespace Compartido.Repositorio
{
    public class Repository<T> : IRepository<T> where T : class
    {
        protected AppDbContext _context;
        internal DbSet<T> _dbSet { get; set; }
        public Repository(AppDbContext context)
        {
            _context = context;
            _dbSet = _context.Set<T>();
        }

        public IQueryable<T> Table => _dbSet.AsNoTracking();
        public IQueryable<T> TableTracking => _dbSet;

        public async Task<IEnumerable<T>> IncludingAsync(Expression<Func<T, bool>> filter, params Expression<Func<T, object>>[] includeProperties)
        {
            IQueryable<T> query = _dbSet.AsNoTracking();

            if (filter != null)
            {
                query = query.Where(filter);
            }

            foreach (var includeProperty in includeProperties)
            {
                query = query.AsNoTracking().Include(includeProperty);
            }

            return await query.ToListAsync();
        }

        public async Task<IEnumerable<T>> IncludingAsync(Expression<Func<T, bool>> filter, Func<IQueryable<T>, IOrderedQueryable<T>> orderBy, params Expression<Func<T, object>>[] includeProperties)
        {
            IQueryable<T> query = _dbSet.AsNoTracking();

            if (filter != null)
            {
                query = query.Where(filter);
            }
            if (orderBy != null)
            {
                query = orderBy(query);
            }

            foreach (var includeProperty in includeProperties)
            {
                query = query.AsNoTracking().Include(includeProperty);
            }

            return await query.ToListAsync();
        }
        public async Task<IEnumerable<T>> IncludingAsync(params Expression<Func<T, object>>[] includeProperties)
        {
            IQueryable<T> query = _dbSet.AsNoTracking();

            foreach (var includeProperty in includeProperties)
            {
                query = query.Include(includeProperty);
            }

            return await query.AsNoTracking().ToListAsync();
        }

        public async Task<T> FindByIdAsync(int id)
        {
            return await _dbSet.FindAsync(id);
        }

        public async Task<IEnumerable<T>> GetAllAsync(int? take = null)
        {
            IQueryable<T> query = _dbSet;

            if (take.HasValue)
            {
                query = query.Take(take.Value);
            }
            return await query.AsNoTracking().ToListAsync();
        }

        public async Task<IEnumerable<T>> GetAllAsync(Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null)
        {
            IQueryable<T> query = _dbSet;
            if (orderBy != null)
            {
                query = orderBy(query);
            }
            return await query.AsNoTracking().ToListAsync();
        }

        public async Task<IEnumerable<T>> GetAllAsync()
        {
            return await _dbSet.AsNoTracking().ToListAsync();
        }
        public async Task<IEnumerable<T>> WhereAsync(Expression<Func<T, bool>> predicate)
        {
            return await _dbSet.IgnoreAutoIncludes().AsNoTracking().Where(predicate).ToListAsync();
        }
        public async Task<IEnumerable<T>> WhereAsync(Expression<Func<T, bool>> predicate,
                                              Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null,
                                              int? take = null)
        {
            IQueryable<T> query = _dbSet.AsNoTracking().IgnoreAutoIncludes().Where(predicate);

            if (orderBy != null)
            {
                query = orderBy(query);
            }

            if (take.HasValue)
            {
                query = query.Take(take.Value);
            }

            return await query.AsNoTracking().ToListAsync();
        }

        public async Task<T> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate)
        {
            return await _dbSet.AsNoTracking().FirstOrDefaultAsync(predicate);
        }

        public async Task<T> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, params Expression<Func<T, object>>[] includes)
        {
            IQueryable<T> query = _dbSet;

            query = query.Where(predicate);

            foreach (var include in includes)
            {
                query = query.Include(include);
            }

            return await query.AsNoTracking().FirstOrDefaultAsync();
        }

        public async Task<T> FirstOrDefaultAsync()
        {
            return await _dbSet.AsNoTracking().FirstOrDefaultAsync();
        }
        public async Task<T> LastOrDefaultAsync(Expression<Func<T, bool>> predicate)
        {
            return await _dbSet.AsNoTracking().OrderByDescending(entity => entity).FirstOrDefaultAsync(predicate);
        }
        public async Task<T> LastOrDefaultAsync()
        {
            return await _dbSet.AsNoTracking().OrderByDescending(entity => entity).FirstOrDefaultAsync();
        }
        public async Task<int> CountAsync(Expression<Func<T, bool>> predicate)
        {
            return await _dbSet.CountAsync(predicate);
        }
        public async Task<int> CountAsync()
        {
            return await _dbSet.CountAsync();
        }
        public async Task<decimal> SumAsync(Expression<Func<T, decimal>> selector)
        {
            return await _dbSet.SumAsync(selector);
        }
        public async Task UpdateAsync(T entity, T old = null)
        {
            if (old != null)
            {
                // Desvincula la entidad antigua para evitar conflictos de seguimiento
                _dbSet.Entry(entity).State = EntityState.Detached;

                // Adjunta la nueva entidad y establece su estado como No Modificado
                _dbSet.Attach(old);
                var entry = _dbSet.Entry(old);
                entry.State = EntityState.Unchanged;

                // Establece los valores actuales de la nueva entidad a los de la antigua
                entry.CurrentValues.SetValues(entity);

                // Marca la entidad como modificada para que se actualice en la base de datos
                entry.State = EntityState.Modified;
            }
            else
            {
                // Adjunta la nueva entidad y marca su estado como Modificado
                _dbSet.Attach(entity);
                var entry = _dbSet.Entry(entity);
                entry.State = EntityState.Modified;
            }


            //_dbSet.Update(entity);
        }
        public async Task UpdateRangeAsync(IEnumerable<T> entities, IEnumerable<T> oldEntities = null)
        {
            if (oldEntities != null)
            {
                var oldEntitiesList = oldEntities.ToList();

                foreach (var entity in entities)
                {
                    dynamic dynamicEntity = entity;
                    var oldEntity = oldEntitiesList.FirstOrDefault(e => ((dynamic)e).id == dynamicEntity.id);

                    if (oldEntity != null)
                    {
                        // Verifica si la entidad ya está siendo rastreada
                        var trackedEntity = _dbSet.Local.FirstOrDefault(e => ((dynamic)e).id == dynamicEntity.id);
                        if (trackedEntity != null)
                        {
                            // Desvincula la entidad rastreada
                            _dbSet.Entry(trackedEntity).State = EntityState.Detached;
                        }

                        // Adjunta la entidad antigua y aplica los valores actuales
                        _dbSet.Attach(oldEntity);
                        var entry = _dbSet.Entry(oldEntity);
                        entry.CurrentValues.SetValues(entity);
                        entry.State = EntityState.Modified;
                    }
                    else
                    {
                        // Verifica si la entidad ya está siendo rastreada
                        var trackedEntity = _dbSet.Local.FirstOrDefault(e => ((dynamic)e).id == dynamicEntity.id);
                        if (trackedEntity != null)
                        {
                            // Desvincula la entidad rastreada
                            _dbSet.Entry(trackedEntity).State = EntityState.Detached;
                        }

                        // Adjunta la nueva entidad y marca su estado como Modificado
                        _dbSet.Attach(entity);
                        var entry = _dbSet.Entry(entity);
                        entry.State = EntityState.Modified;
                    }
                }
            }
            else
            {
                foreach (var entity in entities)
                {
                    // Verifica si la entidad ya está siendo rastreada
                    var trackedEntity = _dbSet.Local.FirstOrDefault(e => ((dynamic)e).id == ((dynamic)entity).id);
                    if (trackedEntity != null)
                    {
                        // Desvincula la entidad rastreada
                        _dbSet.Entry(trackedEntity).State = EntityState.Detached;
                    }

                    // Adjunta la nueva entidad y marca su estado como Modificado
                    _dbSet.Attach(entity);
                    var entry = _dbSet.Entry(entity);
                    entry.State = EntityState.Modified;
                }
            }
        }

        public async Task<T> AddAsync(T entity)
        {
            await _dbSet.AddAsync(entity);

            return entity;
        }
        public async Task AddRangeAsync(IEnumerable<T> entities)
        {
            foreach (var entity in entities)
            {
                var entry = _context.Entry(entity);
                if (entry.State == EntityState.Detached)
                {
                    _dbSet.Attach(entity);
                }
            }

            await _dbSet.AddRangeAsync(entities);
        }

        public async Task RemoveAsync(T entity)
        {
            _dbSet.Remove(entity);

        }
        public async Task RemoveRange(IEnumerable<T> entities)
        {

            _dbSet.RemoveRange(entities);
            await Task.CompletedTask;
        }

        //pagination
        public async Task<IEnumerable<T>> GetAllPaginationAsync(int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!)
        {
            IQueryable<T> query = _dbSet;
            query = query.OrderBy(e => EF.Property<object>(e, orderByColumn));
            if (orderBy != null)
            {
                query = orderBy(query);
            }

            query = query.Skip((pageNumber - 1) * pageSize).Take(pageSize);

            return await query.AsNoTracking().ToListAsync();
        }

        public async Task<Entidades.PagedResult<T>> GetAllPaginationWithTotalsAsync(int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!)
        {
            IQueryable<T> query = _dbSet;
            if (orderBy != null)
            {
                query = orderBy(query);
            }
            else
            {
                query = query.OrderBy(orderByColumn + " DESC");
            }

            var totalCount = await query.CountAsync();
            query = query.Skip(pageNumber).Take(pageSize);
            var items = await query.AsNoTracking().ToListAsync();
            //var items = await query.Skip((pageNumber - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();

            return new Entidades.PagedResult<T>
            {
                Items = items,
                TotalCount = totalCount,
                PageSize = pageSize,
                CurrentPage = pageNumber
            };
        }

        public async Task<Entidades.PagedResult<T>> GetAllPaginationWithTotalsAsync(Expression<Func<T, bool>> predicate, int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!)
        {
            IQueryable<T> query = _dbSet;
            query = _dbSet.AsNoTracking().IgnoreAutoIncludes().Where(predicate);
            //query = query.OrderByDescending(e => EF.Property<object>(e, orderByColumn));
            if (orderBy != null)
            {
                query = orderBy(query);
            }
            else
            {
                query = query.OrderBy(orderByColumn + " DESC");
            }
            var totalCount = await query.CountAsync();
            query = query.Skip(pageNumber).Take(pageSize);
            var items = await query.AsNoTracking().ToListAsync();
            //var items = await query.Skip((pageNumber - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();

            return new Entidades.PagedResult<T>
            {
                Items = items,
                TotalCount = totalCount,
                PageSize = pageSize,
                CurrentPage = pageNumber
            };
        }

        public async Task<Entidades.PagedResult<T>> GetAllPaginationWithTotalsAsync(Expression<Func<T, bool>> predicate, int pageNumber = 1, int pageSize = 20, string orderByColumn = "id", Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null!, params Expression<Func<T, object>>[] includes)
        {
            IQueryable<T> query = _dbSet;
            query = _dbSet.AsNoTracking().IgnoreAutoIncludes().Where(predicate);
            foreach (var include in includes)
            {
                query = query.Include(include);
            }

            //query = query.OrderBy(e => EF.Property<object>(e, orderByColumn));
            //if (orderBy != null)
            //{
            //    query = orderBy(query);
            //}

            if (orderBy != null)
            {
                query = orderBy(query);
            }
            else
            {
                query = query.OrderBy(orderByColumn + " DESC");
            }

            var totalCount = await query.CountAsync();
            query = query.Skip(pageNumber).Take(pageSize);
            var items = await query.AsNoTracking().ToListAsync();
            //var items = await query.Skip((pageNumber - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();

            return new Entidades.PagedResult<T>
            {
                Items = items,
                TotalCount = totalCount,
                PageSize = pageSize,
                CurrentPage = pageNumber
            };
        }



        //public async Task ExecuteTransactionAsync(Func<Task> action)
        //{
        //    using (var transaction = await _context.Database.BeginTransactionAsync())
        //    {
        //        try
        //        {
        //            await action();
        //            await _context.SaveChangesAsync();
        //            transaction.Commit();
        //        }
        //        catch (Exception)
        //        {
        //            transaction.Rollback();
        //            throw;
        //        }
        //    }
        //}
    }
}
