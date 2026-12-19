using System;
using System.Collections.Generic;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// One question of the gap test: some keys in a row or a column, and a line across them that
/// can be drawn for any width of the gap. Every question is a little different: other keys,
/// one or more gaps, a line that rises or falls, one long line or a short steep one at each gap.
/// </summary>
/// <remarks>
/// <para>
/// A line is fixed on the key before a gap and goes on behind it, so between two drawings
/// only the part after the gap moves. A long line that is hidden behind several gaps is hard
/// to follow with the eye; it is only used while the two widths are far apart. When they are
/// close, each gap gets a short and steep line of its own, which jumps more for the same error.
/// </para>
/// </remarks>
internal sealed class GapDrawing
{
    private readonly int size;
    private readonly bool isAcross;
    private readonly bool isOneLine;
    private readonly double slope;
    private readonly double anchor;

    private GapDrawing(int size, bool isAcross, bool isOneLine, double slope, double anchor, List<int> keys, List<int> controls)
    {
        this.size = size;
        this.isAcross = isAcross;
        this.isOneLine = isOneLine;
        this.slope = slope;
        this.anchor = anchor;
        Keys = keys;
        Controls = controls;
    }

    /// <summary>
    /// Gets the positions of the keys the line runs across, in its direction.
    /// </summary>
    public IReadOnlyList<int> Keys { get; }

    /// <summary>
    /// Gets the positions of three keys the line does not use, for the answers.
    /// </summary>
    public IReadOnlyList<int> Controls { get; }

    /// <summary>
    /// Gets how many pixels the line jumps at a gap for each pixel the width is wrong.
    /// </summary>
    public double JumpPerPixel => Math.Abs(slope);

    /// <summary>
    /// Makes up a question.
    /// </summary>
    /// <param name="grid">The keys of the device.</param>
    /// <param name="size">The size of a key image.</param>
    /// <param name="isAcross">True for gaps between columns, false for gaps between rows.</param>
    /// <param name="largestWidth">The larger of the two widths that will be drawn.</param>
    /// <param name="difference">How far the two widths are apart.</param>
    /// <param name="random">Where the variation comes from.</param>
    public static GapDrawing Create(KeyGrid grid, int size, bool isAcross, double largestWidth, double difference, Random random)
    {
        var along = isAcross ? grid.CountX : grid.CountY;
        var lines = isAcross ? grid.CountY : grid.CountX;

        // The answers are on the last three keys whenever the line leaves them free, so they stay where they are.
        var usual = new List<int> { grid.Count - 3, grid.Count - 2, grid.Count - 1 };

        var choices = (
            from line in Enumerable.Range(0, lines)
            from start in Enumerable.Range(0, along - 1)
            from count in Enumerable.Range(2, along - start - 1)
            let keys = Enumerable.Range(start, count).Select(i => isAcross ? (line * grid.CountX) + i : (i * grid.CountX) + line).ToList()
            where grid.Count - keys.Count >= 3
            select keys).ToList();

        var withUsualAnswers = choices.Where(keys => !keys.Intersect(usual).Any()).ToList();
        var pool = withUsualAnswers.Count > 0 ? withUsualAnswers : choices;
        var chosen = pool[random.Next(pool.Count)];
        var controls = chosen.Intersect(usual).Any() ? Enumerable.Range(0, grid.Count).Except(chosen).TakeLast(3).ToList() : usual;

        var direction = random.Next(2) == 0 ? 1 : -1;
        var offset = (random.NextDouble() - 0.5) * 0.16 * size;

        // One long line from the first key to the last: it rises by 0.6 of a key over its whole length.
        var gaps = chosen.Count - 1;
        var longSlope = 0.6 * size / ((gaps * (size + largestWidth)) + (size / 2.0));

        // It is only good while its jump can be seen: three pixels between the two drawings.
        if (longSlope * difference >= 3 && random.Next(2) == 0)
        {
            return new GapDrawing(size, isAcross, true, direction * longSlope, (size / 2.0) - (direction * 0.3 * size) + offset, chosen, controls);
        }

        // A short line at each gap: a quarter of a key before it and a quarter after it, as steep as fits on the keys.
        var steepSlope = Math.Min(1.5, 0.38 * size / ((largestWidth / 2) + (size / 4.0)));
        return new GapDrawing(size, isAcross, false, direction * steepSlope, (size / 2.0) - (direction * steepSlope * largestWidth / 2) + offset, chosen, controls);
    }

    /// <summary>
    /// Draws one of the keys for a width of the gap.
    /// </summary>
    /// <param name="index">The index of the key in <see cref="Keys"/>.</param>
    /// <param name="width">The width of the gap in pixels.</param>
    public Canvas Draw(int index, double width)
    {
        var image = new Canvas(size, size);
        var thickness = 3 + (int)Math.Abs(slope);
        var pitch = size + width;

        for (var pixel = 0; pixel < size; pixel++)
        {
            // Where this pixel is on the line of keys, counted from the first key, gaps included.
            var along = (index * pitch) + pixel;

            if (HeightAt(along, pitch) is not { } height)
            {
                continue;
            }

            var across = (int)Math.Round(height) - (thickness / 2);

            _ = isAcross ? image.FillRect(pixel, across, 1, thickness, Rgb.White) : image.FillRect(across, pixel, thickness, 1, Rgb.White);
        }

        return image;
    }

    private double? HeightAt(double along, double pitch)
    {
        if (isOneLine)
        {
            // From a quarter into the first key to three quarters into the last.
            var end = ((Keys.Count - 1) * pitch) + (size * 0.75);
            return along >= size * 0.25 && along <= end ? anchor + (slope * (along - (size * 0.25))) : null;
        }

        for (var gap = 0; gap < Keys.Count - 1; gap++)
        {
            // Fixed at the edge of the key before the gap.
            var edge = (gap * pitch) + size;

            if (along >= edge - (size * 0.25) && along <= edge + (pitch - size) + (size * 0.25))
            {
                return anchor + (slope * (along - edge));
            }
        }

        return null;
    }
}
