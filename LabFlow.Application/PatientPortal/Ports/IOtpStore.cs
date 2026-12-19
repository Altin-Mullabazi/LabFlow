using LabFlow.Application.PatientPortal.Auth;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>
/// One-time password challenges. Unlike the repositories, the store is NOT part of <c>IUnitOfWork</c>: every operation
/// runs against the database immediately, as one statement, and does not save other tracked changes. Counting a failed
/// attempt and consuming a challenge are atomic, so parallel requests cannot exceed the attempt limit or consume a
/// challenge twice.
/// </summary>
public interface IOtpStore
{
    /// <summary>The newest challenge of the subject for the purpose (by creation time, then id), or null.</summary>
    Task<OtpChallenge?> GetLatest(OtpPurpose purpose, string subject);

    /// <summary>Inserts a new challenge immediately; its <see cref="OtpChallenge.Id"/> is set afterwards.</summary>
    Task Save(OtpChallenge challenge);

    /// <summary>The number of challenges created for the subject and purpose at or after <paramref name="since"/>.</summary>
    Task<int> CountRequestsSince(OtpPurpose purpose, string subject, DateTime since);

    /// <summary>
    /// Consumes the challenge if it is still active (not consumed, not expired, not locked). Atomic: among parallel
    /// callers, true for exactly one.
    /// </summary>
    Task<bool> TryConsume(int challengeId, DateTime now);

    /// <summary>
    /// Counts one failed attempt on an active challenge and locks it until <c>now + lockDuration</c> when the count
    /// reaches <paramref name="maxAttempts"/>. Atomic. Returns true only for the attempt that set the lock; a consumed,
    /// expired or already locked challenge is not changed and gives false.
    /// </summary>
    Task<bool> RegisterFailedAttempt(int challengeId, DateTime now, int maxAttempts, TimeSpan lockDuration);
}
