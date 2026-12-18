using System;

namespace StreamDeckSharp.Internals.HidComDriver;

/// <summary>
/// A message a driver wants to send to the device.
/// </summary>
[System.Diagnostics.CodeAnalysis.Experimental(StreamDeckSharp.Internals.InternalsDiagnostic.Id, Message = StreamDeckSharp.Internals.InternalsDiagnostic.Message)]
public readonly struct StreamDeckHidMessage : IEquatable<StreamDeckHidMessage>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StreamDeckHidMessage"/> struct.
    /// </summary>
    /// <param name="isFeatureReport"><see langword="true"/> for a feature report, <see langword="false"/> for an output report.</param>
    /// <param name="data">The bytes of the report, starting with the report ID.</param>
    public StreamDeckHidMessage(bool isFeatureReport, byte[] data)
    {
        IsFeatureReport = isFeatureReport;
        Data = data;
    }

    /// <summary>
    /// Gets a value indicating whether this is a feature report (<see langword="true"/>) or an output report.
    /// </summary>
    public bool IsFeatureReport { get; }

    /// <summary>
    /// Gets the bytes of the report, starting with the report ID.
    /// </summary>
#pragma warning disable CA1819 // Properties should not return arrays (the reports are sent as arrays)
    public byte[] Data { get; }
#pragma warning restore CA1819

    /// <summary>
    /// Compares two messages.
    /// </summary>
    public static bool operator ==(StreamDeckHidMessage left, StreamDeckHidMessage right)
    {
        return left.Equals(right);
    }

    /// <summary>
    /// Compares two messages.
    /// </summary>
    public static bool operator !=(StreamDeckHidMessage left, StreamDeckHidMessage right)
    {
        return !left.Equals(right);
    }

    /// <inheritdoc/>
    public bool Equals(StreamDeckHidMessage other)
    {
        return IsFeatureReport == other.IsFeatureReport && ReferenceEquals(Data, other.Data);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is StreamDeckHidMessage other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(IsFeatureReport, Data);
    }
}
