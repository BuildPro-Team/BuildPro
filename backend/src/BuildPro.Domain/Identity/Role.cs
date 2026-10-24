namespace BuildPro.Domain.Identity;

public sealed class Role
{
    public Guid Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;

    private Role() { }

    public static Role Create(string code, string name)
    {
        if (!RoleCodes.IsSupported(code)) throw new ArgumentException("Unsupported role code.", nameof(code));
        return new Role
        {
            Id = Guid.CreateVersion7(), Code = code,
            Name = IdentityValues.Required(name, 100, nameof(name))
        };
    }
}
