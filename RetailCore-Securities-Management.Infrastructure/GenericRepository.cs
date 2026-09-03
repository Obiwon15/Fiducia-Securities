using Dapper;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace RetailCore_Securities_Management.Infrastructure
{
    public class GenericRepository<T> : IGenericRepository<T>, IDisposable where T : class
    {
        private readonly SecurityDbContext _dbContext;
        private bool _disposed = false;

        public GenericRepository(SecurityDbContext dbContext)
        {
            _dbContext = dbContext;
            _dbContext.ChangeTracker.Clear();
        }

        public async Task<List<T>> GetAsync(Expression<Func<T, bool>> predicate)
        {
            return await _dbContext.Set<T>().Where(predicate).AsNoTracking().ToListAsync();
        }

        public virtual async Task<T> GetByIdAsync(Guid id)
        {
            var entity = await _dbContext.Set<T>().FindAsync(id);
            return entity;
        }

        public async Task<IReadOnlyList<T>> GetPagedReponseAsync(int pageNumber, int pageSize)
        {
            return await _dbContext
                .Set<T>()
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<T> AddAsync(T entity)
        {
            try
            {
                await _dbContext.Set<T>().AddAsync(entity);
                await _dbContext.SaveChangesAsync();
            }
            catch (Exception e)
            {
                Console.WriteLine(e.GetType());
                //var error = ex.StackTrace.ToString();
                throw;
            }
            return entity;
        }

        //public async Task UpdateAsync(T entity)
        //{
        //    _dbContext.Attach(entity);

        //    _dbContext.Entry(entity).State = EntityState.Modified;
        //    await _dbContext.SaveChangesAsync();
        //}

        public async Task UpdateAsync(T entity)
        {
            try
            {
                // Get the entity type metadata
                var entityType = _dbContext.Model.FindEntityType(typeof(T));
                var primaryKey = entityType.FindPrimaryKey();
                var keyProperty = primaryKey.Properties.First();

                // Get the key value of the entity being updated
                var keyValue = keyProperty.PropertyInfo.GetValue(entity);

                // Check for a tracked entity with the same key
                var localEntity = _dbContext.Set<T>()
                    .Local
                    .FirstOrDefault(e =>
                        keyProperty.PropertyInfo.GetValue(e).Equals(keyValue));

                if (localEntity != null)
                {
                    // Detach the already tracked entity to avoid identity conflict
                    _dbContext.Entry(localEntity).State = EntityState.Detached;
                }

                // Attach and mark the new entity as modified
                _dbContext.Attach(entity);
                _dbContext.Entry(entity).State = EntityState.Modified;

                await _dbContext.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                throw;
            }
        }



        public async Task DeleteAsync(T entity)
        {
            _dbContext.Set<T>().Remove(entity);
            await _dbContext.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<T>> GetAllAsync()
        {
            return await _dbContext
                 .Set<T>()
                 .ToListAsync();
        }

        public Task<IQueryable<T>> GetAllQueryable(Expression<Func<T, bool>> filter, Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null, params Expression<Func<T, object>>[] includes)
        {
            var query = _dbContext.Set<T>().AsNoTracking();

            if (filter != null)
                query = query.Where(filter);

            var count = 0;
            if (includes is not null)
            {
                while (count < includes.Length)
                {
                    query = query.Include(includes[count]);
                    count++;
                }
            }
            if (orderBy is not null)
                query = orderBy(query);

            return Task.FromResult(query);
        }

        public async Task<IReadOnlyList<T>> GetPaginatedReponseAsync(IQueryable<T> query, int pageNumber, int pageSize)
        {
            return await
                query
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<T> GetBy(Expression<Func<T, bool>> predicate)
        {
            var result = await _dbContext.Set<T>().AsNoTracking() 
                                         .FirstOrDefaultAsync(predicate);
            return result;
        }


        public async Task<int> Count(Expression<Func<T, bool>> predicate)
        {
            return await _dbContext.Set<T>().AsNoTracking().CountAsync(predicate);
        }

        public async Task<int> AddManyAsync(List<T> entities)
        {
            await _dbContext.Set<T>().AddRangeAsync(entities);
            return await _dbContext.SaveChangesAsync();
        }

        public async Task<int> DeleteManyAsync(List<T> entities)
        {
            _dbContext.Set<T>().RemoveRange(entities);
            return await _dbContext.SaveChangesAsync();
        }

        public async Task<int> UpdateRangeAsync(List<T> entities)
        {
            _dbContext.Set<T>().UpdateRange(entities);
            return await _dbContext.SaveChangesAsync();

        }

        public async Task<IEnumerable<TResult>> ExecuteSqlQueryAsync<TResult>(string sql, object param = null, CancellationToken cancellationToken = default)
        {
            var results = await _dbContext.Connection.QueryAsync<TResult>(new CommandDefinition(sql, param, cancellationToken: cancellationToken));
            return results;
        }

        public async Task<int> ExecuteSqlCommandAsync(string sql, object param = null, CancellationToken cancellationToken = default)
        {
            var affectedRows = await _dbContext.Connection.ExecuteAsync(new CommandDefinition(sql, param, cancellationToken: cancellationToken));
            return affectedRows;
        }

        public async Task<TResult> ExecuteScalarAsync<TResult>(string sql, object param = null, CancellationToken cancellationToken = default)
        {
            return await _dbContext.Connection.ExecuteScalarAsync<TResult>(
                new CommandDefinition(sql, param, cancellationToken: cancellationToken));
        }

        public async Task<int> UpdateEntityAsync(object updateValues, object keyValue, string keyColumn = "Id", CancellationToken cancellationToken = default)
        {
            if (updateValues == null) throw new ArgumentNullException(nameof(updateValues));
            if (keyValue == null) throw new ArgumentNullException(nameof(keyValue));

            var tableName = _dbContext.Model.FindEntityType(typeof(T))?.GetTableName()
                            ?? throw new InvalidOperationException($"Unable to find table for type {typeof(T).Name}");

            var type = updateValues.GetType();
            var properties = type.GetProperties()
                .Where(p => p.Name != keyColumn && p.CanRead && p.GetValue(updateValues) != null)
                .ToList();

            if (!properties.Any())
                throw new InvalidOperationException("No updatable properties found.");

            var setClause = string.Join(", ", properties.Select(p => $"\"{p.Name}\" = @{p.Name}"));

            var sql = $"""
                        UPDATE "{tableName}"
                        SET {setClause}
                        WHERE "{keyColumn}" = @__keyValue__;
                      """;

            // Build parameters object
            var param = new DynamicParameters(updateValues);
            param.Add("__keyValue__", keyValue);

            return await _dbContext.Connection.ExecuteAsync(
                new CommandDefinition(sql, param, cancellationToken: cancellationToken));
        }

        public void ClearChanges()
        {
            _dbContext.ChangeTracker.Clear();
        }
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _dbContext.Dispose();
                }
                _disposed = true;
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
    }
}
