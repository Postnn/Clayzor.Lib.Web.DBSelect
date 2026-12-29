using Clayzor.Lib.Entities.BudgetLines;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.BudgetLines;

/// <summary>Поиск допустимого родителя статьи без её собственной ветви.</summary>
public sealed class BudgetLineParentSource(BudgetLineDirectory data, int actor, int? rootId, int exclude)
    : IClaySelectDataSource<BudgetLine, int?>
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<BudgetLine>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var rows = await data.Read(actor, rootId, BudgetLineRead.Parents, cancellationToken, exclude);
        var text = request.SearchText ?? "";
        var filtered = rows.Where(x => x.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
            x.Id.ToString() == text).Take(request.Limit + 1).ToList();
        return new() { Items = filtered.Take(request.Limit).ToList(), HasMore = filtered.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<BudgetLine?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not > 0) return null;
        return (await data.Read(actor, rootId, BudgetLineRead.Parents, cancellationToken, exclude))
            .SingleOrDefault(x => x.Id == id);
    }
}
