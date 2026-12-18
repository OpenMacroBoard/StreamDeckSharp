using OpenMacroBoard.SDK;
using System;

namespace StreamDeckSharp.Internals.HidComDriver;

/// <summary>
/// Receives what a driver reads from an input report of a device.
/// </summary>
[System.Diagnostics.CodeAnalysis.Experimental(StreamDeckSharp.Internals.InternalsDiagnostic.Id, Message = StreamDeckSharp.Internals.InternalsDiagnostic.Message)]
public interface IStreamDeckInputReceiver
{
    /// <summary>
    /// The states of the keys, in the order of the device, followed by the states of other
    /// buttons the device reports with its keys (for example touch sensors).
    /// </summary>
    /// <param name="states">One byte per button, zero for a button that is not pressed. Bytes after the last button are ignored.</param>
    void OnButtonStates(ReadOnlySpan<byte> states);

    /// <summary>
    /// The states of the push buttons of the dials.
    /// </summary>
    /// <param name="states">One byte per dial, zero for a dial that is not pressed. Bytes after the last dial are ignored.</param>
    void OnDialButtonStates(ReadOnlySpan<byte> states);

    /// <summary>
    /// The dials were turned.
    /// </summary>
    /// <param name="steps">One value per dial, positive for clockwise. Values after the last dial are ignored.</param>
    void OnDialRotation(ReadOnlySpan<sbyte> steps);

    /// <summary>
    /// The touch surface of the device was touched.
    /// </summary>
    /// <param name="gesture">The kind of touch.</param>
    /// <param name="position">The position where the touch started.</param>
    /// <param name="endPosition">The position where the touch ended.</param>
    void OnTouch(TouchGesture gesture, OmbPoint position, OmbPoint endPosition);
}
