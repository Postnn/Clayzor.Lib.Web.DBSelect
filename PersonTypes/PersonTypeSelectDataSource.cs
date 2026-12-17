using System.Globalization;
using Clayzor.Lib.Entities.PersonTypes;
using Clayzor.Lib.Web.Controls.Components.Select;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

namespace Clayzor.Lib.Web.DBSelect.PersonTypes;

/// <summary>Источник одного поля. При смене каталога результат прежнего запроса не принимается.</summary>
public sealed class PersonTypeSelectDataSource(PersonTypeLookup lookup, PersonLookupKind kind, bool includeAll = false)
    : IClaySelectDataSource<PersonTypeOption, int?>
{
    private long _generation;
    private CatalogKey? _catalog;

    /// <summary>Меняет область выбора и разрешает прежнюю тему заново в новой области.</summary>
    public Task<PersonTypeOption?> SetCatalogAsync(CatalogKey? catalog, int? previousId, CancellationToken token = default)
    {
        if (kind == PersonLookupKind.Catalog) throw new InvalidOperationException("Каталог не зависит от темы.");
        if (catalog is { Value: < 0 }) throw new ArgumentOutOfRangeException(nameof(catalog));
        _generation++;
        _catalog = catalog is { Value: 0 } ? null : catalog;
        return GetByIdAsync(previousId, token);
    }

    /// <inheritdoc />
    public async Task<ClaySelectResult<PersonTypeOption>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var generation = _generation;
        var limit = request.Limit > 0 ? Math.Min(request.Limit, 8) : 8;
        var rows = await lookup.FindAsync(kind, _catalog, includeAll, request.SearchText.Trim(), null, limit + 1, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (generation != _generation) return new();
        return new() { Items = rows.Take(limit).ToArray(), HasMore = rows.Length > limit };
    }

    /// <inheritdoc />
    public async Task<PersonTypeOption?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id == null) return null;
        var generation = _generation;
        var rows = await lookup.FindAsync(kind, _catalog, includeAll, "", id, 2, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return generation == _generation && rows is [var item] && item.Id == id ? item : null;
    }

    /// <summary>Открытие разрешённой карточки. Синтетическая строка и потерянные ключи исключены.</summary>
    public async Task<string?> DetailsAsync(IConfiguration config, int? acceptedId, CancellationToken token = default)
    {
        if (kind == PersonLookupKind.Type || acceptedId is not > 0 || await GetByIdAsync(acceptedId, token) == null)
            return null;
        return PersonLookupUrl.Build(config, kind == PersonLookupKind.Theme ? "URI_theme_form" : "URI_catalog_form",
            new() { ["id"] = acceptedId.Value.ToString(CultureInfo.InvariantCulture) });
    }

    /// <summary>Создаёт адрес с областью текущего поля. Поздний ответ проходит повторное разрешение ключа.</summary>
    public async Task<PersonTypeOption?> ChooseAsync(IConfiguration config, int client, string text,
        Func<string, CancellationToken, Task<int?>> open, CancellationToken token = default)
    {
        if (kind == PersonLookupKind.Catalog) return null;
        var generation = _generation;
        var url = PersonLookupUrl.Search(config, kind == PersonLookupKind.Theme ? "URI_theme_search" : "URI_types_search",
            client, text, _catalog);
        if (url == null) return null;
        var id = await open(url, token);
        token.ThrowIfCancellationRequested();
        return generation == _generation ? await GetByIdAsync(id, token) : null;
    }
}

internal static class PersonLookupUrl
{
    internal static string? Search(IConfiguration config, string key, int client, string text, CatalogKey? catalog)
    {
        var query = new Dictionary<string, string?>
        {
            ["return"] = "1", ["clid"] = client.ToString(CultureInfo.InvariantCulture), ["search"] = text
        };
        if (catalog.HasValue) query["catid"] = catalog.Value.Value.ToString(CultureInfo.InvariantCulture);
        return Build(config, key, query);
    }

    internal static string? Build(IConfiguration config, string key, Dictionary<string, string?> query)
    {
        if (!Uri.TryCreate(config[key], UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")
            || url.UserInfo.Length != 0 || url.Fragment.Length != 0) return null;
        var existing = QueryHelpers.ParseQuery(url.Query);
        if (existing.ContainsKey("catid") || existing.ContainsKey("_catid") || query.Keys.Any(existing.ContainsKey))
            return null;
        return QueryHelpers.AddQueryString(url.AbsoluteUri, query);
    }
}
