using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Infrastructure
{
    public interface IGenericRepository<T> : IDisposable where T : class
    {
        Task<T> GetByIdAsync(Guid id);
        Task<IReadOnlyList<T>> GetPagedReponseAsync(int pageNumber, int pageSize);
        Task<T> AddAsync(T entity);
        Task UpdateAsync(T entity);
        Task DeleteAsync(T entity);
        Task<IReadOnlyList<T>> GetAllAsync();
        Task<IQueryable<T>> GetAllQueryable(Expression<Func<T, bool>> filter, Func<IQueryable<T>, IOrderedQueryable<T>> orderBy = null, params Expression<Func<T, object>>[] includes);
        Task<IReadOnlyList<T>> GetPaginatedReponseAsync(IQueryable<T> query, int pageNumber, int pageSize);
        Task<IReadOnlyList<T>> GetByInterpolatedSqlAsync(FormattableString sql);
        Task<IReadOnlyList<T>> GetByRawSqlAsync(string sql, params object[] parameters);
        Task<T> GetBy(Expression<Func<T, bool>> predicate);
        Task<int> Count(Expression<Func<T, bool>> predicate);
        Task<int> AddManyAsync(List<T> entities);
        Task<int> DeleteManyAsync(List<T> entities);
        Task<int> UpdateRangeAsync(List<T> entities);
        void ClearChanges();
    }
}
