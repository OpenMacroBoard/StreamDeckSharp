using OpenMacroBoard.SDK;
using StreamDeckSharp.Internals.HidComDriver;
using System;
using System.Collections.Generic;

namespace StreamDeckSharp.DeviceProbe;

/// <summary>
/// Draws on the device with what is believed about it so far: the protocol, the size of the
/// images, how they are turned and how the keys are numbered.
/// </summary>
internal sealed class ProbeScreen
{
    private readonly IProbeTarget target;
    private readonly Dictionary<(ImageProtocol Protocol, int Size), IStreamDeckHidComDriver> drivers = [];

    public ProbeScreen(IProbeTarget target, KeyGrid grid)
    {
        this.target = target;
        Grid = grid;
    }

    public KeyGrid Grid { get; }
    public ImageProtocol Protocol { get; set; }
    public Orientation Orientation { get; set; }

    /// <summary>
    /// Gets or sets the width and height of a key image, in pixels.
    /// </summary>
    public int Size { get; set; } = 72;

    /// <summary>
    /// Shows an image on a key. The image is sent with the size it has.
    /// </summary>
    /// <returns>False if the device did not take the reports.</returns>
    public bool ShowKey(int position, Canvas image, Orientation? orientation = null)
    {
        var driver = GetDriver(image.Width);
        var bitmap = (orientation ?? Orientation).Apply(image.ToBitmap());
        var payload = driver.GeneratePayload(bitmap, OmbJpegEncoder.Default);

        var report = new byte[driver.ReportSize];
        var room = report.Length - driver.HeaderSize;
        var sent = 0;

        var page = 0;

        while (sent < payload.Length)
        {
            var length = Math.Min(room, payload.Length - sent);
            var isLast = sent + length == payload.Length;

            Array.Clear(report);
            Array.Copy(payload, sent, report, driver.HeaderSize, length);
            driver.PrepareDataForTransmission(report, page++, length, Grid.DeviceIndex(position), isLast);

            if (!target.Write(report))
            {
                return false;
            }

            sent += length;
        }

        return true;
    }

    public bool Fill(Rgb color)
    {
        var image = Canvas.Solid(Size, color);

        for (var position = 0; position < Grid.Count; position++)
        {
            if (!ShowKey(position, image))
            {
                return false;
            }
        }

        return true;
    }

    public bool SetBrightness(byte percent)
    {
        return target.WriteFeature(GetDriver(Size).GetBrightnessMessage(percent));
    }

    public bool ShowLogo()
    {
        return target.WriteFeature(GetDriver(Size).GetLogoMessage());
    }

    /// <summary>
    /// Sets the light of a button that is not a key to one color, with "Fill Button with Color" of the main protocol.
    /// </summary>
    /// <param name="deviceIndex">The number of the button in the key reports.</param>
    /// <param name="color">The color. Black makes it dark.</param>
    public bool ShowButtonColor(int deviceIndex, Rgb color)
    {
        return target.WriteFeature([0x03, 0x06, (byte)deviceIndex, color.R, color.G, color.B]);
    }

    /// <summary>
    /// Shows an image on a screen that is not a key, with one of the two commands of the main protocol.
    /// </summary>
    /// <param name="command">The command that is used.</param>
    /// <param name="image">The image as a person should see it. Its size is the size of the screen.</param>
    /// <param name="orientation">How the image is turned before it is sent. The size that is told to the device stays the one of the screen.</param>
    public bool ShowWindow(WindowUpdateCommand command, Canvas image, Orientation orientation = default)
    {
        var driver = new HidComDriverStreamDeckJpeg
        {
            KeyImageSize = Size,
            Rotation = ImageRotation.None,
            WindowArea = new OmbRectangle(0, 0, image.Width, image.Height),
            WindowUpdate = command,
        };

        IStreamDeckHidComDriver window = driver;

        // Not with the driver: it would make a turned image as wide and high as the screen again.
        IKeyBitmapDataAccess bitmap = orientation.Apply(image.ToBitmap());
        var turned = orientation.QuarterTurns % 2 == 1;
        var payload = OmbJpegEncoder.Default.Encode(bitmap.GetData().Span, turned ? image.Height : image.Width, turned ? image.Width : image.Height);

        foreach (var message in window.GetDisplayMessages(0, payload, new byte[driver.ReportSize]))
        {
            if (!(message.IsFeatureReport ? target.WriteFeature(message.Data) : target.Write(message.Data)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Shows one image on the whole screen that is behind all keys, with "Update Full Screen
    /// Image" (0x08) of the main protocol. The image is sent with the size it has.
    /// </summary>
    /// <returns>False if the device did not take the reports.</returns>
    public bool ShowPanel(Canvas image, Orientation orientation)
    {
        const int headerSize = 8;

        IKeyBitmapDataAccess bitmap = orientation.Apply(image.ToBitmap());
        var turned = orientation.QuarterTurns % 2 == 1;
        var payload = OmbJpegEncoder.Default.Encode(bitmap.GetData().Span, turned ? image.Height : image.Width, turned ? image.Width : image.Height);

        var report = new byte[GetDriver(Size).ReportSize];
        var room = report.Length - headerSize;
        var pages = (payload.Length + room - 1) / room;

        for (var page = 0; page < pages; page++)
        {
            var sent = page * room;
            var length = Math.Min(room, payload.Length - sent);

            Array.Clear(report);
            report[0] = 0x02;
            report[1] = 0x08;
            report[3] = (byte)(sent + length == payload.Length ? 1 : 0);
            report[4] = (byte)length;
            report[5] = (byte)(length >> 8);
            report[6] = (byte)page;
            report[7] = (byte)(page >> 8);
            Array.Copy(payload, sent, report, headerSize, length);

            if (!target.Write(report))
            {
                return false;
            }
        }

        return true;
    }

    private IStreamDeckHidComDriver GetDriver(int size)
    {
        if (!drivers.TryGetValue((Protocol, size), out var driver))
        {
            driver = ProbeDrivers.Create(Protocol, size);
            drivers[(Protocol, size)] = driver;
        }

        return driver;
    }
}
