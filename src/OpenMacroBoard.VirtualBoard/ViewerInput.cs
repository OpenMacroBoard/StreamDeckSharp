using OpenMacroBoard.SDK;

namespace OpenMacroBoard.VirtualBoard;

internal enum ViewerInputKind
{
    None = 0,
    Button = 1,
    Dial = 2,
    Touch = 3,
}

/// <summary>
/// Something a viewer (a browser page) did with a part of the board that is not a key.
/// </summary>
internal readonly record struct ViewerInput(ViewerInputKind Kind, int Id)
{
    public bool IsDown { get; init; }

    public int Steps { get; init; }

    public TouchGesture Gesture { get; init; }

    public OmbPoint Position { get; init; }

    public OmbPoint EndPosition { get; init; }
}
