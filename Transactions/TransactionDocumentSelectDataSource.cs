using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Transactions;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Transactions;

/// <summary>Зависимый источник документов finop с отменой прежнего контекста.</summary>
public sealed class TransactionDocumentSelectDataSource :
    IClaySelectDataSource<TransactionDocumentLookup, int?>, IDisposable
{
    private readonly DbManager _db;
    private TransactionDocumentScope _scope;
    private CancellationTokenSource _context = new();

    /// <summary>Создаёт источник и принимает владение отдельным подключением.</summary>
    public TransactionDocumentSelectDataSource(DbManager db, TransactionDocumentScope scope)
    {
        _db = db;
        _scope = scope;
    }

    /// <summary>Меняет весь снимок ограничений и отменяет запросы прежнего контекста.</summary>
    public void Change(TransactionDocumentScope scope)
    {
        var previous = _context;
        _scope = scope;
        _context = new();
        previous.Cancel();
        previous.Dispose();
    }

    /// <inheritdoc />
    public async Task<ClaySelectResult<TransactionDocumentLookup>> SearchAsync(
        ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        var rows = await Read(request.SearchText, 0, request.Limit + 1, cancellationToken);
        return new() { Items = rows.Take(request.Limit).ToArray(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<TransactionDocumentLookup?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        id is > 0 ? (await Read("", id.Value, 1, cancellationToken)).SingleOrDefault() : null;

    private async Task<IReadOnlyList<TransactionDocumentLookup>> Read(string search, int id, int limit,
        CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_context.Token, cancellationToken);
        try
        {
            var rows = await TransactionDocuments.SearchAsync(_db, _scope, search, id, limit, linked.Token);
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
        _db.Dispose();
    }
}
