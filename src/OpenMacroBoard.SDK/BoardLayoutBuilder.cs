using System;
using System.Collections.Generic;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Builds a <see cref="BoardLayout"/> for a board that has more than keys.
/// </summary>
/// <remarks>
/// <para>
/// The keys are added by the constructor. Add the other parts in the order their indices
/// should have, and pass the parts that belong together to each other: the light of a button
/// to <see cref="AddButton"/>, the push button of a dial to <see cref="AddDial"/> and the display
/// below a touch surface to <see cref="AddTouchSurface"/>.
/// </para>
/// </remarks>
public sealed class BoardLayoutBuilder
{
    private readonly IKeyLayout keys;
    private readonly List<DisplayInfo> displays = [];
    private readonly List<ButtonInfo> buttons = [];
    private readonly List<DialInfo> dials = [];
    private readonly List<TouchSurfaceInfo> touchSurfaces = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardLayoutBuilder"/> class.
    /// </summary>
    /// <param name="keys">The keys of the board. Each one becomes a display and a button.</param>
    public BoardLayoutBuilder(IKeyLayout keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        this.keys = keys;

        for (var keyId = 0; keyId < keys.Count; keyId++)
        {
            var area = keys[keyId];
            var display = new DisplayInfo(keyId, area, area.Size);

            displays.Add(display);
            buttons.Add(new ButtonInfo(keyId, area, display));
        }
    }

    /// <summary>
    /// Adds a display that has as many pixels as its area is large.
    /// </summary>
    /// <param name="area">The position on the board, in the coordinates of the keys.</param>
    /// <returns>The description of the new display.</returns>
    public DisplayInfo AddDisplay(OmbRectangle area)
    {
        return AddDisplay(area, area.Size);
    }

    /// <summary>
    /// Adds a display.
    /// </summary>
    /// <param name="area">The position on the board, in the coordinates of the keys.</param>
    /// <param name="size">The number of pixels of the display. Use one pixel for a light.</param>
    /// <returns>The description of the new display.</returns>
    public DisplayInfo AddDisplay(OmbRectangle area, OmbSize size)
    {
        ThrowIfNotOnBoard(area);
        ThrowIfEmpty(size);

        var display = new DisplayInfo(displays.Count, area, size);
        displays.Add(display);
        return display;
    }

    /// <summary>
    /// Adds a button that is not a key.
    /// </summary>
    /// <param name="area">The position on the board, in the coordinates of the keys.</param>
    /// <param name="display">The light or display of the button, from <see cref="AddDisplay(OmbRectangle, OmbSize)"/>, or <see langword="null"/>.</param>
    /// <returns>The description of the new button.</returns>
    public ButtonInfo AddButton(OmbRectangle area, DisplayInfo? display = null)
    {
        ThrowIfNotOnBoard(area);
        ThrowIfForeign(display);

        var button = new ButtonInfo(buttons.Count, area, display);
        buttons.Add(button);
        return button;
    }

    /// <summary>
    /// Adds a dial.
    /// </summary>
    /// <param name="area">The position on the board, in the coordinates of the keys.</param>
    /// <param name="stepsPerTurn">The number of steps the dial reports for one full turn.</param>
    /// <param name="button">The button that is pressed by pushing the dial, from <see cref="AddButton"/>, or <see langword="null"/>.</param>
    /// <returns>The description of the new dial.</returns>
    /// <exception cref="ArgumentException">The button was not created by this builder.</exception>
    public DialInfo AddDial(OmbRectangle area, int stepsPerTurn, ButtonInfo? button = null)
    {
        ThrowIfNotOnBoard(area);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepsPerTurn);

        if (button is not null && (button.Id >= buttons.Count || !ReferenceEquals(buttons[button.Id], button)))
        {
            throw new ArgumentException("The button was not created by this builder.", nameof(button));
        }

        var dial = new DialInfo(dials.Count, area, stepsPerTurn, button);
        dials.Add(dial);
        return dial;
    }

    /// <summary>
    /// Adds a touch surface.
    /// </summary>
    /// <param name="area">The position on the board, in the coordinates of the keys.</param>
    /// <param name="size">The range of the positions the surface reports.</param>
    /// <param name="display">The display below the surface, from <see cref="AddDisplay(OmbRectangle, OmbSize)"/>, or <see langword="null"/>.</param>
    /// <returns>The description of the new touch surface.</returns>
    public TouchSurfaceInfo AddTouchSurface(OmbRectangle area, OmbSize size, DisplayInfo? display = null)
    {
        ThrowIfNotOnBoard(area);
        ThrowIfForeign(display);
        ThrowIfEmpty(size);

        var touchSurface = new TouchSurfaceInfo(touchSurfaces.Count, area, size, display);
        touchSurfaces.Add(touchSurface);
        return touchSurface;
    }

    /// <summary>
    /// Creates the layout with everything that was added so far.
    /// </summary>
    /// <returns>The layout.</returns>
    public BoardLayout Build()
    {
        return new BoardLayout(
            keys,
            displays.ToArray(),
            buttons.ToArray(),
            dials.ToArray(),
            touchSurfaces.ToArray()
        );
    }

    private static void ThrowIfEmpty(OmbSize size)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), "The size must be at least one pixel in both directions.");
        }
    }

    private static void ThrowIfNotOnBoard(OmbRectangle area)
    {
        if (area.X < 0 || area.Y < 0 || area.Width <= 0 || area.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "The area must not be empty or start left of or above the origin.");
        }
    }

    private void ThrowIfForeign(DisplayInfo? display)
    {
        if (display is not null && (display.Id >= displays.Count || !ReferenceEquals(displays[display.Id], display)))
        {
            throw new ArgumentException("The display was not created by this builder.", nameof(display));
        }
    }
}
