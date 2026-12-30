using MaintainIQ.Data.ReadModels;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Security;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Attachments;
using MaintainIQ.Services.Maintenance;

namespace MaintainIQ.UI;

internal sealed class EquipmentPresenter(IEquipmentService equipment, IPermissionService permissions,
    IQrService qr, IAttachmentService attachments, IFailureService failures, IMaintenancePlanService plans)
{
    public bool CanEdit => permissions.HasPermission(Permission.ManageEquipment);
    public Task<IReadOnlyList<EquipmentTreeItemDto>> LoadAsync() => equipment.GetTreeAsync();
    public Task<int> CreateAsync(string code, string name, string location, int? parent) =>
        equipment.CreateAsync(new(code, name, location, parent));
    public Task UpdateAsync(int id, string name, string location) => equipment.UpdateAsync(new(id, name, location));
    public Task MoveAsync(int id, int? parent) => equipment.MoveAsync(id, parent);
    public Task DeleteAsync(int id) => equipment.DeleteAsync(id);
    public Task<QrLabel> QrAsync(int id) => qr.CreateLabelAsync(id);
    public Task<IReadOnlyList<MaintainIQ.Domain.Entities.MaintenancePlan>> PlansAsync(int id) => plans.GetForEquipmentAsync(id);
    public async Task<IReadOnlyList<FailureListItemDto>> FailuresAsync(int id) =>
        (await failures.GetListAsync()).Where(x => x.EquipmentId == id).ToArray();
    public Task<IReadOnlyList<MaintainIQ.Domain.Entities.Attachment>> PhotosAsync(int id) =>
        attachments.GetForOwnerAsync(AttachmentOwnerType.Equipment, id);
    public async Task<Image> PhotoAsync(int id)
    {
        await using var stream = await attachments.OpenThumbnailAsync(id);
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }
    public async Task UploadPhotoAsync(int id, string path)
    {
        await using var stream = File.OpenRead(path);
        await attachments.UploadAsync(new(AttachmentOwnerType.Equipment, id, Path.GetFileName(path), stream));
    }
}

internal sealed class FailurePresenter(IFailureService failures, IEquipmentService equipment, IPermissionService permissions,
    IAttachmentService attachments)
{
    public bool CanReport => permissions.HasPermission(Permission.ReportFailure);
    public bool CanManage => permissions.HasPermission(Permission.ManageFailure);
    public bool CanCreateOrder => permissions.HasPermission(Permission.CreateWorkOrderFromFailure);
    public Task<IReadOnlyList<FailureListItemDto>> LoadAsync() => failures.GetListAsync();
    public Task<IReadOnlyList<FailureListItemDto>> SearchAsync(FailureFilter filter) => failures.SearchAsync(filter);
    public Task<IReadOnlyList<FailureCauseOption>> CausesAsync() => failures.GetCausesAsync();
    public Task<IReadOnlyList<EquipmentTreeItemDto>> EquipmentAsync() => equipment.GetTreeAsync();
    public Task<int> ReportAsync(int equipmentId, int causeId, FailureSeverity severity, string description) =>
        failures.ReportAsync(new(equipmentId, causeId, severity, description));
    public Task AcknowledgeAsync(int id) => failures.AcknowledgeAsync(id);
    public Task<int> CreateOrderAsync(int id) => failures.CreateWorkOrderAsync(id, Priority.Normal);
    public Task<IReadOnlyList<MaintainIQ.Domain.Entities.Attachment>> PhotosAsync(int id) =>
        attachments.GetForOwnerAsync(AttachmentOwnerType.Failure,id);
    public async Task<Image> PhotoAsync(int attachmentId,bool original)
    {
        await using var stream=original ? await attachments.OpenAsync(attachmentId) : await attachments.OpenThumbnailAsync(attachmentId);
        using var image=Image.FromStream(stream);
        return new Bitmap(image);
    }
    public async Task UploadPhotoAsync(int id,string path)
    {
        await using var stream=File.OpenRead(path);
        await attachments.UploadAsync(new(AttachmentOwnerType.Failure,id,Path.GetFileName(path),stream));
    }
}
