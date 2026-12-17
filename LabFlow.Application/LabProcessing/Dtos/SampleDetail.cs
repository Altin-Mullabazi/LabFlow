namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>A sample as returned by <c>SampleService</c>. <see cref="Status"/> is the name of the sample status.</summary>
public sealed record SampleDetail(
    int SampleId,
    int PatientId,
    string SampleType,
    DateTime CollectionDate,
    string Status,
    string Barcode);
