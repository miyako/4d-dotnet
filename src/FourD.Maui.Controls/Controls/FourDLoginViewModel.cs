using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace FourD.Maui.Controls;

/// <summary>Platform-neutral login/verification state for a MAUI login page.</summary>
public sealed class FourDLoginViewModel : INotifyPropertyChanged
{
    private readonly Func<FourDCredentials, CancellationToken, Task<FourDAuthResult>> _signIn;
    private string _username = "";
    private string _password = "";
    private string _error = "";
    private bool _isBusy;
    private FourDAuthenticationState _state = FourDAuthenticationState.SignedOut;
    private FourDAuthResult? _result;

    public FourDLoginViewModel(IFourDClient client)
        : this((credentials, ct) => ((FourDClient)client).SignInAsync(credentials, ct)) { }

    public FourDLoginViewModel(Func<FourDCredentials, CancellationToken, Task<FourDAuthResult>> signIn) =>
        _signIn = signIn;

    public string Username { get => _username; set => Set(ref _username, value); }
    public string Password { get => _password; set => Set(ref _password, value); }
    public string Error { get => _error; private set => Set(ref _error, value); }
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }
    public FourDAuthenticationState State { get => _state; private set => Set(ref _state, value); }
    public FourDAuthResult? Result { get => _result; private set => Set(ref _result, value); }
    public bool IsAuthenticated => State == FourDAuthenticationState.Authenticated;
    public bool RequiresVerification => State == FourDAuthenticationState.PendingVerification;
    public string StatusText => Result?.StatusText ?? Error;
    public IReadOnlyList<string> RequiredVerifications => Result?.RequiredVerifications ?? [];

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<FourDAuthResult>? SignedIn;
    public event EventHandler<FourDAuthResult>? VerificationRequired;

    public async Task SignInAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = "";
        State = FourDAuthenticationState.Authenticating;
        try
        {
            var result = await _signIn(FourDCredentials.FromDirectory(Username, Password), ct).ConfigureAwait(false);
            Result = result;
            State = result.State;
            if (result.State == FourDAuthenticationState.Authenticated) SignedIn?.Invoke(this, result);
            if (result.State == FourDAuthenticationState.PendingVerification)
            {
                VerificationRequired?.Invoke(this, result);
                if (string.IsNullOrWhiteSpace(Error) && string.IsNullOrWhiteSpace(Result?.StatusText))
                    Error = "Additional verification is required.";
            }
            else if (result.State == FourDAuthenticationState.Denied)
            {
                Error = result.StatusText ?? "Sign-in was denied.";
            }
        }
        catch (FourDException ex)
        {
            Error = ex.Message;
            State = FourDAuthenticationState.Denied;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void ClearPassword() => Password = "";

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        if (name == nameof(State))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAuthenticated)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RequiresVerification)));
        }
    }
}
