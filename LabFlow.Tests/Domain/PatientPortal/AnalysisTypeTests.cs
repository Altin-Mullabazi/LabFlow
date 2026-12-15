using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.PatientPortal;

public class AnalysisTypeTests
{
    private static AnalysisType NewType() =>
        AnalysisType.Create("CBC", "Complete blood count", "Full blood count with differential", "Blood", 30);

    [Fact]
    public void Create_sets_trimmed_fields_and_starts_at_version_zero()
    {
        var t = AnalysisType.Create(" cbc ", " Complete blood count ", " Differential ", " Blood ", 45);

        Assert.Equal("cbc", t.Code);
        Assert.Equal("Complete blood count", t.Name);
        Assert.Equal("Differential", t.Description);
        Assert.Equal("Blood", t.RequiredSampleType);
        Assert.Equal(45, t.PlannedDuration);
        Assert.Equal(0, t.Version);
    }

    [Theory]
    [InlineData("", "Name", "Description", "Blood")]
    [InlineData("CBC", " ", "Description", "Blood")]
    [InlineData("CBC", "Name", "", "Blood")]
    [InlineData("CBC", "Name", "Description", "  ")]
    [InlineData(null, "Name", "Description", "Blood")]
    [InlineData("CBC", null, "Description", "Blood")]
    [InlineData("CBC", "Name", null, "Blood")]
    [InlineData("CBC", "Name", "Description", null)]
    public void Create_requires_every_field(string? code, string? name, string? description, string? sampleType)
    {
        Assert.Throws<DomainException>(() => AnalysisType.Create(code!, name!, description!, sampleType!, 30));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_requires_a_positive_planned_duration(int minutes)
    {
        Assert.Throws<DomainException>(() => AnalysisType.Create("CBC", "Name", "Description", "Blood", minutes));
    }

    [Fact]
    public void Create_rejects_values_longer_than_the_maximum()
    {
        var code = new string('C', AnalysisType.CodeMaxLength + 1);
        var name = new string('n', AnalysisType.NameMaxLength + 1);
        var sample = new string('s', AnalysisType.RequiredSampleTypeMaxLength + 1);

        Assert.Throws<DomainException>(() => AnalysisType.Create(code, "Name", "Description", "Blood", 30));
        Assert.Throws<DomainException>(() => AnalysisType.Create("CBC", name, "Description", "Blood", 30));
        Assert.Throws<DomainException>(() => AnalysisType.Create("CBC", "Name", "Description", sample, 30));
    }

    [Fact]
    public void Update_changes_every_field_except_the_code()
    {
        var t = NewType();

        t.Update(" Blood count ", " Short ", " Serum ", 60);

        Assert.Equal("CBC", t.Code);
        Assert.Equal("Blood count", t.Name);
        Assert.Equal("Short", t.Description);
        Assert.Equal("Serum", t.RequiredSampleType);
        Assert.Equal(60, t.PlannedDuration);
    }

    [Theory]
    [InlineData("", "Description", "Blood", 30)]
    [InlineData("Name", " ", "Blood", 30)]
    [InlineData("Name", "Description", "", 30)]
    [InlineData("Name", "Description", "Blood", 0)]
    [InlineData("Name", "Description", "Blood", -5)]
    public void An_invalid_Update_throws_and_changes_nothing(string name, string description, string sampleType, int minutes)
    {
        var t = NewType();

        Assert.Throws<DomainException>(() => t.Update(name, description, sampleType, minutes));

        Assert.Equal("Complete blood count", t.Name);
        Assert.Equal("Full blood count with differential", t.Description);
        Assert.Equal("Blood", t.RequiredSampleType);
        Assert.Equal(30, t.PlannedDuration);
    }
}
