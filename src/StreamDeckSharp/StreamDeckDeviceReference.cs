using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals;

namespace StreamDeckSharp;

/// <summary>
/// A device reference pointing to a stream deck.
/// </summary>
public sealed class StreamDeckDeviceReference : IDeviceReference
{
    private readonly StreamDeckOptions options;

    internal StreamDeckDeviceReference(
        string devicePath,
        string deviceName,
        GridKeyLayout keyLayout,
        StreamDeckOptions options
    )
    {
        this.options = options;
        DevicePath = devicePath;
        DeviceName = deviceName;
        Keys = keyLayout;
    }

    /// <summary>
    /// Gets the OSes unique identifier for human interface device.
    /// </summary>
    public string DevicePath { get; }

    /// <inheritdoc/>
    public string DeviceName { get; set; }

    /// <inheritdoc/>
    public IKeyLayout Keys { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return DeviceName;
    }

    /// <inheritdoc/>
    public IMacroBoard Open(bool useWriteCache)
    {
        return StreamDeck.OpenDevice(DevicePath, options with { UseWriteCache = useWriteCache });
    }

    /// <inheritdoc/>
    public IMacroBoard Open()
    {
        return StreamDeck.OpenDevice(DevicePath, options);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return DevicePathIdentity.Of(DevicePath).GetHashCode();
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        if (obj is null)
        {
            return false;
        }

        if (ReferenceEquals(this, obj))
        {
            return true;
        }

        if (obj is not StreamDeckDeviceReference other)
        {
            return false;
        }

        if (!DevicePathIdentity.AreSameDevice(other.DevicePath, DevicePath))
        {
            return false;
        }

        return true;
    }
}
