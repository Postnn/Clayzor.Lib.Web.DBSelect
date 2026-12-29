using System.Collections.Immutable;
using System.Text.Json;
using Clayzor.Lib.Entities.Documents;
using Clayzor.Lib.Web.Controls.Components.Documents;
using Clayzor.Lib.Web.Controls.Components.Form;
using Clayzor.Lib.Web.Controls.Components.Presence;

namespace Clayzor.Lib.Web.DBSelect.Documents;

/// <summary>Связь проверенной сессии с пассивными элементами формы. Не выполняет SQL или повторных записей.</summary>
public class DocumentPage<T>(DocumentSession<T> session,IDocumentActor actor,IDocumentStore<T> archive) : IClayDocumentPage where T:class
{
    private ClayPresenceTarget? _presence;
    private int _presenceId;
    private ClayDocumentDraftOwner? _draftOwner;
    private long _draftRevision;
    private bool _restoring;

    /// <inheritdoc/>
    public void AttachDraft(ClayDocumentDraftOwner owner,Func<CancellationToken,Task> protect)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(protect);
        if (Session.Print || Session.Revoked || _draftOwner!=null && _draftOwner!=owner)
            throw new DocumentConflictException();
        if (_draftOwner==null) _draftRevision=owner.Revision;
        _draftOwner=owner;
        var protecting=false;
        var signing=false;
        Session.ReleaseProtection=()=>
        {
            if (protecting && signing) owner.FinishSignature(_draftRevision);
            else if (protecting) owner.Forget(_draftRevision);
            protecting=false;
        };
        Session.ProtectInputAsync=async ct=>
        {
            // До первого ожидания делаем прежний редактируемый снимок непригодным для передачи.
            if (owner.ProtectedInput!=null) throw new DocumentConflictException();
            AdvanceDraft(owner);
            protecting=true;
            signing=Session.PendingWrite?.Phase==DocumentPhase.Signing;
            await protect(ct);
            owner.Delivered(_draftRevision);
        };
    }

    /// <inheritdoc/>
    public bool AccessLost(Exception? error) => Session.Revoked ||
        error is DocumentRuleException denied && denied.Revokes(Session.Source.Id);

    /// <inheritdoc/>
    public void RevokeAccess()
    {
        if (!Session.Revoked) Session.RevokeAccess();
        _draftOwner?.Forget();
        _retryDraft=null;
        _retained=null;
        _review=[];
    }

    /// <inheritdoc/>
    public async Task<bool> CheckAccessAsync(CancellationToken ct)
    {
        var original=Session.Source;
        if (Session.Revoked) return false;
        if ((await actor.VerifyAsync(ct)).Id!=original.Actor ||
            Session.Unknown && Session.Companion is {} companion && !await companion.CanRetainAsync(ct))
        {
            RevokeAccess();
            return false;
        }
        if (original.Id==0) return true;
        var writable=await archive.PresenceAsync(original,ct);
        ct.ThrowIfCancellationRequested();
        if (writable==null) { RevokeAccess(); return false; }
        if (!writable.Value && original.Editable && (Session.Modified || Session.Busy)) Session.SetConflict();
        return true;
    }

    /// <summary>Сессия принадлежит одному загруженному документу и экземпляру страницы.</summary>
    public DocumentSession<T> Session { get; }=session;

    /// <summary>Особые условия предметной формы на время зависимого действия.</summary>
    protected virtual bool Working => false;

    /// <summary>Возможность повторить автозаполнение.</summary>
    protected virtual bool HasAutomaticDescription => false;

    /// <summary>Пользователь отключил автоматическое описание.</summary>
    protected virtual bool Manual => false;

    /// <summary>Заменяет код пути полем разметки конкретного типа.</summary>
    protected virtual string Field(string path) => path;

    /// <inheritdoc/>
    public ClayDocumentView View
    {
        get
        {
            var source=Session.Source;
            var header=Session.Input.Header;
            var original=source.Content.Header;
            var type=source.Type;
            var signs=source.Signs;
            var busy=Working || Session.Busy;
            var independent=Session.Companion?.IndependentChanges==true;
            var blocked=Session.Blocked;
            var modifyDescription=!Session.ViewOnly && !source.Editable && source.HasForm && source.Rights.Description;
            var signingBlocked=blocked || Session.DescriptionEdit!=null || Session.Pending && source.HasForm;
            var ordinary=Session.Signature(SignatureKind.Ordinary);
            var final=Session.Signature(SignatureKind.Final);
            var history=signs.History.Select(x=>
            {
                var fact=x.Fact;
                var removal=fact.Id>0 && !Session.Print ? Session.Signature(fact.Kind,fact.EmployeeFor,fact.Id) : null;
                return new ClaySignatureRow(fact.Id,fact.Actor,fact.EmployeeFor,fact.AtUtc,x.Text,x.ActorName,x.ForName,
                    removal?.Allowed==true,x.KindText,removal?.Denial);
            }).ToImmutableArray();
            var explain=!Session.Print && (source.HasForm || source.Id==0);
            ClaySignaturePanel panel=new(history,!Session.Print && ordinary.Allowed,!Session.Print && final.Allowed,
                signs.Signed,signs.Finished,source.HasForm,source.HasForm && signs.Representatives.IsEmpty,
                Session.Modified,signingBlocked,explain?ordinary.Denial:null,explain?final.Denial:null);
            ClayDocumentHeader Show(DocumentHeader h) => new(h.Date,h.Name,h.Number,h.Description,type.HasName,
                !type.AutoDate,type.NumberMode==NumberMode.Manual || type.NumberMode==NumberMode.Optional && original.Number.Length==0,
                type.NumberMode==NumberMode.Optional && type.CanGenerate && original.Number.Length==0,
                h.Choice==NumberChoice.Generate,type.AllowNoNumber && (original.Number.Length==0 || type.NumberMode==NumberMode.Manual),
                h.Choice==NumberChoice.Without);
            var errors=Session.Issues.Where(x=>x.Blocks).ToArray();
            var validation=errors.Length==0 ? null : string.Join(" ",errors.Select(x=>x.Message).Distinct());
            return new(type.Code,source.Id,source.Actor,header.Caption(type,source.Id==0),Show(header),Show(original),
                panel,new ClayChangeInfo(source.Audit.ChangedBy,source.Audit.Editor,source.Audit.BodyUtc??source.Audit.HeaderUtc),
                Session.Revision,Session.Modified,Session.Editable,busy,blocked,Session.Unknown,Session.Conflict,Session.NeedsRead,
                source.CanAttach && !Session.ViewOnly,Session.CanDelete,independent,modifyDescription,Session.DescriptionEdit,Session.Pending,validation,
                HasAutomaticDescription,Manual,errors.Length>0 ? Field(errors[0].Path) : null,Session.PendingWrite?.Message,
                source.Id>0 && !source.HasForm && !source.Rights.Description);
        }
    }

    /// <inheritdoc/>
    public ClayPresenceTarget? Presence
    {
        get
        {
            var original=Session.Source;
            if (original.Id<=0 || Session.Print || Session.Deleted) return null;
            if (_presenceId==original.Id) return _presence;
            _presenceId=original.Id;
            return _presence=new(ClayPresenceKey.Create("DS_doc","Документы",original.Id),async (principal,ct)=>
            {
                if (principal.Identity?.IsAuthenticated!=true) return null;
                var user=await actor.VerifyAsync(ct);
                if (user.Id!=original.Actor) return null;
                var editable=await archive.PresenceAsync(original,ct);
                return editable==null ? null : new(user.Id,user.Name,
                    editable.Value && !Session.ViewOnly ? ClayPresenceActivity.Editing : ClayPresenceActivity.Viewing);
            });
        }
    }

    /// <inheritdoc/>
    public virtual bool SameSource(IClayDocumentPage fresh) =>
        fresh is DocumentPage<T> page && Session.Source.SameVersion(page.Session.Source);

    /// <inheritdoc/>
    public virtual Task HeaderAsync(ClayDocumentHeader header,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var input=Session.Input;
        var old=input.Header;
        Session.Change(input with { Header=old with
        {
            Date=header.Date, Name=header.Name, Number=header.Number, Description=header.Description,
            Choice=header.Generating ? NumberChoice.Generate : header.Without ? NumberChoice.Without : NumberChoice.Text
        }});
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void Raw(string path,string? text) => Session.SetRaw(path,text);

    /// <inheritdoc/>
    public virtual void AutomaticDescription() { }

    /// <inheritdoc/>
    public void Description(string? text) => Session.EditDescription(text);

    /// <inheritdoc/>
    public void Conflict() => Session.SetConflict();

    /// <inheritdoc/>
    public void ReadFailed() => Session.ReadFailed();

    /// <inheritdoc/>
    public Task ValidateAsync(CancellationToken ct) => Session.ValidateAsync(ct);

    /// <inheritdoc/>
    public async Task<ClayDocumentResult> ExecuteAsync(ClayDocumentAction action,ClayDocumentQuestions questions,CancellationToken ct)
    {
        if (Working) return new(false,false,"Дождитесь зависимых расчётов.");
        var intent=action.Command switch
        {
            ClayDocumentCommand.Ok=>DocumentIntent.Ok,
            ClayDocumentCommand.Apply=>DocumentIntent.Apply,
            ClayDocumentCommand.Attach=>DocumentIntent.Attach,
            ClayDocumentCommand.Sign=>DocumentIntent.Sign,
            ClayDocumentCommand.Finish=>DocumentIntent.Finish,
            ClayDocumentCommand.Revoke=>DocumentIntent.Revoke,
            ClayDocumentCommand.DeleteForm=>DocumentIntent.DeleteForm,
            ClayDocumentCommand.Description=>DocumentIntent.Description,
            _=>throw new ArgumentOutOfRangeException(nameof(action))
        };
        var original=Session.Source;
        var savedRelated=Session.Companion?.AcceptedChanges;
        var result=await Session.ExecuteAsync(intent,new Decisions(questions),ct,action.SignatureId,questions.KeyAccepted);
        return new(result.Succeeded,result.CoreSaved || result.SignatureSaved || original!=Session.Source ||
            savedRelated!=Session.Companion?.AcceptedChanges,result.Message,
            result.Failure is DocumentRuleException or DocumentConflictException ? null : result.Failure);
    }

    private sealed class Decisions(ClayDocumentQuestions dialogs):IDocumentQuestions
    {
        /// <inheritdoc/>
        public string EventTime(DateTime utc) => dialogs.EventTime(utc);
        /// <inheritdoc/>
        public Task<bool> ConfirmAsync(string title,string text,CancellationToken ct) => dialogs.ConfirmAsync(title,text,ct);
        /// <inheritdoc/>
        public Task<int?> ChooseRepresentativeAsync(ImmutableArray<SigningPerson> candidates,CancellationToken ct) =>
            dialogs.SignerAsync([..candidates.Select(x=>new ClaySigner(x.Id,candidates.Count(y=>y.Name.Trim().Equals(x.Name.Trim(),
                StringComparison.OrdinalIgnoreCase))>1 ? $"{x.Name} (№{x.Id})" : x.Name))],ct);
        /// <inheritdoc/>
        public Task<bool?> ChooseValueAsync(int id,string field,string entered,string archived,bool mayTransfer,CancellationToken ct) =>
            dialogs.ChooseValueAsync(new(id,field,entered,archived,mayTransfer),ct);
        /// <inheritdoc/>
        public Task<int?> ChooseSimilarAsync(ImmutableArray<SimilarCard> candidates,CancellationToken ct) =>
            dialogs.SimilarAsync([..candidates.Select(x=>new ClaySimilarCard(x.Id,x.Caption,x.CanAttach))],ct);
    }

    private sealed record SavedInput(int Type,int Id,int Actor,DocumentAudit Audit,DocumentHeader Header,T Body,
        IReadOnlyDictionary<string,string> Raw,string? Description,string? Extra,
        Dictionary<int,BasisChoice[]> Links,ImmutableArray<DocumentLink> LinkSource,Dictionary<string,string> Sections,
        Guid Owner,long Revision,DocumentPending? PendingWrite);

    // Читается независимо от тела, секций и справочников. Неизвестный результат нельзя
    // потерять даже при несовместимом формате одного из предметных реквизитов.
    private sealed record DraftStamp(int Type,int Id,int Actor,Guid Owner,long Revision,DocumentPending? PendingWrite);
    private string? _retryDraft;
    private SavedInput? _retained;
    private ImmutableArray<string> _review=[];

    private long AdvanceDraft(ClayDocumentDraftOwner owner)
    {
        if (_restoring || !owner.TryAdvance(_draftRevision)) throw new DocumentConflictException();
        return ++_draftRevision;
    }

    /// <inheritdoc/>
    public string Draft
    {
        get
        {
            if (_draftOwner is not {} owner || Session.Revoked || Session.Print)
                throw new DocumentConflictException();
            // Не подменяем защищённый ввод чистой формой, пока повторяется проверка доступа.
            if (_retryDraft!=null && owner.Revision==_draftRevision) return _retryDraft;
            var revision=AdvanceDraft(owner);
            var value=_retained==null ? new SavedInput(Session.Source.Type.Code,Session.Source.Id,
                Session.Source.Actor,Session.Source.Audit,Session.Input.Header,Session.Input.Body,Session.Raw,
                Session.DescriptionEdit,Session.Companion?.AdditionalInput,Session.Input.Links.SaveInput(),
                Session.Input.Links.Modified?Session.Source.Content.Links.Items:[],Session.Input.Sections.SaveInput(),
                owner.Instance,revision,Session.PendingWrite) : _retained with { Revision=revision };
            var text=JsonSerializer.Serialize(value);
            owner.Issue(revision,value.PendingWrite==null ? null : text);
            return text;
        }
    }

    /// <inheritdoc/>
    public IEnumerable<string> UnconfirmedInput => !Session.Unknown || Session.Revoked || _retryDraft!=null ? [] :
        _retained!=null ? _review : Session.Companion?.ForReview(Session.Companion.AdditionalInput)??[];

    private IEnumerable<string> Review(SavedInput input)
    {
        yield return $"Дата документа — {input.Header.Date:dd.MM.yyyy}";
        if (input.Raw.TryGetValue("date",out var date)) yield return $"Непринятый ввод (дата документа) — {date}";
        if (Session.Source.Type.HasName && input.Header.Name.Length>0) yield return $"Название — {input.Header.Name}";
        if (input.Header.Number.Length>0) yield return $"Номер — {input.Header.Number}";
        yield return $"Описание — {input.Description??input.Header.Description}";
        string? RawField(int id) => input.Raw.GetValueOrDefault(Field(id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach(var value in Session.Fields.ForReview(input.Body,RawField)) yield return value;
        foreach(var link in Session.Source.Content.Links.ForReview(input.Links)) yield return link;
        foreach(var row in Session.Source.Content.Sections.ForReview(input.Sections,input.Raw)) yield return row;
        if (Session.Companion is {} companion)
            foreach(var row in companion.ForReview(input.Extra)) yield return row;
    }

    /// <inheritdoc/>
    public async Task RestoreAsync(string draft,CancellationToken ct)
    {
        var source=Session.Source;
        var highWater=_draftOwner?.Revision;
        if (_draftOwner is not {} owner || _restoring || Session.Busy || Session.Revoked || Session.Print ||
            Session.Blocked && (_retryDraft==null || _retryDraft!=draft) ||
            JsonSerializer.Deserialize<DraftStamp>(draft) is not {} stamp ||
            stamp.Id!=source.Id || stamp.Actor!=source.Actor || stamp.Type!=source.Type.Code ||
            stamp.Owner!=owner.Instance || stamp.Revision<=0 ||
            (stamp.PendingWrite!=null ? !owner.MatchesProtected(draft,stamp.Revision) :
                owner.ProtectedInput!=null || stamp.Revision!=owner.Revision || Session.Modified))
            throw new DocumentConflictException();

        // Модель уже открыта с проверкой доступа к конкретной цели. Защита сессии предшествует
        // даже повторной проверке допуска. При сбое ничего из локального ввода не публикуется.
        if (stamp.PendingWrite is {} pending)
        {
            Session.BlockUncertain(pending);
            _retryDraft=draft;
        }
        // При потере доставки текст может быть старше верхней границы выдачи. CAS не откатываем.
        _draftRevision=highWater!.Value;
        _restoring=true;
        try
        {
            if (!await CheckAccessAsync(ct))
                throw new DocumentRuleException("Доступ к документу отозван.",true,source.Id);
            RequireCurrent();
            var input=JsonSerializer.Deserialize<SavedInput>(draft)??throw new DocumentConflictException();
            if (stamp.PendingWrite!=null)
            {
                // Ни совпавший аудит, ни более новая строка не доказывают исход отправки.
                // Сверка не меняет подтверждённую модель и не требует зависимых запросов.
                var review=Review(input).ToImmutableArray();
                RequireCurrent();
                if (stamp.Revision==_draftRevision) owner.Delivered(_draftRevision);
                _retained=input;
                _review=review;
                _retryDraft=null;
                return;
            }
            if (Session.Modified || Session.Blocked) throw new DocumentConflictException();
            await RestoreEditableAsync(input,source,ct);
            RequireCurrent();
        }
        catch(Exception ex) when (AccessLost(ex))
        {
            RevokeAccess();
            throw;
        }
        catch
        {
            // Частично восстановленные поля не должны стать доступным для отправки черновиком.
            if (!Session.Unknown && (Session.Modified || owner.Revision!=_draftRevision)) Session.SetConflict();
            throw;
        }
        finally { _restoring=false; }

        void RequireCurrent()
        {
            ct.ThrowIfCancellationRequested();
            if (owner.Revision!=_draftRevision || !ReferenceEquals(source,Session.Source) || Session.Revoked)
                throw new DocumentConflictException();
        }
    }

    private async Task RestoreEditableAsync(SavedInput input,DocumentSnapshot<T> source,CancellationToken ct)
    {
        if (input.Audit!=source.Audit) throw new DocumentConflictException();
        if (input.Description!=null) Session.EditDescription(input.Description);
        else if (Session.Editable)
        {
            if (input.Links.Count!=0 && !input.LinkSource.SequenceEqual(source.Content.Links.Items))
                throw new DocumentConflictException();
            Session.Change(Session.Input with
            {
                Header=input.Header,Body=input.Body,Links=source.Content.Links.RestoreInput(input.Links),
                Sections=source.Content.Sections.RestoreInput(input.Sections)
            });
            foreach (var (key,value) in input.Raw) Session.SetRaw(key,value);
            if (Session.Companion!=null) await Session.Companion.RestoreInputAsync(input.Extra,ct);
        }
        else throw new DocumentConflictException();
        if (!Session.Unknown)
        {
            await OnInputRestoredAsync(ct);
            await Session.ValidateAsync(ct);
        }
    }

    /// <summary>Зависимая проекция только после восстановления обычного, редактируемого ввода.</summary>
    protected virtual Task OnInputRestoredAsync(CancellationToken ct) => Task.CompletedTask;
}
