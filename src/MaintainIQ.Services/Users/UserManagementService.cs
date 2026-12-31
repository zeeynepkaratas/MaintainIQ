using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;

namespace MaintainIQ.Services.Users;

/// <summary><paramref name="ExistingPersonId"/> doluysa hesap mevcut teknisyene bağlanır; personel bilgileri kullanılmaz.</summary>
public sealed record CreateUserCommand(
    string Username,
    string Password,
    UserRole Role,
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string? Specialty = null,
    int? ExistingPersonId = null);

public sealed record UpdateUserCommand(
    int Id,
    string Username,
    UserRole Role,
    string FirstName,
    string LastName,
    string? Specialty = null);

public interface IUserManagementService
{
    Task<IReadOnlyList<UserListItemDto>> GetListAsync(CancellationToken cancellationToken = default);

    /// <summary>Henüz oturum hesabı olmayan aktif teknisyenler.</summary>
    Task<IReadOnlyList<Technician>> GetTechniciansWithoutAccountAsync(CancellationToken cancellationToken = default);
    Task<int> CreateAsync(CreateUserCommand command, CancellationToken cancellationToken = default);
    Task UpdateAsync(UpdateUserCommand command, CancellationToken cancellationToken = default);
    Task SetActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default);
    Task ResetPasswordAsync(int id, string newPassword, CancellationToken cancellationToken = default);
}

/// <summary>
/// Kullanıcı hesapları (UC-24). Yönetici kendi rolünü ve etkinliğini değiştiremez; böylece işlemi yapan
/// en az bir etkin yönetici her zaman kalır. Parola ve özet değerleri denetim kaydına yazılmaz.
/// </summary>
public sealed class UserManagementService(
    IServiceDataSessionFactory sessionFactory,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IPasswordHasher passwordHasher,
    IClock clock) : IUserManagementService
{
    private readonly AuditWriter _audit = new(currentUser);

    public Task<IReadOnlyList<UserListItemDto>> GetListAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageUsers);
        return ServiceTransaction.RunAsync(
            sessionFactory, session => session.Users.GetListAsync(cancellationToken), cancellationToken);
    }

    public Task<IReadOnlyList<Technician>> GetTechniciansWithoutAccountAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageUsers);
        return ServiceTransaction.RunAsync<IReadOnlyList<Technician>>(sessionFactory, async session =>
        {
            var linked = (await session.Users.GetListAsync(cancellationToken).ConfigureAwait(false))
                .Select(user => user.PersonId).ToHashSet();
            return (await session.Technicians.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .Where(technician => technician.IsActive && !linked.Contains(technician.Id)).ToArray();
        }, cancellationToken);
    }

    public Task<int> CreateAsync(CreateUserCommand command, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageUsers);
        var credential = passwordHasher.Hash(command.Password);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var now = clock.UtcNow;
            await EnsureUsernameIsFreeAsync(session, command.Username, null, cancellationToken).ConfigureAwait(false);
            var personId = command.ExistingPersonId is int existing
                ? await RequireLinkableAsync(session, existing, command.Role, cancellationToken).ConfigureAwait(false)
                : await AddPersonAsync(session, command, now, cancellationToken).ConfigureAwait(false);
            var account = new UserAccount(personId, command.Username, command.Role, credential.Hash, credential.Salt, now);
            var id = await session.Users.AddAsync(account, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(UserAccount), id.ToString(), "Created", null,
                new { account.Username, account.Role, account.PersonId }, now, cancellationToken).ConfigureAwait(false);
            return id;
        }, cancellationToken);
    }

    public Task UpdateAsync(UpdateUserCommand command, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageUsers);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var account = await RequireAsync(session, command.Id, cancellationToken).ConfigureAwait(false);
            var person = await session.People.GetByIdAsync(account.PersonId, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(Person), account.PersonId);
            if (account.Role != command.Role)
            {
                EnsureNotSelf(account, "Kendi rolünüzü değiştiremezsiniz.");
                await EnsureNoOpenWorkAsync(session, person, cancellationToken).ConfigureAwait(false);
            }

            await EnsureUsernameIsFreeAsync(session, command.Username, account.Id, cancellationToken).ConfigureAwait(false);
            var before = Snapshot(account, person);
            var now = clock.UtcNow;
            account.Rename(command.Username);
            account.ChangeRole(command.Role);
            account.MarkUpdated(now);
            var updated = person.WithRole(command.Role, command.Specialty);
            updated.UpdateProfile(command.FirstName, command.LastName, now);
            await session.People.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);
            await session.Users.UpdateAsync(account, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(UserAccount), account.Id.ToString(), "Updated", before,
                Snapshot(account, updated), now, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task SetActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageUsers);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var account = await RequireAsync(session, id, cancellationToken).ConfigureAwait(false);
            if (account.IsActive == isActive)
            {
                return;
            }

            if (isActive)
            {
                account.Activate();
            }
            else
            {
                EnsureNotSelf(account, "Kendi hesabınızı devre dışı bırakamazsınız.");
                account.Deactivate();
            }

            var now = clock.UtcNow;
            account.MarkUpdated(now);
            await session.Users.UpdateAsync(account, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(UserAccount), id.ToString(), isActive ? "Activated" : "Deactivated",
                new { IsActive = !isActive }, new { IsActive = isActive }, now, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task ResetPasswordAsync(int id, string newPassword, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageUsers);
        var credential = passwordHasher.Hash(newPassword);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var account = await RequireAsync(session, id, cancellationToken).ConfigureAwait(false);
            EnsureNotSelf(account, "Kendi parolanızı “Parolamı değiştir” ile, mevcut parolanızı girerek değiştirin.");
            var now = clock.UtcNow;
            account.ChangePassword(credential.Hash, credential.Salt, now);
            account.RecordSuccessfulLogin(); // Başarısız deneme sayacını ve kilidi kaldırır.
            await session.Users.UpdateAsync(account, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(UserAccount), id.ToString(), "PasswordReset", null,
                new { account.Username }, now, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    private static async Task<int> AddPersonAsync(
        IServiceDataSession session, CreateUserCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var person = Person.Create(
            command.Role, command.EmployeeNumber, command.FirstName, command.LastName, now, command.Specialty);
        if (await session.People.EmployeeNumberExistsAsync(person.EmployeeNumber, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException($"{person.EmployeeNumber} personel numarası zaten kullanılıyor.");
        }

        return await session.People.AddAsync(person, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> RequireLinkableAsync(
        IServiceDataSession session, int personId, UserRole role, CancellationToken cancellationToken)
    {
        var person = await session.People.GetByIdAsync(personId, cancellationToken).ConfigureAwait(false)
            ?? throw new EntityNotFoundException(nameof(Person), personId);
        if (person.Role != role)
        {
            throw new DomainValidationException("Hesap rolü seçilen personelin göreviyle aynı olmalıdır.");
        }

        if ((await session.Users.GetListAsync(cancellationToken).ConfigureAwait(false)).Any(user => user.PersonId == personId))
        {
            throw new DomainValidationException("Bu personelin zaten bir hesabı var.");
        }

        return personId;
    }

    private static async Task EnsureUsernameIsFreeAsync(
        IServiceDataSession session, string username, int? ownId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new DomainValidationException("Kullanıcı adı zorunludur.");
        }

        var existing = await session.Users.GetByUsernameAsync(username, cancellationToken).ConfigureAwait(false);
        if (existing is not null && existing.Id != ownId)
        {
            throw new DomainValidationException("Bu kullanıcı adı zaten kullanılıyor.");
        }
    }

    private static async Task EnsureNoOpenWorkAsync(
        IServiceDataSession session, Person person, CancellationToken cancellationToken)
    {
        if (person.Role != UserRole.Technician)
        {
            return;
        }

        var open = await session.WorkOrders.SearchAsync(
            new WorkOrderFilter(TechnicianId: person.Id, OpenOnly: true, PageSize: 1), cancellationToken).ConfigureAwait(false);
        if (open.Count > 0)
        {
            throw new BusinessRuleException("USER-OPEN", "Açık iş emri olan teknisyenin rolü değiştirilemez. Önce işleri yeniden atayın.");
        }
    }

    private void EnsureNotSelf(UserAccount account, string message)
    {
        if (account.Id == currentUser.UserAccountId)
        {
            throw new BusinessRuleException("USER-SELF", message);
        }
    }

    private static async Task<UserAccount> RequireAsync(
        IServiceDataSession session, int id, CancellationToken cancellationToken) =>
        await session.Users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new EntityNotFoundException(nameof(UserAccount), id);

    private static object Snapshot(UserAccount account, Person person) =>
        new { account.Username, account.Role, person.FirstName, person.LastName, (person as Technician)?.Specialty };
}
