using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LabFlow.Tests.Infrastructure.Shared;

/// <summary>Without a database: <see cref="AuditLog"/> only adds the row to the context; it never saves.</summary>
public class AuditLogTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Record_adds_an_unsaved_row_with_time_caller_and_entity()
    {
        using var db = NewContext();
        var log = new AuditLog(db, new FixedClock(Now), new FakeUser(employeeId: 7, patientId: null));

        log.Record("Result.Validate", "Result", 42, "processId=3");

        var entry = Assert.Single(db.ChangeTracker.Entries<AuditEntry>());
        Assert.Equal(EntityState.Added, entry.State);
        Assert.Equal(Now, entry.Entity.OccurredAt);
        Assert.Equal(7, entry.Entity.EmployeeId);
        Assert.Null(entry.Entity.PatientId);
        Assert.Equal("Result.Validate", entry.Entity.Action);
        Assert.Equal("Result", entry.Entity.EntityType);
        Assert.Equal(42, entry.Entity.EntityId);
        Assert.Equal("processId=3", entry.Entity.Details);
    }

    [Fact]
    public void Record_takes_the_patient_from_the_current_user()
    {
        using var db = NewContext();
        var log = new AuditLog(db, new FixedClock(Now), new FakeUser(employeeId: null, patientId: 5));

        log.Record("Report.Viewed", "Report", 9);

        var entry = Assert.Single(db.ChangeTracker.Entries<AuditEntry>()).Entity;
        Assert.Equal(5, entry.PatientId);
        Assert.Null(entry.EmployeeId);
    }

    [Fact]
    public void Record_without_current_user_stores_no_caller()
    {
        using var db = NewContext();
        var log = new AuditLog(db, new FixedClock(Now));

        log.Record("Portal.OtpRequested", "Patient", null);

        var entry = Assert.Single(db.ChangeTracker.Entries<AuditEntry>()).Entity;
        Assert.Null(entry.EmployeeId);
        Assert.Null(entry.PatientId);
        Assert.Null(entry.EntityId);
    }

    [Theory]
    [InlineData("", "Report")]
    [InlineData(" ", "Report")]
    [InlineData("Report.Issue", "")]
    public void Record_rejects_an_empty_action_or_entity_type(string action, string entityType)
    {
        using var db = NewContext();
        var log = new AuditLog(db, new FixedClock(Now));

        Assert.ThrowsAny<ArgumentException>(() => log.Record(action, entityType, 1));
        Assert.Empty(db.ChangeTracker.Entries<AuditEntry>());
    }

    [Fact]
    public void Record_rejects_details_longer_than_the_column()
    {
        using var db = NewContext();
        var log = new AuditLog(db, new FixedClock(Now));

        Assert.Throws<ArgumentOutOfRangeException>(() => log.Record("Report.Issue", "Report", 1, new string('x', 2001)));
    }

    // The connection is never opened: nothing here saves.
    private static TestDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql("Host=localhost;Database=unused")
            .Options);

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now;
    }

    private sealed class FakeUser(int? employeeId, int? patientId) : ICurrentUser
    {
        public UserKind Kind => employeeId is null ? UserKind.Patient : UserKind.Staff;

        public int? PatientId => patientId;

        public int? EmployeeId => employeeId;

        public string? Role => null;

        public bool HasPermission(string name) => false;
    }
}
