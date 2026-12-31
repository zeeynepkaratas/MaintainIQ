using System.Drawing.Imaging;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Advisor;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Attachments;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Reporting;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Technicians;
using MaintainIQ.Services.Users;
using MaintainIQ.Services.WorkOrders;
using MaintainIQ.UI;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

/// <summary>
/// SQL'siz görsel önizleme. Servisler örnek veri döndüren taklitlerdir: hiçbir değişiklik kaydedilmez,
/// iş kuralı veya veritabanı doğrulaması yapılmaz. Yetkiler seçilen role göre gerçek matristen gelir.
/// </summary>
internal static class LayoutPreview
{
    private static T WithId<T>(T entity, int id) where T : BaseEntity
    {
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(entity, id);
        return entity;
    }

    private static Task<IReadOnlyList<T>> Rows<T>(IEnumerable<T> rows) => Task.FromResult<IReadOnlyList<T>>(rows.ToArray());

    public static ServiceProvider Build(UserRole role)
    {
        var now=DateTimeOffset.Now;
        var today=DateOnly.FromDateTime(DateTime.Today);
        DateTimeOffset At(int day,int hour)=>new(DateTime.Today.AddDays(day).AddHours(hour));
        EquipmentTreeItemDto Node(int id,int? parent,string code,string name,string location,EquipmentStatus status=EquipmentStatus.Operational)=>
            new(){Id=id,ParentId=parent,Code=code,Name=name,Location=location,Status=status,Path=code};
        EquipmentTreeItemDto[] tree=
        [Node(1,null,"ORN-TESIS","Örnek Üretim Tesisi","Ana bina"),Node(2,1,"ORN-HAT-A","Montaj Hattı A","Üretim katı"),Node(3,2,"ORN-PRES-01","Hidrolik Pres HP-01","Hat A / İstasyon 01"),
         Node(4,2,"ORN-POMPA-02","Sirkülasyon Pompası SP-02","Hat A / İstasyon 02",EquipmentStatus.Faulty),Node(5,1,"ORN-HAT-B","Talaşlı İmalat Hattı","Üretim katı"),
         Node(6,5,"ORN-CNC-01","CNC Dik İşlem DM-01","Hat B / İstasyon 01",EquipmentStatus.UnderMaintenance),Node(7,1,"ORN-KOMP-01","Vidalı Kompresör VK-01","Enerji merkezi")];
        string Name(int id)=>tree.Single(x=>x.Id==id).Name;
        FailureListItemDto Failure(int id,int item,string cause,FailureSeverity severity,FailureStatus status,string text,int days,string? order=null)=>
            new(){Id=id,EquipmentId=item,EquipmentName=Name(item),CauseName=cause,ReportedBy="Örnek Operatör",Severity=severity,Status=status,Description=text,ReportedAt=now.AddDays(-days),WorkOrderNumber=order};
        FailureListItemDto[] rows=
        [Failure(1,4,"Elektrik",FailureSeverity.Critical,FailureStatus.InReview,"Motor sıcaklığı 92 °C'ye ulaştı",0,"WO-ORNEK-001"),Failure(2,3,"Hidrolik",FailureSeverity.High,FailureStatus.Open,"Basınç dalgalanması ve sızıntı",1),
         Failure(3,6,"Mekanik",FailureSeverity.High,FailureStatus.InReview,"İş mili titreşimi sınırın üzerinde",2,"WO-ORNEK-002"),Failure(4,7,"Sensör",FailureSeverity.Low,FailureStatus.Resolved,"Basınç sensörü kalibrasyonu",20)];
        var equipment=Substitute.For<IEquipmentService>();
        equipment.GetTreeAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(tree));
        var failures=Substitute.For<IFailureService>();
        failures.GetListAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(rows));
        failures.SearchAsync(Arg.Any<FailureFilter>(),Arg.Any<CancellationToken>()).Returns(call=>Task.FromResult(FailureFiltering.Apply(rows,tree,(FailureFilter)call[0])));
        failures.GetCausesAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows<FailureCauseOption>([]));
        Technician[] people=
        [WithId(new Technician("T-01","Mert","Aydın",now,"Hidrolik"),1),WithId(new Technician("T-02","Elif","Kaya",now,"Elektrik"),2),WithId(new Technician("T-03","Can","Demir",now,"Mekanik"),3)];
        WorkOrderListItemDto Order(int id,int item,WorkOrderStatus status,Priority priority,int? technician,int day,int hour,int length,bool preventive,string text)
        {
            var planned=technician is not null;
            return new(){Id=id,Number=$"WO-ORNEK-{id:000}",EquipmentId=item,EquipmentCode=tree.Single(x=>x.Id==item).Code,EquipmentName=Name(item),Status=status,Priority=priority,
                AssignedTechnicianId=technician,TechnicianName=technician is int t?people[t-1].FullName:null,CreatedAt=now.AddDays(-3),PlannedStartAt=planned?At(day,hour):null,PlannedEndAt=planned?At(day,hour+length):null,
                IsPreventive=preventive,DueDate=preventive?DateTime.Today.AddDays(day):null,Description=text,ActualStartAt=status is WorkOrderStatus.Completed or WorkOrderStatus.Closed?At(day,9):status>=WorkOrderStatus.InProgress?now.AddHours(-2):null,
                CompletedAt=status is WorkOrderStatus.Completed or WorkOrderStatus.Closed?At(day,9).AddMinutes(95):null,LaborMinutes=status is WorkOrderStatus.Completed or WorkOrderStatus.Closed?95:0};
        }
        WorkOrderListItemDto[] orders=
        [Order(1,4,WorkOrderStatus.InProgress,Priority.Critical,1,0,9,3,false,"Motor soğutma fanı ve rulman kontrolü"),Order(2,6,WorkOrderStatus.WaitingForParts,Priority.High,3,0,13,2,false,"İş mili rulman değişimi"),
         Order(3,3,WorkOrderStatus.Created,Priority.High,null,0,0,0,false,"Hidrolik basınç dalgalanması"),Order(4,7,WorkOrderStatus.Assigned,Priority.Normal,1,1,10,2,true,"Aylık filtre ve yağ kontrolü"),
         Order(5,2,WorkOrderStatus.Assigned,Priority.Normal,2,2,8,4,true,"Konveyör hizalama"),Order(6,3,WorkOrderStatus.Completed,Priority.Low,1,-1,9,2,true,"Haftalık genel kontrol"),
         Order(7,7,WorkOrderStatus.Closed,Priority.Normal,1,-6,9,2,false,"Basınç sensörü kalibrasyonu")];
        var user=new CurrentUserContext(); user.SignIn(1,1,"örnek."+role.ToString().ToLowerInvariant(),role);
        var permissions=new PermissionService(user);
        var workOrders=Substitute.For<IWorkOrderService>();
        IEnumerable<WorkOrderListItemDto> Visible(WorkOrderFilter filter)=>orders.Where(x=>(role!=UserRole.Technician||x.AssignedTechnicianId==1)&&(!filter.OpenOnly||x.Status<WorkOrderStatus.Closed));
        workOrders.GetListAsync(Arg.Any<WorkOrderFilter>(),Arg.Any<CancellationToken>()).Returns(call=>Rows(Visible((WorkOrderFilter)call[0])));
        workOrders.GetForEquipmentAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(call=>Rows(orders.Where(x=>x.EquipmentId==(int)call[0])));
        WorkOrderDetail Detail(int id)=>new(orders.Single(x=>x.Id==id),
            [new(){SparePartId=1,Code="RLM-6205",Name="Rulman 6205-2RS",Quantity=2,StockQuantity=3,UnitCost=185,Currency="TRY"},new(){SparePartId=2,Code="YAG-46",Name="Hidrolik yağ ISO 46",Quantity=5,StockQuantity=60,UnitCost=140,Currency="TRY"}],
            [new(){FromStatus=WorkOrderStatus.Created,ToStatus=WorkOrderStatus.Assigned,ChangedBy="Örnek Sorumlu",ChangedAt=now.AddHours(-5)},new(){FromStatus=WorkOrderStatus.Assigned,ToStatus=WorkOrderStatus.InProgress,ChangedBy="Mert Aydın",ChangedAt=now.AddHours(-2)}],
            [new(){Author="Mert Aydın",Text="Fan kanadı hasarlı, fotoğraf eklendi.",CreatedAt=now.AddHours(-1)}]);
        workOrders.GetDetailAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(call=>Detail((int)call[0]));
        var plans=Substitute.For<IMaintenancePlanService>();
        MaintenancePlan Plan(int id,int item,string name,int value,MaintenancePeriodUnit unit,Priority priority,int due)=>WithId(new MaintenancePlan(item,name,value,unit,priority,60,today.AddDays(due),now),id);
        MaintenancePlan[] planRows=
        [Plan(1,3,"Aylık hidrolik sistem kontrolü",1,MaintenancePeriodUnit.Month,Priority.Normal,12),Plan(2,4,"Haftalık yağlama",1,MaintenancePeriodUnit.Week,Priority.High,0),
         Plan(3,6,"Üç aylık geometri ölçümü",3,MaintenancePeriodUnit.Month,Priority.Critical,5),Plan(4,7,"Filtre değişimi",2,MaintenancePeriodUnit.Month,Priority.Normal,-2)];
        plans.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(planRows));
        plans.GetForEquipmentAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(call=>Rows(planRows.Where(x=>x.EquipmentId==(int)call[0])));
        plans.GenerateDueWorkOrdersAsync(Arg.Any<DateTimeOffset>(),Arg.Any<CancellationToken>()).Returns(call=>new PlanGenerationResult((DateTimeOffset)call[0],[]));
        var kpi=Substitute.For<IKpiService>();
        var months=Enumerable.Range(0,6).Select(x=>new DateTime(DateTime.Today.Year,DateTime.Today.Month,1).AddMonths(x-5)).ToArray();
        var report=new KpiReport(new(months[0]),now,now,7,27,41.5m,3.4m,19,412m,97.8m,88.5m,26,23,new BacklogAging(3,2,1),9.2m,58m,64850m,"TRY");
        int[] counts=[7,5,6,3,4,2]; decimal[] average=[7,6,6,4.7m,4.3m,3]; int[] planned=[3,4,4,6,5,7]; int[] corrective=[5,4,4,2,3,1]; decimal[] parts=[8200,6400,9100,4300,5200,3150]; decimal[] labor=[5500,4800,6200,3900,4600,3500];
        FailureParetoItemDto Cause(string name,int count,decimal share,decimal sum)=>new(){CauseCode=name,CauseName=name,FailureCount=count,SharePercent=share,CumulativePercent=sum};
        kpi.GetDashboardAsync(Arg.Any<AnalyticsScope>(),Arg.Any<DateTimeOffset>(),Arg.Any<DateTimeOffset>(),Arg.Any<CancellationToken>()).Returns(call=>new KpiDashboard((AnalyticsScope)call[0],report,
            [Cause("Mekanik",10,37,37),Cause("Hidrolik",7,26,63),Cause("Elektrik",5,19,82),Cause("Sensör",3,11,93),Cause("Operatör",2,7,100)],
            months.Select((x,i)=>new MonthlyFailureTrendDto{Year=x.Year,Month=x.Month,FailureCount=counts[i],MovingAverage3=average[i]}).ToArray(),[],[],[],2,
            months.Select((x,i)=>new MonthlyMaintenanceItem(x.Year,x.Month,planned[i],corrective[i],parts[i],labor[i])).ToArray()));
        kpi.GetSummaryAsync(Arg.Any<AnalyticsScope>(),Arg.Any<DateTimeOffset>(),Arg.Any<DateTimeOffset>(),Arg.Any<CancellationToken>()).Returns(report);
        kpi.GetAnalysisAsync(Arg.Any<AnalyticsScope>(),Arg.Any<DateTimeOffset>(),Arg.Any<DateTimeOffset>(),Arg.Any<CancellationToken>()).Returns(new AnalysisData(
            months.SelectMany((x,i)=>new[]{3,4,6}.Select(e=>new CostAnalysisRow(tree[e-1].Code,Name(e),"WO",(i+e)%2==0,x.AddDays(9),parts[i]/e,labor[i]/e))).ToArray(),
            months.SelectMany((x,i)=>new[]{3,4,6}.Select(e=>new FailureAnalysisRow(tree[e-1].Code,Name(e),(i+e)%3==0?"Hidrolik":"Mekanik",FailureSeverity.Medium,FailureStatus.Resolved,x.AddDays(4)))).ToArray()));
        kpi.GetEquipmentCostAsync(Arg.Any<int>(),Arg.Any<DateTimeOffset>(),Arg.Any<DateTimeOffset>(),Arg.Any<CancellationToken>()).Returns(call=>new EquipmentCostItem((int)call[0],"ORN","Örnek",2,1250m,750m,2000m));
        var inventory=Substitute.For<IInventoryService>();
        SparePart[] stock=
        [WithId(new SparePart("RLM-6205","Rulman 6205-2RS",3,8,new Money(185),now,1),1),WithId(new SparePart("YAG-46","Hidrolik yağ ISO 46 (L)",60,20,new Money(140),now,1),2),
         WithId(new SparePart("FLT-HP10","Hidrolik filtre 10 µ",1,4,new Money(920),now,2),3),WithId(new SparePart("KYS-A68","V kayış A68",14,6,new Money(210),now,2),4)];
        StockMovement[] moves=
        [WithId(new StockMovement(1,StockMovementType.Receipt,10,10,new Money(180),now.AddDays(-20),"Satın alma"),1),WithId(new StockMovement(1,StockMovementType.Consumption,7,3,new Money(185),now.AddDays(-2),"İş emri kullanımı",1),2)];
        inventory.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(stock));
        inventory.GetBelowMinimumAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(stock.Where(x=>x.IsBelowMinimum)));
        inventory.GetMovementsAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(moves));
        inventory.GetSuppliersAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows([WithId(new Supplier("ORN-T1","Örnek Rulman Ltd.",now),1),WithId(new Supplier("ORN-T2","Örnek Hidrolik A.Ş.",now),2)]));
        inventory.GetOptionsAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows<PartOption>([]));
        var technicians=Substitute.For<ITechnicianService>();
        technicians.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(people));
        technicians.GetWorkloadAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(call=>Rows(orders.Where(x=>x.AssignedTechnicianId==(int)call[0]&&x.Status<WorkOrderStatus.Closed)));
        var users=Substitute.For<IUserManagementService>();
        users.GetListAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(Enum.GetValues<UserRole>().Select((x,i)=>new UserListItemDto{Id=i+1,Username="örnek."+x.ToString().ToLowerInvariant(),Role=x,IsActive=true,EmployeeNumber="P-0"+(i+1),FirstName="Örnek",LastName=UiLabels.Role(x)})));
        users.GetTechniciansWithoutAccountAsync(Arg.Any<CancellationToken>()).Returns(_=>Rows(people.Skip(1)));
        var audit=Substitute.For<IAuditQueryService>();
        audit.SearchAsync(Arg.Any<AuditFilter>(),Arg.Any<CancellationToken>()).Returns(_=>Rows<AuditListItemDto>(
            [new(){Id=2,PerformedAt=now.AddMinutes(-12),PerformedBy="örnek.supervisor",EntityName="WorkOrder",EntityId="1",Action="Assigned",OldValuesJson="{\"Status\":\"Created\"}",NewValuesJson="{\"Status\":\"Assigned\",\"TechnicianId\":1}"},
             new(){Id=1,PerformedAt=now.AddHours(-3),PerformedBy="örnek.admin",EntityName="SparePart",EntityId="3",Action="StockReceived",NewValuesJson="{\"Quantity\":4}"}]));
        var advice=Substitute.For<IRecommendationService>();
        advice.GetAsync(Arg.Any<AnalyticsScope>(),Arg.Any<CancellationToken>()).Returns(_=>Rows<TrackedRecommendation>(
            [new(new("R1",RecommendationSeverity.Critical,"Sirkülasyon Pompası SP-02: tekrarlayan arıza","Altı ayda dört arıza kaydedildi.",["4 arıza / 183 gün","Eşik: 3"],"Bakım aralığını kısaltın.",4)),
             new(new("R3",RecommendationSeverity.Warning,"Rulman 6205-2RS sık tüketiliyor","90 günde üç ayrı iş emrinde kullanıldı.",["3 iş emri / 90 gün"],"Minimum stoğu artırın.",null,1)),
             new(new("R5",RecommendationSeverity.Info,"Filtre değişimi gecikti","Bakım vadesi iki gün geçti.",["Gecikme: 2 gün"],"İş emrini öne alın.",7,null,4),RecommendationDecision.Applied,"örnek.supervisor",now.AddDays(-1),"Plan öne alındı")]));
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
        var reports=Substitute.For<IReportService>();
        reports.BuildAsync(Arg.Any<ReportRequest>(),Arg.Any<CancellationToken>()).Returns(new ReportTable("Aylık bakım maliyeti","Örnek veri • Tüm tesis",
            [new("Ay",Weight:14),new("Planlı",ReportColumnKind.Number),new("Düzeltici",ReportColumnKind.Number),new("Parça",ReportColumnKind.Money,12),new("İşçilik",ReportColumnKind.Money,12),new("Toplam",ReportColumnKind.Money,12)],
            months.Select((x,i)=>new object?[]{x.ToString("MMMM yyyy",System.Globalization.CultureInfo.GetCultureInfo("tr-TR")),planned[i],corrective[i],parts[i],labor[i],parts[i]+labor[i]}).ToArray(),"Toplam 64.850,00 TRY"));
        reports.BuildWorkOrderFormAsync(Arg.Any<int>(),Arg.Any<CancellationToken>()).Returns(async call=>new MaintainIQ.Services.Reporting.WorkOrderForm(Detail((int)call[0]),await qr.CreateLabelAsync(orders.Single(x=>x.Id==(int)call[0]).EquipmentId),1070m,791.67m,"TRY"));
        var services=new ServiceCollection();
        services.AddSingleton<ICurrentUser>(user); services.AddSingleton<ICurrentUserContext>(user); services.AddSingleton<IPermissionService>(permissions);
        services.AddSingleton(equipment); services.AddSingleton(failures); services.AddSingleton(plans); services.AddSingleton(workOrders); services.AddSingleton(kpi); services.AddSingleton(new KpiOptions());
        services.AddSingleton(qr); services.AddSingleton(attachments); services.AddSingleton(inventory); services.AddSingleton(technicians); services.AddSingleton(users); services.AddSingleton(audit);
        services.AddSingleton(advice); services.AddSingleton(reports); services.AddSingleton(Substitute.For<IAuthService>());
        services.AddSingleton(new AdvisorSelection(new RuleBasedAdvisor(Substitute.For<MaintainIQ.Data.Repositories.IReportQueries>(),permissions,new SystemClock(),new AdvisorOptions()),AdvisorMode.Rules,null));
        services.AddSingleton(new EngineSettings(false,60));
        return services.AddScreens().BuildServiceProvider();
    }

    public static void Run(UserRole role)
    {
        using var provider=Build(role);
        using var form=provider.GetRequiredService<MainForm>();
        form.Text="GÖRSEL ÖNİZLEME — örnek veri, değişiklikler kaydedilmez";
        Application.Run(form);
    }

    // Belgeler için: bütün düzenleme pencereleri, ekipman sekmeleri ve iki PDF çıktısı.
    private static void RenderDialogs(ServiceProvider provider,string directory,Action<Form,string> save)
    {
        void Show(Form form,string name) { using(form) { form.Show(); save(form,name); } }
        var tree=provider.GetRequiredService<IEquipmentService>().GetTreeAsync().Result;
        var people=provider.GetRequiredService<ITechnicianService>().GetAllAsync().Result;
        var inventory=provider.GetRequiredService<IInventoryService>();
        var parts=inventory.GetAllAsync().Result;
        var suppliers=inventory.GetSuppliersAsync().Result;
        var plan=provider.GetRequiredService<IMaintenancePlanService>().GetAllAsync().Result[0];
        FailureCauseOption[] causes=[new(1,"MECHANICAL","Mekanik"),new(2,"ELECTRICAL","Elektrik")];
        var now=DateTimeOffset.Now;
        Show(new EquipmentEditor(tree[3],tree),"dlg-equipment");
        Show(new EquipmentProfileEditor(WithId(new Equipment("ORN-CNC-01","CNC Dik İşlem DM-01","Hat B / İstasyon 01",now),6)),"dlg-equipment-profile");
        Show(new ParentEditor(tree,2),"dlg-equipment-move");
        Show(new FailureEditor(tree,causes),"dlg-failure");
        Show(new FailurePhotosDialog(provider.GetRequiredService<FailurePresenter>(),provider.GetRequiredService<IFailureService>().GetListAsync().Result[0]),"dlg-failure-photos");
        Show(new AssignDialog("WO-ORNEK-003",people,1,DateTime.Today.AddDays(1).AddHours(10),2),"dlg-assign");
        Show(new AddPartDialog(parts.Select(x=>new PartOption(x.Id,x.Code,x.Name,x.StockQuantity))),"dlg-add-part");
        Show(new NumberDialog("WO-ORNEK-001 • Tamamla","İşçilik (dakika) *",95,1,100_000),"dlg-complete");
        Show(new TextDialog("WO-ORNEK-003 • İptal et","Gerekçe *","Gerekçe zorunludur.",1000),"dlg-reason");
        Show(new PartEditor(parts[0],suppliers,"TRY"),"dlg-part");
        Show(new ReceiveDialog(parts[0]),"dlg-receive");
        Show(new AdjustDialog(parts[0]),"dlg-adjust");
        Show(new SuppliersDialog(provider.GetRequiredService<InventoryPresenter>()),"dlg-suppliers");
        Show(new SupplierEditor(suppliers[0]),"dlg-supplier");
        Show(new TechnicianEditor(people[0]),"dlg-technician");
        Show(new PlanEditor(null,tree),"dlg-plan");
        Show(new UserEditor(null,people.Skip(1).ToArray()),"dlg-user");
        Show(new ChangePasswordDialog("Parolamı değiştir",true),"dlg-password");
        static IEnumerable<Control> All(Control root)=>root.Controls.Cast<Control>().SelectMany(x=>All(x).Prepend(x));
        void Tabs(Form form,string name)
        {
            using(form)
            {
                form.Size=new Size(1300,900); form.Show(); Application.DoEvents();
                if(All(form).OfType<DevExpress.XtraTreeList.TreeList>().FirstOrDefault() is { } list) list.FocusedNode=list.FindNodeByKeyID(4);
                save(form,name+"-0");
                foreach(var tabs in All(form).OfType<DevExpress.XtraTab.XtraTabControl>().ToArray())
                    for(var i=1;i<tabs.TabPages.Count;i++) { tabs.SelectedTabPageIndex=i; save(form,name+"-"+i); }
            }
        }
        Tabs(provider.GetRequiredService<EquipmentForm>(),"tab-equipment");
        Tabs(provider.GetRequiredService<AdminForm>(),"tab-admin");
        Tabs(provider.GetRequiredService<AnalysisForm>(),"tab-analysis");
        Tabs(provider.GetRequiredService<MaintainIQ.UI.WorkOrderForm>(),"tab-order");
        Tabs(provider.GetRequiredService<InventoryForm>(),"tab-inventory");
        using(var form=provider.GetRequiredService<ReportForm>())
        {
            form.Size=new Size(1300,850); form.Show(); Application.DoEvents();
            All(form).OfType<DevExpress.XtraEditors.SimpleButton>().Single(x=>x.Text=="Önizle").PerformClick(); save(form,"report-preview");
        }
        var reports=provider.GetRequiredService<ReportPresenter>();
        var today=DateOnly.FromDateTime(DateTime.Today);
        using var cost=reports.BuildAsync(new(ReportKind.MonthlyCost,today,today)).GetAwaiter().GetResult();
        cost.ExportToPdf(Path.Combine(directory,"ornek-aylik-maliyet.pdf"));
        using var order=reports.WorkOrderAsync(6).GetAwaiter().GetResult();
        order.ExportToPdf(Path.Combine(directory,"ornek-is-emri.pdf"));
    }

    // Etkileşimsiz görsel kontrol: örnek verili ekranları PNG olarak kaydeder.
    public static void Render(string path,string part)
    {
        var directory=Directory.CreateDirectory(path).FullName;
        static IEnumerable<Control> All(Control root)=>root.Controls.Cast<Control>().SelectMany(x=>All(x).Prepend(x));
        static void Pump(int milliseconds)
        {
            var until=Environment.TickCount64+milliseconds;
            while(Environment.TickCount64<until) { Application.DoEvents(); Thread.Sleep(10); }
        }
        void Save(Form form,string name)
        {
            Pump(900);
            using var bitmap=new Bitmap(form.Width,form.Height);
            form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));
            bitmap.Save(Path.Combine(directory,name+".png"),ImageFormat.Png);
            Console.WriteLine(name);
        }
        if(part=="roles")
        {
            foreach(var role in Enum.GetValues<UserRole>())
            {
                using var provider=Build(role);
                using(var main=provider.GetRequiredService<MainForm>())
                {
                    main.WindowState=FormWindowState.Normal; main.Size=new Size(1500,950); main.Show(); Save(main,"shell-"+role.ToString().ToLowerInvariant());
                    main.Hide();
                }
                using var home=provider.GetRequiredService<DashboardForm>();
                home.Size=new Size(1300,role==UserRole.Technician?1250:1900); home.Show(); Save(home,"home-"+role.ToString().ToLowerInvariant());
                var scroll=All(home).OfType<DevExpress.XtraEditors.XtraScrollableControl>().First();
                scroll.AutoScrollPosition=new Point(0,560); Save(home,"home2-"+role.ToString().ToLowerInvariant());
            }
            return;
        }
        using var admin=Build(UserRole.Admin);
        if(part=="dialogs") { RenderDialogs(admin,directory,Save); return; }
        foreach(var type in new[]{typeof(MaintainIQ.UI.WorkOrderForm),typeof(FailureForm),typeof(CalendarForm),typeof(MaintenancePlanForm),typeof(TechnicianForm),typeof(InventoryForm),typeof(AnalysisForm),typeof(ReportForm),typeof(AdvisorForm),typeof(AdminForm)})
        {
            using var form=(Form)admin.GetRequiredService(type);
            form.Size=new Size(1300,850); form.Show(); Save(form,type.Name);
            if(form is MaintainIQ.UI.WorkOrderForm) { All(form).OfType<DevExpress.XtraEditors.SimpleButton>().Single(x=>x.Text=="Liste / pano").PerformClick(); Save(form,"WorkOrderBoard"); }
        }
        using(var equipment=admin.GetRequiredService<EquipmentForm>())
        {
            equipment.Size=new Size(1300,820); equipment.Show(); Save(equipment,"EquipmentForm");
            All(equipment).OfType<DevExpress.XtraEditors.SimpleButton>().Single(x=>x.Text=="Kart / ağaç").PerformClick();
            Save(equipment,"EquipmentCards");
        }
        using var editor=new EquipmentEditor(null,[]);
        editor.Show(); editor.Validation.Validate(); Save(editor,"Validation");
        using var userEditor=new UserEditor(null,[]);
        userEditor.Show(); Save(userEditor,"UserEditor");
        using var planEditor=new PlanEditor(null,[]);
        planEditor.Show(); Save(planEditor,"PlanEditor");
    }
}
