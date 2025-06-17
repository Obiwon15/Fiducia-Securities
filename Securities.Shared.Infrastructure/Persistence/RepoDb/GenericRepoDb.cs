using Dapper;
using RepoDb;

namespace Securities.Shared.infrastructure.Persistence.RepoDb;

public class GenericRepoDb<T> : IGenericRepoDb<T> where T : class
{
    private readonly ApplicationDbContext _dbContext;
    public GenericRepoDb(ApplicationDbContext dbContext) => _dbContext = dbContext;

    /// <inheritdoc />
    public async Task<T?> GetByIdAsync(object id)
    {
        return await _dbContext.Connection.QueryAsync<T>(new { Id = id }).ContinueWith(t => t.Result.FirstOrDefault());
    }

    /// <inheritdoc />
    public async Task<IEnumerable<T>> GetAllAsync()
    {
        return await _dbContext.Connection.QueryAllAsync<T>();
    }

    /// <inheritdoc />
    public async Task<object> InsertAsync(T entity)
    {
        return await _dbContext.Connection.InsertAsync(entity);
    }

    /// <inheritdoc />
    public async Task<int> UpdateAsync(T entity)
    {
        return await _dbContext.Connection.UpdateAsync(entity);
    }

    /// <inheritdoc />
    public async Task<int> DeleteAsync(object id)
    {
        return await _dbContext.Connection.DeleteAsync<T>(new { Id = id });
    }

    /// <inheritdoc />
    public async Task<IEnumerable<T>> GetWhereAsync(object where, IEnumerable<OrderField> orderBy = default, int limit = 0)
    {
        return await _dbContext.Connection.QueryAsync<T>(where, orderBy: orderBy, top: limit);
    }

    /// <inheritdoc />
    public async Task<IEnumerable<TResult>> ExecuteSqlQueryAsync<TResult>(string sql, object? param = null, CancellationToken cancellationToken = default)
    {
        var results = await _dbContext.Connection.ExecuteQueryAsync<TResult>(sql, param, cancellationToken: cancellationToken);
        return results;
    }

    /// <inheritdoc />
    public async Task<TResult?> ExecuteSqlQuerySingleAsync<TResult>(string sql, object? param = null)
    {
        var result = await _dbContext.Connection.ExecuteQueryAsync<TResult>(sql, param);
        return result.FirstOrDefault();
    }

    /// <inheritdoc />
    public async Task<int> ExecuteSqlNonQueryAsync(string sql, object? param = null)
    {
        var rowsAffected = await _dbContext.Connection.ExecuteNonQueryAsync(sql, param);
        return rowsAffected;
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(object where)
    {
        var count = await _dbContext.Connection.CountAsync<T>(where);
        return count > 0;
    }

    /// <inheritdoc />
    public async Task<bool> ExistsByIdAsync(object id)
    {
        var count = await _dbContext.Connection.CountAsync<T>(new { Id = id });
        return count > 0;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<TResult>> QueryWithJoinAsync<T1, T2, TResult>(
    string sql,
    Func<T1, T2, TResult> map,
    object? param = null)
    {
        return await _dbContext.Connection.QueryAsync<T1, T2, TResult>(
            sql,
            map,
            param
        );
    }
}