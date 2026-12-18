using OpenMacroBoard.SDK;
using System.Collections.Generic;
using System.Threading;

namespace OpenMacroBoard.VirtualBoard;

/// <summary>
/// Combines the buttons (keys included) several viewers (browser pages) hold into the state
/// of the board: a button is down while at least one viewer holds it.
/// </summary>
internal sealed class ViewerButtons
{
    private readonly Lock gate = new();
    private readonly InMemoryMacroBoard board;
    private readonly HashSet<long>[] buttonHolders;

    public ViewerButtons(InMemoryMacroBoard board)
    {
        this.board = board;
        buttonHolders = new HashSet<long>[board.Buttons.Count];

        for (var i = 0; i < buttonHolders.Length; i++)
        {
            buttonHolders[i] = [];
        }
    }

    /// <summary>
    /// Records that a viewer holds or releases a button. Buttons the board does not have are ignored.
    /// </summary>
    public void SetViewerButtonState(long viewerId, int buttonId, bool isDown)
    {
        if (buttonId < 0 || buttonId >= buttonHolders.Length)
        {
            return;
        }

        lock (gate)
        {
            var holders = buttonHolders[buttonId];

            if (isDown)
            {
                holders.Add(viewerId);
            }
            else
            {
                holders.Remove(viewerId);
            }

            // The board raises its event only if the state of the button really changes.
            board.SetButtonState(buttonId, holders.Count > 0);
        }
    }

    /// <summary>
    /// Releases every button a viewer holds, for example when its connection ends.
    /// </summary>
    public void ReleaseViewer(long viewerId)
    {
        for (var buttonId = 0; buttonId < buttonHolders.Length; buttonId++)
        {
            SetViewerButtonState(viewerId, buttonId, isDown: false);
        }
    }
}
