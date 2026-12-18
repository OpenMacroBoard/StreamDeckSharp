using System;

namespace OpenMacroBoard.SDK;

/// <summary>
/// Tells where and how a touch surface was touched.
/// </summary>
public class TouchEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TouchEventArgs"/> class for a touch
    /// that did not move.
    /// </summary>
    /// <param name="touchSurface">The index of the surface in <see cref="IMacroBoard.TouchSurfaces"/>.</param>
    /// <param name="gesture">The kind of touch.</param>
    /// <param name="position">The position of the touch.</param>
    public TouchEventArgs(int touchSurface, TouchGesture gesture, OmbPoint position)
        : this(touchSurface, gesture, position, position)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TouchEventArgs"/> class.
    /// </summary>
    /// <param name="touchSurface">The index of the surface in <see cref="IMacroBoard.TouchSurfaces"/>.</param>
    /// <param name="gesture">The kind of touch.</param>
    /// <param name="position">The position where the touch started.</param>
    /// <param name="endPosition">The position where the touch ended.</param>
    public TouchEventArgs(int touchSurface, TouchGesture gesture, OmbPoint position, OmbPoint endPosition)
    {
        TouchSurface = touchSurface;
        Gesture = gesture;
        Position = position;
        EndPosition = endPosition;
    }

    /// <summary>
    /// Gets the index of the surface in <see cref="IMacroBoard.TouchSurfaces"/>.
    /// </summary>
    public int TouchSurface { get; }

    /// <summary>
    /// Gets the kind of touch.
    /// </summary>
    public TouchGesture Gesture { get; }

    /// <summary>
    /// Gets the position where the touch started, within <see cref="TouchSurfaceInfo.Size"/>.
    /// </summary>
    public OmbPoint Position { get; }

    /// <summary>
    /// Gets the position where the touch ended. It only differs from <see cref="Position"/>
    /// for a <see cref="TouchGesture.Flick"/>.
    /// </summary>
    public OmbPoint EndPosition { get; }
}
