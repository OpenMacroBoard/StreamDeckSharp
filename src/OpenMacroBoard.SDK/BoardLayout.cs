using System;
using System.Collections.Generic;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Describes everything a board has: its keys, and the displays, buttons, dials and touch
/// surfaces (the keys included). Create one with <see cref="FromKeys"/> or a <see cref="BoardLayoutBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every key is a display and a button, with the index of the key in both lists. Displays and
/// buttons that are not keys follow after the keys.
/// </para>
/// </remarks>
public sealed class BoardLayout
{
    internal BoardLayout(
        IKeyLayout keys,
        IReadOnlyList<DisplayInfo> displays,
        IReadOnlyList<ButtonInfo> buttons,
        IReadOnlyList<DialInfo> dials,
        IReadOnlyList<TouchSurfaceInfo> touchSurfaces
    )
    {
        Keys = keys;
        Displays = displays;
        Buttons = buttons;
        Dials = dials;
        TouchSurfaces = touchSurfaces;
        Area = GetFullArea();
    }

    /// <summary>
    /// Gets the keys: the grid of buttons that have their own display.
    /// </summary>
    public IKeyLayout Keys { get; }

    /// <summary>
    /// Gets everything that can show an image. The displays of the keys come first.
    /// </summary>
    public IReadOnlyList<DisplayInfo> Displays { get; }

    /// <summary>
    /// Gets everything that can be pressed. The keys come first.
    /// </summary>
    public IReadOnlyList<ButtonInfo> Buttons { get; }

    /// <summary>
    /// Gets the dials.
    /// </summary>
    public IReadOnlyList<DialInfo> Dials { get; }

    /// <summary>
    /// Gets the touch surfaces.
    /// </summary>
    public IReadOnlyList<TouchSurfaceInfo> TouchSurfaces { get; }

    /// <summary>
    /// Gets the smallest rectangle that starts at the origin and contains everything on the board.
    /// </summary>
    public OmbRectangle Area { get; }

    /// <summary>
    /// Creates the layout of a board that only has keys.
    /// </summary>
    /// <param name="keys">The keys of the board.</param>
    /// <returns>A layout with one display and one button for every key.</returns>
    public static BoardLayout FromKeys(IKeyLayout keys)
    {
        return new BoardLayoutBuilder(keys).Build();
    }

    private OmbRectangle GetFullArea()
    {
        var right = 0;
        var bottom = 0;

        void Include(OmbRectangle area)
        {
            right = Math.Max(right, area.Right);
            bottom = Math.Max(bottom, area.Bottom);
        }

        foreach (var display in Displays)
        {
            Include(display.Area);
        }

        foreach (var button in Buttons)
        {
            Include(button.Area);
        }

        foreach (var dial in Dials)
        {
            Include(dial.Area);
        }

        foreach (var touchSurface in TouchSurfaces)
        {
            Include(touchSurface.Area);
        }

        return new OmbRectangle(0, 0, right, bottom);
    }
}
