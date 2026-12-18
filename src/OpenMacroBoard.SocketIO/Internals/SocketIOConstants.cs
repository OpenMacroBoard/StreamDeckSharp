namespace OpenMacroBoard.SocketIO.Internals;

internal static class SocketIOConstants
{
    /// <summary>
    /// An identifier to make sure it doesn't collide with
    /// other UDP discovery mechanisms.
    /// </summary>
    public const string BeaconIdentifier = "#Rm7M?";

    /// <summary>
    /// The version of the meta structure and the packages this library speaks.
    /// </summary>
    public const int MetaVersion = 2;
}
