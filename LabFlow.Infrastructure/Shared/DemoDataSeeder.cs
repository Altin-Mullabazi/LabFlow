using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// Development-only demo data: three staff accounts, three analysis types, two patients with verified phones, one
/// completed request with an issued report and one request still in progress. Called by
/// <see cref="DatabaseInitializer"/> after the schema and the administrator, only in the Development environment with
/// <c>Database:SeedDemoData=true</c>. Infrastructure.Shared is the only place allowed to use both modules (M8).
/// The aggregates are built through their factories and domain methods, so every invariant holds; the domain events
/// they raise are cleared, never published. Everything runs in one transaction and only while there is no patient,
/// so a second start changes nothing.
/// </summary>
public sealed class DemoDataSeeder
{
    /// <summary>The password of every demo staff account. Acceptable only because this seeder runs in Development.</summary>
    public const string DemoPassword = "Demo-Pass-123!";

    public const string LabEmployeeEmail = "lab.demo@labflow.local";
    public const string Technician1Email = "tech1.demo@labflow.local";
    public const string Technician2Email = "tech2.demo@labflow.local";

    public const string FirstPatientPersonalNumber = "1234567890";
    public const string SecondPatientPersonalNumber = "1987654321";

    private readonly LabFlowDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStaffAccountGateway _accounts;
    private readonly IEmployeeRepository _employees;
    private readonly ISampleRepository _samples;
    private readonly IAnalysisProcessRepository _processes;
    private readonly IBarcodeGenerator _barcodes;
    private readonly IPatientRepository _patients;
    private readonly IAnalysisTypeRepository _analysisTypes;
    private readonly IAnalysisRequestRepository _requests;
    private readonly IReportRepository _reports;
    private readonly IReportNumberGenerator _reportNumbers;
    private readonly IClock _clock;
    private readonly PhoneOptions _phoneOptions;

    public DemoDataSeeder(
        LabFlowDbContext db,
        IUnitOfWork unitOfWork,
        IStaffAccountGateway accounts,
        IEmployeeRepository employees,
        ISampleRepository samples,
        IAnalysisProcessRepository processes,
        IBarcodeGenerator barcodes,
        IPatientRepository patients,
        IAnalysisTypeRepository analysisTypes,
        IAnalysisRequestRepository requests,
        IReportRepository reports,
        IReportNumberGenerator reportNumbers,
        IClock clock,
        PhoneOptions phoneOptions)
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _accounts = accounts;
        _employees = employees;
        _samples = samples;
        _processes = processes;
        _barcodes = barcodes;
        _patients = patients;
        _analysisTypes = analysisTypes;
        _requests = requests;
        _reports = reports;
        _reportNumbers = reportNumbers;
        _clock = clock;
        _phoneOptions = phoneOptions;
    }

    /// <returns>True if the demo data was created; false if the database already has a patient.</returns>
    public async Task<bool> Seed()
    {
        if (await _db.Set<Patient>().AnyAsync())
        {
            return false;
        }

        await _unitOfWork.InTransaction(async () =>
        {
            var now = _clock.UtcNow;

            var labEmployee = await EnsureEmployee("DEMO-LAB-01", "Lirije Berisha", LabEmployeeEmail, EmployeeRole.LabEmployee, null);
            var tech1 = await EnsureEmployee("DEMO-TECH-01", "Driton Gashi", Technician1Email, EmployeeRole.Technician, "Hematologji");
            var tech2 = await EnsureEmployee("DEMO-TECH-02", "Blerta Hoxha", Technician2Email, EmployeeRole.Technician, "Biokimi");

            var cbc = await EnsureAnalysisType("CBC", "Hemogram i plotë", "Numërimi i plotë i qelizave të gjakut.", "Gjak", 60);
            var glu = await EnsureAnalysisType("GLU", "Glukoza", "Glukoza në gjak esëll.", "Gjak", 30);
            await EnsureAnalysisType("URI", "Analiza e urinës", "Analiza kimike dhe mikroskopike e urinës.", "Urinë", 45);

            var first = await AddPatient(FirstPatientPersonalNumber, "Test", "Pacient", new DateOnly(1985, 3, 14),
                Gender.Male, "044123456", "Rr. Nënë Tereza 10, Prishtinë", now);
            var second = await AddPatient(SecondPatientPersonalNumber, "Arbër", "Krasniqi", new DateOnly(1992, 11, 2),
                Gender.Male, "044765432", "Rr. Agim Ramadani 5, Prishtinë", now);

            await SeedCompletedRequest(first, cbc, glu, labEmployee, tech1, tech2, now);
            await SeedRequestInProgress(second, glu, labEmployee, tech1, now);
        });

        return true;
    }

    /// <summary>Like EmployeeService.CreateEmployee: the employee row, then its login account, in one transaction.</summary>
    private async Task<int> EnsureEmployee(
        string personalNumber, string fullName, string email, EmployeeRole role, string? specialization)
    {
        var employee = await _employees.FindByEmail(email);
        if (employee is null)
        {
            employee = Employee.Create(personalNumber, fullName, email, role, specialization);
            await _employees.Add(employee);
            await _unitOfWork.SaveChanges(); // assigns the id the account refers to
        }

        if (await _accounts.GetAccountState(employee.Id) is null)
        {
            await _accounts.CreateAccount(employee.Id, employee.Email, DemoPassword);
        }

        return employee.Id;
    }

    private async Task<AnalysisType> EnsureAnalysisType(
        string code, string name, string description, string sampleType, int plannedDuration)
    {
        var type = await _analysisTypes.GetByCode(code);
        if (type is not null)
        {
            return type;
        }

        type = AnalysisType.Create(code, name, description, sampleType, plannedDuration);
        await _analysisTypes.Add(type);
        await _unitOfWork.SaveChanges();
        return type;
    }

    private async Task<Patient> AddPatient(
        string personalNumber, string firstName, string lastName, DateOnly dateOfBirth, Gender gender,
        string phone, string address, DateTime now)
    {
        var patient = Patient.Register(personalNumber, firstName, lastName, dateOfBirth, gender,
            PhoneNumber.Parse(phone, _phoneOptions.DefaultCountryCode), address, DateOnly.FromDateTime(now));
        patient.VerifyPhone(now.AddDays(-7));
        await _patients.Add(patient);
        await _unitOfWork.SaveChanges();
        return patient;
    }

    /// <summary>
    /// Two blood analyses from one sample, results recorded by <paramref name="recorderId"/> and validated by
    /// <paramref name="validatorId"/> (never the same employee), the request completed and one issued report.
    /// </summary>
    private async Task SeedCompletedRequest(
        Patient patient, AnalysisType cbc, AnalysisType glu, int collectorId, int recorderId, int validatorId, DateTime now)
    {
        var requestedAt = now.AddDays(-2);
        var request = AnalysisRequest.Create(patient.Id, requestedAt, "Kontroll rutinë.",
            [(cbc.Id, Priority.Routine), (glu.Id, Priority.Routine)]);
        await _requests.Add(request);
        await _unitOfWork.SaveChanges();

        var sample = Sample.Collect(patient.Id, "Gjak", requestedAt.AddHours(1), collectorId, await _barcodes.Next(), now);
        await _samples.Add(sample);
        await _unitOfWork.SaveChanges();

        sample.Receive(requestedAt.AddHours(2));
        request.MarkSampleReceived([cbc.Id, glu.Id]);

        var cbcItem = request.Items.Single(i => i.AnalysisTypeId == cbc.Id);
        var gluItem = request.Items.Single(i => i.AnalysisTypeId == glu.Id);
        var cbcProcess = AnalysisProcess.Assign(sample.Id, cbcItem.Id, recorderId);
        var gluProcess = AnalysisProcess.Assign(sample.Id, gluItem.Id, recorderId);
        await _processes.Add(cbcProcess);
        await _processes.Add(gluProcess);
        await _unitOfWork.SaveChanges();

        var startedAt = requestedAt.AddHours(3);
        cbcProcess.Start(recorderId, startedAt);
        gluProcess.Start(recorderId, startedAt);
        sample.MarkProcessing();

        var recordedAt = requestedAt.AddHours(5);
        cbcProcess.RecordResult(recorderId, "Hb 14.2; WBC 6.8; PLT 250", "g/dL; 10^9/L; 10^9/L",
            "Hb 13.0-17.0; WBC 4.0-10.0; PLT 150-400", "Brenda kufijve normalë.", recordedAt);
        gluProcess.RecordResult(recorderId, "5.4", "mmol/L", "3.9-6.1", "Normale.", recordedAt);

        var validatedAt = requestedAt.AddHours(6);
        cbcProcess.ValidateResult(validatorId, validatedAt);
        gluProcess.ValidateResult(validatorId, validatedAt);
        sample.Complete(hasOpenProcesses: false);

        request.ApplyProgress(new Dictionary<int, ProgressInfo>
        {
            [cbcItem.Id] = new(AnalysisProgress.ResultValidated, validatedAt),
            [gluItem.Id] = new(AnalysisProgress.ResultValidated, validatedAt)
        });
        await _unitOfWork.SaveChanges(); // assigns the result ids

        request.EnsureCanBeReported();
        var issuedAt = requestedAt.AddHours(7);
        var number = await _reportNumbers.Next(issuedAt.Year);
        var report = Report.CreateDraft(number, request.Id, [cbcProcess.Result!.Id, gluProcess.Result!.Id]);
        report.Issue(issuedAt, $"reports/{number}");
        await _reports.Add(report);
        await _unitOfWork.SaveChanges();

        ClearEvents(request, sample, cbcProcess, gluProcess, report);
    }

    /// <summary>One analysis whose sample was received and whose process is assigned but not started; no report.</summary>
    private async Task SeedRequestInProgress(Patient patient, AnalysisType glu, int collectorId, int technicianId, DateTime now)
    {
        var requestedAt = now.AddHours(-3);
        var request = AnalysisRequest.Create(patient.Id, requestedAt, "Glukoza esëll.", [(glu.Id, Priority.Routine)]);
        await _requests.Add(request);
        await _unitOfWork.SaveChanges();

        var sample = Sample.Collect(patient.Id, "Gjak", requestedAt.AddMinutes(30), collectorId, await _barcodes.Next(), now);
        await _samples.Add(sample);
        await _unitOfWork.SaveChanges();

        sample.Receive(requestedAt.AddHours(1));
        request.MarkSampleReceived([glu.Id]);

        var process = AnalysisProcess.Assign(sample.Id, request.Items.Single().Id, technicianId);
        await _processes.Add(process);
        await _unitOfWork.SaveChanges();

        ClearEvents(request, sample, process);
    }

    private static void ClearEvents(params AggregateRoot[] roots)
    {
        foreach (var root in roots)
        {
            root.ClearEvents();
        }
    }
}
