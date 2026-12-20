using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.Shared;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;

namespace LabFlow.Tests.Application.PatientPortal;

public class AnalysisTypeServiceTests
{
    private const int EmployeeId = 30;

    private readonly Journal _journal = new();
    private readonly FakeAnalysisTypeRepository _types = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;

    public AnalysisTypeServiceTests()
    {
        _unitOfWork = new FakeUnitOfWork(_journal, _types);
        _audit = new FakeAuditLog(_journal);
    }

    private AnalysisTypeService Service(ICurrentUser user) => new(_types, _unitOfWork, user, _audit);

    private AnalysisTypeService As(string role) => Service(FakeCurrentUser.Staff(EmployeeId, role));

    private AnalysisTypeService AsAdmin() => As(Roles.Administrator);

    private Task<int> Create(string code = "CBC", string name = "Complete blood count", int duration = 30) =>
        AsAdmin().CreateType(code, name, "Blood cells", "Blood", duration);

    private void AssertNothingSaved()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
    }

    // ListTypes

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Technician)]
    [InlineData(Roles.Administrator)]
    public async Task ListTypes_returns_every_type_ordered_by_name_for_every_staff_role(string role)
    {
        _types.Seed(1, "URI", "Urine");
        _types.Seed(2, "CBC");
        _types.Seed(3, "GLU");

        var types = await As(role).ListTypes();

        Assert.Equal(["Analysis CBC", "Analysis GLU", "Analysis URI"], types.Select(t => t.Name));
        Assert.Equal(new AnalysisTypeDetail(1, "URI", "Analysis URI", "Description", "Urine", 30), types[^1]);
        AssertNothingSaved();
    }

    [Fact]
    public async Task ListTypes_is_forbidden_for_a_patient_and_an_anonymous_caller()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(FakeCurrentUser.Patient(42)).ListTypes());
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(FakeCurrentUser.Anonymous()).ListTypes());
    }

    // CreateType

    [Fact]
    public async Task CreateType_by_an_Administrator_saves_the_type_and_audits_only_the_code()
    {
        var id = await AsAdmin().CreateType(" CBC ", " Complete blood count ", "Blood cells", "Blood", 30);

        var type = Assert.Single(_types.Saved);
        Assert.Equal((id, "CBC", "Complete blood count", 30), (type.Id, type.Code, type.Name, type.PlannedDuration));
        Assert.Equal(["Begin", "SaveChanges", $"Audit AnalysisType.Create {id}", "SaveChanges", "Commit"], _journal.Entries);
        Assert.Equal(("AnalysisType.Create", nameof(AnalysisType), (int?)id, (string?)"CBC"), Assert.Single(_audit.Entries));
    }

    [Theory]
    [InlineData("CBC")]
    [InlineData("  CBC  ")] // the repository compares trimmed codes; the comparison is case-sensitive, like the unique index
    public async Task CreateType_with_an_existing_code_is_a_Conflict(string code)
    {
        _types.Seed(1, "CBC");

        var e = await Assert.ThrowsAsync<ConflictException>(() => Create(code));

        Assert.Contains("'CBC'", e.Message);
        Assert.Single(_types.Saved);
        AssertNothingSaved();
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Technician)]
    public async Task CreateType_by_a_non_administrator_is_forbidden_and_saves_nothing(string role)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => As(role).CreateType("CBC", "Count", "D", "Blood", 30));

        Assert.Empty(_types.Saved);
        AssertNothingSaved();
    }

    [Theory]
    [InlineData("CBC", "", 30)]
    [InlineData("CBC", "Count", 0)]
    [InlineData("", "Count", 30)]
    public async Task CreateType_with_invalid_input_is_a_DomainException_and_saves_nothing(string code, string name, int duration)
    {
        await Assert.ThrowsAsync<DomainException>(() => Create(code, name, duration));

        Assert.Empty(_types.Saved);
        AssertNothingSaved();
    }

    // UpdateType

    [Fact]
    public async Task UpdateType_changes_everything_but_the_code_and_audits_it_with_one_save()
    {
        var type = _types.Seed(1, "CBC");

        await AsAdmin().UpdateType(1, "Full blood count", "New description", "Serum", 45);

        Assert.Equal(("CBC", "Full blood count", "New description", "Serum", 45),
            (type.Code, type.Name, type.Description, type.RequiredSampleType, type.PlannedDuration));
        Assert.Equal(("AnalysisType.Update", nameof(AnalysisType), (int?)1, (string?)null), Assert.Single(_audit.Entries));
        Assert.Equal(["Audit AnalysisType.Update 1", "SaveChanges"], _journal.Entries);
    }

    [Fact]
    public async Task UpdateType_of_an_unknown_type_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdmin().UpdateType(999, "N", "D", "Blood", 30));

        AssertNothingSaved();
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Technician)]
    public async Task UpdateType_by_a_non_administrator_is_forbidden_and_changes_nothing(string role)
    {
        var type = _types.Seed(1, "CBC");

        await Assert.ThrowsAsync<ForbiddenException>(() => As(role).UpdateType(1, "Changed", "D", "Serum", 45));

        Assert.Equal(("Analysis CBC", "Blood"), (type.Name, type.RequiredSampleType));
        AssertNothingSaved();
    }

    [Fact]
    public async Task UpdateType_with_invalid_input_is_a_DomainException_and_saves_nothing()
    {
        _types.Seed(1, "CBC");

        await Assert.ThrowsAsync<DomainException>(() => AsAdmin().UpdateType(1, "Name", "D", "Blood", 0));

        AssertNothingSaved();
    }
}
