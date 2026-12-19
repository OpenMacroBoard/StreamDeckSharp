using AwesomeAssertions;
using OpenMacroBoard.SDK;
using System;
using System.Linq;
using Xunit;

namespace OpenMacroBoard.Tests;

public class ButtonPressEffectTests
{
    private const int Size = 100;

    [Fact]
    public void WithoutACornerRadiusThePressedImageHasItsCorners()
    {
        var pressed = PressedImage(new ButtonPressEffectConfig());

        // The image is 80 x 80 pixels in the middle of the key, all of it red.
        Pixel(pressed, 10, 10).Should().Be((255, 0, 0));
        Pixel(pressed, 89, 89).Should().Be((255, 0, 0));
        Pixel(pressed, 9, 9).Should().Be((0, 0, 0));
    }

    [Fact]
    public void WithACornerRadiusTheCornersShowTheBackground()
    {
        var pressed = PressedImage(new ButtonPressEffectConfig { CornerRadius = 0.25, BackgroundColor = OmbColor.FromRgb(0, 0, 255) });

        // The radius is a quarter of 80 pixels: 20.
        Pixel(pressed, 10, 10).Should().Be((0, 0, 255), "the corner is cut off");
        Pixel(pressed, 89, 10).Should().Be((0, 0, 255));
        Pixel(pressed, 10, 89).Should().Be((0, 0, 255));
        Pixel(pressed, 89, 89).Should().Be((0, 0, 255));

        Pixel(pressed, 50, 10).Should().Be((255, 0, 0), "the sides stay");
        Pixel(pressed, 10, 50).Should().Be((255, 0, 0));
        Pixel(pressed, 30, 30).Should().Be((255, 0, 0), "the middle of the circle of a corner is inside");
        Pixel(pressed, 50, 50).Should().Be((255, 0, 0));

        // On the edge of the circle the image fades into the background.
        var onTheEdge = (
            from y in Enumerable.Range(10, 20)
            from x in Enumerable.Range(10, 20)
            select Pixel(pressed, x, y)).Distinct().ToList();

        onTheEdge.Should().Contain(p => p.R > 0 && p.R < 255 && p.B > 0 && p.B < 255);
    }

    [Fact]
    public void TheFourCornersAreRoundInTheSameWay()
    {
        var pressed = PressedImage(new ButtonPressEffectConfig { CornerRadius = 0.3 });

        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                Pixel(pressed, x, y).Should().Be(Pixel(pressed, Size - 1 - x, y));
                Pixel(pressed, x, y).Should().Be(Pixel(pressed, x, Size - 1 - y));
            }
        }
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(7, 0.5)]
    [InlineData(-1, 0)]
    [InlineData(double.NaN, 0)]
    public void ARadiusOutsideOfTheRangeIsTakenAsTheNearestInside(double radius, double same)
    {
        var pressed = PressedImage(new ButtonPressEffectConfig { CornerRadius = radius });
        var expected = PressedImage(new ButtonPressEffectConfig { CornerRadius = same });

        Data(pressed).Should().Equal(Data(expected));
    }

    [Fact]
    public void AnImageThatIsNotPressedKeepsItsCorners()
    {
        using var inner = new InMemoryMacroBoard(new GridKeyLayout(1, 1, Size, 10));
        using var board = inner.WithButtonPressEffect(new ButtonPressEffectConfig { CornerRadius = 0.5 });

        board.SetKeyBitmap(0, RedKey());

        Pixel(inner.GetKeyBitmap(0), 0, 0).Should().Be((255, 0, 0));
    }

    private static KeyBitmap PressedImage(ButtonPressEffectConfig config)
    {
        using var inner = new InMemoryMacroBoard(new GridKeyLayout(1, 1, Size, 10));
        using var board = inner.WithButtonPressEffect(config);

        board.SetKeyBitmap(0, RedKey());
        inner.SetKeyState(0, true);

        return inner.GetKeyBitmap(0);
    }

    private static KeyBitmap RedKey()
    {
        var pixels = new byte[Size * Size * 3];

        for (var index = 2; index < pixels.Length; index += 3)
        {
            pixels[index] = 255;
        }

        return KeyBitmap.Create.FromBgr24Array(Size, Size, pixels);
    }

    private static byte[] Data(KeyBitmap bitmap)
    {
        return ((IKeyBitmapDataAccess)bitmap).GetData().ToArray();
    }

    private static (byte R, byte G, byte B) Pixel(KeyBitmap bitmap, int x, int y)
    {
        ReadOnlySpan<byte> data = ((IKeyBitmapDataAccess)bitmap).GetData().Span;
        var index = ((y * Size) + x) * 3;

        return (data[index + 2], data[index + 1], data[index]);
    }
}
