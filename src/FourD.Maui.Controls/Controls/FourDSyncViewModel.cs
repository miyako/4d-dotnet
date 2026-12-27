using System.ComponentModel;
using FourD.Offline;

namespace FourD.Maui.Controls;

/// <summary>Platform-neutral account/sync status for an outbox/sync page.</summary>
public sealed class FourDSyncViewModel : INotifyPropertyChanged
{
    private readonly FourDOfflineManager _manager;
    private readonly FourDOutboxProcessor _processor;
    private int _pending;
    private int _rejected;
    private int _conflicts;
    private string _status = "";
    private bool _isBusy;

    public FourDSyncViewModel(FourDOfflineManager manager, FourDOutboxProcessor processor)
    {
        _manager = manager;
        _processor = processor;
    }

    public int Pending { get => _pending; private set { _pending = value; Notify(); } }
    public int Rejected { get => _rejected; private set { _rejected = value; Notify(); } }
    public int Conflicts { get => _conflicts; private set { _conflicts = value; Notify(); } }
    public string Status { get => _status; private set { _status = value; Notify(); } }
    public bool IsBusy { get => _isBusy; private set { _isBusy = value; Notify(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<FourDOperation>? ConflictRaised;
    public event EventHandler<FourDOperation>? RejectedRaised;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        Pending = (await _manager.Store.GetOperationsAsync(FourDOutboxState.Pending, 1000, ct).ConfigureAwait(false)).Count;
        Rejected = (await _manager.Store.GetOperationsAsync(FourDOutboxState.Rejected, 1000, ct).ConfigureAwait(false)).Count;
        Conflicts = (await _manager.Store.GetOperationsAsync(FourDOutboxState.Conflict, 1000, ct).ConfigureAwait(false)).Count;
        Status = $"Pending {Pending}, rejected {Rejected}, conflicts {Conflicts}";
    }

    public async Task SyncNowAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;
        IsBusy = true;
        Status = "Syncing…";
        try
        {
            await _processor.ProcessAsync(ct).ConfigureAwait(false);
            await RefreshAsync(ct).ConfigureAwait(false);
            foreach (var op in await _manager.Store.GetOperationsAsync(FourDOutboxState.Conflict, 100, ct)
                         .ConfigureAwait(false))
                ConflictRaised?.Invoke(this, op);
            foreach (var op in await _manager.Store.GetOperationsAsync(FourDOutboxState.Rejected, 100, ct)
                         .ConfigureAwait(false))
                RejectedRaised?.Invoke(this, op);
        }
        catch (FourDException ex)
        {
            Status = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task EditRejectedAsync(string operationId, object newParameters, CancellationToken ct = default)
    {
        await _manager.Store.EditRejectedAsync(operationId, FourDJson.ToElement(newParameters), ct).ConfigureAwait(false);
        await _manager.Store.ResubmitAsync(operationId, ct).ConfigureAwait(false);
        await RefreshAsync(ct).ConfigureAwait(false);
    }

    public Task NewActionAsync(string dataClass, string functionName, object? arguments = null,
        CancellationToken ct = default) =>
        _manager.EnqueueAsync(FourDOperationKind.Function, dataClass,
            FourDJson.ToElement(arguments ?? Array.Empty<object?>()), functionName, ct);

    private void Notify([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
