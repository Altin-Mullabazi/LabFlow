using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.PatientPortal.Otp;

/// <summary>
/// OTP challenges in the shared database. Every operation runs immediately as one statement; it is not part of the unit
/// of work. Consuming a challenge and counting a failed attempt are single conditional UPDATEs, so PostgreSQL row locks
/// make them atomic under parallel calls.
/// </summary>
internal sealed class OtpStore : IOtpStore
{
    private readonly LabFlowDbContext _db;

    public OtpStore(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<OtpChallenge?> GetLatest(OtpPurpose purpose, string subject) =>
        _db.Set<OtpChallenge>().AsNoTracking()
            .Where(c => c.Purpose == purpose && c.Subject == subject)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync();

    /// <summary>
    /// One INSERT ... RETURNING, so nothing else tracked by the shared context is saved with it. The challenge is not
    /// tracked afterwards; its id is set through the EF model (the setter is private).
    /// </summary>
    public async Task Save(OtpChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var purpose = challenge.Purpose.ToString();
        var ids = await _db.Database.SqlQuery<int>($"""
            INSERT INTO otp_challenge (purpose, subject, hash, salt, created_at, expires_at, failed_attempts, consumed_at, locked_until)
            VALUES ({purpose}, {challenge.Subject}, {challenge.Hash}, {challenge.Salt}, {challenge.CreatedAt}, {challenge.ExpiresAt},
                    {challenge.FailedAttempts}, {challenge.ConsumedAt}, {challenge.LockedUntil})
            RETURNING id AS "Value"
            """).ToListAsync();

        _db.Entry(challenge).Property(c => c.Id).CurrentValue = ids.Single();
    }

    public Task<int> CountRequestsSince(OtpPurpose purpose, string subject, DateTime since) =>
        _db.Set<OtpChallenge>().CountAsync(c => c.Purpose == purpose && c.Subject == subject && c.CreatedAt >= since);

    public async Task<bool> TryConsume(int challengeId, DateTime now) =>
        await _db.Set<OtpChallenge>()
            .Where(c => c.Id == challengeId && c.ConsumedAt == null && c.ExpiresAt > now
                        && (c.LockedUntil == null || c.LockedUntil <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAt, now)) == 1;

    /// <summary>
    /// The counter keeps rising past the limit (it is not reset): it records every failed attempt. Each failure that
    /// brings it to the limit or above sets a new lock; with the default limits the lock (15 minutes) outlasts the
    /// challenge (5 minutes), so in practice the challenge is never usable again after the lock.
    /// </summary>
    public async Task<bool> RegisterFailedAttempt(int challengeId, DateTime now, int maxAttempts, TimeSpan lockDuration)
    {
        var lockedUntil = now + lockDuration;
        var rows = await _db.Database.SqlQuery<bool>($"""
            UPDATE otp_challenge
            SET failed_attempts = failed_attempts + 1,
                locked_until = CASE WHEN failed_attempts + 1 >= {maxAttempts} THEN {lockedUntil} ELSE NULL END
            WHERE id = {challengeId}
              AND consumed_at IS NULL
              AND expires_at > {now}
              AND (locked_until IS NULL OR locked_until <= {now})
            RETURNING failed_attempts >= {maxAttempts} AS "Value"
            """).ToListAsync();

        return rows is [true];
    }
}
