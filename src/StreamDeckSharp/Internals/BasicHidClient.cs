using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals.HidComDriver;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace StreamDeckSharp.Internals;

internal class BasicHidClient : IMacroBoard, IStreamDeckInputReceiver
{
    private readonly BoardLayout layout;
    private readonly byte[] buttonStates;
    private readonly Lock disposeLock = new();

    public BasicHidClient(
        IStreamDeckHid deckHid,
        BoardLayout layout,
        IStreamDeckHidComDriver hidComDriver,
        IJpegEncoder jpegEncoder
    )
    {
        this.layout = layout;

        JpegEncoder = jpegEncoder;
        DeckHid = deckHid;

        deckHid.ConnectionStateChanged += (_, e) => ConnectionStateChanged?.Invoke(this, e);
        deckHid.ReportReceived += DeckHid_ReportReceived;

        HidComDriver = hidComDriver;
        Buffer = new byte[deckHid.OutputReportLength];
        buttonStates = new byte[layout.Buttons.Count];
    }

    public event EventHandler<KeyEventArgs>? KeyStateChanged;
    public event EventHandler<ButtonEventArgs>? ButtonStateChanged;
    public event EventHandler<DialEventArgs>? DialRotated;
    public event EventHandler<TouchEventArgs>? Touched;
    public event EventHandler<ConnectionEventArgs>? ConnectionStateChanged;

    public IKeyLayout Keys => layout.Keys;
    public IReadOnlyList<DisplayInfo> Displays => layout.Displays;
    public IReadOnlyList<ButtonInfo> Buttons => layout.Buttons;
    public IReadOnlyList<DialInfo> Dials => layout.Dials;
    public IReadOnlyList<TouchSurfaceInfo> TouchSurfaces => layout.TouchSurfaces;
    public bool IsDisposed { get; private set; }
    public bool IsConnected => DeckHid.IsConnected;

    protected IStreamDeckHid DeckHid { get; }
    protected IStreamDeckHidComDriver HidComDriver { get; }
    protected IJpegEncoder JpegEncoder { get; }
    protected byte[] Buffer { get; }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    public string GetFirmwareVersion()
    {
        return ReadFeatureString(ChooseFirmwareVersionFeatureId(), HidComDriver.FirmwareVersionReportSkip) ?? string.Empty;
    }

    public string GetSerialNumber()
    {
        return ReadFeatureString(HidComDriver.SerialNumberFeatureId, HidComDriver.SerialNumberReportSkip) ?? string.Empty;
    }

    public void SetBrightness(byte percent)
    {
        ThrowIfAlreadyDisposed();
        DeckHid.WriteFeature(HidComDriver.GetBrightnessMessage(percent));
    }

    public void SetKeyBitmap(int keyId, KeyBitmap bitmapData)
    {
        // Convert before the range check of the mapper, so a wrong key ID is reported as such.
        ArgumentOutOfRangeException.ThrowIfNegative(keyId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(keyId, Keys.Count);

        var hardwareKeyId = HidComDriver.KeyIdMapper.ExtKeyIdToHardwareKeyId(keyId);
        var payload = HidComDriver.GeneratePayload(bitmapData, JpegEncoder);

        SendPayload(hardwareKeyId, payload);
    }

    public void SetDisplayBitmap(int displayId, KeyBitmap bitmap)
    {
        if (displayId >= 0 && displayId < Keys.Count)
        {
            SetKeyBitmap(displayId, bitmap);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(displayId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(displayId, layout.Displays.Count);

        var payload = HidComDriver.GenerateDisplayPayload(displayId - Keys.Count, bitmap, JpegEncoder);

        // The displays after the keys keep their index: it can not collide with the key IDs
        // of the device, which are all smaller.
        SendPayload(displayId, payload);
    }

    public void ShowLogo()
    {
        ThrowIfAlreadyDisposed();
        ShowLogoWithoutDisposeVerification();
    }

    void IStreamDeckInputReceiver.OnButtonStates(ReadOnlySpan<byte> states)
    {
        var keyCount = Keys.Count;
        var buttonCount = Math.Min(states.Length, layout.Buttons.Count - layout.Dials.Count);

        for (var i = 0; i < buttonCount; i++)
        {
            // Only the keys can be numbered differently on the device.
            var buttonId = i < keyCount ? HidComDriver.KeyIdMapper.HardwareKeyIdToExtKeyId(i) : i;
            UpdateButtonState(buttonId, states[i]);
        }
    }

    void IStreamDeckInputReceiver.OnDialButtonStates(ReadOnlySpan<byte> states)
    {
        var dialCount = Math.Min(states.Length, layout.Dials.Count);

        for (var i = 0; i < dialCount; i++)
        {
            var button = layout.Dials[i].Button;

            if (button is not null)
            {
                UpdateButtonState(button.Id, states[i]);
            }
        }
    }

    void IStreamDeckInputReceiver.OnDialRotation(ReadOnlySpan<sbyte> steps)
    {
        var dialCount = Math.Min(steps.Length, layout.Dials.Count);

        for (var i = 0; i < dialCount; i++)
        {
            if (steps[i] != 0)
            {
                DialRotated?.Invoke(this, new DialEventArgs(i, steps[i], layout.Dials[i].StepsPerTurn));
            }
        }
    }

    void IStreamDeckInputReceiver.OnTouch(TouchGesture gesture, OmbPoint position, OmbPoint endPosition)
    {
        if (layout.TouchSurfaces.Count > 0)
        {
            Touched?.Invoke(this, new TouchEventArgs(0, gesture, position, endPosition));
        }
    }

    /// <summary>
    /// Sends the payload of a display to the device: for a key with the key ID of the device,
    /// for another display with its index in <see cref="Displays"/>.
    /// </summary>
    protected virtual void SendPayload(int hardwareDisplayId, byte[] payload)
    {
        WritePayload(hardwareDisplayId, payload);
    }

    protected void WritePayload(int hardwareDisplayId, byte[] payload)
    {
        if (hardwareDisplayId >= Keys.Count)
        {
            foreach (var message in HidComDriver.GetDisplayMessages(hardwareDisplayId - Keys.Count, payload, Buffer))
            {
                if (message.IsFeatureReport)
                {
                    DeckHid.WriteFeature(message.Data);
                }
                else
                {
                    DeckHid.WriteReport(message.Data);
                }
            }

            return;
        }

        var reports = OutputReportSplitter.Split(
            payload,
            Buffer,
            HidComDriver.ReportSize,
            HidComDriver.HeaderSize,
            hardwareDisplayId,
            HidComDriver.PrepareDataForTransmission
        );

        foreach (var report in reports)
        {
            DeckHid.WriteReport(report);
        }
    }

    protected virtual void Shutdown()
    {
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (disposeLock)
            {
                if (IsDisposed)
                {
                    return;
                }

                IsDisposed = true;
            }

            Shutdown();

            // Sleep to let the stream deck catch up.
            // Without this Sleep() the stream deck might set a key image after the logo was shown.
            // I've no idea why it's sometimes executed out of order even though the write is synchronized.
            Thread.Sleep(50);

            ShowLogoWithoutDisposeVerification();

            DeckHid.Dispose();
        }
    }

    protected void ThrowIfAlreadyDisposed()
    {
        if (IsDisposed)
        {
            throw new ObjectDisposedException(nameof(BasicHidClient));
        }
    }

    /// <summary>
    /// The first feature report for the firmware version that the device says it has. If the
    /// device does not tell which reports it has, the one the driver names first.
    /// </summary>
    private byte ChooseFirmwareVersionFeatureId()
    {
        var first = HidComDriver.FirmwareVersionFeatureId;

        return HidComDriver.FirmwareVersionFallbackFeatureIds
            .Prepend(first)
            .Where(id => DeckHid.HasFeatureReport(id) == true)
            .DefaultIfEmpty(first)
            .First();
    }

    private string? ReadFeatureString(byte featureId, int skipBytes)
    {
        if (!DeckHid.ReadFeatureData(featureId, out var featureData))
        {
#pragma warning disable AV1135 // Do not return null for strings, collections or tasks
            return null;
#pragma warning restore AV1135
        }

        return Encoding.UTF8.GetString(featureData, skipBytes, featureData.Length - skipBytes).Trim('\0');
    }

    private void DeckHid_ReportReceived(object? sender, ReportReceivedEventArgs e)
    {
        HidComDriver.ReadInputReport(e.ReportData, this);
    }

    private void UpdateButtonState(int buttonId, byte newState)
    {
        if (buttonStates[buttonId] == newState)
        {
            return;
        }

        var isDown = newState != 0;

        if (buttonId < Keys.Count)
        {
            KeyStateChanged?.Invoke(this, new KeyEventArgs(buttonId, isDown));
        }

        ButtonStateChanged?.Invoke(this, new ButtonEventArgs(buttonId, isDown));
        buttonStates[buttonId] = newState;
    }

    private void ShowLogoWithoutDisposeVerification()
    {
        DeckHid.WriteFeature(HidComDriver.GetLogoMessage());
    }
}
