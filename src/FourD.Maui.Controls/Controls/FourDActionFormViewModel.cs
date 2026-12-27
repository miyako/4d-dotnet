using System.ComponentModel;
using System.Text.Json;

namespace FourD.Maui.Controls;

public sealed record FourDActionDescriptor(
    string Name, string? DataClass = null, string? FunctionName = null,
    IReadOnlyList<string>? Parameters = null, string? Icon = null, string? Label = null);

public sealed class FourDFormField : INotifyPropertyChanged
{
    private string _value = "";
    public FourDFormField(string name, bool required = false, string? value = null)
    {
        Name = name;
        Required = required;
        _value = value ?? "";
    }
    public string Name { get; }
    public bool Required { get; }
    public string Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            _value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Optional form view model for server-exposed functions. No local business logic is applied.</summary>
public sealed class FourDActionFormViewModel : INotifyPropertyChanged
{
    private readonly IFourDClient _client;
    private bool _isBusy;
    private string _error = "";
    private JsonElement? _lastResult;

    public FourDActionFormViewModel(IFourDClient client, FourDActionDescriptor action)
    {
        _client = client;
        Action = action;
        Fields = (action.Parameters ?? []).Select(p => new FourDFormField(p, required: true)).ToArray();
    }

    public FourDActionDescriptor Action { get; }
    public IReadOnlyList<FourDFormField> Fields { get; }
    public bool IsBusy { get => _isBusy; private set { if (_isBusy == value) return; _isBusy = value; Notify(); } }
    public string Error { get => _error; private set { if (_error == value) return; _error = value; Notify(); } }
    public JsonElement? LastResult { get => _lastResult; private set { _lastResult = value; Notify(); } }
    public bool IsValid => Fields.All(f => !f.Required || !string.IsNullOrWhiteSpace(f.Value));

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<JsonElement>? Completed;
    public event EventHandler<FourDValidationException>? ValidationRejected;

    public async Task SubmitAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;
        if (!IsValid) { Error = "Please complete all required fields."; return; }
        var dataClassName = Action.DataClass ??
            throw new FourDProtocolException("Action has no data class; use an explicit function wrapper instead.");
        var functionName = Action.FunctionName ?? Action.Name;
        IsBusy = true;
        Error = "";
        try
        {
            var arguments = Fields.Select(f => (object?)f.Value).ToArray();
            var result = await _client.DataClass(dataClassName).InvokeFunctionAsync(functionName, arguments, ct)
                .ConfigureAwait(false);
            LastResult = result;
            Completed?.Invoke(this, result);
        }
        catch (FourDValidationException ex)
        {
            Error = ex.Message;
            ValidationRejected?.Invoke(this, ex);
        }
        catch (FourDException ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Notify([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
