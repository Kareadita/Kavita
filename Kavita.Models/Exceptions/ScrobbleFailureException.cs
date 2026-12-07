using System;
using Kavita.Common;
using Kavita.Models.Entities.Enums.KavitaPlus;

namespace Kavita.Models.Exceptions;

public class ScrobbleFailureException : KavitaException
{
    public ScrobbleFailureReason Reason { get; }

    public ScrobbleFailureException(ScrobbleFailureReason reason, string message) : base(message)
    {
        Reason = reason;
    }

    public ScrobbleFailureException(ScrobbleFailureReason reason, string message, Exception inner)
        : base(message, inner)
    {
        Reason = reason;
    }
}
