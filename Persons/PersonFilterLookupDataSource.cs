using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Persons;

/// <summary>Источник справочников дополнительных фильтров Persons через DS_person.</summary>
public sealed class PersonFilterLookupDataSource(DbManager db, PersonFilterLookupKind kind)
    : IClaySelectDataSource<PersonFilterLookup, int?>, IDisposable
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<PersonFilterLookup>> SearchAsync(
        ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sql = kind switch
        {
            PersonFilterLookupKind.BusinessProject => SQLQueries.SELECT_PersonFilterBusinessProjects,
            PersonFilterLookupKind.Country => SQLQueries.SELECT_PersonFilterCountries,
            PersonFilterLookupKind.Theme => SQLQueries.SELECT_PersonFilterThemes,
            _ => throw new InvalidOperationException("Для ОПФ используется чтение полного списка.")
        };
        var rows = (await db.QueryRequiredAsync<PersonFilterLookup>(sql,
            new { Search = request.SearchText, LimitPlusOne = request.Limit + 1 }, cancellationToken)).ToList();
        cancellationToken.ThrowIfCancellationRequested();
        return new() { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<PersonFilterLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is null) return null;
        var sql = kind switch
        {
            PersonFilterLookupKind.BusinessProject => SQLQueries.SELECT_PersonFilterBusinessProjectById,
            PersonFilterLookupKind.Country => SQLQueries.SELECT_PersonFilterCountryById,
            PersonFilterLookupKind.Theme => SQLQueries.SELECT_PersonFilterThemeById,
            _ => throw new InvalidOperationException("Для ОПФ используется чтение полного списка.")
        };
        cancellationToken.ThrowIfCancellationRequested();
        return (await db.QueryRequiredAsync<PersonFilterLookup>(sql, new { Id = id.Value }, cancellationToken))
            .FirstOrDefault();
    }

    /// <summary>Читает ОПФ один раз с исходным видом лица для последующей локальной фильтрации.</summary>
    public Task<IEnumerable<PersonFilterLookup>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        if (kind != PersonFilterLookupKind.IncorporationForm)
            throw new InvalidOperationException("Полный список предусмотрен только для ОПФ.");
        return db.QueryRequiredAsync<PersonFilterLookup>(SQLQueries.SELECT_PersonFilterIncorporationForms,
            cancellationToken: cancellationToken);
    }

    /// <summary>Восстанавливает подписи уже выбранных тем в одном запросе.</summary>
    public async Task<IReadOnlyList<PersonFilterLookup>> GetByIdsAsync(IReadOnlyList<int> ids,
        CancellationToken cancellationToken = default)
    {
        if (kind != PersonFilterLookupKind.Theme) throw new InvalidOperationException("Список предусмотрен для тем.");
        if (ids.Count == 0) return [];
        if (ids.Any(id => id <= 0)) throw new ArgumentOutOfRangeException(nameof(ids));
        return (await db.QueryRequiredAsync<PersonFilterLookup>(SQLQueries.SELECT_PersonFilterThemeSet,
            new { Ids = string.Join(',', ids.Distinct()) }, cancellationToken)).ToArray();
    }

    /// <summary>Освобождает выделенное источнику подключение.</summary>
    public void Dispose() => db.Dispose();
}
