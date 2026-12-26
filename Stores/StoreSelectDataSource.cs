using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Entities.Stores;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Clayzor.Lib.Web.DBSelect.Stores;

/// <summary>Подбор Stores с проверкой поколения при смене зависимостей. Подключениями владеет вызывающая форма.</summary>
public sealed class StoreSelectDataSource : IClaySelectDataSource<StoreOption,int?>, IDisposable
{
    private readonly Func<StoreScope,string,int?,int,CancellationToken,Task<StoreOption[]>> _read;
    private StoreScope _scope;
    private CancellationTokenSource _context = new();

    /// <summary>Источник текущего сотрудника.</summary>
    public StoreSelectDataSource(StoreScope scope, DbManager persons, DbManager? documents, Employee actor)
        : this(scope,(filter,text,id,take,token) => StoreLookup.ReadAsync(persons,documents,actor,filter,text,id,take,token)) { }

    /// <summary>Источник с заданным транспортом.</summary>
    public StoreSelectDataSource(StoreScope scope, Func<StoreScope,string,int?,int,CancellationToken,Task<StoreOption[]>> read)
    {
        _read = read;
        _scope = Snapshot(scope);
    }

    private static StoreScope Snapshot(StoreScope scope) => scope with { Ids=[..scope.Ids], Selected=[..scope.Selected],
        Types=scope.Types?.ToArray(), Managers=scope.Managers?.ToArray() };

    /// <summary>Смена компании, участников или корней отменяет все предыдущие обращения.</summary>
    public void Change(StoreScope scope)
    {
        var old = _context;
        _scope = Snapshot(scope);
        _context = new();
        old.Cancel();
        old.Dispose();
    }

    private async Task<StoreOption[]> ReadAsync(string text, int? id, int take, CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_context.Token,token);
        try
        {
            var rows = await _read(_scope,text,id,take,request.Token);
            request.Token.ThrowIfCancellationRequested();
            return rows;
        }
        catch (Exception) when (request.IsCancellationRequested) { throw new OperationCanceledException(request.Token); }
    }

    /// <inheritdoc/>
    public async Task<ClaySelectResult<StoreOption>> SearchAsync(ClaySelectSearchRequest request, CancellationToken cancellationToken = default)
    {
        if (_scope.Catalog==StoreCatalog.Type && request.Limit==StoreLookup.AllTypes)
            return new() { Items=(await ReadAsync(request.SearchText,null,StoreLookup.AllTypes,cancellationToken)).ToList(), HasMore=false };
        if (request.Limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(request.Limit));
        var rows = await ReadAsync(request.SearchText,null,request.Limit+1,cancellationToken);
        return new() { Items=rows.Take(request.Limit).ToList(), HasMore=rows.Length>request.Limit };
    }

    /// <inheritdoc/>
    public async Task<StoreOption?> GetByIdAsync(int? id, CancellationToken cancellationToken = default) =>
        id == null ? null : (await ReadAsync("",id,1,cancellationToken)).SingleOrDefault();

    /// <summary>Первые 500 совпадений. Массив может быть неполным. Для проверки используйте <see cref="ExpandPageAsync"/>.</summary>
    public async Task<StoreOption[]> ExpandAsync(string text, CancellationToken token = default) =>
        (await ReadAsync(text,null,500,token)).Take(500).ToArray();

    /// <summary>До 500 записей и явный признак неполного результата.</summary>
    public Task<ClaySelectResult<StoreOption>> ExpandPageAsync(string text, CancellationToken token = default) =>
        SearchAsync(new() { SearchText=text, Limit=500 },token);

    /// <inheritdoc/>
    public void Dispose()
    {
        _context.Cancel();
        _context.Dispose();
    }
}
