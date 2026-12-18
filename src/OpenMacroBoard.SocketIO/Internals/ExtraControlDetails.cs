using Newtonsoft.Json;
using OpenMacroBoard.SDK;
using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenMacroBoard.SocketIO.Internals;

/// <summary>
/// What a board has besides its keys. Part of the meta data, which is broad-casted via UDP.
/// </summary>
internal class ExtraControlDetails
{
    // Note: This class crosses process boundaries (via UDP).
    // Keep that in mind before you changes things.

    // Note: Property names and values are intentionally short to reduce
    // unnecessary overhead: every entry is a list of numbers.

    private const int NoLink = -1;

    /// <summary>
    /// The displays after the keys: [x, y, width, height, pixel width, pixel height].
    /// </summary>
    [JsonProperty("d")]
    public List<int[]> Displays { get; set; } = [];

    /// <summary>
    /// The buttons after the keys: [x, y, width, height, ID of the display or -1].
    /// </summary>
    [JsonProperty("b")]
    public List<int[]> Buttons { get; set; } = [];

    /// <summary>
    /// The dials: [x, y, width, height, steps per turn, ID of the push button or -1].
    /// </summary>
    [JsonProperty("r")]
    public List<int[]> Dials { get; set; } = [];

    /// <summary>
    /// The touch surfaces: [x, y, width, height, position range x, position range y, ID of the display or -1].
    /// </summary>
    [JsonProperty("t")]
    public List<int[]> TouchSurfaces { get; set; } = [];

    /// <summary>
    /// Describes what a board has besides its keys, or returns null if it has nothing else.
    /// </summary>
    public static ExtraControlDetails? FromBoard(IMacroBoard board)
    {
        var keyCount = board.Keys.Count;

        var details = new ExtraControlDetails
        {
            Displays = board.Displays
                .Skip(keyCount)
                .Select(d => new[] { d.Area.X, d.Area.Y, d.Area.Width, d.Area.Height, d.Size.Width, d.Size.Height })
                .ToList(),

            Buttons = board.Buttons
                .Skip(keyCount)
                .Select(b => new[] { b.Area.X, b.Area.Y, b.Area.Width, b.Area.Height, b.Display?.Id ?? NoLink })
                .ToList(),

            Dials = board.Dials
                .Select(d => new[] { d.Area.X, d.Area.Y, d.Area.Width, d.Area.Height, d.StepsPerTurn, d.Button?.Id ?? NoLink })
                .ToList(),

            TouchSurfaces = board.TouchSurfaces
                .Select(t => new[] { t.Area.X, t.Area.Y, t.Area.Width, t.Area.Height, t.Size.Width, t.Size.Height, t.Display?.Id ?? NoLink })
                .ToList(),
        };

        var isEmpty = details.Displays.Count == 0
            && details.Buttons.Count == 0
            && details.Dials.Count == 0
            && details.TouchSurfaces.Count == 0;

        return isEmpty ? null : details;
    }

    /// <summary>
    /// Creates the layout of a board from its keys and these details.
    /// </summary>
    /// <exception cref="ArgumentException">The details are not valid.</exception>
    public BoardLayout CreateLayout(IKeyLayout keys)
    {
        var builder = new BoardLayoutBuilder(keys);

        var displays = new List<DisplayInfo?>(new DisplayInfo?[keys.Count]);
        var buttons = new List<ButtonInfo?>(new ButtonInfo?[keys.Count]);

        foreach (var d in Entries(Displays, 6))
        {
            displays.Add(builder.AddDisplay(Area(d), new OmbSize(d[4], d[5])));
        }

        foreach (var b in Entries(Buttons, 5))
        {
            buttons.Add(builder.AddButton(Area(b), Linked(displays, b[4])));
        }

        foreach (var r in Entries(Dials, 6))
        {
            builder.AddDial(Area(r), r[4], Linked(buttons, r[5]));
        }

        foreach (var t in Entries(TouchSurfaces, 7))
        {
            builder.AddTouchSurface(Area(t), new OmbSize(t[4], t[5]), Linked(displays, t[6]));
        }

        return builder.Build();
    }

    private static List<int[]> Entries(List<int[]>? entries, int length)
    {
        var result = entries ?? [];

        if (result.Exists(entry => entry is null || entry.Length < length))
        {
            throw new ArgumentException("An entry of the board description is too short.");
        }

        return result;
    }

    private static OmbRectangle Area(int[] entry)
    {
        return new OmbRectangle(entry[0], entry[1], entry[2], entry[3]);
    }

    /// <summary>
    /// Only the parts after the keys can be linked: the keys link to their own display already.
    /// </summary>
    /// <typeparam name="T">The kind of part.</typeparam>
    /// <exception cref="ArgumentException">The linked part does not exist.</exception>
    private static T? Linked<T>(List<T?> parts, int id)
        where T : class
    {
        if (id == NoLink)
        {
            return null;
        }

        if (id < 0 || id >= parts.Count || parts[id] is null)
        {
            throw new ArgumentException("The board description links to a part that does not exist.");
        }

        return parts[id];
    }
}
