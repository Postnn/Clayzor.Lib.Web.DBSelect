using Clayzor.Lib.Entities.Resources;
using Clayzor.Lib.Web.Controls.Services;

namespace Clayzor.Lib.Web.DBSelect.Equipment;

/// <summary>Ограничения из адреса вызывающей стороны, одинаковые при открытии и при приёме результата.</summary>
public sealed record ResourceWindowScope(ResourceScope Scope, int[]? Organisations)
{
    /// <summary>Разбирает исходный адрес без повторного декодирования и без доверия данным ответа.</summary>
    public static ResourceWindowScope Parse(Uri address)
    {
        var query = ClayPageQuery.Parse(address, "ResourceRoot", "Parent", "_resourceRoot", "orgList", "_orgList",
            "root", "ids", "searchParams", "currency", "isnotperson", "resource", "editable", "adminable");
        string? Read(string key) => query.TryGetValue(key, out var value) ? value.ToString() : null;
        if (new[] { "root", "ids", "searchParams", "currency", "isnotperson", "resource", "editable", "adminable" }.Any(query.ContainsKey))
            throw new FormatException("Неподдерживаемое ограничение формы поиска.");
        var scope = ResourceScope.Search(Read("ResourceRoot"), Read("Parent"));
        if (Read("_resourceRoot") is string shortened)
        {
            if (scope.Roots.Count != 0) throw new FormatException("Переданы несовместимые корни поиска.");
            scope = ResourceScope.ShortRoot(shortened);
        }
        int[]? orgs = null;
        foreach (var key in new[] { "orgList", "_orgList" })
            if (Read(key) is { } value) orgs = ResourceScope.Codes(value);
        return new(scope, orgs);
    }
}
