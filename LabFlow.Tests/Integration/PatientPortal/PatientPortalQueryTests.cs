using LabFlow.Application.PatientPortal;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>
/// The read-only queries that the Patient Portal offers to Lab Processing, on a real PostgreSQL,
/// resolved through dependency injection as the composition root wires them.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class PatientPortalQueryTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public PatientPortalQueryTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task GetPatient_returns_the_patient_without_phone_or_address()
    {
        var personalNumber = TestPatientPortal.NewPersonalNumber();
        var patient = Patient.Register(personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female,
            PhoneNumber.Parse("044 123 456", "+383"), "Prishtinë", new DateOnly(2026, 12, 17));
        await Save(patient);

        using var scope = Scope();
        var info = await PatientQuery(scope).GetPatient(patient.Id);

        Assert.Equal(
            new PatientInfo(patient.Id, personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), "Female"),
            info);
        Assert.DoesNotContain(typeof(PatientInfo).GetProperties(), p => p.Name is "Phone" or "Address");
    }

    [Fact]
    public async Task GetPatient_returns_null_for_an_unknown_patient()
    {
        using var scope = Scope();

        Assert.Null(await PatientQuery(scope).GetPatient(int.MaxValue));
    }

    [Fact]
    public async Task GetRequestedAnalysis_returns_one_analysis_with_its_request_patient_and_sample_type()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var cbc = (await CreateType("Blood")).Id;
        var urineType = await CreateType("Urine", "Urinaliza");
        var urine = urineType.Id;
        var request = AnalysisRequest.Create(patientId, Now, "", [(cbc, Priority.Routine), (urine, Priority.Urgent)]);
        request.MarkSampleReceived([urine]);
        await Save(request);
        var urineItem = request.Items[1];

        using var scope = Scope();
        var info = await AnalysisQuery(scope).GetRequestedAnalysis(urineItem.Id);

        Assert.Equal(
            new RequestedAnalysisInfo(urineItem.Id, request.Id, patientId, urine, "Urine",
                AnalysisPriorityInfo.Urgent, RequestedAnalysisStatusInfo.SampleReceived, urineType.Code, "Urinaliza"),
            info);
        Assert.Null(await AnalysisQuery(scope).GetRequestedAnalysis(int.MaxValue));
    }

    [Fact]
    public async Task GetRequestedAnalyses_returns_analyses_of_two_requests_ordered_by_id_and_skips_unknown_ids()
    {
        var firstPatient = await TestPatientPortal.CreatePatient(_db);
        var secondPatient = await TestPatientPortal.CreatePatient(_db);
        var bloodType = await CreateType("Blood", "Hemogrami");
        var serumType = await CreateType("Serum", "Glukoza");
        var blood = bloodType.Id;
        var serum = serumType.Id;
        var first = AnalysisRequest.Create(firstPatient, Now, "", [(blood, Priority.Routine), (serum, Priority.Urgent)]);
        await Save(first);
        var second = AnalysisRequest.Create(secondPatient, Now, "", [(serum, Priority.Routine), (blood, Priority.Routine)]);
        await Save(second);

        var firstBlood = first.Items[0];
        var firstSerum = first.Items[1];
        var secondSerum = second.Items[0]; // second.Items[1] is not asked for and must not be returned

        using var scope = Scope();
        var infos = await AnalysisQuery(scope).GetRequestedAnalyses(
            [secondSerum.Id, int.MaxValue, firstBlood.Id, firstSerum.Id, firstBlood.Id]);

        Assert.Equal(
        [
            new RequestedAnalysisInfo(firstBlood.Id, first.Id, firstPatient, blood, "Blood",
                AnalysisPriorityInfo.Routine, RequestedAnalysisStatusInfo.Requested, bloodType.Code, "Hemogrami"),
            new RequestedAnalysisInfo(firstSerum.Id, first.Id, firstPatient, serum, "Serum",
                AnalysisPriorityInfo.Urgent, RequestedAnalysisStatusInfo.Requested, serumType.Code, "Glukoza"),
            new RequestedAnalysisInfo(secondSerum.Id, second.Id, secondPatient, serum, "Serum",
                AnalysisPriorityInfo.Routine, RequestedAnalysisStatusInfo.Requested, serumType.Code, "Glukoza"),
        ], infos);
        Assert.Empty(await AnalysisQuery(scope).GetRequestedAnalyses([]));
        Assert.Empty(await AnalysisQuery(scope).GetRequestedAnalyses([int.MaxValue]));
    }

    [Fact]
    public void The_query_enums_have_the_same_values_as_the_domain_enums()
    {
        Assert.Equal(Enum.GetNames<Priority>(), Enum.GetNames<AnalysisPriorityInfo>());
        Assert.Equal(Enum.GetNames<RequestedAnalysisStatus>(), Enum.GetNames<RequestedAnalysisStatusInfo>());
    }

    private async Task<AnalysisType> CreateType(string sampleType, string name = "Analysis")
    {
        var type = AnalysisType.Create(TestPatientPortal.NewCode(), name, "Description", sampleType, 30);
        await Save(type);
        return type;
    }

    private async Task Save(object aggregate)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(aggregate);
        await UnitOfWork(ctx).SaveChanges();
    }

    private IServiceScope Scope()
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        // Only the queries are resolved here; the services need ports this scope does not register (unit of work,
        // clock, current user, ...), so the whole graph is validated by CompositionRootTests instead.
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }).CreateScope();
    }

    private static IPatientQuery PatientQuery(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IPatientQuery>();

    private static IRequestedAnalysisQuery AnalysisQuery(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IRequestedAnalysisQuery>();
}
