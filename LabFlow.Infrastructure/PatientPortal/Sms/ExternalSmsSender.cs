using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.ValueObjects;

namespace LabFlow.Infrastructure.PatientPortal.Sms;

/// <summary>
/// Placeholder for the real SMS provider, which is not chosen yet. When it is, only this class changes; Application
/// keeps using <see cref="ISmsSender"/>.
/// </summary>
internal sealed class ExternalSmsSender : ISmsSender
{
    public Task Send(PhoneNumber to, string message) =>
        throw new NotSupportedException(
            "No SMS provider is configured. Set Sms:Provider to \"Simulated\" or implement ExternalSmsSender.");
}
