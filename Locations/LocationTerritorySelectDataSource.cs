using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.TerritorialEntity;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Locations;

/// <summary>Источник территорий для расположения с допустимыми типами 1–5.</summary>
public sealed class LocationTerritorySelectDataSource(DbManager db) : IClaySelectDataSource<TerritorialEntityLookup, int?>
{
    private static readonly int[] AllowedTypes = [1, 2, 3, 4, 5];

    /// <inheritdoc />
    public async Task<ClaySelectResult<TerritorialEntityLookup>> SearchAsync(
        ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        var rows = (await TerritorialEntityData.SearchTerritoriesAsync(
            db, request.SearchText, request.Limit + 1, AllowedTypes, cancellationToken)).ToList();
        return new ClaySelectResult<TerritorialEntityLookup>
        {
            Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit,
        };
    }

    /// <inheritdoc />
    public Task<TerritorialEntityLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        id is > 0 ? TerritorialEntityData.FindTerritoryAsync(db, id.Value, cancellationToken)
            : Task.FromResult<TerritorialEntityLookup?>(null);
}
