using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Stores;
using Clayzor.Lib.Entities.Transactions;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Transactions;

/// <summary>Профильный источник складов finop; подключением владеет форма.</summary>
public sealed class TransactionStoreSelectDataSource : IClaySelectDataSource<StoreOption, int?>, IDisposable
{
    private readonly DbManager _people;
    private TransactionStoreScope _scope;
    private CancellationTokenSource _context = new();

    /// <summary>Создаёт источник с независимым снимком стороны.</summary>
    public TransactionStoreSelectDataSource(DbManager people, TransactionStoreScope scope)
    {
        _people = people;
        _scope = scope;
    }

    /// <summary>Отменяет прежние запросы и заменяет все ограничения.</summary>
    public void Change(TransactionStoreScope scope)
    {
        var previous = _context;
        _scope = scope;
        _context = new();
        previous.Cancel();
        previous.Dispose();
    }

    /// <inheritdoc />
    public async Task<ClaySelectResult<StoreOption>> SearchAsync(ClaySelectSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var rows = await Read(request.SearchText, 0, request.Limit + 1, cancellationToken);
        return new() { Items = rows.Take(request.Limit).ToArray(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<StoreOption?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        id is > 0 ? (await Read("", id.Value, 1, cancellationToken)).SingleOrDefault() : null;

    private async Task<IReadOnlyList<StoreOption>> Read(string search, int id, int limit, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_context.Token, token);
        try
        {
            var rows = await TransactionParties.StoresAsync(_people, _scope, search, id, limit, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            return rows;
        }
        catch (Exception) when (linked.IsCancellationRequested)
        {
            throw new OperationCanceledException(linked.Token);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _context.Cancel();
        _context.Dispose();
    }
}
