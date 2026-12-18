using OpenMacroBoard.SDK;
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Linq;
using System.Text.Json;

namespace OpenMacroBoard.VirtualBoard;

/// <summary>
/// The messages between the server and a viewer (the browser page). The protocol is
/// described in the README of this project.
/// </summary>
internal static class ViewerProtocol
{
    public const byte KeyImageMessageType = 1;
    public const int KeyImageHeaderSize = 7;

    public static byte[] BoardMessage(VirtualBoardSettings settings, InMemoryMacroBoard board, string? boardEndpoint)
    {
        var keyCount = board.Keys.Count;

        return Write(json =>
        {
            json.WriteString("type", "board");
            json.WriteString("deviceName", settings.DeviceName);

            if (boardEndpoint is null)
            {
                json.WriteNull("endpoint");
            }
            else
            {
                json.WriteString("endpoint", boardEndpoint);
            }

            json.WriteNumber("countX", settings.KeysX);
            json.WriteNumber("countY", settings.KeysY);
            json.WriteNumber("keySize", settings.KeySize);
            json.WriteNumber("gapSize", settings.KeyGap);
            json.WriteNumber("brightness", board.Brightness);

            // Everything the board has besides its keys. Positions are in the coordinates
            // of the keys: the first key starts at 0, 0.
            json.WriteStartArray("displays");

            foreach (var display in board.Displays.Skip(keyCount))
            {
                json.WriteStartObject();
                json.WriteNumber("id", display.Id);
                WriteArea(json, display.Area);
                json.WriteNumber("pixelWidth", display.Size.Width);
                json.WriteNumber("pixelHeight", display.Size.Height);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("buttons");

            foreach (var button in board.Buttons.Skip(keyCount))
            {
                json.WriteStartObject();
                json.WriteNumber("id", button.Id);
                WriteArea(json, button.Area);
                WriteLink(json, "display", button.Display?.Id);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("dials");

            foreach (var dial in board.Dials)
            {
                json.WriteStartObject();
                json.WriteNumber("id", dial.Id);
                WriteArea(json, dial.Area);
                json.WriteNumber("stepsPerTurn", dial.StepsPerTurn);
                WriteLink(json, "button", dial.Button?.Id);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("touchSurfaces");

            foreach (var touchSurface in board.TouchSurfaces)
            {
                json.WriteStartObject();
                json.WriteNumber("id", touchSurface.Id);
                WriteArea(json, touchSurface.Area);
                json.WriteNumber("rangeX", touchSurface.Size.Width);
                json.WriteNumber("rangeY", touchSurface.Size.Height);
                WriteLink(json, "display", touchSurface.Display?.Id);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        });
    }

    public static byte[] ButtonStateMessage(int buttonId, bool isDown)
    {
        return Write(json =>
        {
            json.WriteString("type", "buttonState");
            json.WriteNumber("button", buttonId);
            json.WriteBoolean("down", isDown);
        });
    }

    public static byte[] DialMessage(int dialId, int steps)
    {
        return Write(json =>
        {
            json.WriteString("type", "dial");
            json.WriteNumber("dial", dialId);
            json.WriteNumber("steps", steps);
        });
    }

    public static byte[] KeyStateMessage(int keyId, bool isDown)
    {
        return Write(json =>
        {
            json.WriteString("type", "keyState");
            json.WriteNumber("key", keyId);
            json.WriteBoolean("down", isDown);
        });
    }

    public static byte[] BrightnessMessage(byte percent)
    {
        return Write(json =>
        {
            json.WriteString("type", "brightness");
            json.WriteNumber("percent", percent);
        });
    }

    /// <summary>
    /// Binary message: type (1 byte), display ID, width and height (2 bytes each, little endian),
    /// then the pixels as RGBA, row by row. A width and height of zero mean a black display.
    /// The display of a key has the ID of the key.
    /// </summary>
    public static byte[] KeyImageMessage(int keyId, KeyBitmap image)
    {
        IKeyBitmapDataAccess access = image;
        var bgr = access.GetData().Span;

        var width = bgr.IsEmpty ? 0 : access.Width;
        var height = bgr.IsEmpty ? 0 : access.Height;
        var pixelCount = width * height;

        var message = new byte[KeyImageHeaderSize + pixelCount * 4];
        message[0] = KeyImageMessageType;
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(1), (ushort)keyId);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(3), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(5), (ushort)height);

        var rgba = message.AsSpan(KeyImageHeaderSize);

        for (var i = 0; i < pixelCount; i++)
        {
            rgba[i * 4] = bgr[i * 3 + 2];
            rgba[i * 4 + 1] = bgr[i * 3 + 1];
            rgba[i * 4 + 2] = bgr[i * 3];
            rgba[i * 4 + 3] = 255;
        }

        return message;
    }

    /// <summary>
    /// Reads a key message of a viewer: <c>{"type":"key","key":3,"down":true}</c>.
    /// </summary>
    public static bool TryReadKeyMessage(ReadOnlySpan<byte> utf8Json, out int keyId, out bool isDown)
    {
        keyId = 0;
        isDown = false;

        try
        {
            var reader = new Utf8JsonReader(utf8Json);

            if (!JsonDocument.TryParseValue(ref reader, out var document))
            {
                return false;
            }

            using (document)
            {
                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("type", out var type)
                    || type.ValueKind != JsonValueKind.String
                    || type.GetString() != "key"
                    || !root.TryGetProperty("key", out var key)
                    || !key.TryGetInt32(out keyId)
                    || !root.TryGetProperty("down", out var down)
                    || (down.ValueKind != JsonValueKind.True && down.ValueKind != JsonValueKind.False))
                {
                    return false;
                }

                isDown = down.GetBoolean();
                return true;
            }
        }
        catch (JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            // For example a number where no number is expected.
            return false;
        }
    }

    /// <summary>
    /// Reads a message of a viewer that is not about a key:
    /// <c>{"type":"button","button":9,"down":true}</c>,
    /// <c>{"type":"dial","dial":0,"steps":-2}</c> or
    /// <c>{"type":"touch","surface":0,"gesture":"flick","x":10,"y":20,"endX":300,"endY":25}</c>
    /// (gesture: tap, longPress or flick; endX and endY only for a flick).
    /// </summary>
    public static bool TryReadInputMessage(ReadOnlySpan<byte> utf8Json, out ViewerInput input)
    {
        input = default;

        try
        {
            var reader = new Utf8JsonReader(utf8Json);

            if (!JsonDocument.TryParseValue(ref reader, out var document))
            {
                return false;
            }

            using (document)
            {
                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("type", out var type)
                    || type.ValueKind != JsonValueKind.String)
                {
                    return false;
                }

                switch (type.GetString())
                {
                    case "button":
                        if (!TryGetInt(root, "button", out var buttonId)
                            || !root.TryGetProperty("down", out var down)
                            || (down.ValueKind != JsonValueKind.True && down.ValueKind != JsonValueKind.False))
                        {
                            return false;
                        }

                        input = new ViewerInput(ViewerInputKind.Button, buttonId) { IsDown = down.GetBoolean() };
                        return true;

                    case "dial":
                        if (!TryGetInt(root, "dial", out var dialId) || !TryGetInt(root, "steps", out var steps))
                        {
                            return false;
                        }

                        input = new ViewerInput(ViewerInputKind.Dial, dialId) { Steps = steps };
                        return true;

                    case "touch":
                        if (!TryGetInt(root, "surface", out var surfaceId)
                            || !TryGetInt(root, "x", out var x)
                            || !TryGetInt(root, "y", out var y)
                            || !root.TryGetProperty("gesture", out var gestureName)
                            || gestureName.ValueKind != JsonValueKind.String)
                        {
                            return false;
                        }

                        TouchGesture gesture;

                        switch (gestureName.GetString())
                        {
                            case "tap":
                                gesture = TouchGesture.Tap;
                                break;
                            case "longPress":
                                gesture = TouchGesture.LongPress;
                                break;
                            case "flick":
                                gesture = TouchGesture.Flick;
                                break;
                            default:
                                return false;
                        }

                        var position = new OmbPoint(x, y);
                        var endPosition = position;

                        if (gesture == TouchGesture.Flick)
                        {
                            if (!TryGetInt(root, "endX", out var endX) || !TryGetInt(root, "endY", out var endY))
                            {
                                return false;
                            }

                            endPosition = new OmbPoint(endX, endY);
                        }

                        input = new ViewerInput(ViewerInputKind.Touch, surfaceId)
                        {
                            Gesture = gesture,
                            Position = position,
                            EndPosition = endPosition,
                        };

                        return true;

                    default:
                        return false;
                }
            }
        }
        catch (JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            // For example a number where no number is expected.
            return false;
        }
    }

    private static bool TryGetInt(JsonElement root, string name, out int value)
    {
        value = 0;

        return root.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value);
    }

    private static void WriteArea(Utf8JsonWriter json, OmbRectangle area)
    {
        json.WriteNumber("x", area.X);
        json.WriteNumber("y", area.Y);
        json.WriteNumber("width", area.Width);
        json.WriteNumber("height", area.Height);
    }

    private static void WriteLink(Utf8JsonWriter json, string name, int? id)
    {
        if (id is null)
        {
            json.WriteNull(name);
        }
        else
        {
            json.WriteNumber(name, id.Value);
        }
    }

    private static byte[] Write(Action<Utf8JsonWriter> writeProperties)
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            writeProperties(json);
            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
