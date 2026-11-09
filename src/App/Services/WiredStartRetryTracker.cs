using IPhoneMirror.App.Interop;

namespace IPhoneMirror.App.Services;

/// <summary>
/// Retries a wired start that stalled in the QuickTime handshake.
///
/// When the cable is pulled while mirroring, iOS cannot finish its screen
/// capture session. The next start after reconnecting then opens the
/// QuickTime endpoint, but the iPhone sends no PING or no video frame. The
/// teardown of that failed start sends the "disable QuickTime" request and
/// waits until the iPhone is back in its normal USB configuration; that clears
/// the stale session on the phone. A later start then works without
/// restarting the phone, as long as the phone is given a few seconds first.
/// The logs show a retry 4 s after the cleanup failing and one 58 s after it
/// working, so the delays grow from attempt to attempt.
/// </summary>
internal sealed class WiredStartRetryTracker
{
    internal static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(25),
        TimeSpan.FromSeconds(60),
    ];

    internal static int MaxAttempts => Delays.Length;

    private const string RestoreUnconfirmedMarker =
        "could not confirm that the Apple USB device returned";

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries =
        new(StringComparer.OrdinalIgnoreCase);
    private long _nextGeneration;

    private sealed class Entry
    {
        internal int Attempts;
        internal long Generation;
    }

    /// <summary>
    /// True for a wired start that never produced a picture because the
    /// iPhone did not answer the QuickTime handshake. Not true once frames
    /// arrived (that is a stream failure, not a stale session) or when the
    /// teardown could not confirm the normal USB configuration: then the
    /// device has to be replugged before any start is safe.
    /// </summary>
    internal static bool IsRetryable(NativeCaptureStatus status)
    {
        if (status.State != CaptureState.Error || status.VideoFrames != 0) return false;
        var message = status.Message ?? string.Empty;
        if (message.Contains(RestoreUnconfirmedMarker, StringComparison.OrdinalIgnoreCase))
            return false;
        return status.FailureKind == CaptureFailureKind.NoVideoFrames ||
            CaptureErrorGuidance.IsNoPingTimeout(message) ||
            (status.FailureKind == CaptureFailureKind.Timeout &&
             status.FailureStage == CaptureFailureStage.QuickTimeHandshake);
    }

    /// <summary>
    /// Reserves the next automatic attempt for this device. Returns false when
    /// all attempts are used; the caller then shows the error as before.
    /// </summary>
    internal bool TrySchedule(string udid, out int attempt, out TimeSpan delay,
        out long generation)
    {
        attempt = 0;
        delay = TimeSpan.Zero;
        generation = 0;
        if (string.IsNullOrWhiteSpace(udid)) return false;
        lock (_gate)
        {
            if (!_entries.TryGetValue(udid, out var entry))
            {
                entry = new Entry();
                _entries[udid] = entry;
            }
            if (entry.Attempts >= MaxAttempts) return false;
            delay = Delays[entry.Attempts];
            entry.Attempts++;
            entry.Generation = ++_nextGeneration;
            attempt = entry.Attempts;
            generation = entry.Generation;
            return true;
        }
    }

    /// <summary>
    /// True while the scheduled attempt is still wanted: no reset, no newer
    /// schedule and no manual start happened since it was reserved.
    /// </summary>
    internal bool IsCurrent(string udid, long generation)
    {
        lock (_gate)
            return _entries.TryGetValue(udid, out var entry) &&
                entry.Generation == generation;
    }

    internal bool HasPendingOrUsedAttempts(string udid)
    {
        lock (_gate) return _entries.ContainsKey(udid);
    }

    /// <summary>
    /// Forgets the attempts and cancels a pending one: after a picture
    /// arrived, a manual start or stop, or when the device was unplugged.
    /// </summary>
    internal void Reset(string? udid)
    {
        if (string.IsNullOrWhiteSpace(udid)) return;
        lock (_gate) _entries.Remove(udid);
    }
}
