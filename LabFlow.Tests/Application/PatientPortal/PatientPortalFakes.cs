using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Tests.Application.LabProcessing;

namespace LabFlow.Tests.Application.PatientPortal;

// Hand-written fakes for Patient Portal service tests. The shared ones (Journal, FakeUnitOfWork, FakeAuditLog,
// FakeCurrentUser, FixedClock, Ids, IFakeStore) come from LabProcessingFakes.cs; only the M1 ports are faked here.

/// <summary>A staff member with permissions, which <see cref="FakeCurrentUser"/> does not model.</summary>
internal sealed class FakePermittedStaff(int employeeId, string role, params string[] permissions) : ICurrentUser
{
    public UserKind Kind => UserKind.Staff;

    public int? PatientId => null;

    public int? EmployeeId { get; } = employeeId;

    public string? Role { get; } = role;

    public bool HasPermission(string name) => permissions.Contains(name, StringComparer.Ordinal);
}

internal sealed class FakePatientRepository : IPatientRepository
{
    public List<Patient> Saved { get; } = [];

    public Patient Seed(int id)
    {
        var patient = Patient.Register($"{id:D10}", "Test", "Patient", new DateOnly(1990, 1, 1), Gender.Female,
            PhoneNumber.Parse("044 123 456", "+383"), "", new DateOnly(2026, 12, 19));
        Saved.Add(Ids.Set(patient, id));
        return patient;
    }

    public Task<Patient?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(p => p.Id == id));

    public Task<Patient?> FindByPersonalNumber(string personalNumber) =>
        Task.FromResult(Saved.SingleOrDefault(p => p.PersonalNumber == personalNumber.Trim()));

    public Task Add(Patient patient)
    {
        Saved.Add(patient);
        return Task.CompletedTask;
    }
}

internal sealed class FakeAnalysisTypeRepository : IAnalysisTypeRepository
{
    public List<AnalysisType> Saved { get; } = [];

    /// <summary>The id lists passed to <see cref="GetByIds"/>, one per call.</summary>
    public List<IReadOnlyCollection<int>> GetByIdsCalls { get; } = [];

    public AnalysisType Seed(int id, string code, string sampleType = "Blood")
    {
        var type = AnalysisType.Create(code, "Analysis " + code, "Description", sampleType, 30);
        Saved.Add(Ids.Set(type, id));
        return type;
    }

    public Task<AnalysisType?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(t => t.Id == id));

    public Task<IReadOnlyList<AnalysisType>> GetByIds(IEnumerable<int> ids)
    {
        var wanted = ids.ToList();
        GetByIdsCalls.Add(wanted);
        return Task.FromResult<IReadOnlyList<AnalysisType>>(
            Saved.Where(t => wanted.Contains(t.Id)).OrderBy(t => t.Id).ToList());
    }

    public Task<AnalysisType?> GetByCode(string code) => Task.FromResult(Saved.SingleOrDefault(t => t.Code == code.Trim()));

    public Task<IReadOnlyList<AnalysisType>> List() =>
        Task.FromResult<IReadOnlyList<AnalysisType>>(Saved.OrderBy(t => t.Name).ToList());

    public Task Add(AnalysisType analysisType)
    {
        Saved.Add(analysisType);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Analysis requests in memory. Like EF, a request added gets its id (and its analyses theirs) only when the unit of
/// work saves.
/// </summary>
internal sealed class FakeAnalysisRequestRepository(Journal journal) : IAnalysisRequestRepository, IFakeStore
{
    private readonly List<AnalysisRequest> _pending = [];
    private int _nextId = 300;
    private int _nextItemId = 3000;

    public List<AnalysisRequest> Saved { get; } = [];

    /// <summary>A request that already exists, with the given id; its analyses get the given ids in order.</summary>
    public AnalysisRequest Seed(AnalysisRequest request, int id, params int[] itemIds)
    {
        Ids.Set(request, id);
        for (var i = 0; i < request.Items.Count; i++)
        {
            Ids.Set(request.Items[i], itemIds[i]);
        }

        Saved.Add(request);
        return request;
    }

    public Task<AnalysisRequest?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(r => r.Id == id));

    public Task<AnalysisRequest?> GetByRequestedAnalysisId(int requestedAnalysisId) =>
        Task.FromResult(Saved.SingleOrDefault(r => r.Items.Any(i => i.Id == requestedAnalysisId)));

    public Task<IReadOnlyList<AnalysisRequest>> GetByRequestedAnalysisIds(IReadOnlyCollection<int> requestedAnalysisIds) =>
        Task.FromResult<IReadOnlyList<AnalysisRequest>>(Saved
            .Where(r => r.Items.Any(i => requestedAnalysisIds.Contains(i.Id)))
            .OrderBy(r => r.Id)
            .ToList());

    public Task<IReadOnlyList<AnalysisRequest>> FindOpenForPatient(int patientId, DateTime requestedSince) =>
        Task.FromResult<IReadOnlyList<AnalysisRequest>>(Saved
            .Where(r => r.PatientId == patientId && r.RequestDate >= requestedSince && IsOpen(r))
            .OrderByDescending(r => r.RequestDate).ThenBy(r => r.Id)
            .ToList());

    /// <summary>The arguments of every <see cref="ListByPatient"/> call.</summary>
    public List<(int PatientId, bool OnlyOpen, int Page, int PageSize)> ListByPatientCalls { get; } = [];

    public Task<IReadOnlyList<AnalysisRequest>> ListByPatient(int patientId, bool onlyOpen, int page, int pageSize)
    {
        ListByPatientCalls.Add((patientId, onlyOpen, page, pageSize));
        return Task.FromResult<IReadOnlyList<AnalysisRequest>>(Saved
            .Where(r => r.PatientId == patientId && (!onlyOpen || IsOpen(r)))
            .OrderByDescending(r => r.RequestDate).ThenBy(r => r.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList());
    }

    public Task<bool> ExistsForAnalysisType(int analysisTypeId) =>
        Task.FromResult(Saved.Any(r => r.Items.Any(i => i.AnalysisTypeId == analysisTypeId)));

    public Task Add(AnalysisRequest request)
    {
        journal.Write("Add");
        _pending.Add(request);
        return Task.CompletedTask;
    }

    public void AssignIds()
    {
        foreach (var request in _pending)
        {
            Ids.Set(request, _nextId++);
            foreach (var item in request.Items)
            {
                Ids.Set(item, _nextItemId++);
            }

            Saved.Add(request);
        }

        _pending.Clear();
    }

    private static bool IsOpen(AnalysisRequest r) => r.Status is not (RequestStatus.Completed or RequestStatus.Cancelled);
}

/// <summary>Reports in memory. Like EF, a report added gets its id only when the unit of work saves.</summary>
internal sealed class FakeReportRepository(Journal? journal = null) : IReportRepository, IFakeStore
{
    private readonly List<Report> _pending = [];
    private int _nextId = 800;

    public List<Report> Saved { get; } = [];

    /// <summary>Requests that have an Issued report, in addition to the issued reports in <see cref="Saved"/>.</summary>
    public HashSet<int> IssuedForRequests { get; } = [];

    /// <summary>A report that already exists, with the given id.</summary>
    public Report Seed(Report report, int id)
    {
        Saved.Add(Ids.Set(report, id));
        return report;
    }

    public Task<Report?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(r => r.Id == id));

    public Task<bool> HasIssuedForRequest(int requestId) =>
        Task.FromResult(IssuedForRequests.Contains(requestId)
                        || Saved.Any(r => r.RequestId == requestId && r.Status == ReportStatus.Issued));

    public Task<IReadOnlyList<Report>> ListByRequest(int requestId) =>
        Task.FromResult<IReadOnlyList<Report>>(Saved.Where(r => r.RequestId == requestId).OrderByDescending(r => r.Id).ToList());

    public Task<IReadOnlyList<Report>> ListIssuedByPatient(int patientId) => Task.FromResult<IReadOnlyList<Report>>([]);

    public Task Add(Report report)
    {
        journal?.Write("Add report");
        _pending.Add(report);
        return Task.CompletedTask;
    }

    public void AssignIds()
    {
        foreach (var report in _pending)
        {
            Saved.Add(Ids.Set(report, _nextId++));
        }

        _pending.Clear();
    }
}

/// <summary>The Lab Processing result query: validated results set by the test, keyed by requested analysis id.</summary>
internal sealed class FakeResultQuery : IResultQuery
{
    public Dictionary<int, ResultInfo> Validated { get; } = [];

    /// <summary>The id lists passed to <see cref="GetValidatedResults"/>, one per call.</summary>
    public List<IReadOnlyCollection<int>> Calls { get; } = [];

    public void Set(int requestedAnalysisId, int resultId, DateTime validatedAt) =>
        Validated[requestedAnalysisId] = new ResultInfo(resultId, requestedAnalysisId, 500, "5.4", "mmol/L", "3.9-5.6", "Normal", validatedAt);

    public Task<IReadOnlyDictionary<int, ResultInfo>> GetValidatedResults(IReadOnlyCollection<int> requestedAnalysisIds)
    {
        Calls.Add(requestedAnalysisIds.ToList());
        return Task.FromResult<IReadOnlyDictionary<int, ResultInfo>>(
            Validated.Where(kv => requestedAnalysisIds.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
    }

    public Task<IReadOnlyList<ResultInfo>> GetResults(IReadOnlyCollection<int> resultIds) =>
        Task.FromResult<IReadOnlyList<ResultInfo>>(
            Validated.Values.Where(r => resultIds.Contains(r.ResultId)).OrderBy(r => r.ResultId).ToList());
}

/// <summary>Report numbers RPT-{year}-{n:D5}, counting from 1.</summary>
internal sealed class FakeReportNumberGenerator(Journal journal) : IReportNumberGenerator
{
    public int Calls { get; private set; }

    public Task<string> Next(int year)
    {
        Calls++;
        var number = $"RPT-{year}-{Calls:D5}";
        journal.Write("Number " + number);
        return Task.FromResult(number);
    }
}

/// <summary>The Lab Processing progress query: ids without an entry are <see cref="ProcessingProgress.NoProcess"/>.</summary>
internal sealed class FakeAnalysisProgressQuery : IAnalysisProgressQuery
{
    public Dictionary<int, ProgressItem> Items { get; } = [];

    /// <summary>The id lists passed to <see cref="GetProgress"/>, one per call.</summary>
    public List<IReadOnlyCollection<int>> Calls { get; } = [];

    public void Set(int requestedAnalysisId, ProcessingProgress progress, DateTime? changedAt = null) =>
        Items[requestedAnalysisId] = new ProgressItem(requestedAnalysisId, progress, changedAt);

    public Task<IReadOnlyList<ProgressItem>> GetProgress(IReadOnlyCollection<int> requestedAnalysisIds)
    {
        Calls.Add(requestedAnalysisIds.ToList());
        return Task.FromResult<IReadOnlyList<ProgressItem>>(requestedAnalysisIds
            .Distinct()
            .Order()
            .Select(id => Items.GetValueOrDefault(id) ?? new ProgressItem(id, ProcessingProgress.NoProcess, null))
            .ToList());
    }
}

/// <summary>Builds analysis requests in a given state through the domain only.</summary>
internal static class TestRequests
{
    public static readonly DateTime ValidatedAt = new(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc);

    public static Dictionary<int, ProgressInfo> Validated(params int[] requestedAnalysisIds) =>
        requestedAnalysisIds.ToDictionary(id => id, _ => new ProgressInfo(AnalysisProgress.ResultValidated, ValidatedAt));
}

/// <summary>Records every SMS. <see cref="OnSend"/> can make a send block or fail.</summary>
internal sealed class FakeSmsSender : ISmsSender
{
    private readonly List<(PhoneNumber To, string Message)> _sent = [];

    public Func<PhoneNumber, string, Task>? OnSend { get; set; }

    public IReadOnlyList<(PhoneNumber To, string Message)> Sent
    {
        get { lock (_sent) return _sent.ToList(); }
    }

    public async Task Send(PhoneNumber to, string message)
    {
        if (OnSend is not null)
        {
            await OnSend(to, message);
        }

        lock (_sent) _sent.Add((to, message));
    }
}
