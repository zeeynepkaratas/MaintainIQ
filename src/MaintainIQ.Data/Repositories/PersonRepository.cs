using Dapper;
using MaintainIQ.Data.Common;
using MaintainIQ.Data.Persistence.Rows;
using MaintainIQ.Data.Transactions;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;

namespace MaintainIQ.Data.Repositories;

/// <summary>Kullanıcı yönetimi için rol türünden bağımsız personel erişimi.</summary>
public sealed class PersonRepository(IUnitOfWork unitOfWork) : IPersonRepository
{
    public async Task<Person?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var row = await unitOfWork.Connection.QuerySingleOrDefaultAsync<PersonRow>(Command("""
            SELECT Id, PersonType, EmployeeNumber, FirstName, LastName, Specialty, IsActive, CreatedAt, UpdatedAt, RowVersion
            FROM dbo.Person WHERE Id = @Id;
            """, new { Id = id }, cancellationToken)).ConfigureAwait(false);
        return row is null ? null : Person.Rehydrate(
            row.Id, (UserRole)row.PersonType, row.EmployeeNumber, row.FirstName, row.LastName, row.Specialty,
            row.IsActive, row.CreatedAt, row.UpdatedAt, row.RowVersion);
    }

    public Task<bool> EmployeeNumberExistsAsync(string employeeNumber, CancellationToken cancellationToken = default) =>
        unitOfWork.Connection.ExecuteScalarAsync<bool>(Command("""
            SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Person WHERE EmployeeNumber = @EmployeeNumber) THEN 1 ELSE 0 END AS bit);
            """, new { EmployeeNumber = employeeNumber.Trim() }, cancellationToken));

    public Task<int> AddAsync(Person person, CancellationToken cancellationToken = default) =>
        unitOfWork.Connection.ExecuteScalarAsync<int>(Command("""
            INSERT dbo.Person (PersonType, EmployeeNumber, FirstName, LastName, Specialty, IsActive, CreatedAt, UpdatedAt)
            OUTPUT INSERTED.Id
            VALUES (@PersonType, @EmployeeNumber, @FirstName, @LastName, @Specialty, @IsActive, @CreatedAt, @UpdatedAt);
            """, Parameters(person), cancellationToken));

    public async Task UpdateAsync(Person person, CancellationToken cancellationToken = default)
    {
        var affected = await unitOfWork.Connection.ExecuteAsync(Command("""
            UPDATE dbo.Person
            SET PersonType = @PersonType, FirstName = @FirstName, LastName = @LastName,
                Specialty = @Specialty, IsActive = @IsActive, UpdatedAt = @UpdatedAt
            WHERE Id = @Id AND RowVersion = @RowVersion;
            """, Parameters(person), cancellationToken)).ConfigureAwait(false);
        if (affected == 0)
        {
            throw new ConcurrencyException("Personel kaydı başka bir kullanıcı tarafından değiştirilmiş.");
        }
    }

    private CommandDefinition Command(string sql, object parameters, CancellationToken cancellationToken) =>
        new(sql, parameters, unitOfWork.Transaction, cancellationToken: cancellationToken);

    private static object Parameters(Person person) => new
    {
        person.Id,
        PersonType = (byte)person.Role,
        person.EmployeeNumber,
        person.FirstName,
        person.LastName,
        (person as Technician)?.Specialty,
        person.IsActive,
        person.CreatedAt,
        person.UpdatedAt,
        person.RowVersion,
    };
}
