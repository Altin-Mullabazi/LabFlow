using LabFlow.Domain.LabProcessing.Entities;

namespace LabFlow.Application.LabProcessing.Ports;

/// <summary>Samples. Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.</summary>
public interface ISampleRepository
{
    Task<Sample?> GetById(int id);

    Task<Sample?> FindByBarcode(string barcode);

    Task Add(Sample sample);
}
