using OpenMacroBoard.SDK;
using Overby.Extensions.AsyncBinaryReaderWriter;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenMacroBoard.SocketIO.Internals;

internal sealed class ClientConnectionHandler : IDisposable
{
    private readonly IMacroBoard board;
    private readonly TcpClient client;
    private readonly CancellationToken cancellationToken;
    private readonly ConcurrentQueue<byte[]> outgoingPackages = new();
    private readonly AutoResetEvent keyUpdateEvent = new(false);

    /// <summary>
    /// Set when the client said hello: it understands the packages for buttons, dials and touches.
    /// </summary>
    private volatile bool clientKnowsExtraControls;

    public ClientConnectionHandler(
        IMacroBoard board,
        TcpClient client,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(client);

        this.board = board;
        this.client = client;
        this.cancellationToken = cancellationToken;

        this.board.ButtonStateChanged += Board_ButtonStateChanged;
        this.board.DialRotated += Board_DialRotated;
        this.board.Touched += Board_Touched;

        this.cancellationToken.Register(() =>
        {
            try
            {
                keyUpdateEvent.Set();
            }
            catch (ObjectDisposedException)
            {
                // we don't care about that exception.
            }
        });
    }

    public async Task HandleConnectionAsync()
    {
        try
        {
            var incommingTrafficTask = HandleIncommingTrafficAsync();
            var outgoingTraffic = HandleOutGoingTrafficAsync();

            await Task.WhenAll(incommingTrafficTask, outgoingTraffic);
        }
        catch (OperationCanceledException)
        {
            // Happens when we are shutting down
        }
        finally
        {
            board.ButtonStateChanged -= Board_ButtonStateChanged;
            board.DialRotated -= Board_DialRotated;
            board.Touched -= Board_Touched;
            client.Dispose();
            keyUpdateEvent.Dispose();
        }
    }

    public void Dispose()
    {
        keyUpdateEvent.Dispose();
    }

    private static void WriteUInt16(byte[] package, int offset, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(package.AsSpan(offset), (ushort)value);
    }

    private void Board_ButtonStateChanged(object? sender, ButtonEventArgs e)
    {
        // A key is a button too. Keys keep their own package, so older clients understand it.
        var isKey = e.Button < board.Keys.Count;

        if (!isKey && !clientKnowsExtraControls)
        {
            return;
        }

        var package = new byte[4];
        package[0] = (byte)(isKey ? PackageType.KeyStateChange : PackageType.ButtonStateChange);
        WriteUInt16(package, 1, e.Button);
        package[3] = (byte)(e.IsDown ? 1 : 0);

        Send(package);
    }

    private void Board_DialRotated(object? sender, DialEventArgs e)
    {
        if (!clientKnowsExtraControls)
        {
            return;
        }

        var package = new byte[5];
        package[0] = (byte)PackageType.DialRotation;
        WriteUInt16(package, 1, e.Dial);
        BinaryPrimitives.WriteInt16LittleEndian(package.AsSpan(3), (short)Math.Clamp(e.Steps, short.MinValue, short.MaxValue));

        Send(package);
    }

    private void Board_Touched(object? sender, TouchEventArgs e)
    {
        if (!clientKnowsExtraControls)
        {
            return;
        }

        var package = new byte[12];
        package[0] = (byte)PackageType.Touch;
        WriteUInt16(package, 1, e.TouchSurface);
        package[3] = (byte)e.Gesture;
        WriteUInt16(package, 4, e.Position.X);
        WriteUInt16(package, 6, e.Position.Y);
        WriteUInt16(package, 8, e.EndPosition.X);
        WriteUInt16(package, 10, e.EndPosition.Y);

        Send(package);
    }

    private void Send(byte[] package)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        outgoingPackages.Enqueue(package);

        try
        {
            keyUpdateEvent.Set();
        }
        catch (ObjectDisposedException)
        {
            // The connection ended meanwhile.
        }
    }

    private async Task HandleOutGoingTrafficAsync()
    {
        var stream = client.GetStream();
        using var writer = new AsyncBinaryWriter(stream, Encoding.UTF8, true);

        while (!cancellationToken.IsCancellationRequested)
        {
            keyUpdateEvent.WaitOne();

            while (outgoingPackages.TryDequeue(out var package))
            {
                await writer.WriteAsync(package);
            }
        }
    }

    private async Task HandleIncommingTrafficAsync()
    {
        var stream = client.GetStream();
        using var reader = new AsyncBinaryReader(stream, Encoding.UTF8, true);

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var packageType = (PackageType)(await reader.ReadByteAsync(cancellationToken));

                if (packageType == PackageType.SetBrightness)
                {
                    var percent = Math.Min(await reader.ReadByteAsync(cancellationToken), (byte)100);
                    board.SetBrightness(percent);
                }
                else if (packageType == PackageType.ShowLogo)
                {
                    board.ShowLogo();
                }
                else if (packageType == PackageType.Hello)
                {
                    clientKnowsExtraControls = true;
                }
                else if (packageType is PackageType.SetKeyImage or PackageType.SetDisplayImage)
                {
                    var keyId = (int)(await reader.ReadUInt16Async());
                    var width = (int)(await reader.ReadUInt16Async());
                    var height = (int)(await reader.ReadUInt16Async());
                    var length = await reader.ReadInt32Async();
                    var data = await reader.ReadBytesAsync(length);

                    var keyBitmap = KeyBitmap.Black;

                    if (data.Length > 0)
                    {
                        keyBitmap = KeyBitmap.Create.FromBgr24Array(width, height, data);
                    }

                    if (packageType == PackageType.SetKeyImage)
                    {
                        board.SetKeyBitmap(keyId, keyBitmap);
                    }
                    else if (keyId < board.Displays.Count)
                    {
                        board.SetDisplayBitmap(keyId, keyBitmap);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down
        }
    }
}
