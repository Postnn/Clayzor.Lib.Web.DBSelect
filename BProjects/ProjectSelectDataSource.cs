using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.BProjects;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.BProjects;

/// <summary>Серверный выбор бизнес-проектов в текущей разрешённой области.</summary>
public sealed class ProjectSelectDataSource : IClaySelectDataSource<BusinessProject, int?>
{
    private readonly ProjectDirectory _directory;
    private readonly int _actor;

    /// <summary>Создаёт источник с серверным кодом текущего сотрудника.</summary>
    public ProjectSelectDataSource(DbManager people, DbManager users, int actor)
    {
        _directory = new ProjectDirectory(people, users);
        _actor = actor;
    }

    /// <inheritdoc />
    public async Task<ClaySelectResult<BusinessProject>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var rows = await _directory.Read(_actor, ProjectArea.Full, ProjectRead.Filter, cancellationToken,
            phrase: request.SearchText);
        var matches = rows.Where(x => x.Match).ToArray();
        return new()
        {
            Items = matches.Take(request.Limit).ToArray(),
            HasMore = matches.Length > request.Limit
        };
    }

    /// <inheritdoc />
    public async Task<BusinessProject?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is null) return null;
        var rows = await _directory.Read(_actor, ProjectArea.Full, ProjectRead.Selected, cancellationToken,
            ids: [id.Value]);
        return rows.SingleOrDefault();
    }
}
