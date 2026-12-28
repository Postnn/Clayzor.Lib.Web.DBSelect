using Clayzor.Lib.Entities.Documents.Vacation;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Documents;

/// <summary>Один серверный контекст для списка, разрешения кода и внешнего подтверждения.</summary>
public sealed class VacationOptionsSource(IVacationDirectory directory,Func<VacationFilter> context)
    : IClaySelectDataSource<VacationOption,int?>
{
    /// <inheritdoc/>
    public async Task<ClaySelectResult<VacationOption>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken=default)
    {
        var scope=context() with { Historical=false };
        var limit=Math.Clamp(request.Limit,1,scope.Lookup==VacationLookup.Deputy ? 20 : 100);
        var rows=await directory.FindAsync(scope,request.SearchText??"",limit+1,null,cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (scope!=context()) return new() { Items=[] };
        return new() { Items=rows.Take(limit).ToArray(), HasMore=rows.Count>limit };
    }

    /// <inheritdoc/>
    public async Task<VacationOption?> GetByIdAsync(int? id,CancellationToken cancellationToken=default)
    {
        if (id is not >0) return null;
        var scope=context() with { Historical=false };
        var rows=await directory.FindAsync(scope,"",1,id,cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (scope!=context()) return null;
        var item=rows.SingleOrDefault(x=>x.Id==id);
        return scope.Lookup==VacationLookup.Worker && item?.Group==true ||
               scope.Lookup==VacationLookup.Kind && !VacationDefinition.CanUseKind(id.Value,scope.Sex) ? null : item;
    }
}
