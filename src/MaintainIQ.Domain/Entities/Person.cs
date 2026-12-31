using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Enums;

namespace MaintainIQ.Domain.Entities;

public abstract class Person : BaseEntity
{
    protected Person(
        string employeeNumber,
        string firstName,
        string lastName,
        DateTimeOffset createdAt)
        : base(createdAt)
    {
        EmployeeNumber = Guard.Required(employeeNumber, "Personel numarası", 30);
        FirstName = Guard.Required(firstName, "Ad", 80);
        LastName = Guard.Required(lastName, "Soyad", 80);
    }

    public string EmployeeNumber { get; private set; }

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    public string FullName => $"{FirstName} {LastName}";

    public bool IsActive { get; private set; } = true;
    public abstract UserRole Role { get; }

    internal void RestorePersonState(
        int id, bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt, byte[] rowVersion)
    {
        IsActive = isActive;
        RestorePersistenceState(id, createdAt, updatedAt, rowVersion);
    }

    public static Person Create(
        UserRole role, string employeeNumber, string firstName, string lastName,
        DateTimeOffset createdAt, string? specialty = null) => role switch
        {
            UserRole.Admin => new AdminPerson(employeeNumber, firstName, lastName, createdAt),
            UserRole.Supervisor => new Supervisor(employeeNumber, firstName, lastName, createdAt),
            UserRole.Technician => new Technician(employeeNumber, firstName, lastName, createdAt, specialty),
            UserRole.Operator => new OperatorPerson(employeeNumber, firstName, lastName, createdAt),
            _ => throw new DomainValidationException("Geçerli bir rol seçilmelidir."),
        };

    internal static Person Rehydrate(
        int id, UserRole role, string employeeNumber, string firstName, string lastName, string? specialty,
        bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt, byte[] rowVersion)
    {
        var person = Create(role, employeeNumber, firstName, lastName, createdAt, specialty);
        person.RestorePersonState(id, isActive, createdAt, updatedAt, rowVersion);
        return person;
    }

    /// <summary>Aynı personelin yeni role karşılık gelen türü; uzmanlık yalnızca teknisyende tutulur.</summary>
    public Person WithRole(UserRole role, string? specialty)
    {
        var person = Create(role, EmployeeNumber, FirstName, LastName, CreatedAt, specialty);
        person.RestorePersonState(Id, IsActive, CreatedAt, UpdatedAt, RowVersion);
        return person;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    public void UpdateProfile(string firstName, string lastName, DateTimeOffset changedAt)
    {
        FirstName = Guard.Required(firstName, "Ad", 80);
        LastName = Guard.Required(lastName, "Soyad", 80);
        MarkUpdated(changedAt);
    }
}

public sealed class Technician : Person
{
    public Technician(
        string employeeNumber,
        string firstName,
        string lastName,
        DateTimeOffset createdAt,
        string? specialty = null)
        : base(employeeNumber, firstName, lastName, createdAt)
    {
        Specialty = Guard.Optional(specialty, "Uzmanlık", 120);
    }

    public string? Specialty { get; private set; }
    public override UserRole Role => UserRole.Technician;

    public void ChangeSpecialty(string? specialty) =>
        Specialty = Guard.Optional(specialty, "Uzmanlık", 120);

    internal static Technician Rehydrate(
        int id, string employeeNumber, string firstName, string lastName, string? specialty,
        bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt, byte[] rowVersion)
    {
        var technician = new Technician(employeeNumber, firstName, lastName, createdAt, specialty);
        technician.RestorePersonState(id, isActive, createdAt, updatedAt, rowVersion);
        return technician;
    }
}

public sealed class Supervisor : Person
{
    public override UserRole Role => UserRole.Supervisor;

    public Supervisor(string employeeNumber, string firstName, string lastName, DateTimeOffset createdAt)
        : base(employeeNumber, firstName, lastName, createdAt)
    {
    }
}

public sealed class AdminPerson : Person
{
    public override UserRole Role => UserRole.Admin;

    public AdminPerson(string employeeNumber, string firstName, string lastName, DateTimeOffset createdAt)
        : base(employeeNumber, firstName, lastName, createdAt)
    {
    }
}

public sealed class OperatorPerson : Person
{
    public override UserRole Role => UserRole.Operator;

    public OperatorPerson(string employeeNumber, string firstName, string lastName, DateTimeOffset createdAt)
        : base(employeeNumber, firstName, lastName, createdAt)
    {
    }
}
