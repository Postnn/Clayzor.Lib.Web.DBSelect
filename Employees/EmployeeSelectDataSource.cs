using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Employees;

/// <summary>
/// Источник сотрудников с поиском по русскому и английскому имени.
/// </summary>
public sealed class EmployeeSelectDataSource : IClaySelectDataSource<Employee, int?>
{
    private readonly DbManager _db;

    /// <summary>
    /// Создаёт источник с менеджером подключения текущего circuit.
    /// </summary>
    public EmployeeSelectDataSource(DbManager db) => _db = db;

    /// <summary>Ограничить поиск работающими сотрудниками до применения ограничения выдачи.</summary>
    public bool ActiveOnly { get; init; }

    /// <inheritdoc />
    public async Task<ClaySelectResult<Employee>> SearchAsync(
        ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sql = ActiveOnly ? SQLQueries.SELECT_ActiveDeputies : SQLQueries.SELECT_СотрудникиДляВыбора;
        var rows = (await _db.QueryRequiredAsync<Employee>(sql, new
        {
            Search = request.SearchText,
            LimitPlusOne = request.Limit + 1,
        }, cancellationToken: cancellationToken)).ToList();
        cancellationToken.ThrowIfCancellationRequested();

        return new ClaySelectResult<Employee>
        {
            Items = rows.Take(request.Limit).ToList(),
            HasMore = rows.Count > request.Limit,
        };
    }

    /// <inheritdoc />
    public async Task<Employee?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is null)
            return null;
        cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.QueryRequiredAsync<Employee>(SQLQueries.SELECT_СотрудникПоИдентификатору, new { Id = id.Value }, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return rows.FirstOrDefault();
    }

    /// <summary>Для редактора с проверкой доступности отличает отсутствие сотрудника от сбоя чтения.</summary>
    public IClaySelectDataSource<Employee, int?> WithRequiredResolution() => new RequiredResolution(this);

    private sealed class RequiredResolution(EmployeeSelectDataSource source) : IClaySelectDataSource<Employee, int?>
    {
        public Task<ClaySelectResult<Employee>> SearchAsync(ClaySelectSearchRequest request, CancellationToken cancellationToken = default) =>
            source.SearchAsync(request, cancellationToken);

        public async Task<Employee?> GetByIdAsync(int? id, CancellationToken cancellationToken = default)
        {
            if (id is null)
                return null;
            var rows = await source._db.QueryRequiredAsync<Employee>(
                SQLQueries.SELECT_СотрудникПоИдентификатору, new { Id = id.Value }, cancellationToken);
            return rows.FirstOrDefault(row => row.Id == id);
        }
    }
}
