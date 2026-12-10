using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Locations;

/// <summary>Источник расположений для перемещения розетки с типами 0–5.</summary>
public sealed class LocationMoveSelectDataSource(DbManager db) : IClaySelectDataSource<LocationLookup, int?>
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<LocationLookup>> SearchAsync(
        ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        var rows = (await db.QueryRequiredAsync<LocationLookup>(SQLQueries.SELECT_LocationMoveDestinations,
            new { Search = request.SearchText, LimitPlusOne = request.Limit + 1 }, cancellationToken)).ToList();
        return new ClaySelectResult<LocationLookup>
        {
            Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit,
        };
    }

    /// <inheritdoc />
    public async Task<LocationLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        id is > 0
            ? (await db.QueryRequiredAsync<LocationLookup>(SQLQueries.SELECT_LocationMoveDestinationById,
                new { Id = id.Value }, cancellationToken)).SingleOrDefault()
            : null;
}
