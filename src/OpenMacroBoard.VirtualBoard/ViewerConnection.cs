using OpenMacroBoard.SDK;
using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace OpenMacroBoard.VirtualBoard;

/// <summary>
/// One viewer (a browser page) that is connected through a WebSocket.
/// </summary>
/// <remarks>
/// <para>
/// Key images are not queued one by one. A changed key is only marked, and the image it has
/// at the time of sending is sent. A slow viewer therefore skips images, it never falls behind.
/// </para>
/// </remarks>
internal sealed class ViewerConnection : IDisposable
{
    private const int MaxIncomingMessageSize = 1024;

    private static long lastViewerId;

    private readonly long viewerId = Interlocked.Increment(ref lastViewerId);
    private readonly Lock gate = new();
    private readonly SemaphoreSlim pendingSignal = new(0);
    private readonly List<byte[]> pendingTextMessages = [];
    private readonly SortedSet<int> changedKeys = [];

    private readonly WebSocket socket;
    private readonly InMemoryMacroBoard board;
    private readonly ViewerButtons viewerButtons;

    public ViewerConnection(WebSocket socket, InMemoryMacroBoard board, ViewerButtons viewerButtons)
    {
        this.socket = socket;
        this.board = board;
        this.viewerButtons = viewerButtons;
    }

    /// <summary>
    /// Serves the viewer until it disconnects or <paramref name="stopping"/> is cancelled.
    /// </summary>
    public async Task RunAsync(byte[] boardMessage, CancellationToken stopping)
    {
        using var connectionEnd = CancellationTokenSource.CreateLinkedTokenSource(stopping);

        board.DisplayBitmapChanged += OnDisplayBitmapChanged;
        board.ButtonStateChanged += QueueButtonState;
        board.DialRotated += QueueDialRotation;
        board.BrightnessChanged += QueueBrightness;

        try
        {
            // The description of the board comes first, then the current state. Changes that
            // happen meanwhile are already recorded by the handlers above.
            QueueText(boardMessage);
            QueueText(ViewerProtocol.BrightnessMessage(board.Brightness));

            for (var displayId = 0; displayId < board.Displays.Count; displayId++)
            {
                MarkKeyChanged(displayId);
            }

            for (var buttonId = 0; buttonId < board.Buttons.Count; buttonId++)
            {
                if (board.IsButtonDown(buttonId))
                {
                    QueueButtonState(board, new ButtonEventArgs(buttonId, isDown: true));
                }
            }

            var sending = SendLoopAsync(connectionEnd.Token);
            var receiving = ReceiveLoopAsync(connectionEnd.Token);

            await Task.WhenAny(sending, receiving);
            await connectionEnd.CancelAsync();

            await IgnoreConnectionEndAsync(sending);
            await IgnoreConnectionEndAsync(receiving);
        }
        finally
        {
            board.DisplayBitmapChanged -= OnDisplayBitmapChanged;
            board.ButtonStateChanged -= QueueButtonState;
            board.DialRotated -= QueueDialRotation;
            board.BrightnessChanged -= QueueBrightness;

            // A button this viewer still holds must not stay down forever.
            viewerButtons.ReleaseViewer(viewerId);
        }
    }

    public void Dispose()
    {
        pendingSignal.Dispose();
    }

    private static async Task IgnoreConnectionEndAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
            // The connection ended.
        }
        catch (WebSocketException)
        {
            // The viewer went away without closing the connection properly.
        }
    }

    private static bool IsOn(OmbPoint position, OmbSize range)
    {
        return position.X >= 0 && position.Y >= 0 && position.X < range.Width && position.Y < range.Height;
    }

    private void QueueButtonState(object? sender, ButtonEventArgs e)
    {
        // Keys keep their own message.
        var message = e.Button < board.Keys.Count
            ? ViewerProtocol.KeyStateMessage(e.Button, e.IsDown)
            : ViewerProtocol.ButtonStateMessage(e.Button, e.IsDown);

        QueueText(message);
    }

    private void QueueDialRotation(object? sender, DialEventArgs e)
    {
        // Every viewer turns the dial it shows, also the one that caused the rotation.
        QueueText(ViewerProtocol.DialMessage(e.Dial, e.Steps));
    }

    private void QueueBrightness(object? sender, EventArgs e)
    {
        QueueText(ViewerProtocol.BrightnessMessage(board.Brightness));
    }

    private void OnDisplayBitmapChanged(object? sender, DisplayBitmapChangedEventArgs e)
    {
        MarkKeyChanged(e.Display);
    }

    private void QueueText(byte[] message)
    {
        lock (gate)
        {
            pendingTextMessages.Add(message);
        }

        pendingSignal.Release();
    }

    private void MarkKeyChanged(int keyId)
    {
        bool isNew;

        lock (gate)
        {
            isNew = changedKeys.Add(keyId);
        }

        if (isNew)
        {
            pendingSignal.Release();
        }
    }

    private async Task SendLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await pendingSignal.WaitAsync(cancellationToken);

            byte[][] textMessages;
            int[] keys;

            lock (gate)
            {
                textMessages = [.. pendingTextMessages];
                keys = [.. changedKeys];

                pendingTextMessages.Clear();
                changedKeys.Clear();
            }

            foreach (var message in textMessages)
            {
                await socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }

            foreach (var keyId in keys)
            {
                var message = ViewerProtocol.KeyImageMessage(keyId, board.GetDisplayBitmap(keyId));
                await socket.SendAsync(message, WebSocketMessageType.Binary, endOfMessage: true, cancellationToken);
            }
        }
    }

    private void HandleMessage(ReadOnlySpan<byte> message)
    {
        if (ViewerProtocol.TryReadKeyMessage(message, out var keyId, out var isDown))
        {
            if (keyId < board.Keys.Count)
            {
                viewerButtons.SetViewerButtonState(viewerId, keyId, isDown);
            }

            return;
        }

        if (!ViewerProtocol.TryReadInputMessage(message, out var input))
        {
            return;
        }

        // Parts the board does not have and positions outside of a touch surface are ignored.
        switch (input.Kind)
        {
            case ViewerInputKind.Button:
                viewerButtons.SetViewerButtonState(viewerId, input.Id, input.IsDown);
                break;

            case ViewerInputKind.Dial when input.Id >= 0 && input.Id < board.Dials.Count:
                board.RotateDial(input.Id, Math.Clamp(input.Steps, -1000, 1000));
                break;

            case ViewerInputKind.Touch when input.Id >= 0 && input.Id < board.TouchSurfaces.Count:
                var range = board.TouchSurfaces[input.Id].Size;

                if (IsOn(input.Position, range) && IsOn(input.EndPosition, range))
                {
                    board.Touch(input.Id, input.Gesture, input.Position, input.EndPosition);
                }

                break;
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxIncomingMessageSize];
        var length = 0;
        var isTooLong = false;

        while (!cancellationToken.IsCancellationRequested)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(length), cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            length += result.Count;

            if (!result.EndOfMessage)
            {
                if (length == buffer.Length)
                {
                    // Longer than any valid message. Drop the rest of it.
                    isTooLong = true;
                    length = 0;
                }

                continue;
            }

            if (!isTooLong && result.MessageType == WebSocketMessageType.Text)
            {
                HandleMessage(buffer.AsSpan(0, length));
            }

            length = 0;
            isTooLong = false;
        }
    }
}
