using System;
using System.Collections.Generic;
using System.Linq;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Finds the width of a gap from many small answers. It keeps a belief: a probability for
/// every width. Each question compares two widths, one below and one above what is believed
/// most, and the answer moves the belief. The two widths come closer as the belief gets
/// narrower, until the person can no longer tell them apart; some more questions at that
/// point show how wide the range is in which nobody can decide.
/// </summary>
/// <remarks>
/// <para>
/// The belief expects that a person errs: an answer is a slip now and then (one in ten), and
/// the eye sees a jump of a line only so exactly. So one wrong answer moves the result a
/// little, and the answers after it move it back.
/// </para>
/// </remarks>
internal sealed class GapEstimator
{
    private const double Step = 0.5;
    private const double SlipRate = 0.1;

    /// <summary>
    /// How exactly an eye sees whether two parts of a line meet, in pixels. An assumption on
    /// the careful side: a sharper eye only makes the range that is reported too wide.
    /// </summary>
    private const double UsualEyeNoise = 1.5;

    private const int UsualMinQuestions = 14;
    private const int MaxQuestions = 45;

    private readonly double[] widths;
    private readonly double[] belief;
    private readonly List<double> deviations = [];
    private readonly List<(double First, double Second, GapAnswer Answer)> answers = [];
    private readonly double eyeNoise = UsualEyeNoise;
    private readonly int minQuestions = UsualMinQuestions;
    private readonly int questionsAfterTheEyeGivesUp = 8;
    private int questionsLeft = -1;
    private int stalled;

    public GapEstimator(double largestGap)
    {
        widths = [.. Enumerable.Range(0, (int)(largestGap / Step) + 1).Select(i => i * Step)];
        belief = [.. widths.Select(_ => 1.0 / widths.Length)];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GapEstimator"/> class for something that is
    /// about known before the first question, and that an eye sees more exactly than a line behind a gap.
    /// </summary>
    /// <param name="largest">The largest value that is possible.</param>
    /// <param name="expected">The value that is expected.</param>
    /// <param name="spread">How far the real value is expected to be from <paramref name="expected"/>.</param>
    /// <param name="eyeNoise">How exactly the eye sees a difference, in pixels.</param>
    /// <param name="minQuestions">How many questions are asked at least.</param>
    public GapEstimator(double largest, double expected, double spread, double eyeNoise, int minQuestions = 8)
        : this(largest)
    {
        this.eyeNoise = eyeNoise;
        this.minQuestions = minQuestions;
        questionsAfterTheEyeGivesUp = 4;

        // Never nothing: what is expected may be wrong.
        var floor = 0.02 / widths.Length;
        belief = [.. widths.Select(w => floor + Math.Exp(-((w - expected) * (w - expected)) / (2 * spread * spread)))];

        var sum = belief.Sum();
        belief = [.. belief.Select(p => p / sum)];
    }

    /// <summary>
    /// Gets the width that is believed, in pixels.
    /// </summary>
    public double Mean => widths.Zip(belief, (w, p) => w * p).Sum();

    /// <summary>
    /// Gets how far the belief is spread around <see cref="Mean"/>, in pixels.
    /// </summary>
    public double Deviation => Math.Sqrt(widths.Zip(belief, (w, p) => (w - Mean) * (w - Mean) * p).Sum());

    public int Count => answers.Count;
    public int SameCount => answers.Count(a => a.Answer == GapAnswer.Same);

    /// <summary>
    /// Gets how many answers picked the width that is further from the result.
    /// </summary>
    public int AgainstCount => answers.Count(a => a.Answer != GapAnswer.Same && (a.Answer == GapAnswer.First) != (Math.Abs(a.First - Mean) < Math.Abs(a.Second - Mean)));

    /// <summary>
    /// Gets a value indicating whether more questions would not make the result better.
    /// </summary>
    public bool IsDone => questionsLeft == 0 || Count >= MaxQuestions;

    /// <summary>
    /// Returns the two widths to compare next: one below and one above what is believed, as
    /// far apart as the belief is wide.
    /// </summary>
    public (double Lower, double Higher) NextPair(Random random, double largestDistance = double.MaxValue)
    {
        var deviation = Deviation;
        var center = Mean + ((random.NextDouble() - 0.5) * 0.6 * deviation);
        var distance = Math.Clamp(1.3 * deviation, 1, Math.Max(1, Math.Min(largestDistance, widths[^1] / 4)));

        var lower = Math.Max(0, Math.Round(center - distance));
        var higher = Math.Min(widths[^1], Math.Round(center + distance));

        return (lower, Math.Max(higher, lower + 1));
    }

    /// <summary>
    /// Takes an answer.
    /// </summary>
    /// <param name="first">The width the first drawing was made for.</param>
    /// <param name="second">The width the second drawing was made for.</param>
    /// <param name="jumpPerPixel">How many pixels the line jumps at a gap for each pixel the width is wrong.</param>
    /// <param name="answer">What the person said.</param>
    /// <exception cref="ArgumentOutOfRangeException">The answer is none of the three.</exception>
    public void Answer(double first, double second, double jumpPerPixel, GapAnswer answer)
    {
        answers.Add((first, second, answer));

        for (var index = 0; index < widths.Length; index++)
        {
            // How much more the line of the second drawing jumps than the one of the first, if this width is true.
            var difference = jumpPerPixel * (Math.Abs(widths[index] - second) - Math.Abs(widths[index] - first));

            var same = 0.5 * Math.Exp(-(difference * difference) / (2 * eyeNoise * eyeNoise));
            var firstIsBetter = 1 / (1 + Math.Exp(-difference / (eyeNoise / 1.7)));

            var chance = answer switch
            {
                GapAnswer.Same => same,
                GapAnswer.First => (1 - same) * firstIsBetter,
                GapAnswer.Second => (1 - same) * (1 - firstIsBetter),
                _ => throw new ArgumentOutOfRangeException(nameof(answer)),
            };

            belief[index] *= (SlipRate / 3) + ((1 - SlipRate) * chance);
        }

        var sum = belief.Sum();

        for (var index = 0; index < belief.Length; index++)
        {
            belief[index] /= sum;
        }

        deviations.Add(Deviation);

        if (questionsLeft > 0)
        {
            questionsLeft--;
        }
        else if (questionsLeft < 0 && Count >= minQuestions)
        {
            // One answer that does not fit makes the belief wider for a moment. Only when it has
            // not become narrower for some answers in a row, the eye has given up.
            stalled = Deviation > 0.93 * deviations[Math.Max(0, deviations.Count - 6)] ? stalled + 1 : 0;

            if (Deviation <= 0.75 || stalled >= 4)
            {
                // A few more questions at this point, for the range.
                questionsLeft = questionsAfterTheEyeGivesUp;
            }
        }
    }

    /// <summary>
    /// Returns the range in which the width is with a chance of nine in ten.
    /// </summary>
    public (double Low, double High) Range()
    {
        double Quantile(double share)
        {
            var sum = 0.0;

            for (var index = 0; index < widths.Length; index++)
            {
                sum += belief[index];

                if (sum >= share)
                {
                    return widths[index];
                }
            }

            return widths[^1];
        }

        return (Quantile(0.05), Quantile(0.95));
    }
}
