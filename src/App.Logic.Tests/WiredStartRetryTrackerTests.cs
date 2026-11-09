using IPhoneMirror.App.Interop;
using IPhoneMirror.App.Services;

internal static class WiredStartRetryTrackerTests
{
    internal static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static NativeCaptureStatus Failed(CaptureFailureKind kind, CaptureFailureStage stage,
            string message, ulong videoFrames = 0) => new()
        {
            State = CaptureState.Error,
            FailureKind = kind,
            FailureStage = stage,
            ErrorCode = -2105,
            VideoFrames = videoFrames,
            Message = message,
        };

        // The stale session after a pulled cable: endpoint opens, no picture.
        var noFrames = Failed(CaptureFailureKind.NoVideoFrames, CaptureFailureStage.VideoStream,
            "采集失败：QuickTime session established but no video frame arrived within 12 seconds");
        var noPing = Failed(CaptureFailureKind.Timeout, CaptureFailureStage.QuickTimeHandshake,
            "采集失败：QuickTime endpoint opened but iPhone sent no PING; keep the device unlocked");
        Check(WiredStartRetryTracker.IsRetryable(noFrames), "no video frame after the handshake is retried");
        Check(WiredStartRetryTracker.IsRetryable(noPing), "a missing PING is retried");

        Check(!WiredStartRetryTracker.IsRetryable(Failed(CaptureFailureKind.NoVideoFrames,
                CaptureFailureStage.VideoStream, noFrames.Message, videoFrames: 12)),
            "a stream that already showed frames is not a stale handshake");
        Check(!WiredStartRetryTracker.IsRetryable(Failed(CaptureFailureKind.NoVideoFrames,
                CaptureFailureStage.VideoStream, noFrames.Message +
                "; teardown released application resources but could not confirm that the Apple USB device returned to its normal configuration")),
            "no retry when the USB configuration restore is unconfirmed");
        Check(!WiredStartRetryTracker.IsRetryable(Failed(CaptureFailureKind.Driver,
                CaptureFailureStage.VideoStream, "采集失败：QuickTime bulk read: libusb0 error -5")),
            "the unplug itself is not retried");
        Check(!WiredStartRetryTracker.IsRetryable(noFrames with { State = CaptureState.Stopped }),
            "only failed sessions are retried");

        var tracker = new WiredStartRetryTracker();
        const string udid = "00008140-000A1B2C3D4E5F60";
        var delays = new List<TimeSpan>();
        long lastGeneration = 0;
        for (var expected = 1; expected <= WiredStartRetryTracker.MaxAttempts; expected++)
        {
            Check(tracker.TrySchedule(udid, out var attempt, out var delay, out var generation),
                $"attempt {expected} is scheduled");
            Check(attempt == expected, $"attempt number {expected} is reported");
            Check(tracker.IsCurrent(udid, generation), "the newest attempt is current");
            Check(lastGeneration == 0 || !tracker.IsCurrent(udid, lastGeneration),
                "an older attempt is superseded");
            delays.Add(delay);
            lastGeneration = generation;
        }
        Check(delays.SequenceEqual(WiredStartRetryTracker.Delays), "delays follow the schedule");
        Check(delays.Zip(delays.Skip(1)).All(pair => pair.First < pair.Second),
            "each retry waits longer than the one before");
        Check(!tracker.TrySchedule(udid, out _, out _, out _), "attempts are limited");

        tracker.Reset(udid.ToLowerInvariant());
        Check(!tracker.IsCurrent(udid, lastGeneration), "a reset cancels the pending attempt");
        Check(!tracker.HasPendingOrUsedAttempts(udid), "a reset forgets the used attempts");
        Check(tracker.TrySchedule(udid, out var fresh, out _, out _) && fresh == 1,
            "after a reset the first attempt is available again");
        Check(!tracker.TrySchedule(" ", out _, out _, out _), "an empty device id is never scheduled");
    }
}
