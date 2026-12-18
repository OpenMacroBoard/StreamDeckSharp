namespace OpenMacroBoard.SocketIO.Internals;

internal enum PackageType : byte
{
    Reserved0 = 0x00,
    Reserved1 = 0x01,
    Reserved2 = 0x02,

    /// <summary>
    /// [0x03] [keyId : UInt16] [is_down : byte|bool]
    /// </summary>
    KeyStateChange = 0x03,          // out ---->

    /// <summary>
    /// [0x04] [keyId : UInt16] [img_width : UInt16] [img_height : UInt16] [data_length : int] [data : byte[]]
    /// </summary>
    SetKeyImage = 0x04,             // in  <----

    /// <summary>
    /// [0x05] [percent_brightness (0-100) : byte]
    /// </summary>
    SetBrightness = 0x05,           // in  <----

    /// <summary>
    /// [0x08]
    /// </summary>
    ShowLogo = 0x06,                // in  <----

    // The packages below exist since version 2 of the meta structure.

    /// <summary>
    /// [0x07]
    /// The client understands the packages for buttons, dials and touches. A host only sends
    /// them after it got this package, so older clients never see them. It has no payload,
    /// because older hosts skip package types they do not know one byte at a time.
    /// </summary>
    Hello = 0x07,                   // in  <----

    /// <summary>
    /// [0x08] [displayId : UInt16] [img_width : UInt16] [img_height : UInt16] [data_length : int] [data : byte[]]
    /// For a display that is not the display of a key.
    /// </summary>
    SetDisplayImage = 0x08,         // in  <----

    /// <summary>
    /// [0x09] [buttonId : UInt16] [is_down : byte|bool]
    /// For a button that is not a key.
    /// </summary>
    ButtonStateChange = 0x09,       // out ---->

    /// <summary>
    /// [0x0A] [dialId : UInt16] [steps : Int16]
    /// </summary>
    DialRotation = 0x0A,            // out ---->

    /// <summary>
    /// [0x0B] [touchSurfaceId : UInt16] [gesture : byte] [x : UInt16] [y : UInt16] [end_x : UInt16] [end_y : UInt16]
    /// </summary>
    Touch = 0x0B,                   // out ---->
}
