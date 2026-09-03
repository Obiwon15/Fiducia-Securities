using System.Linq.Expressions;


namespace RetailCore_Securities_Management.Infrastructure
{
    public interface IGenericRepository<T> : IDisposable where T : class
    {
        Task<List<T>> GetAsync(Expression<Func<T, bool>> predicate);
        Task<T> GetByIdAsync(Guid id);
        Task<IReadOnlyList<T>> GetPagedReponseAsync(int pageNumber, int pageSize);
        Task<T> AddAsync(T entity);
        Task UpdateAsync(T entity);
        Task DeleteAsync(T entity);
        Task<IReadOnlyList<T>> GetAllAsync();
        Task<IQueryable<T>> GetAllQueryable(Expression<Func<T, bool>> filter, Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null, params Expression<Func<T, object>>[] includes);
        Task<IReadOnlyList<T>> GetPaginatedReponseAsync(IQueryable<T> query, int pageNumber, int pageSize);
        Task<T> GetBy(Expression<Func<T, bool>> predicate);
        Task<int> Count(Expression<Func<T, bool>> predicate);
        Task<int> AddManyAsync(List<T> entities);
        Task<int> DeleteManyAsync(List<T> entities);
        Task<int> UpdateRangeAsync(List<T> entities);
        Task<IEnumerable<TResult>> ExecuteSqlQueryAsync<TResult>(string sql, object param = null, CancellationToken cancellationToken = default);
        Task<int> ExecuteSqlCommandAsync(string sql, object param = null, CancellationToken cancellationToken = default);
        Task<TResult> ExecuteScalarAsync<TResult>(string sql, object param = null, CancellationToken cancellationToken = default);
        Task<int> UpdateEntityAsync(object updateValues, object keyValue, string keyColumn = "Id", CancellationToken cancellationToken = default);
        void ClearChanges();
    }
}
