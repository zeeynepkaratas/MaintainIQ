using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Attachments;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Security;
using MaintainIQ.UI;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System.Drawing.Imaging;

internal static class LayoutPreview
{
    // Explicit test-only snapshots; no SQL connection, credentials, or writable business services.
    public static void Run()
    {
        var now=DateTimeOffset.Now;
        EquipmentTreeItemDto[] tree=
        [new(){Id=1,Code="TEST-TESIS",Name="Örnek Üretim Tesisi",Location="Yerleşim testi",Status=EquipmentStatus.Operational,Path="TEST-TESIS"},
         new(){Id=2,ParentId=1,Code="TEST-HAT-A",Name="Montaj Hattı A",Location="Örnek üretim alanı",Status=EquipmentStatus.Operational,Path="TEST-TESIS > TEST-HAT-A"},
         new(){Id=3,ParentId=2,Code="TEST-PRES-01",Name="Hidrolik Pres HP-01",Location="Hat A / İstasyon 01",Status=EquipmentStatus.Operational,Path="TEST-TESIS > TEST-HAT-A > TEST-PRES-01"},
         new(){Id=4,ParentId=2,Code="TEST-POMPA-02",Name="Sirkülasyon Pompası SP-02",Location="Hat A / İstasyon 02",Status=EquipmentStatus.Faulty,Path="TEST-TESIS > TEST-HAT-A > TEST-POMPA-02"}];
        FailureListItemDto[] rows=
        [new(){Id=1,EquipmentId=4,EquipmentName=tree[3].Name,CauseName="Elektrik arızası",ReportedBy="Test kullanıcısı",Severity=FailureSeverity.Critical,Status=FailureStatus.InReview,Description="Yerleşim testi: motor sıcaklığı yüksek",ReportedAt=now.AddHours(-2),WorkOrderNumber="WO-TEST-001"},
         new(){Id=2,EquipmentId=3,EquipmentName=tree[2].Name,CauseName="Hidrolik arıza",ReportedBy="Test kullanıcısı",Severity=FailureSeverity.Medium,Status=FailureStatus.Open,Description="Yerleşim testi: basınç dalgalanması",ReportedAt=now.AddDays(-1)}];
        var equipment=Substitute.For<IEquipmentService>();
        equipment.GetTreeAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<EquipmentTreeItemDto>>(tree));
        var failures=Substitute.For<IFailureService>();
        failures.GetListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<FailureListItemDto>>(rows));
        failures.SearchAsync(Arg.Any<FailureFilter>(),Arg.Any<CancellationToken>()).Returns(call=>Task.FromResult(FailureFiltering.Apply(rows,tree,(FailureFilter)call[0])));
        var plans=Substitute.For<IMaintenancePlanService>();
        plans.GetAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<MaintenancePlan>>([]));
        plans.GetForEquipmentAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<MaintenancePlan>>([]));
        plans.GenerateDueWorkOrdersAsync(Arg.Any<DateTimeOffset>(),Arg.Any<CancellationToken>()).Returns(call=>new PlanGenerationResult((DateTimeOffset)call[0],[]));
        var user=new CurrentUserContext(); user.SignIn(1,1,"SALT OKUNUR ÖNİZLEME",UserRole.Admin);
        var permissions=Substitute.For<IPermissionService>();
        permissions.HasPermission(Arg.Any<Permission>()).Returns(false);
        var qr=Substitute.For<IQrService>();
        var qrEncoder=new QrService(Substitute.For<IServiceDataSessionFactory>(),user,permissions,new SystemClock());
        qr.CreateLabelAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(call=>
        {
            var row=tree.Single(x=>x.Id==(int)call[0]);
            var payload=qrEncoder.BuildPayload("layout-test-"+row.Id);
            return new QrLabel(row.Id,row.Code,row.Name,payload,qrEncoder.GeneratePng(payload),"");
        });
        byte[] testImage;
        using(var bitmap=new Bitmap(320,220))
        {
            using var graphics=Graphics.FromImage(bitmap);
            graphics.Clear(Color.FromArgb(229,246,243));
            using var pen=new Pen(Color.Teal,5);
            graphics.DrawRectangle(pen,70,50,180,110);
            graphics.DrawEllipse(pen,130,80,60,60);
            using var font=new Font("Segoe UI",12);
            graphics.DrawString("TEST GÖRSELİ",font,Brushes.Teal,90,180);
            using var stream=new MemoryStream(); bitmap.Save(stream,ImageFormat.Png); testImage=stream.ToArray();
        }
        var attachments=Substitute.For<IAttachmentService>();
        attachments.GetForOwnerAsync(Arg.Any<AttachmentOwnerType>(),Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(call=>
            Task.FromResult<IReadOnlyList<Attachment>>([new((AttachmentOwnerType)call[0],(int)call[1],"layout.png","Yerleşim testi.png","image/png",testImage.Length,now)]));
        attachments.OpenThumbnailAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(_=>Task.FromResult<Stream>(new MemoryStream(testImage)));
        attachments.OpenAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(_=>Task.FromResult<Stream>(new MemoryStream(testImage)));
        var services=new ServiceCollection();
        services.AddSingleton<ICurrentUser>(user); services.AddSingleton<IPermissionService>(permissions);
        services.AddSingleton(equipment); services.AddSingleton(failures); services.AddSingleton(plans);
        services.AddSingleton(qr); services.AddSingleton(attachments);
        services.AddSingleton(new EngineSettings(false,60));
        services.AddTransient<MainPresenter>(); services.AddTransient<EquipmentPresenter>(); services.AddTransient<FailurePresenter>();
        services.AddTransient<EquipmentForm>(); services.AddTransient<FailureForm>(); services.AddTransient<MainForm>();
        using var provider=services.BuildServiceProvider();
        using var form=provider.GetRequiredService<MainForm>();
        form.Text="GÖRSEL ÖNİZLEME — SQL doğrulaması yapılmaz";
        Application.Run(form);
    }
}
