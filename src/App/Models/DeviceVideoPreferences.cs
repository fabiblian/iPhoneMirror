namespace IPhoneMirror.App.Models;

// Persisted subset of the existing DeviceCaptureState. Both setup and normal
// projection settings continue to edit the same runtime state.
internal sealed record DeviceVideoPreferences(uint Width, uint Height, int FrameRate, DecoderPreference Decoder,
    UsbProjectionMode? UsbMode = null, bool? UsbVideoOnly = null,
    bool? PlayAudio = null, double? Volume = null)
{
    public bool SyncAudioPreview { get; init; }
    public ProjectionAudioBuffer AudioBuffer { get; init; }
    internal bool IsValid => Width <= 8192 && Height <= 8192 && (Width == 0) == (Height == 0) &&
        FrameRate is 24 or 30 or 60 or 120 && Enum.IsDefined(Decoder);
    internal static DeviceVideoPreferences From(DeviceCaptureState state) =>
        new(state.RenderWidth, state.RenderHeight, state.FrameRate, state.DecoderPreference, state.UsbProjectionMode,
            state.UsbVideoOnly, state.PlayAudio, state.Volume)
        { SyncAudioPreview = state.SyncAudioPreview, AudioBuffer = state.AudioBuffer };
    internal void Apply(DeviceCaptureState state)
    {
        // Entries saved before the mode was persisted keep the new default.
        // The retired fixed-size mode (2) migrates to AirPlay, as upstream does.
        if (UsbMode is { } mode)
            state.UsbProjectionMode = Enum.IsDefined(mode) ? mode : UsbProjectionMode.AirPlay;
        if (UsbVideoOnly is { } videoOnly) state.UsbVideoOnly = videoOnly;
        if (PlayAudio is { } playAudio) state.PlayAudio = playAudio;
        if (Volume is { } volume && double.IsFinite(volume) && volume is >= 0 and <= 100)
            state.Volume = volume;
        if (!IsValid) return;
        state.RenderWidth = Width; state.RenderHeight = Height; state.FrameRate = FrameRate; state.DecoderPreference = Decoder;
        state.SyncAudioPreview = SyncAudioPreview;
        state.AudioBuffer = Enum.IsDefined(AudioBuffer) ? AudioBuffer : default;
    }
}
