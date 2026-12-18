using System;
using System.Collections.Generic;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Wraps an <see cref="IMacroBoard"/> and allows for hooks to implement "middle-ware" features.
/// </summary>
public abstract class MacroBoardAdapter : IMacroBoard
{
    private readonly IMacroBoard macroBoard;
    private readonly bool leaveOpen;

    private bool disposed = false;

    /// <summary>
    /// Initializes a new instance of the <see cref="MacroBoardAdapter"/> class.
    /// </summary>
    /// <remarks>
    /// <para>When this instance is disposed, the underlying board is disposed as well.</para>
    /// </remarks>
    /// <param name="macroBoard">The macroBoard that is wrapped.</param>
    protected MacroBoardAdapter(IMacroBoard macroBoard)
        : this(macroBoard, false)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MacroBoardAdapter"/> class.
    /// </summary>
    /// <param name="macroBoard">The macroBoard that is wrapped.</param>
    /// <param name="leaveOpen">When true, the underlying macroBoard will not be disposed with this instance.</param>
    protected MacroBoardAdapter(IMacroBoard macroBoard, bool leaveOpen)
    {
        ArgumentNullException.ThrowIfNull(macroBoard);

        this.macroBoard = macroBoard;
        this.leaveOpen = leaveOpen;

        macroBoard.ConnectionStateChanged += OnConnectionStateChanged;
        macroBoard.KeyStateChanged += OnKeyStateChanged;
        macroBoard.ButtonStateChanged += OnButtonStateChanged;
        macroBoard.DialRotated += OnDialRotated;
        macroBoard.Touched += OnTouched;
    }

    /// <summary>
    /// Finalizes an instance of the <see cref="MacroBoardAdapter"/> class.
    /// </summary>
    ~MacroBoardAdapter()
    {
        Dispose(false);
    }

    /// <inheritdoc/>
    public event EventHandler<KeyEventArgs>? KeyStateChanged;

    /// <inheritdoc/>
    public event EventHandler<ConnectionEventArgs>? ConnectionStateChanged;

    /// <inheritdoc/>
    public event EventHandler<ButtonEventArgs>? ButtonStateChanged;

    /// <inheritdoc/>
    public event EventHandler<DialEventArgs>? DialRotated;

    /// <inheritdoc/>
    public event EventHandler<TouchEventArgs>? Touched;

    /// <inheritdoc/>
    public virtual IKeyLayout Keys => macroBoard.Keys;

    /// <inheritdoc/>
    public virtual IReadOnlyList<DisplayInfo> Displays => macroBoard.Displays;

    /// <inheritdoc/>
    public virtual IReadOnlyList<ButtonInfo> Buttons => macroBoard.Buttons;

    /// <inheritdoc/>
    public virtual IReadOnlyList<DialInfo> Dials => macroBoard.Dials;

    /// <inheritdoc/>
    public virtual IReadOnlyList<TouchSurfaceInfo> TouchSurfaces => macroBoard.TouchSurfaces;

    /// <inheritdoc/>
    public virtual bool IsConnected => macroBoard.IsConnected;

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public virtual void SetBrightness(byte percent)
    {
        macroBoard.SetBrightness(percent);
    }

    /// <inheritdoc/>
    public virtual void SetKeyBitmap(int keyId, KeyBitmap bitmapData)
    {
        macroBoard.SetKeyBitmap(keyId, bitmapData);
    }

    /// <summary>
    /// Sets the image of a display. The display of a key is passed on to <see cref="SetKeyBitmap"/>,
    /// so an adapter that overrides that method sees every key image.
    /// </summary>
    /// <param name="displayId">The index of the display.</param>
    /// <param name="bitmap">The image.</param>
    public virtual void SetDisplayBitmap(int displayId, KeyBitmap bitmap)
    {
        if (displayId >= 0 && displayId < Keys.Count)
        {
            SetKeyBitmap(displayId, bitmap);
        }
        else
        {
            macroBoard.SetDisplayBitmap(displayId, bitmap);
        }
    }

    /// <inheritdoc/>
    public virtual void ShowLogo()
    {
        macroBoard.ShowLogo();
    }

    /// <inheritdoc/>
    public string GetFirmwareVersion()
    {
        return macroBoard.GetFirmwareVersion();
    }

    /// <inheritdoc/>
    public string GetSerialNumber()
    {
        return macroBoard.GetSerialNumber();
    }

    /// <summary>
    /// Virtual KeyStateChanged event handler.
    /// </summary>
    /// <param name="sender">The sender of the original event.</param>
    /// <param name="e">The event arguments.</param>
    protected virtual void OnKeyStateChanged(object? sender, KeyEventArgs e)
    {
        KeyStateChanged?.Invoke(this, e);
    }

    /// <summary>
    /// Virtual ButtonStateChanged event handler.
    /// </summary>
    /// <param name="sender">The sender of the original event.</param>
    /// <param name="e">The event arguments.</param>
    protected virtual void OnButtonStateChanged(object? sender, ButtonEventArgs e)
    {
        ButtonStateChanged?.Invoke(this, e);
    }

    /// <summary>
    /// Virtual DialRotated event handler.
    /// </summary>
    /// <param name="sender">The sender of the original event.</param>
    /// <param name="e">The event arguments.</param>
    protected virtual void OnDialRotated(object? sender, DialEventArgs e)
    {
        DialRotated?.Invoke(this, e);
    }

    /// <summary>
    /// Virtual Touched event handler.
    /// </summary>
    /// <param name="sender">The sender of the original event.</param>
    /// <param name="e">The event arguments.</param>
    protected virtual void OnTouched(object? sender, TouchEventArgs e)
    {
        Touched?.Invoke(this, e);
    }

    /// <summary>
    /// Virtual ConnectionStateChanged event handler.
    /// </summary>
    /// <param name="sender">The sender of the original event.</param>
    /// <param name="e">The event arguments.</param>
    protected virtual void OnConnectionStateChanged(object? sender, ConnectionEventArgs e)
    {
        ConnectionStateChanged?.Invoke(this, e);
    }

    /// <summary>
    /// Protected implementation of Dispose pattern.
    /// </summary>
    /// <param name="disposing">True when called from <see cref="Dispose()"/> and false when called from the finalizer.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposed)
        {
            return;
        }

        if (disposing && !leaveOpen)
        {
            macroBoard?.Dispose();
        }

        disposed = true;
    }
}
