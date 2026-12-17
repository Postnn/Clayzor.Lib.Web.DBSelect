using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Entities.Resources;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Equipment;

/// <summary>Источник ресурсов из отдельной базы справочников.</summary>
public sealed class ResourceSelectDataSource : IClaySelectDataSource<ResourceLookup, int?>, IDisposable
{
    private readonly DbManager _db;

    /// <summary>Создаёт источник и принимает владение переданным менеджером подключения.</summary>
    public ResourceSelectDataSource(DbManager db) => _db = db;

    /// <inheritdoc />
    public async Task<ClaySelectResult<ResourceLookup>> SearchAsync(
        ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = (await _db.QueryRequiredAsync<ResourceLookup>(SQLQueries.SELECT_РесурсыДляВыбора, new
        {
            Search = request.SearchText,
            LimitPlusOne = request.Limit + 1,
        }, cancellationToken: cancellationToken)).ToList();
        cancellationToken.ThrowIfCancellationRequested();
        return new ClaySelectResult<ResourceLookup>
        {
            Items = rows.Take(request.Limit).ToList(),
            HasMore = rows.Count > request.Limit,
        };
    }

    /// <inheritdoc />
    public async Task<ResourceLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is null or <= 0)
            return null;
        cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.QueryRequiredAsync<ResourceLookup>(SQLQueries.SELECT_РесурсПоИдентификатору, new { Id = id.Value }, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return rows.FirstOrDefault();
    }

    /// <summary>Перечитывает выбор с проверкой исходных корней и организаций до передачи значения в ClaySelect.</summary>
    public async Task<ResourceLookup?> ResolveChoiceAsync(int id, ResourceWindowScope window, CancellationToken token)
    {
        if (id <= 0) return null;
        if (window.Scope.Roots.Count == 0 && window.Organisations == null)
            return await GetByIdAsync(id, token);
        var query = new ResourceQuery(window.Scope,
            new ResourcePersons(window.Organisations != null, false, window.Organisations ?? []), "", false);
        var row = await ResourceSearch.ChoiceAsync(_db, query, id, token);
        if (row == null) return null;
        return new ResourceLookup { Id = id, Name = string.IsNullOrEmpty(row.Name) ? $"#{id}" : row.Name };
    }

    /// <summary>Зависимый выбор родителя с одинаковой проверкой в списке и при восстановлении.</summary>
    public IClaySelectDataSource<ResourceLookup, int?> ForParents(ResourceScope scope, int? exclude) =>
        new ParentSource(_db, scope, exclude);

    private sealed class ParentSource(DbManager db, ResourceScope scope, int? exclude) : IClaySelectDataSource<ResourceLookup, int?>
    {
        /// <inheritdoc />
        public async Task<ClaySelectResult<ResourceLookup>> SearchAsync(ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
        {
            var rows = await ResourceNode.ParentsAsync(db, scope, exclude, request.SearchText, null, request.Limit + 1, cancellationToken);
            return new ClaySelectResult<ResourceLookup> { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Length > request.Limit };
        }

        /// <inheritdoc />
        public async Task<ResourceLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
            id is not > 0 ? null : (await ResourceNode.ParentsAsync(db, scope, exclude, "", id, 1, cancellationToken)).SingleOrDefault();
    }

    /// <summary>Освобождает отдельное подключение к базе ресурсов.</summary>
    public void Dispose() => _db.Dispose();
}
