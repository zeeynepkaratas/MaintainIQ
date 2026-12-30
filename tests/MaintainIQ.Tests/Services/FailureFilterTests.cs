using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Failures;

namespace MaintainIQ.Tests.Services;

public sealed class FailureFilterTests
{
    private static readonly EquipmentTreeItemDto[] Tree =
    [new() { Id=1 }, new() { Id=2, ParentId=1 }, new() { Id=3, ParentId=2 }, new() { Id=4 }];
    private static readonly FailureListItemDto[] Rows =
    [new() { Id=1, EquipmentId=1, Severity=FailureSeverity.High, Status=FailureStatus.Open, ReportedAt=new(2026,12,9,21,30,0,TimeSpan.Zero) },
     new() { Id=2, EquipmentId=3, Severity=FailureSeverity.Critical, Status=FailureStatus.InReview, ReportedAt=new(2026,12,10,12,0,0,TimeSpan.Zero) },
     new() { Id=3, EquipmentId=4, Severity=FailureSeverity.Low, Status=FailureStatus.Resolved, ReportedAt=new(2026,12,11,12,0,0,TimeSpan.Zero) }];

    [Fact] public void SubtreeIncludesGrandchildrenButNotOtherRoots() =>
        Assert.Equal(new[] { 1,2 }, FailureFiltering.Apply(Rows, Tree, new(EquipmentId:1)).Select(x=>x.Id));
    [Fact] public void SingleEquipmentExcludesDescendants() =>
        Assert.Equal(1, Assert.Single(FailureFiltering.Apply(Rows, Tree, new(EquipmentId:1, IncludeDescendants:false))).Id);
    [Fact] public void DateRangeUsesDisplayTimeZoneAndIncludesWholeFinalDay()
    {
        var zone=TimeZoneInfo.CreateCustomTimeZone("Test+3",TimeSpan.FromHours(3),"Test+3","Test+3");
        Assert.Equal(new[] {1,2}, FailureFiltering.Apply(Rows,Tree,new(new(2026,12,10),new(2026,12,10)),zone).Select(x=>x.Id));
    }
    [Fact] public void SeverityAndStatusCombine() =>
        Assert.Equal(2, Assert.Single(FailureFiltering.Apply(Rows,Tree,new(Severity:FailureSeverity.Critical,Status:FailureStatus.InReview))).Id);
    [Fact] public void InvalidDatesAreRejected() =>
        Assert.Throws<DomainValidationException>(()=>FailureFiltering.Apply(Rows,Tree,new(new(2026,12,11),new(2026,12,9))));
    [Fact] public void EmptyFilterRetainsAllRows() => Assert.Equal(3,FailureFiltering.Apply(Rows,Tree,new()).Count);
}
