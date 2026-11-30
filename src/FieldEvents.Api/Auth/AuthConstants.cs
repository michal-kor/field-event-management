namespace FieldEvents.Api.Auth;

/// <summary>Short JWT claim names. Inbound claim mapping is disabled, so these are used as-is everywhere.</summary>
public static class AppClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Role = "role";
    public const string DisplayName = "display_name";
    public const string ClientType = "client_type";
}

public static class Policies
{
    public const string Dispatcher = "Dispatcher";
    public const string Technician = "Technician";

    /// <summary>Machine-to-machine policy used only by the ingestion endpoint.</summary>
    public const string Agent = "Agent";
}
