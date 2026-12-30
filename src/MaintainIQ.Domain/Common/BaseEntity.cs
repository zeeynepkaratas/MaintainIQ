namespace MaintainIQ.Domain.Common;

public abstract class BaseEntity
{
    protected BaseEntity(DateTimeOffset createdAt)
    {
        // The database stores entity timestamps as datetimeoffset(0). Truncate rather
        // than round so a freshly reloaded entity never appears created in the future.
        CreatedAt = ToStoragePrecision(createdAt);
        UpdatedAt = CreatedAt;
    }

    public int Id { get; protected set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public void MarkUpdated(DateTimeOffset updatedAt)
    {
        if (updatedAt < CreatedAt)
        {
            throw new DomainValidationException("Güncelleme zamanı oluşturma zamanından önce olamaz.");
        }

        UpdatedAt = ToStoragePrecision(updatedAt);
    }

    private static DateTimeOffset ToStoragePrecision(DateTimeOffset value) =>
        value.AddTicks(-(value.Ticks % TimeSpan.TicksPerSecond));

    internal void RestorePersistenceState(
        int id,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        byte[] rowVersion)
    {
        if (id <= 0 || updatedAt < createdAt || rowVersion.Length == 0)
        {
            throw new DomainValidationException("Kalıcı varlık bilgileri geçersizdir.");
        }

        Id = id;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        RowVersion = rowVersion.ToArray();
    }
}
