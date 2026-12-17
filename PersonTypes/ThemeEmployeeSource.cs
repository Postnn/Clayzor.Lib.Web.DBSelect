using System.Globalization;
using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Entities.PersonTypes;
using Clayzor.Lib.Web.Controls.Components.Select;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.WebUtilities;

namespace Clayzor.Lib.Web.DBSelect.PersonTypes;

/// <summary>Подбор через DS_user. Исторический режим используется только при просмотре назначений.</summary>
public sealed class ThemeEmployeeSource(DbManager users, bool history = false, bool acceptUsersSelection = false) : IClaySelectDataSource<Employee, int?>
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<Employee>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var limit = request.Limit > 0 ? Math.Min(request.Limit, 8) : 8;
        var rows = await ThemeEmployees.FindAsync(users, history, request.SearchText.Trim(), null, limit + 1, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new() { Items = rows.Take(limit).ToArray(), HasMore = rows.Length > limit };
    }

    /// <inheritdoc />
    public async Task<Employee?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not > 0) return null;
        var rows = await ThemeEmployees.FindAsync(users, history || acceptUsersSelection, "", new(id.Value), 2, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (rows is not [var row] || row.Id != id) return null;
        return history || row.EmploymentStatus == 0 || (acceptUsersSelection && row.EmploymentStatus is 1 or 2) ? row : null;
    }

    /// <summary>Повторно проверяет выбранного сотрудника, в том числе после расширенного поиска.</summary>
    public async Task<string?> DetailsAsync(IConfiguration config, int? acceptedId, CancellationToken token = default) =>
        await GetByIdAsync(acceptedId, token) is Employee person
            ? PersonLookupUrl.Build(config, "URI_user_form", new() { ["employeeId"] = person.Id.ToString(CultureInfo.InvariantCulture) })
            : null;

    /// <summary>В Users ограничивается только состояние. Учётная запись проверяется при разрешении ID.</summary>
    public static string SearchUrl(Uri address, string text)
    {
        var url = new UriBuilder(address);
        var query = QueryHelpers.ParseQuery(url.Query);
        query.Remove("userstate");
        query.Remove("search");
        url.Query = "";
        return QueryHelpers.AddQueryString(QueryHelpers.AddQueryString(url.Uri.AbsoluteUri, query),
            new Dictionary<string,string?> { ["userstate"]="3", ["search"]=text });
    }

    /// <summary>Возврат расширенного поиска не даёт разрешения обойти фильтр состояний.</summary>
    public async Task<Employee?> ChooseAsync(IConfiguration config, int client, string text,
        Func<string, CancellationToken, Task<int?>> open, CancellationToken token = default)
    {
        var url = PersonLookupUrl.Search(config, "URI_user_search", client, text, null);
        return url == null ? null : await GetByIdAsync(await open(SearchUrl(new Uri(url),text), token), token);
    }
}
