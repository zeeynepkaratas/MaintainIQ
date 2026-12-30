using Dapper;
using MaintainIQ.Data.Connection;

namespace MaintainIQ.Data.Repositories;

public sealed class InitialSetupStore(IDbConnectionFactory connections)
{
    public async Task<bool> IsRequiredAsync()
    {
        await using var connection = await connections.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.UserAccount;") == 0;
    }

    public async Task CreateAdministratorAsync(string username, string hash, string salt)
    {
        await using var connection = await connections.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        const string sql = """
            IF EXISTS(SELECT 1 FROM dbo.UserAccount WITH (TABLOCKX,HOLDLOCK))
                THROW 51100, 'Initial setup has already been completed.', 1;
            INSERT dbo.Person(PersonType,EmployeeNumber,FirstName,LastName,CreatedAt,UpdatedAt)
            VALUES(1,CONCAT('ADMIN-',LEFT(CONVERT(varchar(36),NEWID()),20)),N'Sistem',N'Yöneticisi',@Now,@Now);
            DECLARE @PersonId int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.UserAccount(PersonId,Username,Role,PasswordHash,PasswordSalt,CreatedAt,UpdatedAt)
            VALUES(@PersonId,@Username,1,@Hash,@Salt,@Now,@Now);
            DECLARE @AccountId int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.AuditLog(EntityName,EntityId,Action,PerformedByPersonId,PerformedAt,CreatedAt,UpdatedAt)
            VALUES(N'UserAccount',CONVERT(nvarchar(80),@AccountId),N'InitialAdministratorCreated',@PersonId,@Now,@Now,@Now);
            """;
        // SQL datetimeoffset(0) rounds fractional seconds; truncate so immediate login
        // cannot precede CreatedAt by a fraction of a second.
        var now = DateTimeOffset.UtcNow;
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        await connection.ExecuteAsync(sql, new { Username = username, Hash = hash, Salt = salt, Now = now }, transaction);
        await transaction.CommitAsync();
    }
}
