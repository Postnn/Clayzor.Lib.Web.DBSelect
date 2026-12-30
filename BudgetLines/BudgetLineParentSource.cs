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
        var text = (request.SearchText ?? "").Trim();
        var rows = await data.Read(actor, rootId, BudgetLineRead.Parents, cancellationToken, exclude, phrase: text);
        var filtered = rows.Where(x => x.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
            x.Id.ToString() == text).Take(request.Limit + 1).ToList();
        return new() { Items = filtered.Take(request.Limit).ToList(), HasMore = rows.FirstOrDefault()?.Total > request.Limit };
    }

    /// <inheritdoc />
    public async Task<BudgetLine?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not > 0) return null;
        var selected = (await data.Read(actor, rootId, BudgetLineRead.Selected, cancellationToken, ids: [id.Value]))
            .Single();
        var branch = await data.Read(actor, rootId, BudgetLineRead.Branch, cancellationToken, exclude);
        return branch.Any(x => x.Id == id.Value) ? null : selected;
    }
}
