using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Firebreak;

/// <summary>
/// A failure that is fully describable as data.
/// </summary>
/// <remarks>
/// Everything in the payload is either a value or a reference that is stable
/// across incremental compilation passes, which is what lets the incremental
/// driver compare two failures and avoid reporting the same diagnostic twice.
/// The <see cref="SyntaxTree" /> is kept rather than a
/// <see cref="Location" /> so a precise location can be materialised when the
/// diagnostic is emitted.
/// </remarks>
/// <param name="Descriptor">The diagnostic descriptor to report the failure with.</param>
/// <param name="Message">The human readable failure message.</param>
/// <param name="Tree">The syntax tree the failure was located in, if any.</param>
/// <param name="Span">The span of the node the failure is attributed to.</param>
/// <param name="MessageArgs">Arguments for the descriptor's message format.</param>
public sealed record GenerationError(
    DiagnosticDescriptor Descriptor,
    string Message,
    SyntaxTree? Tree,
    TextSpan Span,
    ImmutableArray<string> MessageArgs
)
{
    /// <summary>
    /// A failure located at <paramref name="node" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame for the failure.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError At(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node
    )
    {
        return At(descriptor, message, node, ImmutableArray<string>.Empty);
    }

    /// <summary>
    /// A failure located at <paramref name="node" /> with message arguments.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame for the failure.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError At(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node,
        ImmutableArray<string> messageArgs
    )
    {
        return node is null
            ? Unlocated(descriptor, message, messageArgs)
            : new GenerationError(descriptor, message, node.SyntaxTree, node.Span, messageArgs);
    }

    /// <summary>
    /// A failure with no syntax node to point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <returns>An unlocated <see cref="GenerationError" />.</returns>
    public static GenerationError Unlocated(DiagnosticDescriptor descriptor, string message)
    {
        return Unlocated(descriptor, message, ImmutableArray<string>.Empty);
    }

    /// <summary>
    /// A failure with no syntax node to point at, with message arguments.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>An unlocated <see cref="GenerationError" />.</returns>
    public static GenerationError Unlocated(
        DiagnosticDescriptor descriptor,
        string message,
        ImmutableArray<string> messageArgs
    )
    {
        return new GenerationError(
            descriptor,
            message,
            null,
            default,
            messageArgs.IsDefault ? ImmutableArray<string>.Empty : messageArgs
        );
    }

    /// <summary>
    /// Turns an exception into a located failure. The exception type and stack
    /// trace are deliberately discarded: an incremental generator needs a
    /// comparison friendly value, not a crash report.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="exception">The exception that escaped the stage.</param>
    /// <param name="origin">The node the stage was working on, if known.</param>
    /// <returns>A <see cref="GenerationError" /> describing the exception.</returns>
    public static GenerationError FromException(
        DiagnosticDescriptor descriptor,
        Exception exception,
        SyntaxNode? origin
    )
    {
        return At(descriptor, exception.Message, origin);
    }

    /// <summary>
    /// A copy of this failure with different message arguments.
    /// </summary>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A new <see cref="GenerationError" /> with the same location.</returns>
    public GenerationError WithMessageArgs(params string[] messageArgs)
    {
        return new GenerationError(Descriptor, Message, Tree, Span, messageArgs.ToImmutableArray());
    }

    /// <summary>
    /// True when the failure can be pointed at a node.
    /// </summary>
    public bool IsLocated => Tree is not null;

    /// <summary>
    /// Materialises the failure as a Roslyn diagnostic.
    /// </summary>
    /// <returns>A diagnostic located at the failing node, or <c>Location.None</c>.</returns>
    /// <remarks>
    /// A descriptor whose message format has placeholders is only useful when
    /// the failure carries arguments for them. When it does not, the failure's
    /// own message is passed as the argument, so the diagnostic never renders a
    /// literal <c>{0}</c>.
    /// </remarks>
    public Diagnostic ToDiagnostic()
    {
        var location = Tree is null ? Location.None : Tree.GetLocation(Span);

        if (!MessageArgs.IsEmpty)
        {
            return Diagnostic.Create(Descriptor, location, MessageArgs.ToArray());
        }

        if (
            !string.IsNullOrEmpty(Message)
            && Descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture).IndexOf('{') >= 0
        )
        {
            return Diagnostic.Create(Descriptor, location, Message);
        }

        return Diagnostic.Create(Descriptor, location);
    }
}
