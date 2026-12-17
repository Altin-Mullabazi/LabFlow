namespace LabFlow.Application.LabProcessing.Ports;

/// <summary>Issues unique sample barcodes in the form <c>S-{year}-{number with 6 digits}</c>, e.g. S-2026-000001.</summary>
public interface IBarcodeGenerator
{
    Task<string> Next();
}
