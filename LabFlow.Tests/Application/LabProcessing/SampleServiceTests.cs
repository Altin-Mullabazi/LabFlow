using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Application.LabProcessing;

public class SampleServiceTests
{
    private const int PatientId = 42;
    private const int CallerEmployeeId = 7;
    private const int ExistingSampleId = 5;
    private const string ExistingBarcode = "S-2026-000077";

    private static readonly DateTime Now = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CollectedAt = Now.AddHours(-1);

    private readonly Journal _journal = new();
    private readonly FakePatientQuery _patients = new();
    private readonly FakeSampleRepository _samples;
    private readonly FakeBarcodeGenerator _barcodes;
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;
    private readonly FakeEventPublisher _events;

    public SampleServiceTests()
    {
        _patients.Existing.Add(PatientId);
        _samples = new FakeSampleRepository(_journal);
        _barcodes = new FakeBarcodeGenerator(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _samples);
        _audit = new FakeAuditLog(_journal);
        _events = new FakeEventPublisher(_journal);
    }

    private SampleService Service(ICurrentUser user) =>
        new(_samples, _barcodes, _patients, _events, _unitOfWork, new FixedClock(Now), user, _audit);

    private SampleService AsStaff(string role = Roles.LabEmployee) =>
        Service(FakeCurrentUser.Staff(CallerEmployeeId, role));

    private Sample SeedSample() =>
        _samples.Seed(Sample.Collect(PatientId, "Blood", CollectedAt, 3, ExistingBarcode, Now), ExistingSampleId);

    public static TheoryData<string> StaffRoles => new(Roles.LabEmployee, Roles.Technician);

    public static TheoryData<string> ReadRoles => new(Roles.LabEmployee, Roles.Technician, Roles.Administrator);

    public static TheoryData<string> NotAllowedToChange => new("Administrator", "Patient", "Anonymous", "UnknownRole");

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(PatientId),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        _ => FakeCurrentUser.Staff(CallerEmployeeId, who)
    };

    private void AssertNoSideEffects()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_events.Published);
    }

    // RegisterSample

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task RegisterSample_saves_the_sample_and_its_audit_row_in_one_transaction(string role)
    {
        var id = await AsStaff(role).RegisterSample(PatientId, " Blood ", CollectedAt);

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(sample.Id, id);
        Assert.True(id > 0);
        Assert.Equal(PatientId, sample.PatientId);
        Assert.Equal("Blood", sample.SampleType);
        Assert.Equal(CollectedAt, sample.CollectionDate);
        Assert.Equal(SampleStatus.Collected, sample.Status);
        Assert.Equal(
            ["Barcode S-2026-000001", "Begin", "Add", "SaveChanges", $"Audit SampleRegistered {id}", "SaveChanges", "Commit"],
            _journal.Entries);
        Assert.Equal(("SampleRegistered", nameof(Sample), (int?)id), (_audit.Entries[0].Action, _audit.Entries[0].EntityType, _audit.Entries[0].EntityId));
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task RegisterSample_uses_the_callers_employee_id_and_the_generated_barcode()
    {
        await Service(FakeCurrentUser.Staff(31, Roles.Technician)).RegisterSample(PatientId, "Urine", CollectedAt);

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(31, sample.CollectedByEmployeeId);
        Assert.Equal("S-2026-000001", sample.Barcode);
        Assert.Equal(1, _barcodes.Calls);
    }

    [Theory]
    [MemberData(nameof(NotAllowedToChange))]
    public async Task RegisterSample_is_forbidden_for_others_before_anything_else(string who)
    {
        // The patient does not exist either: the role is checked first.
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).RegisterSample(999, "Blood", CollectedAt));

        Assert.Empty(_journal.Entries);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task RegisterSample_for_a_missing_patient_is_NotFound_and_takes_no_barcode()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().RegisterSample(999, "Blood", CollectedAt));

        Assert.Equal(0, _barcodes.Calls);
        Assert.Empty(_samples.Saved);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task RegisterSample_lets_a_DomainException_through_and_saves_nothing()
    {
        await Assert.ThrowsAsync<DomainException>(() => AsStaff().RegisterSample(PatientId, "Blood", Now.AddMinutes(1)));
        await Assert.ThrowsAsync<DomainException>(() => AsStaff().RegisterSample(PatientId, "  ", CollectedAt));

        Assert.Empty(_samples.Saved);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task RegisterSample_takes_a_collection_date_without_time_zone_as_UTC()
    {
        var unspecified = DateTime.SpecifyKind(CollectedAt, DateTimeKind.Unspecified);

        await AsStaff().RegisterSample(PatientId, "Blood", unspecified);

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(DateTimeKind.Utc, sample.CollectionDate.Kind);
        Assert.Equal(CollectedAt, sample.CollectionDate);
    }

    [Fact]
    public async Task RegisterSample_converts_a_local_collection_date_to_UTC()
    {
        await AsStaff().RegisterSample(PatientId, "Blood", CollectedAt.ToLocalTime());

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(DateTimeKind.Utc, sample.CollectionDate.Kind);
        Assert.Equal(CollectedAt, sample.CollectionDate);
    }

    [Fact]
    public async Task RegisterSample_rolls_back_when_saving_fails()
    {
        _unitOfWork.FailWith = new ConflictException("duplicate barcode");

        await Assert.ThrowsAsync<ConflictException>(() => AsStaff().RegisterSample(PatientId, "Blood", CollectedAt));

        Assert.Equal("Rollback", _journal.Entries[^1]);
        Assert.Empty(_audit.Entries);
    }

    // ReceiveSample

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task ReceiveSample_saves_then_publishes_SampleReceived_and_clears_the_events(string role)
    {
        var sample = SeedSample();

        await AsStaff(role).ReceiveSample(ExistingSampleId);

        Assert.Equal(SampleStatus.Received, sample.Status);
        Assert.Equal(
            [$"Audit SampleReceived {ExistingSampleId}", "SaveChanges", "Publish SampleReceived"],
            _journal.Entries);
        var e = Assert.IsType<SampleReceived>(Assert.Single(_events.Published));
        Assert.Equal(new SampleReceived(ExistingSampleId, PatientId, "Blood", CollectedAt, Now), e);
        Assert.Empty(sample.DomainEvents);
    }

    [Theory]
    [MemberData(nameof(NotAllowedToChange))]
    public async Task ReceiveSample_is_forbidden_for_others(string who)
    {
        var sample = SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).ReceiveSample(ExistingSampleId));

        Assert.Equal(SampleStatus.Collected, sample.Status);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task ReceiveSample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().ReceiveSample(999));

        AssertNoSideEffects();
    }

    [Fact]
    public async Task ReceiveSample_lets_a_DomainException_through_and_publishes_nothing()
    {
        var sample = SeedSample();
        sample.Receive(Now);
        sample.ClearEvents();

        await Assert.ThrowsAsync<DomainException>(() => AsStaff().ReceiveSample(ExistingSampleId));

        AssertNoSideEffects();
    }

    [Fact]
    public async Task ReceiveSample_publishes_nothing_when_saving_fails()
    {
        SeedSample();
        _unitOfWork.FailWith = new ConcurrencyException("changed by someone else");

        await Assert.ThrowsAsync<ConcurrencyException>(() => AsStaff().ReceiveSample(ExistingSampleId));

        Assert.Equal("SaveChanges failed", _journal.Entries[^1]);
        Assert.Empty(_events.Published);
    }

    // GetSample

    [Theory]
    [MemberData(nameof(ReadRoles))]
    public async Task GetSample_returns_the_detail_without_side_effects(string role)
    {
        SeedSample();

        var detail = await AsStaff(role).GetSample(ExistingSampleId);

        Assert.Equal(("Blood", PatientId, ExistingSampleId, ExistingBarcode, "Collected", CollectedAt),
            (detail.SampleType, detail.PatientId, detail.SampleId, detail.Barcode, detail.Status, detail.CollectionDate));
        Assert.Empty(_journal.Entries);
        AssertNoSideEffects();
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task GetSample_is_forbidden_for_non_staff(string who)
    {
        SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).GetSample(ExistingSampleId));
    }

    [Fact]
    public async Task GetSample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff(Roles.Administrator).GetSample(999));
    }

    // FindByBarcode

    [Theory]
    [MemberData(nameof(ReadRoles))]
    public async Task FindByBarcode_returns_the_sample(string role)
    {
        SeedSample();

        var detail = await AsStaff(role).FindByBarcode(" " + ExistingBarcode + " ");

        Assert.Equal(ExistingSampleId, detail.SampleId);
        Assert.Equal(ExistingBarcode, detail.Barcode);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task FindByBarcode_of_an_unknown_barcode_is_NotFound()
    {
        SeedSample();

        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().FindByBarcode("S-2026-999999"));
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task FindByBarcode_is_forbidden_for_non_staff(string who)
    {
        SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).FindByBarcode(ExistingBarcode));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task FindByBarcode_without_a_barcode_is_a_ValidationException(string barcode)
    {
        await Assert.ThrowsAsync<ValidationException>(() => AsStaff().FindByBarcode(barcode));
    }
}
