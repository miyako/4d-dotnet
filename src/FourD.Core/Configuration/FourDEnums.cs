namespace FourD.Core;

/// <summary>Wire protocol profile. Profiles never share wire semantics.</summary>
public enum FourDProtocol
{
    /// <summary>Documented 4D REST/ORDA API under <c>/rest</c>.</summary>
    Rest,

    /// <summary>QMobile-specific contract. Operations stay disabled until fixture-verified.</summary>
    QMobile
}

public enum FourDOfflineMode
{
    OnlineOnly,
    CacheRead,
    OfflineFirst,
    EmbeddedSnapshot
}

public enum FourDSessionPersistence
{
    Memory,
    Secure
}

public enum FourDAuthenticationKind
{
    Directory,
    Authentify,
    QMobileGuest,
    QMobileEmail,
    Custom
}

public enum FourDAuthenticationState
{
    SignedOut,
    Authenticating,
    Authenticated,
    PendingVerification,
    Denied,
    SessionExpired
}

/// <summary>Compatibility status attached to every public capability.</summary>
public enum FourDCompatibilityStatus
{
    Verified,
    FixtureVerified,
    Provisional,
    Experimental,
    Unsupported
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Property)]
public sealed class FourDCompatibilityAttribute : Attribute
{
    public FourDCompatibilityAttribute(FourDCompatibilityStatus status, string contract = "", string notes = "")
    {
        Status = status;
        Contract = contract;
        Notes = notes;
    }
    public FourDCompatibilityStatus Status { get; }
    public string Contract { get; }
    public string Notes { get; }
}
