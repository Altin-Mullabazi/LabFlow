using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.Events;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.PatientPortal;

public class ReportTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void CreateDraft_creates_a_draft_with_the_result_ids_in_ascending_order()
    {
        var report = Report.CreateDraft("RPT-2026-00001", 7, [30, 10, 20]);

        Assert.Equal("RPT-2026-00001", report.ReportNumber);
        Assert.Equal(7, report.RequestId);
        Assert.Equal(ReportStatus.Draft, report.Status);
        Assert.Null(report.IssuedAt);
        Assert.Null(report.DocumentLocation);
        Assert.Equal([10, 20, 30], report.ResultIds);
        Assert.Empty(report.DomainEvents);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void CreateDraft_requires_a_report_number(string? reportNumber)
    {
        Assert.Throws<DomainException>(() => Report.CreateDraft(reportNumber!, 7, [1]));
    }

    [Fact]
    public void CreateDraft_requires_at_least_one_result()
    {
        Assert.Throws<DomainException>(() => Report.CreateDraft("RPT-1", 7, []));
    }

    [Fact]
    public void CreateDraft_rejects_duplicate_results()
    {
        Assert.Throws<DomainException>(() => Report.CreateDraft("RPT-1", 7, [1, 2, 1]));
    }

    [Fact]
    public void Issue_moves_a_draft_to_issued_and_raises_ReportIssued()
    {
        var report = Report.CreateDraft("RPT-1", 7, [1, 2]);

        report.Issue(Now, "reports/RPT-1");

        Assert.Equal(ReportStatus.Issued, report.Status);
        Assert.Equal(Now, report.IssuedAt);
        Assert.Equal("reports/RPT-1", report.DocumentLocation);
        var e = Assert.IsType<ReportIssued>(Assert.Single(report.DomainEvents));
        Assert.Equal(new ReportIssued("RPT-1", 7, Now), e);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void Issue_requires_a_document_location(string? location)
    {
        var report = Report.CreateDraft("RPT-1", 7, [1]);

        Assert.Throws<DomainException>(() => report.Issue(Now, location!));
        Assert.Equal(ReportStatus.Draft, report.Status);
        Assert.Empty(report.DomainEvents);
    }

    [Fact]
    public void Issue_is_allowed_only_once()
    {
        var report = Report.CreateDraft("RPT-1", 7, [1]);
        report.Issue(Now, "reports/RPT-1");

        Assert.Throws<DomainException>(() => report.Issue(Now.AddHours(1), "reports/other"));
        Assert.Equal(Now, report.IssuedAt);
        Assert.Single(report.DomainEvents);
    }

    [Fact]
    public void A_revoked_report_cannot_be_issued_again()
    {
        var report = Report.CreateDraft("RPT-1", 7, [1]);
        report.Issue(Now, "reports/RPT-1");
        report.Revoke();

        Assert.Throws<DomainException>(() => report.Issue(Now, "reports/RPT-1"));
    }

    [Fact]
    public void Revoke_moves_an_issued_report_to_revoked_and_keeps_the_other_fields()
    {
        var report = Report.CreateDraft("RPT-1", 7, [2, 1]);
        report.Issue(Now, "reports/RPT-1");

        report.Revoke();

        Assert.Equal(ReportStatus.Revoked, report.Status);
        Assert.Equal(Now, report.IssuedAt);
        Assert.Equal("reports/RPT-1", report.DocumentLocation);
        Assert.Equal([1, 2], report.ResultIds);
        Assert.Equal("RPT-1", report.ReportNumber);
        Assert.Equal(7, report.RequestId);
    }

    [Fact]
    public void A_draft_cannot_be_revoked()
    {
        var report = Report.CreateDraft("RPT-1", 7, [1]);

        Assert.Throws<DomainException>(report.Revoke);
        Assert.Equal(ReportStatus.Draft, report.Status);
    }

    [Fact]
    public void A_revoked_report_cannot_be_revoked_again()
    {
        var report = Report.CreateDraft("RPT-1", 7, [1]);
        report.Issue(Now, "reports/RPT-1");
        report.Revoke();

        Assert.Throws<DomainException>(report.Revoke);
    }
}
