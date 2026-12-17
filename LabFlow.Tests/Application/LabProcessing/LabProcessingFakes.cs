using System.Reflection;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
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

    private FakeCurrentUser(UserKind? kind, int? employeeId, int? patientId, string? role)
    {
        _kind = kind;
        EmployeeId = employeeId;
        PatientId = patientId;
        Role = role;
    }

    public static FakeCurrentUser Staff(int employeeId, string role) => new(UserKind.Staff, employeeId, null, role);

    public static FakeCurrentUser Patient(int patientId) => new(UserKind.Patient, null, patientId, null);

    /// <summary>Like the real CurrentUser without an authenticated caller: reading Kind throws.</summary>
    public static FakeCurrentUser Anonymous() => new(null, null, null, null);

    public UserKind Kind => _kind ?? throw new InvalidOperationException("There is no authenticated user in this request.");

    public int? PatientId { get; }

    public int? EmployeeId { get; }

    public string? Role { get; }

    public bool HasPermission(string name) => false;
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

/// <summary>Samples in memory. Like EF, a sample added gets its id only when the unit of work saves.</summary>
internal sealed class FakeSampleRepository(Journal journal) : ISampleRepository
{
    private static readonly PropertyInfo IdProperty = typeof(AggregateRoot).GetProperty(nameof(AggregateRoot.Id))!;

    private readonly List<Sample> _pending = [];
    private int _nextId = 100;

    public List<Sample> Saved { get; } = [];

    /// <summary>A sample that already exists (saved), with the given id.</summary>
    public Sample Seed(Sample sample, int id)
    {
        IdProperty.SetValue(sample, id);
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

    internal void AssignIds()
    {
        foreach (var sample in _pending)
        {
            IdProperty.SetValue(sample, _nextId++);
            Saved.Add(sample);
        }

        _pending.Clear();
    }
}

internal sealed class FakeUnitOfWork(Journal journal, FakeSampleRepository samples) : IUnitOfWork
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

        samples.AssignIds();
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
