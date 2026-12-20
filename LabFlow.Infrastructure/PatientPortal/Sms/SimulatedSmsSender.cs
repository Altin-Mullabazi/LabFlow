using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.ValueObjects;
using Microsoft.Extensions.Logging;

namespace LabFlow.Infrastructure.PatientPortal.Sms;

/// <summary>
/// Sends nothing: writes one log line with the masked number and the message length. The text is logged only when
/// <c>Sms:LogMessageText</c> is true, which is meant for local development (to read one-time codes) only.
/// </summary>
internal sealed class SimulatedSmsSender : ISmsSender
{
    private readonly ILogger _logger;
    private readonly bool _logMessageText;

    public SimulatedSmsSender(ILogger logger, bool logMessageText)
    {
        _logger = logger;
        _logMessageText = logMessageText;
    }

    public Task Send(PhoneNumber to, string message)
    {
        var masked = PhoneMask.Mask(to.Value);
        if (_logMessageText)
        {
            _logger.LogInformation("Simulated SMS to {Phone} ({Length} characters): {Text}", masked, message.Length, message);
        }
        else
        {
            _logger.LogInformation("Simulated SMS to {Phone} ({Length} characters)", masked, message.Length);
        }

        return Task.CompletedTask;
    }
}
