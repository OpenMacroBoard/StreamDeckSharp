using OpenMacroBoard.SDK;
using System;
using System.Net;

namespace OpenMacroBoard.VirtualBoard;

/// <summary>
/// Everything that defines one virtual board.
/// </summary>
internal sealed record VirtualBoardSettings
{
    public const ushort DefaultBoardPort = 27621;
    public const int WebPortOffset = 1000;

    /// <summary>
    /// The steps the dials of the virtual board report for one full turn.
    /// </summary>
    public const int DialStepsPerTurn = 30;

    public required string DeviceName { get; init; }

    /// <summary>
    /// The address the board (SocketIO) and the page listen on.
    /// </summary>
    public IPAddress BindAddress { get; init; } = IPAddress.Loopback;

    /// <summary>
    /// The port applications use to reach the board. Zero lets the operating system choose.
    /// </summary>
    public ushort BoardPort { get; init; } = DefaultBoardPort;

    /// <summary>
    /// The port of the page. Zero lets the operating system choose.
    /// </summary>
    public ushort WebPort { get; init; } = DefaultBoardPort + WebPortOffset;

    public int KeysX { get; init; } = 5;

    public int KeysY { get; init; } = 3;

    public int KeySize { get; init; } = 72;

    public int KeyGap { get; init; } = 25;

    /// <summary>
    /// The number of dials in a row below the keys (and the touch strip).
    /// </summary>
    public int Dials { get; init; }

    /// <summary>
    /// The height of the touch display below the keys, zero for none.
    /// </summary>
    public int TouchStripHeight { get; init; }

    /// <summary>
    /// Adds an info screen between two lit touch buttons below the keys, like a Stream Deck Neo.
    /// </summary>
    public bool InfoScreenWithTouchButtons { get; init; }

    /// <summary>
    /// Whether the page shows the address and port of the board.
    /// </summary>
    public bool ShowBoardEndpoint { get; init; } = true;

    /// <summary>
    /// Creates the description of everything the board has.
    /// </summary>
    public BoardLayout CreateLayout()
    {
        var keys = new GridKeyLayout(KeysX, KeysY, KeySize, KeyGap);
        var builder = new BoardLayoutBuilder(keys);

        var width = keys.Area.Width;
        var top = keys.Area.Bottom + KeyGap;

        if (InfoScreenWithTouchButtons)
        {
            // Below the keys: a touch button, the info screen, a touch button.
            var height = Math.Max(16, KeySize * 6 / 10);
            var buttonWidth = Math.Min(KeySize, width / 4);

            var screenArea = new OmbRectangle(buttonWidth + KeyGap, top, Math.Max(1, width - 2 * (buttonWidth + KeyGap)), height);
            builder.AddDisplay(screenArea);

            foreach (var left in new[] { 0, width - buttonWidth })
            {
                var area = new OmbRectangle(left, top, buttonWidth, height);
                builder.AddButton(area, builder.AddDisplay(area, new OmbSize(1, 1)));
            }

            top += height + KeyGap;
        }

        if (TouchStripHeight > 0)
        {
            var area = new OmbRectangle(0, top, width, TouchStripHeight);
            builder.AddTouchSurface(area, area.Size, builder.AddDisplay(area));

            top += TouchStripHeight + KeyGap;
        }

        if (Dials > 0)
        {
            // Spread evenly over the width of the keys.
            var slot = width / Dials;
            var size = Math.Clamp(slot * 6 / 10, 16, Math.Max(16, KeySize));

            for (var i = 0; i < Dials; i++)
            {
                var area = new OmbRectangle(i * slot + (slot - size) / 2, top, size, size);
                builder.AddDial(area, DialStepsPerTurn, builder.AddButton(area));
            }
        }

        return builder.Build();
    }
}
