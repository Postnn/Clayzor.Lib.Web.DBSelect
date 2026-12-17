using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Resources;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Equipment;

/// <summary>Зависимый выбор единицы для одного экземпляра связки «ресурс — единица».</summary>
public sealed class ResourceUnitSelectDataSource(DbManager db) : IClaySelectDataSource<ResourceOption, int?>
{
    private long _generation;
    private ResourceUnitSet? _units;

    /// <summary>Текущая область. До ответа для нового ресурса старый список недоступен.</summary>
    public ResourceUnitSet? Units => _units;

    /// <summary>Новая область заменяет старую только при совпадении поколения. Пустое значение очищает выбор.</summary>
    public async Task SetResourceAsync(int? resourceId, CancellationToken token = default)
    {
        var generation = ++_generation;
        _units = null;
        if (resourceId == null) return;
        var rows = await ResourceServiceData.ReadUnitsAsync(db, resourceId.Value, token);
        token.ThrowIfCancellationRequested();
        if (generation == _generation && rows?.ResourceId == resourceId) _units = rows;
    }

    /// <inheritdoc />
    public Task<ClaySelectResult<ResourceOption>> SearchAsync(ClaySelectSearchRequest request, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var rows = (_units?.Choices() ?? []).Where(x =>
            x.Caption.Contains(request.SearchText ?? "", StringComparison.OrdinalIgnoreCase))
            .Take(request.Limit + 1).ToArray();
        return Task.FromResult(new ClaySelectResult<ResourceOption>
            { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Length > request.Limit });
    }

    /// <inheritdoc />
    public Task<ResourceOption?> GetByIdAsync(int? id, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(_units?.Choices().FirstOrDefault(x => x.Id == id));
    }

    /// <summary>Внешний выбор подтверждается свежим чтением, а не только наличием ID в прежнем списке.</summary>
    public async Task<ResourceOption?> ResolveExternalAsync(int expectedResource, int unitId, CancellationToken token = default)
    {
        if (_units?.ResourceId != expectedResource || unitId <= 0) return null;
        var version = _generation;
        var current = await ResourceServiceData.ReadUnitsAsync(db, expectedResource, token);
        token.ThrowIfCancellationRequested();
        if (version != _generation) return null;
        _units = current?.ResourceId == expectedResource ? current : null;
        if (_units == null) return null;
        return _units.Choices().FirstOrDefault(x => x.Id == unitId);
    }
}
