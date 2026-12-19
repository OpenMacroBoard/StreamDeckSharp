using System.Collections.Generic;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// What a device says about itself without a person: what the operating system knows about
/// it, and the feature reports that can be read from it. Bytes are written as hexadecimal text.
/// </summary>
internal sealed class DeviceFacts
{
    public int VendorId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string UsbSerialNumber { get; set; } = string.Empty;
    public string DeviceRelease { get; set; } = string.Empty;
    public int InputReportLength { get; set; }
    public int OutputReportLength { get; set; }
    public int FeatureReportLength { get; set; }
    public string ReportDescriptor { get; set; } = string.Empty;
    public List<string> Reports { get; } = [];
    public List<FeatureReading> FeatureReports { get; } = [];
    public UnitInformation? UnitInformation { get; set; }

    /// <summary>
    /// Gets or sets the name the library has for this product ID, or an empty text if it does not know it.
    /// </summary>
    public string KnownToLibraryAs { get; set; } = string.Empty;

    public int KnownCountX { get; set; }
    public int KnownCountY { get; set; }
    public int KnownKeySize { get; set; }
    public int KnownGapX { get; set; }
    public int KnownGapY { get; set; }
}
