using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Services;

/// <summary>
/// The analysis type catalog (DDD D5, 1.4, 1.11). Every operation checks the caller's role first: any staff member may
/// read the catalog, only an Administrator may change it. Changes are saved through <see cref="IUnitOfWork"/> with
/// their audit row; reads are not audited in V1.
/// </summary>
public sealed class AnalysisTypeService
{
    private static readonly string[] ReadRoles = [Roles.LabEmployee, Roles.Technician, Roles.Administrator];
    private static readonly string[] ManageRoles = [Roles.Administrator];

    private readonly IAnalysisTypeRepository _types;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public AnalysisTypeService(IAnalysisTypeRepository types, IUnitOfWork unitOfWork, ICurrentUser currentUser, IAuditLog audit)
    {
        _types = types;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>All analysis types, ordered by name.</summary>
    public async Task<IReadOnlyList<AnalysisTypeDetail>> ListTypes()
    {
        StaffRoleGuard.Require(_currentUser, ReadRoles);

        var types = await _types.List();
        return types.Select(t =>
            new AnalysisTypeDetail(t.Id, t.Code, t.Name, t.Description, t.RequiredSampleType, t.PlannedDuration)).ToList();
    }

    /// <summary>Adds a type with a new code. The unique index on the code is the last guarantee against duplicates.</summary>
    /// <returns>The id of the new type.</returns>
    public async Task<int> CreateType(string code, string name, string description, string requiredSampleType, int plannedDuration)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        if (!string.IsNullOrWhiteSpace(code) && await _types.GetByCode(code.Trim()) is not null)
        {
            throw new ConflictException($"An analysis type with the code '{code.Trim()}' already exists.");
        }

        var type = AnalysisType.Create(code, name, description, requiredSampleType, plannedDuration);

        await _unitOfWork.InTransaction(async () =>
        {
            await _types.Add(type);
            await _unitOfWork.SaveChanges(); // assigns the id used by the audit row
            _audit.Record("AnalysisType.Create", nameof(AnalysisType), type.Id, type.Code);
            await _unitOfWork.SaveChanges();
        });

        return type.Id;
    }

    /// <summary>
    /// Changes everything but the code, which never changes. Changing <paramref name="requiredSampleType"/> affects open
    /// requests that wait for a sample of the old type (DDD 8.2 #8, open decision); V1 does not block it.
    /// </summary>
    public async Task UpdateType(int analysisTypeId, string name, string description, string requiredSampleType, int plannedDuration)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var type = await _types.GetById(analysisTypeId)
            ?? throw new NotFoundException($"Analysis type {analysisTypeId} does not exist.");
        type.Update(name, description, requiredSampleType, plannedDuration);

        _audit.Record("AnalysisType.Update", nameof(AnalysisType), type.Id);
        await _unitOfWork.SaveChanges();
    }
}
