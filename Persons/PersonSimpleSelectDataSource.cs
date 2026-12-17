using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Web.Controls.Components.Select;
using Dapper;

namespace Clayzor.Lib.Web.DBSelect.Persons;

/// <summary>Фильтры простого выбора лица из legacy PersonSimpleSelect.</summary>
public sealed record PersonSimpleSearchFilter
{
    /// <summary>Искать с начала названия вместо совпадения в любом месте.</summary>
    public bool StartsWith { get; init; }
    /// <summary>Разрешённые ID.</summary>
    public IReadOnlyList<int>? Ids { get; init; }
    /// <summary>Исключённые ID.</summary>
    public IReadOnlyList<int>? NotIds { get; init; }
    /// <summary>Разрешённые типы лиц.</summary>
    public IReadOnlyList<int>? PersonTypes { get; init; }
    /// <summary>Признак государственной организации.</summary>
    public bool? IsState { get; init; }
    /// <summary>Признак проверенного лица.</summary>
    public bool? IsChecked { get; init; }
    /// <summary>Признак банка.</summary>
    public bool? IsBank { get; init; }
    /// <summary>Разрешённые ИНН.</summary>
    public IReadOnlyList<string>? Inns { get; init; }
    /// <summary>Исключённые ИНН.</summary>
    public IReadOnlyList<string>? NotInns { get; init; }
    /// <summary>Разрешённые территории.</summary>
    public IReadOnlyList<int>? TerritoryIds { get; init; }
    /// <summary>Исключённые территории.</summary>
    public IReadOnlyList<int>? NotTerritoryIds { get; init; }
    /// <summary>Разрешённые бизнес-проекты.</summary>
    public IReadOnlyList<int>? BusinessProjectIds { get; init; }
    /// <summary>Исключённые бизнес-проекты.</summary>
    public IReadOnlyList<int>? NotBusinessProjectIds { get; init; }
}

/// <summary>Источник простого выбора лица с фильтрами legacy и проверкой восстановления по ID.</summary>
public sealed class PersonSimpleSelectDataSource(DbManager db, PersonSimpleSearchFilter? filter = null)
    : IClaySelectDataSource<PersonLookup, int?>, IDisposable
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<PersonLookup>> SearchAsync(
        ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        var parameters = FilterSql(out var where);
        parameters.Add("Search", request.SearchText);
        parameters.Add("LimitPlusOne", request.Limit + 1);
        var sql = $"""
            SELECT TOP (@LimitPlusOne) КодЛица, Кличка
            FROM dbo.vwЛица
            {where}
            ORDER BY Кличка, КодЛица
            """;
        var rows = (await db.QueryRequiredAsync<PersonLookup>(sql, parameters, cancellationToken)).ToList();
        return new() { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<PersonLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is null or <= 0) return null;
        var parameters = FilterSql(out var where);
        where = where.Length == 0 ? "WHERE КодЛица = @Id" : $"{where} AND КодЛица = @Id";
        parameters.Add("Id", id.Value);
        return (await db.QueryRequiredAsync<PersonLookup>(
            $"SELECT TOP (1) КодЛица, Кличка FROM dbo.vwЛица {where}", parameters, cancellationToken)).FirstOrDefault();
    }

    private DynamicParameters FilterSql(out string where)
    {
        var parameters = new DynamicParameters();
        var conditions = new List<string>();
        if (filter is not null)
        {
            var search = filter.StartsWith ? "" : "%";
            conditions.Add($"(@Search = '' OR НазваниеRL LIKE Инвентаризация.dbo.fn_ReplaceRusLat(Инвентаризация.dbo.fn_ReplaceKeySymbols(@Search)) + '{search}%')");
            AddIds(conditions, parameters, "КодЛица", filter.Ids, filter.NotIds);
            AddIds(conditions, parameters, "ТипЛица", filter.PersonTypes, null);
            AddFlag(conditions, "ГосОрганизация", filter.IsState);
            AddFlag(conditions, "Проверено", filter.IsChecked);
            if (filter.IsBank is not null)
                conditions.Add(filter.IsBank.Value ? "(БИК <> '' OR SWIFT <> '')" : "(БИК = '' AND SWIFT = '')");
            AddStrings(conditions, parameters, "ИНН", filter.Inns, filter.NotInns);
            AddIds(conditions, parameters, "КодТерритории", filter.TerritoryIds, filter.NotTerritoryIds);
            AddIds(conditions, parameters, "КодБизнесПроекта", filter.BusinessProjectIds, filter.NotBusinessProjectIds);
        }
        else
            conditions.Add("(@Search = '' OR НазваниеRL LIKE Инвентаризация.dbo.fn_ReplaceRusLat(Инвентаризация.dbo.fn_ReplaceKeySymbols(@Search)) + '%')");
        where = conditions.Count == 0 ? "" : $"WHERE {string.Join(" AND ", conditions)}";
        return parameters;
    }

    private static void AddIds(List<string> conditions, DynamicParameters parameters,
        string column, IReadOnlyList<int>? included, IReadOnlyList<int>? excluded)
    {
        if (included is not null) conditions.Add($"{column} IN @{column}Ids");
        if (excluded is not null) conditions.Add($"{column} NOT IN @{column}NotIds");
        if (included is not null) parameters.Add($"{column}Ids", included);
        if (excluded is not null) parameters.Add($"{column}NotIds", excluded);
    }

    private static void AddStrings(List<string> conditions, DynamicParameters parameters,
        string column, IReadOnlyList<string>? included, IReadOnlyList<string>? excluded)
    {
        if (included is not null) conditions.Add($"{column} IN @{column}Values");
        if (excluded is not null) conditions.Add($"{column} NOT IN @{column}NotValues");
        if (included is not null) parameters.Add($"{column}Values", included);
        if (excluded is not null) parameters.Add($"{column}NotValues", excluded);
    }

    private static void AddFlag(List<string> conditions, string column, bool? value)
    {
        if (value is not null) conditions.Add($"{column} = {(value.Value ? "1" : "0")}");
    }

    /// <inheritdoc />
    public void Dispose() => db.Dispose();
}
