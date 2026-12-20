using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Persons;

/// <summary>Фильтры простого выбора лица из legacy PersonSimpleSelect.</summary>
public sealed record PersonSimpleSearchFilter : PersonSimpleLookupFilter
{
    /// <summary>Искать с начала слова вместо совпадения в любом месте.</summary>
    public bool StartsWith { get; init; }
}

/// <summary>Источник простого выбора лица с фильтрами legacy и проверкой восстановления по ID.</summary>
public sealed class PersonSimpleSelectDataSource(DbManager db, PersonSimpleSearchFilter? filter = null)
    : IClaySelectDataSource<PersonLookup, int?>, IDisposable
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<PersonLookup>> SearchAsync(
        ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        var rows = await PersonSimpleLookupData.SearchAsync(db, filter, request.SearchText,
            filter?.StartsWith ?? false, request.Limit, cancellationToken);
        return new() { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public Task<PersonLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        PersonSimpleLookupData.GetByIdAsync(db, filter, id, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => db.Dispose();
}
