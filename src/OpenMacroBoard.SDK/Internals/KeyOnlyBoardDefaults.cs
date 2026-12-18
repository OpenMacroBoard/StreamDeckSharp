using System;
using System.Runtime.CompilerServices;

namespace OpenMacroBoard.SDK.Internals;

/// <summary>
/// What <see cref="IMacroBoard"/> answers for a board that only implements the members for
/// keys: every key is a display and a button, and there is nothing else.
/// </summary>
internal sealed class KeyOnlyBoardDefaults
{
    private static readonly ConditionalWeakTable<IMacroBoard, KeyOnlyBoardDefaults> Instances = [];

    private readonly IMacroBoard board;

    private KeyOnlyBoardDefaults(IMacroBoard board)
    {
        this.board = board;

        Layout = BoardLayout.FromKeys(board.Keys);
        board.KeyStateChanged += OnKeyStateChanged;
    }

    public event EventHandler<ButtonEventArgs>? ButtonStateChanged;

    public BoardLayout Layout { get; }

    public static KeyOnlyBoardDefaults For(IMacroBoard board)
    {
        return Instances.GetValue(board, static b => new KeyOnlyBoardDefaults(b));
    }

    /// <summary>
    /// For the events a board that only has keys never raises: the handler is not kept.
    /// </summary>
    public static void IgnoreHandler(Delegate? handler)
    {
        _ = handler;
    }

    private void OnKeyStateChanged(object? sender, KeyEventArgs e)
    {
        ButtonStateChanged?.Invoke(board, new ButtonEventArgs(e.Key, e.IsDown));
    }
}
