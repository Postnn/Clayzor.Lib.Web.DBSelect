using Clayzor.Lib.Entities.BProjects;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Persons;

/// <summary>Подбор родителя внутри разрешённых корней, без собственной ветви.</summary>
public sealed class ProjectParentSource(ProjectDirectory data,int actor,ProjectArea area,int exclude)
    : IClaySelectDataSource<BusinessProject,int?>
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<BusinessProject>> SearchAsync(ClaySelectSearchRequest request,CancellationToken cancellationToken=default)
    {
        var rows=await data.Read(actor,area,ProjectRead.Parents,cancellationToken,exclude);
        var filtered=rows.Where(x=>x.Name.Contains(request.SearchText??"",StringComparison.CurrentCultureIgnoreCase)
            || x.Id.ToString()==request.SearchText).Take(request.Limit+1).ToList();
        return new(){Items=filtered.Take(request.Limit).ToList(),HasMore=filtered.Count>request.Limit};
    }

    /// <inheritdoc />
    public async Task<BusinessProject?> GetByIdAsync(int? id,CancellationToken cancellationToken=default)
    {
        if(id is not >0) return null;
        return (await data.Read(actor,area,ProjectRead.Parents,cancellationToken,exclude)).SingleOrDefault(x=>x.Id==id);
    }
}
