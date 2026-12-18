using OpenMacroBoard.SDK.Internals;
using System;
using System.Collections.Generic;

namespace OpenMacroBoard.SDK;

/// <summary>
/// An interface that allows you to interact with (LCD) macro boards
/// </summary>
/// <remarks>
/// <para>
/// A board is described by four lists: <see cref="Displays"/> (everything that shows an image),
/// <see cref="Buttons"/> (everything that can be pressed), <see cref="Dials"/> and
/// <see cref="TouchSurfaces"/>. A list is empty if the board has no such part.
/// </para>
/// <para>
/// <see cref="Keys"/> are the buttons that have their own display, arranged in a grid. Every key
/// is in <see cref="Buttons"/> and in <see cref="Displays"/>, with the index of the key in both.
/// </para>
/// <para>
/// The members for displays, buttons, dials and touch have default implementations for a board
/// that only has keys, so such a board only needs to implement the members for keys.
/// </para>
/// </remarks>
public interface IMacroBoard : IDisposable
{
    /// <summary>
    /// Is raised when a key is pressed
    /// </summary>
    event EventHandler<KeyEventArgs> KeyStateChanged;

    /// <summary>
    /// Is raised when a button is pressed or released. This includes the keys (in addition
    /// to <see cref="KeyStateChanged"/>) and the push function of dials.
    /// </summary>
    event EventHandler<ButtonEventArgs> ButtonStateChanged
    {
        add => KeyOnlyBoardDefaults.For(this).ButtonStateChanged += value;
        remove => KeyOnlyBoardDefaults.For(this).ButtonStateChanged -= value;
    }

    /// <summary>
    /// Is raised when a dial is turned.
    /// </summary>
    event EventHandler<DialEventArgs> DialRotated
    {
        add => KeyOnlyBoardDefaults.IgnoreHandler(value);
        remove => KeyOnlyBoardDefaults.IgnoreHandler(value);
    }

    /// <summary>
    /// Is raised when a touch surface is touched.
    /// </summary>
    event EventHandler<TouchEventArgs> Touched
    {
        add => KeyOnlyBoardDefaults.IgnoreHandler(value);
        remove => KeyOnlyBoardDefaults.IgnoreHandler(value);
    }

    /// <summary>
    /// Is raised when the MarcoBoard is being disconnected or connected
    /// </summary>
    event EventHandler<ConnectionEventArgs> ConnectionStateChanged;

    /// <summary>
    /// Informations about the keys and their position
    /// </summary>
    IKeyLayout Keys { get; }

    /// <summary>
    /// Gets everything on the board that can show an image: the displays of the keys first
    /// (with the index of the key), then other screens and lights.
    /// </summary>
    IReadOnlyList<DisplayInfo> Displays => KeyOnlyBoardDefaults.For(this).Layout.Displays;

    /// <summary>
    /// Gets everything on the board that can be pressed: the keys first (with the index of the
    /// key), then other buttons, for example the push function of a dial.
    /// </summary>
    IReadOnlyList<ButtonInfo> Buttons => KeyOnlyBoardDefaults.For(this).Layout.Buttons;

    /// <summary>
    /// Gets the dials of the board. The list is empty if the board has none.
    /// </summary>
    IReadOnlyList<DialInfo> Dials => KeyOnlyBoardDefaults.For(this).Layout.Dials;

    /// <summary>
    /// Gets the touch surfaces of the board. The list is empty if the board has none.
    /// </summary>
    IReadOnlyList<TouchSurfaceInfo> TouchSurfaces => KeyOnlyBoardDefaults.For(this).Layout.TouchSurfaces;

    /// <summary>
    /// Gets a value indicating whether the MarcoBoard is connected.
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// Sets the brightness for this <see cref="IMacroBoard"/>
    /// </summary>
    /// <param name="percent">Brightness in percent (0 - 100)</param>
    /// <remarks>
    /// <para>
    /// The brightness on the device is controlled with PWM (https://en.wikipedia.org/wiki/Pulse-width_modulation).
    /// This results in a non-linear correlation between set percentage and perceived brightness.
    /// </para>
    /// <para>
    /// In a nutshell: changing from 10 - 30 results in a bigger change than 80 - 100 (barely visible change)
    /// This effect should be compensated outside this library
    /// </para>
    /// </remarks>
    void SetBrightness(byte percent);

    /// <summary>
    /// Sets a background image for a given key
    /// </summary>
    /// <param name="keyId">Specifies which key the image will be applied on</param>
    /// <param name="bitmapData">Bitmap. The key will be painted black if this value is null.</param>
    void SetKeyBitmap(int keyId, KeyBitmap bitmapData);

    /// <summary>
    /// Sets the image of a display. For the display of a key this is the same as <see cref="SetKeyBitmap"/>.
    /// </summary>
    /// <param name="displayId">The index of the display in <see cref="Displays"/>.</param>
    /// <param name="bitmap">The image. It is scaled to the size of the display.</param>
    void SetDisplayBitmap(int displayId, KeyBitmap bitmap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(displayId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(displayId, Keys.Count);

        SetKeyBitmap(displayId, bitmap);
    }

    /// <summary>
    /// Shows the standby logo (full-screen)
    /// </summary>
    void ShowLogo();

    /// <summary>
    /// Gets the firmware version.
    /// </summary>
    /// <returns>
    /// Returns the firmware version
    /// or <see cref="string.Empty"/> if the device doesn't have a firmware.
    /// </returns>
    string GetFirmwareVersion();

    /// <summary>
    /// Gets the serial number.
    /// </summary>
    /// <returns>
    /// Returns the serial number
    /// or <see cref="string.Empty"/> if the device doesn't have a serial number.
    /// </returns>
    string GetSerialNumber();
}
