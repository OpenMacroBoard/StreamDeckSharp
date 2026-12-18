using OpenMacroBoard.SDK;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace OpenMacroBoard.SocketIO.Internals;

internal sealed class SocketIOMacroBoardClient : IMacroBoard
{
    private readonly IPEndPoint ipEndPoint;
    private readonly BoardLayout layout;
    private readonly bool hostKnowsExtraControls;

    private readonly CancellationTokenSource shutdownSource;
    private readonly CancellationToken shutdownToken;

    private readonly ManualResetEventSlim endReadEventLoop = new(false);
    private readonly ManualResetEventSlim endWriteEventLoop = new(false);
    private readonly SemaphoreSlim ensureConnectionLock = new(1, 1);

    private readonly AutoResetEvent writeTrigger = new(false);

    private readonly Lock brightnessSync = new();
    private readonly Lock keyBitmapSync = new();

    private readonly bool[] keyBitmapSendRequested;
    private readonly KeyBitmap[] keyBitmaps;

    private TcpClientBinaryIO? tcpClient = null;

    private bool brightnessSendRequested = false;
    private byte desiredBrightness = 250;
    private bool showLogoRequested = false;

    public SocketIOMacroBoardClient(
        IPEndPoint ipEndPoint,
        BoardLayout layout,
        bool hostKnowsExtraControls
    )
    {
        ArgumentNullException.ThrowIfNull(ipEndPoint);
        ArgumentNullException.ThrowIfNull(layout);

        this.ipEndPoint = ipEndPoint;
        this.layout = layout;
        this.hostKnowsExtraControls = hostKnowsExtraControls;

        // One entry per display. The displays of the keys come first.
        keyBitmapSendRequested = new bool[layout.Displays.Count];
        keyBitmaps = new KeyBitmap[layout.Displays.Count];

        shutdownSource = new CancellationTokenSource();
        shutdownToken = shutdownSource.Token;

        _ = Task.Run(WriteLoopAsync);
        _ = Task.Run(ReadLoopAsync);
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
    public bool IsConnected { get; private set; }

    /// <inheritdoc/>
    public void SetBrightness(byte percent)
    {
        if (percent > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(percent));
        }

        lock (brightnessSync)
        {
            desiredBrightness = percent;
            brightnessSendRequested = true;
        }

        writeTrigger.Set();
    }

    public void SetKeyBitmap(int keyId, KeyBitmap bitmapData)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keyId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(keyId, Keys.Count);

        SetDisplayBitmap(keyId, bitmapData);
    }

    public void SetDisplayBitmap(int displayId, KeyBitmap bitmap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(displayId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(displayId, keyBitmaps.Length);

        lock (keyBitmapSync)
        {
            keyBitmaps[displayId] = bitmap;
            keyBitmapSendRequested[displayId] = true;
        }

        writeTrigger.Set();
    }

    public void ShowLogo()
    {
        showLogoRequested = true;
        writeTrigger.Set();
    }

    public string GetFirmwareVersion()
    {
        return string.Empty;
    }

    public string GetSerialNumber()
    {
        return string.Empty;
    }

    public void Dispose()
    {
        shutdownSource.Cancel();

        ShowLogo();
        writeTrigger.Set();
        endWriteEventLoop.Wait();

        tcpClient?.Dispose();

        endReadEventLoop.Wait();

        endWriteEventLoop.Dispose();
        endReadEventLoop.Dispose();
        shutdownSource.Dispose();
    }

    private void SetConnectionStateAndRaiseEvent(bool connectionState)
    {
        if (IsConnected == connectionState)
        {
            return;
        }

        IsConnected = connectionState;
        ConnectionStateChanged?.Invoke(this, new ConnectionEventArgs(connectionState));
    }

    private async Task RenewTcpClientAsync()
    {
        shutdownToken.ThrowIfCancellationRequested();

        await ensureConnectionLock.WaitAsync();

        try
        {
            while (true)
            {
                shutdownToken.ThrowIfCancellationRequested();

                // if TCP client is good, do nothing.
                if (tcpClient?.Client?.Connected == true)
                {
                    SetConnectionStateAndRaiseEvent(true);
                    return;
                }

                SetConnectionStateAndRaiseEvent(false);

                try
                {
                    // (Re-)connect

                    tcpClient?.Dispose();
                    tcpClient = null;
                    var newClient = await TcpClientBinaryIO.ConnectAsync(ipEndPoint);

                    if (hostKnowsExtraControls)
                    {
                        // Nobody else can write to the new connection before it is published below.
                        await newClient.Writer.WriteAsync((byte)PackageType.Hello);
                    }

                    tcpClient = newClient;

                    SetConnectionStateAndRaiseEvent(tcpClient?.Client?.Connected == true);
                    return;
                }
                catch
                {
                    // we don't want to "die" because of exceptions here.

                    // wait a little bit
                    await Task.Delay(500);
                }
            }
        }
        finally
        {
            ensureConnectionLock.Release();
        }
    }

    [SuppressMessage("Major Code Smell", "S1854:Unused assignments should be removed", Justification = "False positive.")]
    private async Task WriteLoopAsync()
    {
        const int startTimeout = 250;
        const int maxTimout = 10000;

        try
        {
            await RenewTcpClientAsync();
            bool successfulRun = true;

            int timeout = startTimeout;

            void ResetTimeout()
            {
                timeout = startTimeout;
            }

            void IncreaseTimeout()
            {
                timeout *= 2;

                if (timeout > maxTimout)
                {
                    timeout = maxTimout;
                }
            }

            while (true)
            {
                try
                {
                    if (tcpClient is null)
                    {
                        throw new InvalidOperationException("Unexpected state: TcpClient net set up correctly.");
                    }

                    if (successfulRun)
                    {
                        if (shutdownToken.IsCancellationRequested)
                        {
                            return;
                        }

                        // if the last run was successful, wait for another trigger.
                        // if it wasn't don't wait and try to send again.
                        writeTrigger.WaitOne();

                        // Do not exit here. Make sure we add another run before
                        // we dispose (to display the logo, etc.).
                    }

                    successfulRun = false;

                    if (showLogoRequested)
                    {
                        await tcpClient.Writer.WriteAsync((byte)PackageType.ShowLogo);
                        showLogoRequested = false;
                    }

                    // copy the value because it could be set again in another thread.
                    if (brightnessSendRequested)
                    {
                        var sendingBrightness = desiredBrightness;

                        await tcpClient.Writer.WriteAsync((byte)PackageType.SetBrightness);
                        await tcpClient.Writer.WriteAsync(sendingBrightness);

                        lock (brightnessSync)
                        {
                            if (desiredBrightness == sendingBrightness)
                            {
                                brightnessSendRequested = false;
                            }
                        }
                    }

                    // update keys
                    for (int i = 0; i < keyBitmapSendRequested.Length; i++)
                    {
                        if (keyBitmapSendRequested[i])
                        {
                            var sendingBitmap = keyBitmaps[i];

                            // FIX: get rid of array copy.
                            var data = ((IKeyBitmapDataAccess)sendingBitmap).GetData().ToArray();

                            var packageType = i < Keys.Count ? PackageType.SetKeyImage : PackageType.SetDisplayImage;

                            await tcpClient.Writer.WriteAsync((byte)packageType);
                            await tcpClient.Writer.WriteAsync((ushort)i);
                            await tcpClient.Writer.WriteAsync((ushort)sendingBitmap.Width);
                            await tcpClient.Writer.WriteAsync((ushort)sendingBitmap.Height);
                            await tcpClient.Writer.WriteAsync(data.Length);
                            await tcpClient.Writer.WriteAsync(data);

                            lock (keyBitmapSync)
                            {
                                if (keyBitmaps[i] == sendingBitmap)
                                {
                                    keyBitmapSendRequested[i] = false;
                                }
                            }
                        }
                    }

                    successfulRun = true;
                    ResetTimeout();
                }
                catch
                {
                    // catch all, we don't want the write loop to die because of exceptions.

                    if (shutdownToken.IsCancellationRequested)
                    {
                        // if we are shutting down, do not try to reconnect.
                        return;
                    }

                    // something went wrong so we report a disconnect state.
                    IsConnected = false;
                    ConnectionStateChanged?.Invoke(this, new ConnectionEventArgs(false));

                    // wait to cool down
                    await Task.Delay(timeout);

                    // make sure the client is healthy (try to reconnect if needed)
                    await RenewTcpClientAsync();

                    // if there is a problem with the connection we
                    // don't want to spam and back off a little.
                    IncreaseTimeout();
                }
            }
        }
        finally
        {
            endWriteEventLoop.Set();
        }
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (!shutdownToken.IsCancellationRequested)
            {
                try
                {
                    await RenewTcpClientAsync();

                    while (!shutdownToken.IsCancellationRequested)
                    {
                        var packageType = (PackageType)await tcpClient!.Reader.ReadByteAsync(shutdownToken);

                        if (packageType == PackageType.KeyStateChange)
                        {
                            var keyId = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var isDown = await tcpClient.Reader.ReadBooleanAsync(shutdownToken);

                            if (keyId < Keys.Count)
                            {
                                KeyStateChanged?.Invoke(this, new KeyEventArgs(keyId, isDown));
                                ButtonStateChanged?.Invoke(this, new ButtonEventArgs(keyId, isDown));
                            }
                        }
                        else if (packageType == PackageType.ButtonStateChange)
                        {
                            var buttonId = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var isDown = await tcpClient.Reader.ReadBooleanAsync(shutdownToken);

                            if (buttonId >= Keys.Count && buttonId < Buttons.Count)
                            {
                                ButtonStateChanged?.Invoke(this, new ButtonEventArgs(buttonId, isDown));
                            }
                        }
                        else if (packageType == PackageType.DialRotation)
                        {
                            var dialId = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var steps = (int)await tcpClient.Reader.ReadInt16Async(shutdownToken);

                            if (dialId < Dials.Count && steps != 0)
                            {
                                DialRotated?.Invoke(this, new DialEventArgs(dialId, steps, Dials[dialId].StepsPerTurn));
                            }
                        }
                        else if (packageType == PackageType.Touch)
                        {
                            var touchSurfaceId = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var gesture = (TouchGesture)await tcpClient.Reader.ReadByteAsync(shutdownToken);
                            var x = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var y = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var endX = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);
                            var endY = (int)await tcpClient.Reader.ReadUInt16Async(shutdownToken);

                            if (touchSurfaceId < TouchSurfaces.Count && Enum.IsDefined(gesture))
                            {
                                Touched?.Invoke(
                                    this,
                                    new TouchEventArgs(touchSurfaceId, gesture, new OmbPoint(x, y), new OmbPoint(endX, endY))
                                );
                            }
                        }
                    }
                }
                catch (EndOfStreamException)
                {
                    // other end dropped connection
                    // force creating a new client

#pragma warning disable S3966 // Objects should not be disposed more than once
                    tcpClient?.Dispose();
#pragma warning restore S3966
                }
            }
        }
        finally
        {
            endReadEventLoop.Set();
        }
    }
}
