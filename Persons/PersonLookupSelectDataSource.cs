using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Persons;

/// <summary>Фильтр связи по стороне, типам и режиму текстового поиска.</summary>
public sealed record PersonLinkLookupFilter
{
    /// <summary>Фиксированный родитель; видимой стороной становится потомок.</summary>
    public int? ParentId { get; init; }
    /// <summary>Фиксированный потомок; видимой стороной становится родитель.</summary>
    public int? ChildId { get; init; }
    /// <summary>Допустимые типы связи; пустой набор означает все.</summary>
    public IReadOnlyList<int> TypeIds { get; init; } = [];
    /// <summary>Искать с начала подписи.</summary>
    public bool StartsWith { get; init; }
}

/// <summary>Источник связей с противоположной видимой стороной для ЮЛ и ФЛ.</summary>
public sealed class PersonLinkSelectDataSource(DbManager db, PersonLinkLookupFilter? filter = null)
    : IClaySelectDataSource<PersonLinkLookup, int?>, IDisposable
{
    private readonly PersonLinkLookupFilter _filter = filter ?? new();

    /// <inheritdoc />
    public async Task<ClaySelectResult<PersonLinkLookup>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default) => await SearchPageAsync(request, 1, cancellationToken);

    /// <summary>Возвращает страницу начиная с одноосновного StartFrom.</summary>
    public async Task<ClaySelectResult<PersonLinkLookup>> SearchPageAsync(ClaySelectSearchRequest request,
        int startFrom, CancellationToken cancellationToken = default)
    {
        var rows = await PersonLookupSelectionData.SearchLinksAsync(db, request.SearchText, _filter.StartsWith,
            _filter.ParentId, _filter.ChildId, _filter.TypeIds, startFrom, request.Limit + 1,
            cancellationToken: cancellationToken);
        return new() { Items = rows.Take(request.Limit).Select(Project).ToList(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<PersonLinkLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not > 0) return null;
        var rows = await PersonLookupSelectionData.SearchLinksAsync(db, null, false, _filter.ParentId,
            _filter.ChildId, _filter.TypeIds, 1, 1, id.Value, cancellationToken);
        return rows.SingleOrDefault() is { } row ? Project(row) : null;
    }

    private PersonLinkLookup Project(PersonLinkLookup row) => row with
    {
        Name = _filter.ParentId.HasValue && !_filter.ChildId.HasValue ? row.ChildName :
            _filter.ChildId.HasValue && !_filter.ParentId.HasValue ? row.ParentName : $"{row.ParentName} / {row.ChildName}"
    };

    /// <inheritdoc />
    public void Dispose() => db.Dispose();
}

/// <summary>Фильтр контактов по владельцу и допустимым типам.</summary>
public sealed record PersonContactLookupFilter(int PersonId)
{
    /// <summary>Допустимые типы контактов; пустой набор означает все.</summary>
    public IReadOnlyList<int> TypeIds { get; init; } = [];
    /// <summary>Тип владельца: 1 — родитель ЮЛ, 2 — потомок ФЛ.</summary>
    public int OwnerPersonType { get; init; }
}

/// <summary>Источник контактов владельца с повторной проверкой GetById.</summary>
public sealed class PersonContactSelectDataSource(DbManager db, PersonContactLookupFilter filter)
    : IClaySelectDataSource<PersonContactLookup, int?>, IDisposable
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<PersonContactLookup>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var rows = await PersonLookupSelectionData.SearchContactsAsync(db, filter.PersonId, request.SearchText,
            filter.TypeIds, cancellationToken);
        return new() { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public Task<PersonContactLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        id is > 0 ? PersonLookupSelectionData.GetContactByIdAsync(db, filter.PersonId, filter.TypeIds,
            id.Value, filter.OwnerPersonType, cancellationToken) : Task.FromResult<PersonContactLookup?>(null);

    /// <inheritdoc />
    public void Dispose() => db.Dispose();
}
