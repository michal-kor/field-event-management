namespace FieldEvents.Domain;

public class User
{
    private User() { } // EF Core

    public Guid Id { get; private set; }
    public string UserName { get; private set; } = default!;
    public string DisplayName { get; private set; } = default!;
    public string PasswordHash { get; private set; } = default!;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; }

    public static User Create(string userName, string displayName, string passwordHash, UserRole role)
    {
        if (string.IsNullOrWhiteSpace(userName)) throw new DomainException("User name is required.");
        return new User
        {
            Id = Guid.NewGuid(),
            UserName = userName.Trim(),
            DisplayName = displayName,
            PasswordHash = passwordHash,
            Role = role,
            IsActive = true
        };
    }
}
