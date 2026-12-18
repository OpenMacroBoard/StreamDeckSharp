using System;

namespace OpenMacroBoard.Examples.RecordingGuide;

/// <summary>
/// The user asked to start the current task again (R instead of an answer), for example
/// because they did not look at the device in time.
/// </summary>
public sealed class RetryTaskException : Exception
{
    public RetryTaskException()
        : base("The user asked to start the task again.")
    {
    }

    public RetryTaskException(string message)
        : base(message)
    {
    }

    public RetryTaskException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
