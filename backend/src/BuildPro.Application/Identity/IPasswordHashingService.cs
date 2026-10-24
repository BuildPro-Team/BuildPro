using BuildPro.Domain.Identity;

namespace BuildPro.Application.Identity;

public interface IPasswordHashingService
{
    PasswordHash Hash(string password);
    bool Verify(string password, PasswordHash hash);
}
