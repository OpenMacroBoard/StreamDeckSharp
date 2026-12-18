using System;
using System.Collections.Generic;
using System.Threading;

namespace OpenMacroBoard.SDK;

/// <summary>
/// A macro board that only exists in memory. It remembers what an application does with it
/// (images, brightness) and lets code press its keys and buttons, turn its dials and touch it.
/// </summary>
/// <remarks>
/// <para>
/// Use it to test an application without a device: pass it wherever an <see cref="IMacroBoard"/>
/// is expected, press keys with <see cref="SetKeyState"/> and check the result with
/// <see cref="GetKeyBitmap"/>, <see cref="Brightness"/> and <see cref="IsLogoShown"/>.
/// It can also be the model behind a board that is drawn on screen.
/// </para>
/// <para>
/// Like a device, it starts with its logo shown, and it ignores what is sent to it while it is
/// not connected (see <see cref="IsConnected"/>).
/// </para>
/// <para>
/// All members are thread-safe. The events are raised while an internal lock is held, so
/// handlers see the changes in the order they happened, and they must return quickly.
/// </para>
/// </remarks>
public sealed class InMemoryMacroBoard : IMacroBoard
{
    private readonly Lock gate = new();
    private readonly BoardLayout layout;
    private readonly KeyBitmap[] displayBitmaps;
    private readonly bool[] buttonStates;

    private bool isConnected = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="InMemoryMacroBoard"/> class.
    /// </summary>
    /// <param name="keys">The keys of the board, for example a <see cref="GridKeyLayout"/>.</param>
    public InMemoryMacroBoard(IKeyLayout keys)
        : this(BoardLayout.FromKeys(keys))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InMemoryMacroBoard"/> class for a board
    /// that has more than keys.
    /// </summary>
    /// <param name="layout">Everything the board has, see <see cref="BoardLayoutBuilder"/>.</param>
    public InMemoryMacroBoard(BoardLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        this.layout = layout;
        displayBitmaps = new KeyBitmap[layout.Displays.Count];
        buttonStates = new bool[layout.Buttons.Count];

        Array.Fill(displayBitmaps, KeyBitmap.Black);
    }

    /// <inheritdoc/>
    public event EventHandler<KeyEventArgs>? KeyStateChanged;

    /// <inheritdoc/>
    public event EventHandler<ButtonEventArgs>? ButtonStateChanged;

    /// <inheritdoc/>
    public event EventHandler<DialEventArgs>? DialRotated;

    /// <inheritdoc/>
    public event EventHandler<TouchEventArgs>? Touched;

    /// <inheritdoc/>
    public event EventHandler<ConnectionEventArgs>? ConnectionStateChanged;

    /// <summary>
    /// Is raised after the image of a key was set, also if the same image was set again.
    /// </summary>
    public event EventHandler<KeyBitmapChangedEventArgs>? KeyBitmapChanged;

    /// <summary>
    /// Is raised after the image of a display was set, also if the same image was set again.
    /// For the display of a key it is raised in addition to <see cref="KeyBitmapChanged"/>.
    /// </summary>
    public event EventHandler<DisplayBitmapChangedEventArgs>? DisplayBitmapChanged;

    /// <summary>
    /// Is raised after the brightness was set, also if the same value was set again.
    /// </summary>
    public event EventHandler? BrightnessChanged;

    /// <inheritdoc/>
    public IKeyLayout Keys => layout.Keys;

    /// <inheritdoc/>
    public IReadOnlyList<DisplayInfo> Displays => layout.Displays;

    /// <inheritdoc/>
    public IReadOnlyList<ButtonInfo> Buttons => layout.Buttons;

    /// <inheritdoc/>
    public IReadOnlyList<DialInfo> Dials => layout.Dials;

    /// <inheritdoc/>
    public IReadOnlyList<TouchSurfaceInfo> TouchSurfaces => layout.TouchSurfaces;

    /// <summary>
    /// Gets or sets a value indicating whether the board is connected. Set it to simulate
    /// that the device is unplugged or plugged in again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// While the board is not connected, images, brightness and input (keys, buttons, dials,
    /// touch) are ignored. Disconnecting releases all buttons without raising an event, and
    /// connecting again shows the logo, like a device that was plugged in.
    /// </para>
    /// </remarks>
    public bool IsConnected
    {
        get
        {
            lock (gate)
            {
                return isConnected;
            }
        }

        set
        {
            lock (gate)
            {
                if (value == isConnected)
                {
                    return;
                }

                isConnected = value;

                if (value)
                {
                    ShowLogoCore();
                }
                else
                {
                    Array.Clear(buttonStates);
                }

                ConnectionStateChanged?.Invoke(this, new ConnectionEventArgs(value));
            }
        }
    }

    /// <summary>
    /// Gets the brightness in percent (0 to 100) that was set last. It starts at 100.
    /// </summary>
    public byte Brightness
    {
        get
        {
            lock (gate)
            {
                return field;
            }
        }

        private set;
    }

    = 100;

    /// <summary>
    /// Gets a value indicating whether the board shows its logo: at the start and after
    /// <see cref="ShowLogo"/>, until the first image is set.
    /// </summary>
    public bool IsLogoShown
    {
        get
        {
            lock (gate)
            {
                return field;
            }
        }

        private set;
    }

    = true;

    /// <summary>
    /// Gets a value indicating whether <see cref="Dispose"/> was called.
    /// </summary>
    public bool IsDisposed
    {
        get
        {
            lock (gate)
            {
                return field;
            }
        }

        private set;
    }

    /// <summary>
    /// Gets the firmware version <see cref="GetFirmwareVersion"/> returns. It is empty by default.
    /// </summary>
    public string FirmwareVersion { get; init; } = string.Empty;

    /// <summary>
    /// Gets the serial number <see cref="GetSerialNumber"/> returns. It is empty by default.
    /// </summary>
    public string SerialNumber { get; init; } = string.Empty;

    /// <summary>
    /// Sets the brightness. Values above 100 count as 100.
    /// </summary>
    /// <param name="percent">Brightness in percent (0 - 100)</param>
    public void SetBrightness(byte percent)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);

            if (!isConnected)
            {
                return;
            }

            Brightness = Math.Min(percent, (byte)100);
            BrightnessChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc/>
    public void SetKeyBitmap(int keyId, KeyBitmap bitmapData)
    {
        ThrowIfNoKey(keyId);
        SetDisplayBitmap(keyId, bitmapData);
    }

    /// <inheritdoc/>
    public void SetDisplayBitmap(int displayId, KeyBitmap bitmap)
    {
        ThrowIfNotIn(displayId, displayBitmaps.Length, nameof(displayId));

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);

            if (!isConnected)
            {
                return;
            }

            IsLogoShown = false;
            displayBitmaps[displayId] = bitmap ?? KeyBitmap.Black;
            RaiseBitmapChanged(displayId);
        }
    }

    /// <summary>
    /// Shows the logo. This board has no logo image: all displays become black and
    /// <see cref="IsLogoShown"/> is <see langword="true"/> until the next image is set.
    /// </summary>
    public void ShowLogo()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);

            if (!isConnected)
            {
                return;
            }

            ShowLogoCore();
        }
    }

    /// <inheritdoc/>
    public string GetFirmwareVersion()
    {
        return FirmwareVersion;
    }

    /// <inheritdoc/>
    public string GetSerialNumber()
    {
        return SerialNumber;
    }

    /// <summary>
    /// Gets the image a key shows: the one that was set last, in the size it was set with.
    /// A key that never got an image, or that is covered by the logo, is black.
    /// </summary>
    /// <param name="keyId">The index of the key.</param>
    /// <returns>The image of the key.</returns>
    public KeyBitmap GetKeyBitmap(int keyId)
    {
        ThrowIfNoKey(keyId);

        lock (gate)
        {
            return displayBitmaps[keyId];
        }
    }

    /// <summary>
    /// Gets the image a display shows: the one that was set last, in the size it was set with.
    /// A display that never got an image, or that is covered by the logo, is black.
    /// </summary>
    /// <param name="displayId">The index of the display.</param>
    /// <returns>The image of the display.</returns>
    public KeyBitmap GetDisplayBitmap(int displayId)
    {
        ThrowIfNotIn(displayId, displayBitmaps.Length, nameof(displayId));

        lock (gate)
        {
            return displayBitmaps[displayId];
        }
    }

    /// <summary>
    /// Gets a value indicating whether a key is held down at the moment.
    /// </summary>
    /// <param name="keyId">The index of the key.</param>
    /// <returns><see langword="true"/> if the key is down.</returns>
    public bool IsKeyDown(int keyId)
    {
        ThrowIfNoKey(keyId);

        lock (gate)
        {
            return buttonStates[keyId];
        }
    }

    /// <summary>
    /// Gets a value indicating whether a button is held down at the moment.
    /// </summary>
    /// <param name="buttonId">The index of the button.</param>
    /// <returns><see langword="true"/> if the button is down.</returns>
    public bool IsButtonDown(int buttonId)
    {
        ThrowIfNotIn(buttonId, buttonStates.Length, nameof(buttonId));

        lock (gate)
        {
            return buttonStates[buttonId];
        }
    }

    /// <summary>
    /// Presses or releases a key, like a finger on the device. Raises
    /// <see cref="KeyStateChanged"/> and <see cref="ButtonStateChanged"/> if that changes the
    /// state of the key.
    /// </summary>
    /// <param name="keyId">The index of the key.</param>
    /// <param name="isDown"><see langword="true"/> to press the key, <see langword="false"/> to release it.</param>
    public void SetKeyState(int keyId, bool isDown)
    {
        ThrowIfNoKey(keyId);
        SetButtonState(keyId, isDown);
    }

    /// <summary>
    /// Presses or releases a button, like a finger on the device. Raises
    /// <see cref="ButtonStateChanged"/> (and for a key <see cref="KeyStateChanged"/> first) if
    /// that changes the state of the button.
    /// </summary>
    /// <param name="buttonId">The index of the button.</param>
    /// <param name="isDown"><see langword="true"/> to press the button, <see langword="false"/> to release it.</param>
    public void SetButtonState(int buttonId, bool isDown)
    {
        ThrowIfNotIn(buttonId, buttonStates.Length, nameof(buttonId));

        lock (gate)
        {
            if (IsDisposed || !isConnected || buttonStates[buttonId] == isDown)
            {
                return;
            }

            buttonStates[buttonId] = isDown;

            if (buttonId < layout.Keys.Count)
            {
                KeyStateChanged?.Invoke(this, new KeyEventArgs(buttonId, isDown));
            }

            ButtonStateChanged?.Invoke(this, new ButtonEventArgs(buttonId, isDown));
        }
    }

    /// <summary>
    /// Turns a dial, like a hand on the device, and raises <see cref="DialRotated"/>.
    /// </summary>
    /// <param name="dialId">The index of the dial.</param>
    /// <param name="steps">The number of steps, positive for clockwise. Zero does nothing.</param>
    public void RotateDial(int dialId, int steps)
    {
        ThrowIfNotIn(dialId, layout.Dials.Count, nameof(dialId));

        lock (gate)
        {
            if (IsDisposed || !isConnected || steps == 0)
            {
                return;
            }

            DialRotated?.Invoke(this, new DialEventArgs(dialId, steps, layout.Dials[dialId].StepsPerTurn));
        }
    }

    /// <summary>
    /// Touches a touch surface at one position, like a finger on the device, and raises <see cref="Touched"/>.
    /// </summary>
    /// <param name="touchSurfaceId">The index of the touch surface.</param>
    /// <param name="gesture">The kind of touch.</param>
    /// <param name="position">The position of the touch.</param>
    public void Touch(int touchSurfaceId, TouchGesture gesture, OmbPoint position)
    {
        Touch(touchSurfaceId, gesture, position, position);
    }

    /// <summary>
    /// Touches a touch surface, like a finger on the device, and raises <see cref="Touched"/>.
    /// </summary>
    /// <param name="touchSurfaceId">The index of the touch surface.</param>
    /// <param name="gesture">The kind of touch.</param>
    /// <param name="position">The position where the touch starts.</param>
    /// <param name="endPosition">The position where the touch ends.</param>
    public void Touch(int touchSurfaceId, TouchGesture gesture, OmbPoint position, OmbPoint endPosition)
    {
        ThrowIfNotIn(touchSurfaceId, layout.TouchSurfaces.Count, nameof(touchSurfaceId));

        var size = layout.TouchSurfaces[touchSurfaceId].Size;
        ThrowIfNotOn(position, size, nameof(position));
        ThrowIfNotOn(endPosition, size, nameof(endPosition));

        lock (gate)
        {
            if (IsDisposed || !isConnected)
            {
                return;
            }

            Touched?.Invoke(this, new TouchEventArgs(touchSurfaceId, gesture, position, endPosition));
        }
    }

    /// <summary>
    /// Marks the board as disposed (see <see cref="IsDisposed"/>). Calling it again does nothing.
    /// Afterwards the methods that send something to the board throw <see cref="ObjectDisposedException"/>.
    /// </summary>
    public void Dispose()
    {
        lock (gate)
        {
            IsDisposed = true;
        }
    }

    private static void ThrowIfNotIn(int index, int count, string parameterName)
    {
        if (index < 0 || index >= count)
        {
            throw new ArgumentOutOfRangeException(parameterName);
        }
    }

    private static void ThrowIfNotOn(OmbPoint position, OmbSize size, string parameterName)
    {
        if (position.X < 0 || position.Y < 0 || position.X >= size.Width || position.Y >= size.Height)
        {
            throw new ArgumentOutOfRangeException(parameterName, "The position is outside of the touch surface.");
        }
    }

    private void ShowLogoCore()
    {
        IsLogoShown = true;

        for (var displayId = 0; displayId < displayBitmaps.Length; displayId++)
        {
            displayBitmaps[displayId] = KeyBitmap.Black;
            RaiseBitmapChanged(displayId);
        }
    }

    private void RaiseBitmapChanged(int displayId)
    {
        if (displayId < layout.Keys.Count)
        {
            KeyBitmapChanged?.Invoke(this, new KeyBitmapChangedEventArgs(displayId));
        }

        DisplayBitmapChanged?.Invoke(this, new DisplayBitmapChangedEventArgs(displayId));
    }

    private void ThrowIfNoKey(int keyId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keyId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(keyId, layout.Keys.Count);
    }
}
