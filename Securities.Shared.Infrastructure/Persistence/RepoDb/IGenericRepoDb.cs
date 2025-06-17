using RepoDb;

namespace Securities.Shared.infrastructure.Persistence.RepoDb;
/// <summary>
/// Represents a generic repository interface for data access operations.
/// </summary>
/// <typeparam name="T">The type of the entity.</typeparam>
public interface IGenericRepoDb<T> where T : class
{
    /// <summary>
    /// Gets an entity by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the entity.</param>
    /// <returns>The entity if found; otherwise, null.</returns>
    Task<T?> GetByIdAsync(object id);

    /// <summary>
    /// Gets all entities of type <typeparamref name="T"/>.
    /// </summary>
    /// <returns>A collection of entities.</returns>
    Task<IEnumerable<T>> GetAllAsync();

    /// <summary>
    /// Inserts a new entity into the database.
    /// </summary>
    /// <param name="entity">The entity to insert.</param>
    /// <returns>The identifier of the inserted entity.</returns>
    Task<object> InsertAsync(T entity);

    /// <summary>
    /// Updates an existing entity in the database.
    /// </summary>
    /// <param name="entity">The entity with updated values.</param>
    /// <returns>The number of affected rows.</returns>
    Task<int> UpdateAsync(T entity);

    /// <summary>
    /// Deletes an entity from the database by its identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the entity.</param>
    /// <returns>The number of affected rows.</returns>
    Task<int> DeleteAsync(object id);

    /// <summary>
    /// Executes a raw SQL command that does not return any result set.
    /// </summary>
    /// <param name="sql">The SQL command to execute.</param>
    /// <param name="param">Optional parameters for the SQL command.</param>
    /// <returns>The number of affected rows.</returns>
    Task<int> ExecuteSqlNonQueryAsync(string sql, object? param = null);

    /// <summary>
    /// Executes a raw SQL query and returns a single result.
    /// </summary>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="sql">The SQL query to execute.</param>
    /// <param name="param">Optional parameters for the SQL query.</param>
    /// <returns>A single result object if found; otherwise, null.</returns>
    Task<TResult?> ExecuteSqlQuerySingleAsync<TResult>(string sql, object? param = null);

    /// <summary>
    /// Executes a raw SQL query and returns a collection of results.
    /// </summary>
    /// <typeparam name="TResult">The type of the results.</typeparam>
    /// <param name="sql">The SQL query to execute.</param>
    /// <param name="param">Optional parameters for the SQL query.</param>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    /// <returns>A collection of result objects.</returns>
    Task<IEnumerable<TResult>> ExecuteSqlQueryAsync<TResult>(string sql, object? param = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks if an entity exists based on a predicate.
    /// </summary>
    /// <param name="where">The condition to check for existence.</param>
    /// <returns>True if an entity exists; otherwise, false.</returns>
    Task<bool> ExistsAsync(object where);

    /// <summary>
    /// Checks if an entity exists by its ID.
    /// </summary>
    /// <param name="id">The unique identifier of the entity.</param>
    /// <returns>True if the entity exists; otherwise, false.</returns>
    Task<bool> ExistsByIdAsync(object id);

    /// <summary>
    /// Retrieves entities based on a specified condition.
    /// </summary>
    /// <param name="where">The condition to filter entities.</param>
    /// <returns>A collection of filtered entities.</returns>
    Task<IEnumerable<T>> GetWhereAsync(object where, IEnumerable<OrderField>? orderBy = default, int limit = 0);

    /// <summary>
    /// Executes a multi-mapping query joining two tables using RepoDb.
    /// </summary>
    /// <typeparam name="T1">The first entity type.</typeparam>
    /// <typeparam name="T2">The second entity type.</typeparam>
    /// <typeparam name="TResult">The result type (usually T1 with T2 loaded as property).</typeparam>
    /// <param name="sql">The SQL query string.</param>
    /// <param name="map">The mapping function to map T1 and T2 into TResult.</param>
    /// <param name="param">Optional parameters for the SQL query.</param>
    /// <returns>List of mapped result records.</returns>
    Task<IEnumerable<TResult>> QueryWithJoinAsync<T1, T2, TResult>(string sql, Func<T1, T2, TResult> map, object? param = null);
}
