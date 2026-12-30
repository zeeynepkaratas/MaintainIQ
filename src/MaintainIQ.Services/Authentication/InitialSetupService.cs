using MaintainIQ.Data.Repositories;
using MaintainIQ.Domain.Common;
using MaintainIQ.Services.Security;

namespace MaintainIQ.Services.Authentication;

public sealed class InitialSetupService(InitialSetupStore store, IPasswordHasher hasher)
{
    public Task<bool> IsRequiredAsync() => store.IsRequiredAsync();

    public Task CreateAdministratorAsync(string username, string password, string confirmation)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Trim().Length > 80)
            throw new DomainValidationException("Kullanıcı adı zorunludur ve en fazla 80 karakter olabilir.");
        if (password != confirmation)
            throw new DomainValidationException("Parolalar eşleşmiyor.");
        var credential = hasher.Hash(password);
        return store.CreateAdministratorAsync(username.Trim(), credential.Hash, credential.Salt);
    }
}
