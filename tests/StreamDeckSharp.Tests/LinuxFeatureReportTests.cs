using AwesomeAssertions;
using StreamDeckSharp.Internals;
using System;
using Xunit;

namespace StreamDeckSharp.Tests;

/// <summary>
/// Tests for reading feature reports on Linux, with the serial number report of a
/// Stream Deck + (recordings/20261218-180907-library-stream-deck-plus).
/// </summary>
public class LinuxFeatureReportTests
{
    private const string SerialNumberReport = "060C454C31384C3141303631303400000000000000000000000000000000000000";

    [Fact]
    public void TheReportIdThatHidSharpDoublesIsRemoved()
    {
        // What HidSharp 2.6.4 leaves in a buffer of 33 bytes for a report of 32 bytes.
        var buffer = Convert.FromHexString("06" + SerialNumberReport[..64]);

        var report = StreamDeckHidWrapper.RemoveDoubledReportId(buffer);

        Convert.ToHexString(report).Should().Be(SerialNumberReport[..64]);
    }

    [Fact]
    public void AReportThatWasReadCorrectlyStaysAsItIs()
    {
        // What a HidSharp without that error would leave in the same buffer.
        var buffer = Convert.FromHexString(SerialNumberReport);

        var report = StreamDeckHidWrapper.RemoveDoubledReportId(buffer);

        Convert.ToHexString(report).Should().Be(SerialNumberReport[..64]);
    }
}
