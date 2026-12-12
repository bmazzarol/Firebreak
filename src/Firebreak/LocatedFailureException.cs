using System;
using Microsoft.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// An exception that already carries its located diagnostic payload.
/// </summary>
/// <remarks>
/// Throw this from inside a pipeline stage when the failure is known and
/// located. <see cref="FirebreakPipeline.Capture{T}" /> and
/// <see cref="Ok{T}.Map{U}" /> surface it as an <see cref="Err{T}" /> with the
/// payload intact, instead of treating it as an internal generator bug.
/// </remarks>
#pragma warning disable RCS1194 // Exception constructors must be implemented; the GenerationError payload is required
public sealed class LocatedFailureException : Exception
{
    /// <summary>
    /// The located failure this exception carries.
    /// </summary>
    public GenerationError Error { get; }

    /// <summary>
    /// A failure whose location is already known.
    /// </summary>
    /// <param name="error">The located failure.</param>
    public LocatedFailureException(GenerationError error)
        : base(error is null ? "Generator failure." : error.Message)
    {
        Error = error ?? throw new ArgumentNullException(nameof(error));
    }

    /// <summary>
    /// A failure whose location is already known, with the exception that
    /// caused it.
    /// </summary>
    /// <param name="error">The located failure.</param>
    /// <param name="cause">The exception that triggered the failure.</param>
    public LocatedFailureException(GenerationError error, Exception cause)
        : base(error is null ? "Generator failure." : error.Message, cause)
    {
        Error = error ?? throw new ArgumentNullException(nameof(error));
    }

    /// <summary>
    /// An unlocated failure described by <paramref name="message" />.
    /// </summary>
    /// <param name="message">The human readable failure message.</param>
    public LocatedFailureException(string message)
        : base(message)
    {
        Error = GenerationError.Unlocated(FirebreakDescriptors.InternalError, message);
    }

    /// <summary>
    /// An unlocated failure described by <paramref name="message" /> and
    /// reported with <paramref name="descriptor" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    public LocatedFailureException(DiagnosticDescriptor descriptor, string message)
        : base(message)
    {
        Error = GenerationError.Unlocated(descriptor, message);
    }

    /// <summary>
    /// An unlocated failure described by <paramref name="message" />, with the
    /// exception that caused it.
    /// </summary>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="cause">The exception that triggered the failure.</param>
    public LocatedFailureException(string message, Exception cause)
        : base(message, cause)
    {
        Error = GenerationError.Unlocated(FirebreakDescriptors.InternalError, message);
    }
}

#pragma warning restore RCS1194
