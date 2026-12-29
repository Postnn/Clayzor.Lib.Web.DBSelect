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

    /// <inheritdoc/>
    public void AttachDraft(ClayDocumentDraftOwner owner,Func<CancellationToken,Task> protect)
    {
        if (_draftOwner!=null && _draftOwner!=owner) throw new DocumentConflictException();
        _draftOwner=owner;
        Session.ProtectInputAsync=protect;
    }

    /// <inheritdoc/>
    public bool AccessLost(Exception? error) => Session.Revoked ||
        error is DocumentRuleException denied && denied.Revokes(Session.Source.Id);

    /// <inheritdoc/>
    public void RevokeAccess() => Session.RevokeAccess();

    /// <inheritdoc/>
    public async Task<bool> CheckAccessAsync(CancellationToken ct)
    {
        var original=Session.Source;
        if (Session.Revoked || (await actor.VerifyAsync(ct)).Id!=original.Actor) return false;
        if (original.Id==0) return true;
        var writable=await archive.PresenceAsync(original,ct);
        ct.ThrowIfCancellationRequested();
        if (writable==null) return false;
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
            var modifyDescription=!source.Editable && source.HasForm && source.Rights.Description;
            var signingBlocked=blocked || Session.DescriptionEdit!=null || Session.Pending && source.HasForm;
            var ordinary=Session.Signature(SignatureKind.Ordinary);
            var final=Session.Signature(SignatureKind.Final);
            var history=signs.History.Select(x=>new ClaySignatureRow(x.Fact.Id,x.Fact.Actor,x.Fact.EmployeeFor,
                x.Fact.AtUtc,x.Text,x.ActorName,x.ForName,
                x.Removable && Session.Signature(x.Fact.Kind,x.Fact.EmployeeFor,x.Fact.Id).Allowed,x.KindText)).ToImmutableArray();
            ClaySignaturePanel panel=new(history,!Session.Print && ordinary.Allowed,!Session.Print && final.Allowed,
                signs.Signed,signs.Finished,source.HasForm,source.HasForm && signs.Representatives.IsEmpty,
                Session.Modified,signingBlocked,source.HasForm && signs.Allows(SignatureKind.Final) ?
                    final.Denial??ordinary.Denial : null);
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
                source.CanAttach,Session.CanDelete,independent,modifyDescription,Session.DescriptionEdit,Session.Pending,validation,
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
                    editable.Value ? ClayPresenceActivity.Editing : ClayPresenceActivity.Viewing);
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

    private SavedInput? _retained;

    /// <inheritdoc/>
    public virtual string Draft
    {
        get
        {
            var revision=_draftOwner?.Advance()??0;
            var value=_retained==null ? new SavedInput(Session.Source.Type.Code,Session.Source.Id,
                Session.Source.Actor,Session.Source.Audit,Session.Input.Header,Session.Input.Body,Session.Raw,
                Session.DescriptionEdit,Session.Companion?.AdditionalInput,Session.Input.Links.SaveInput(),
                Session.Input.Links.Modified?Session.Source.Content.Links.Items:[],Session.Input.Sections.SaveInput(),
                _draftOwner?.Instance??Guid.Empty,revision,Session.PendingWrite) : _retained with { Revision=revision };
            return JsonSerializer.Serialize(value);
        }
    }

    /// <inheritdoc/>
    public IEnumerable<string> UnconfirmedInput
    {
        get
        {
            if (!Session.Unknown || Session.Revoked) yield break;
            if (_retained is {} input)
            {
                yield return $"Дата документа — {input.Header.Date:dd.MM.yyyy}";
                if (Session.Source.Type.HasName) yield return $"Название — {input.Header.Name}";
                yield return $"Номер — {input.Header.Number}";
                yield return $"Описание — {input.Description??input.Header.Description}";
                foreach(var value in Session.Fields.ForReview(input.Body)) yield return value;
                foreach(var raw in input.Raw) yield return $"Непринятый ввод ({raw.Key}) — {raw.Value}";
                foreach(var link in input.Links) yield return $"Основания поля №{link.Key} — {string.Join(", ",link.Value.Select(x=>x.Id))}";
                foreach(var section in input.Sections.Keys) yield return $"Сохранён локальный состав «{section}».";
            }
            if (Session.Companion is {} companion)
                foreach(var row in companion.ForReview(_retained?.Extra??companion.AdditionalInput)) yield return row;
        }
    }

    /// <inheritdoc/>
    public virtual async Task RestoreAsync(string draft,CancellationToken ct)
    {
        var input=JsonSerializer.Deserialize<SavedInput>(draft);
        var source=Session.Source;
        if (input==null || input.Id!=source.Id || input.Actor!=source.Actor || input.Type!=source.Type.Code ||
            input.Owner!=(_draftOwner?.Instance??Guid.Empty) || input.Revision!=(_draftOwner?.Revision??0) ||
            Session.Blocked || Session.Modified)
            throw new DocumentConflictException();
        // До явной сверки не смешиваем локальный ввод и версию, которую вернуло новое чтение.
        if (input.PendingWrite!=null) _retained=input;
        if (input.PendingWrite!=null && (input.Audit!=source.Audit || !Session.Editable && input.Description==null))
        {
            // Архив мог измениться. Ни совпадение, ни отсутствие видимой строки не доказывают исход команды.
            Session.BlockUncertain(input.PendingWrite);
            return;
        }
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
        if (input.PendingWrite!=null) Session.BlockUncertain(input.PendingWrite);
        else if (!Session.Unknown) await Session.ValidateAsync(ct);
    }
}
