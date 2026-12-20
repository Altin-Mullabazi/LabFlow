using System.Reflection;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;

namespace LabFlow.Tests.Application.LabProcessing;

/// <summary>
/// Hand-written fakes for Lab Processing service tests (the project has no mocking library).
/// They all write to one <see cref="Journal"/>, so tests can check the order of the calls.
/// </summary>
internal sealed class Journal
{
    public List<string> Entries { get; } = [];

    public void Write(string entry) => Entries.Add(entry);
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    private readonly UserKind? _kind;
    private readonly HashSet<string> _permissions;

    private FakeCurrentUser(UserKind? kind, int? employeeId, int? patientId, string? role, params string[] permissions)
    {
        _kind = kind;
        EmployeeId = employeeId;
        PatientId = patientId;
        Role = role;
        _permissions = permissions.ToHashSet(StringComparer.Ordinal);
    }

    public static FakeCurrentUser Staff(int employeeId, string role, params string[] permissions) =>
        new(UserKind.Staff, employeeId, null, role, permissions);

    public static FakeCurrentUser Patient(int patientId) => new(UserKind.Patient, null, patientId, null);

    /// <summary>Like the real CurrentUser without an authenticated caller: reading Kind throws.</summary>
    public static FakeCurrentUser Anonymous() => new(null, null, null, null);

    public UserKind Kind => _kind ?? throw new InvalidOperationException("There is no authenticated user in this request.");

    public int? PatientId { get; }

    public int? EmployeeId { get; }

    public string? Role { get; }

    public bool HasPermission(string name) => _permissions.Contains(name);
}

internal sealed class FixedClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; } = utcNow;
}

internal sealed class FakePatientQuery : IPatientQuery
{
    public HashSet<int> Existing { get; } = [];

    public Task<PatientInfo?> GetPatient(int patientId) =>
        Task.FromResult(Existing.Contains(patientId)
            ? new PatientInfo(patientId, "1234567890", "Test", "Patient", new DateOnly(1990, 1, 1), "Female")
            : null);
}

internal sealed class FakeBarcodeGenerator(Journal journal) : IBarcodeGenerator
{
    public int Calls { get; private set; }

    public Task<string> Next()
    {
        Calls++;
        var barcode = $"S-2026-{Calls:D6}";
        journal.Write("Barcode " + barcode);
        return Task.FromResult(barcode);
    }
}

/// <summary>Sets the id of an entity, as the database would.</summary>
internal static class Ids
{
    public static T Set<T>(T entity, int id) where T : class
    {
        typeof(T).GetProperty("Id", BindingFlags.Public | BindingFlags.Instance)!.SetValue(entity, id);
        return entity;
    }
}

/// <summary>A fake repository whose added entities get their ids when the unit of work saves (like EF).</summary>
internal interface IFakeStore
{
    void AssignIds();
}

/// <summary>Samples in memory. Like EF, a sample added gets its id only when the unit of work saves.</summary>
internal sealed class FakeSampleRepository(Journal journal) : ISampleRepository, IFakeStore
{
    private readonly List<Sample> _pending = [];
    private int _nextId = 100;

    public List<Sample> Saved { get; } = [];

    /// <summary>A sample that already exists (saved), with the given id.</summary>
    public Sample Seed(Sample sample, int id)
    {
        Ids.Set(sample, id);
        Saved.Add(sample);
        return sample;
    }

    public Task<Sample?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(s => s.Id == id));

    public Task<Sample?> FindByBarcode(string barcode) =>
        Task.FromResult(Saved.SingleOrDefault(s => s.Barcode == barcode.Trim()));

    public Task Add(Sample sample)
    {
        journal.Write("Add");
        _pending.Add(sample);
        return Task.CompletedTask;
    }

    public void AssignIds()
    {
        foreach (var sample in _pending)
        {
            Ids.Set(sample, _nextId++);
            Saved.Add(sample);
        }

        _pending.Clear();
    }
}

internal sealed class FakeUnitOfWork(Journal journal, params IFakeStore[] stores) : IUnitOfWork
{
    /// <summary>When set, <see cref="SaveChanges"/> throws it instead of saving.</summary>
    public Exception? FailWith { get; set; }

    public int Saves { get; private set; }

    public Task SaveChanges()
    {
        if (FailWith is not null)
        {
            journal.Write("SaveChanges failed");
            throw FailWith;
        }

        foreach (var store in stores)
        {
            store.AssignIds();
        }
        Saves++;
        journal.Write("SaveChanges");
        return Task.CompletedTask;
    }

    public async Task InTransaction(Func<Task> action)
    {
        journal.Write("Begin");
        try
        {
            await action();
            journal.Write("Commit");
        }
        catch
        {
            journal.Write("Rollback");
            throw;
        }
    }
}

internal sealed class FakeAuditLog(Journal journal) : IAuditLog
{
    public List<(string Action, string EntityType, int? EntityId, string? Details)> Entries { get; } = [];

    public void Record(string action, string entityType, int? entityId, string? details = null)
    {
        Entries.Add((action, entityType, entityId, details));
        journal.Write($"Audit {action} {entityId}");
    }
}

internal sealed class FakeEventPublisher(Journal journal) : IEventPublisher
{
    public List<IDomainEvent> Published { get; } = [];

    public Task Publish(IDomainEvent e)
    {
        Published.Add(e);
        journal.Write("Publish " + e.GetType().Name);
        return Task.CompletedTask;
    }
}

/// <summary>Analysis processes in memory, with their results. Ids are given when the unit of work saves.</summary>
internal sealed class FakeAnalysisProcessRepository(Journal journal) : IAnalysisProcessRepository, IFakeStore
{
    private readonly List<AnalysisProcess> _pending = [];
    private int _nextId = 500;
    private int _nextResultId = 9000;

    public List<AnalysisProcess> Saved { get; } = [];

    /// <summary>A process that already exists, with the given id (and result id, if it has a result).</summary>
    public AnalysisProcess Seed(AnalysisProcess process, int id, int? resultId = null)
    {
        Ids.Set(process, id);
        if (process.Result is not null)
        {
            Ids.Set(process.Result, resultId ?? id * 10);
        }

        Saved.Add(process);
        return process;
    }

    public Task<AnalysisProcess?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(p => p.Id == id));

    public Task<AnalysisProcess?> GetByResultId(int resultId) =>
        Task.FromResult(Saved.SingleOrDefault(p => p.Result?.Id == resultId));

    public Task<IReadOnlyList<AnalysisProcess>> ListByResultIds(IReadOnlyCollection<int> resultIds)
    {
        ResultIdCalls.Add(resultIds.ToList());
        return Task.FromResult<IReadOnlyList<AnalysisProcess>>(
            Saved.Where(p => p.Result is not null && resultIds.Contains(p.Result.Id)).OrderBy(p => p.Id).ToList());
    }

    public Task<IReadOnlyList<AnalysisProcess>> ListBySample(int sampleId) =>
        Task.FromResult<IReadOnlyList<AnalysisProcess>>(Saved.Where(p => p.SampleId == sampleId).OrderBy(p => p.Id).ToList());

    public Task<IReadOnlyList<AnalysisProcess>> ListOpenBySample(int sampleId) =>
        Task.FromResult<IReadOnlyList<AnalysisProcess>>(
            Saved.Where(p => p.SampleId == sampleId && p.IsOpen).OrderBy(p => p.Id).ToList());

    public Task<bool> HasOpenForRequestedAnalysis(int requestedAnalysisId)
    {
        journal.Write("HasOpenForRequestedAnalysis");
        return Task.FromResult(Saved.Any(p => p.RequestedAnalysisId == requestedAnalysisId && p.IsOpen));
    }

    /// <summary>The id lists passed to <see cref="GetNewestActiveByRequestedAnalysisIds"/>, one per call.</summary>
    public List<IReadOnlyCollection<int>> NewestActiveCalls { get; } = [];

    /// <summary>The id lists passed to <see cref="ListByResultIds"/>, one per call.</summary>
    public List<IReadOnlyCollection<int>> ResultIdCalls { get; } = [];

    public Task<IReadOnlyDictionary<int, AnalysisProcess>> GetNewestActiveByRequestedAnalysisIds(
        IReadOnlyCollection<int> requestedAnalysisIds)
    {
        NewestActiveCalls.Add(requestedAnalysisIds.ToList());
        return Task.FromResult<IReadOnlyDictionary<int, AnalysisProcess>>(Saved
            .Where(p => requestedAnalysisIds.Contains(p.RequestedAnalysisId) && p.Status != ProcessStatus.Cancelled)
            .GroupBy(p => p.RequestedAnalysisId)
            .ToDictionary(g => g.Key, g => g.MaxBy(p => p.Id)!));
    }

    public Task<IReadOnlyList<AnalysisProcess>> ListRunningByEmployee(int employeeId)
    {
        journal.Write("ListRunningByEmployee");
        return Task.FromResult<IReadOnlyList<AnalysisProcess>>(Saved
            .Where(p => p.EmployeeId == employeeId && p.Status is ProcessStatus.Assigned or ProcessStatus.Processing)
            .OrderBy(p => p.Id)
            .ToList());
    }

    public Task<IReadOnlyList<AnalysisProcess>> ListPendingValidation(int excludeEmployeeId, int page, int pageSize)
    {
        journal.Write("ListPendingValidation");
        return Task.FromResult<IReadOnlyList<AnalysisProcess>>(Saved
            .Where(p => p.Result?.Status == ResultStatus.Entered && p.EmployeeId != excludeEmployeeId)
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList());
    }

    public Task Add(AnalysisProcess process)
    {
        journal.Write("Add");
        _pending.Add(process);
        return Task.CompletedTask;
    }

    public void AssignIds()
    {
        foreach (var process in _pending)
        {
            Ids.Set(process, _nextId++);
            Saved.Add(process);
        }

        _pending.Clear();

        // A result recorded on a saved process gets its id on save too.
        foreach (var result in Saved.Select(p => p.Result).Where(r => r is { Id: 0 }))
        {
            Ids.Set(result!, _nextResultId++);
        }
    }
}

/// <summary>Employees in memory. Like EF, an employee added gets its id only when the unit of work saves.</summary>
internal sealed class FakeEmployeeRepository : IEmployeeRepository, IFakeStore
{
    private readonly List<Employee> _pending = [];
    private int _nextId = 1000;

    public List<Employee> Saved { get; } = [];

    public Employee Seed(int id, EmployeeRole role, string? email = null, string? personalNumber = null,
        string fullName = "Test Employee", string? specialization = null)
    {
        var employee = Ids.Set(
            Employee.Create(personalNumber ?? $"{id:D10}", fullName, email ?? $"employee{id}@labflow.test", role,
                specialization), id);
        Saved.Add(employee);
        return employee;
    }

    public Task<Employee?> GetById(int id) => Task.FromResult(Saved.SingleOrDefault(e => e.Id == id));

    public Task<Employee?> FindByPersonalNumber(string personalNumber) =>
        Task.FromResult(Saved.SingleOrDefault(e => e.PersonalNumber == personalNumber.Trim()));

    public Task<Employee?> FindByEmail(string email) =>
        Task.FromResult(Saved.SingleOrDefault(e => e.Email == email.Trim().ToLowerInvariant()));

    public Task<IReadOnlyList<Employee>> List() =>
        Task.FromResult<IReadOnlyList<Employee>>(Saved.OrderBy(e => e.FullName).ThenBy(e => e.Id).ToList());

    public Task Add(Employee employee)
    {
        _pending.Add(employee);
        return Task.CompletedTask;
    }

    public void AssignIds()
    {
        foreach (var employee in _pending)
        {
            Ids.Set(employee, _nextId++);
            Saved.Add(employee);
        }

        _pending.Clear();
    }
}

internal sealed class FakeRequestedAnalysisQuery : IRequestedAnalysisQuery
{
    public Dictionary<int, RequestedAnalysisInfo> Items { get; } = [];

    /// <summary>Adds a requested analysis; its analysis type code and name are "A{id}" and "Analysis {id}".</summary>
    public void Add(int id, int patientId, string requiredSampleType,
        RequestedAnalysisStatusInfo status = RequestedAnalysisStatusInfo.SampleReceived,
        AnalysisPriorityInfo priority = AnalysisPriorityInfo.Routine) =>
        Items[id] = new RequestedAnalysisInfo(id, 1, patientId, 1, requiredSampleType, priority, status,
            Code(id), Name(id));

    public static string Code(int requestedAnalysisId) => $"A{requestedAnalysisId}";

    public static string Name(int requestedAnalysisId) => $"Analysis {requestedAnalysisId}";

    /// <summary>The id lists passed to <see cref="GetRequestedAnalyses"/>, one per call.</summary>
    public List<IReadOnlyCollection<int>> BatchCalls { get; } = [];

    public Task<RequestedAnalysisInfo?> GetRequestedAnalysis(int requestedAnalysisId) =>
        Task.FromResult(Items.GetValueOrDefault(requestedAnalysisId));

    public Task<IReadOnlyList<RequestedAnalysisInfo>> GetRequestedAnalyses(IReadOnlyCollection<int> ids)
    {
        BatchCalls.Add(ids.ToList());
        return Task.FromResult<IReadOnlyList<RequestedAnalysisInfo>>(
            Items.Values.Where(i => ids.Contains(i.RequestedAnalysisId)).OrderBy(i => i.RequestedAnalysisId).ToList());
    }
}

/// <summary>The states a process can be seeded in; Validated and Rejected are Completed with a reviewed result.</summary>
public enum ProcessStage
{
    Assigned,
    Processing,
    ResultEntered,
    ResultValidated,
    ResultRejected,
    Cancelled
}

internal static class TestProcesses
{
    public const int Technician = 20;
    public const int Validator = 21;

    public static readonly DateTime StartedAt = new(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime RecordedAt = StartedAt.AddHours(1);
    public static readonly DateTime ReviewedAt = StartedAt.AddHours(2);

    /// <summary>A process of the requested analysis in the given stage, built through the domain only.</summary>
    public static AnalysisProcess At(ProcessStage stage, int requestedAnalysisId, int sampleId = 5)
    {
        var p = AnalysisProcess.Assign(sampleId, requestedAnalysisId, Technician);
        if (stage == ProcessStage.Cancelled)
        {
            p.Cancel();
        }
        else if (stage != ProcessStage.Assigned)
        {
            p.Start(Technician, StartedAt);
            if (stage != ProcessStage.Processing)
            {
                p.RecordResult(Technician, "5.4", "mmol/L", "3.9-5.6", "Normal", RecordedAt);
                if (stage == ProcessStage.ResultValidated) p.ValidateResult(Validator, ReviewedAt);
                if (stage == ProcessStage.ResultRejected) p.RejectResult(Validator, ReviewedAt);
            }
        }

        p.ClearEvents();
        return p;
    }
}
