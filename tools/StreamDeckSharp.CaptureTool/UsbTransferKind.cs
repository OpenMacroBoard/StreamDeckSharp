namespace StreamDeckSharp.CaptureTool;

/// <summary>
/// The kinds of USB transfers a Stream Deck uses.
/// </summary>
public enum UsbTransferKind
{
    /// <summary>
    /// A request on the control endpoint that the device answered with data, for example
    /// "get descriptor" or "get feature report".
    /// </summary>
    ControlIn = 0,

    /// <summary>
    /// A request on the control endpoint, with or without data for the device, for example
    /// "set feature report".
    /// </summary>
    ControlOut = 1,

    /// <summary>
    /// Data from the device on an interrupt endpoint: an input report.
    /// </summary>
    InterruptIn = 2,

    /// <summary>
    /// Data for the device on an interrupt endpoint: an output report.
    /// </summary>
    InterruptOut = 3,
}
