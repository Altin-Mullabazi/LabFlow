using LabFlow.Domain.PatientPortal.ValueObjects;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>
/// Sends a text message (Strategy, DDD 5.2): the provider is chosen by configuration, Application does not know it.
/// The message may contain a one-time code, so no implementation may log or store the message text.
/// </summary>
public interface ISmsSender
{
    Task Send(PhoneNumber to, string message);
}
