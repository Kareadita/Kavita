using System;

namespace Kavita.Common;

/// <summary>
/// These are used for errors to send to the UI that should not be reported to Sentry
/// </summary>
public class KavitaException : Exception
{
    public KavitaException()
    { }

    public KavitaException(string message) : base(message)
    { }

    public KavitaException(string message, Exception inner)
        : base(message, inner) { }

    /// <param name="message">A localization key</param>
    /// <param name="args">Values for the key's placeholders</param>
    public KavitaException(string message, params object[] args) : base(message)
    {
        Args = args;
    }

    public object[] Args { get; } = [];
}
