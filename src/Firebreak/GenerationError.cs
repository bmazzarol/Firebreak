using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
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
/// <para>
/// The message is rendered once, when the failure is created. A descriptor
/// whose message format has placeholders is filled with
/// <paramref name="MessageArgs" />; a descriptor with no placeholders uses the
/// message the caller supplied. A caller that supplies neither gets the
/// descriptor's own text, so a failure is never reported with an empty message.
/// There is never a second, unused message string hiding behind the arguments.
/// </para>
/// </remarks>
/// <param name="Descriptor">The diagnostic descriptor to report the failure with.</param>
/// <param name="Message">The rendered failure message.</param>
/// <param name="Tree">The syntax tree the failure was located in, if any.</param>
/// <param name="Span">The span of the node the failure is attributed to.</param>
/// <param name="MessageArgs">Arguments for the descriptor's message format.</param>
/// <param name="Path">The file the failure is located in, when there is no
/// syntax tree to point at. Additional files have no syntax tree, so a failure
/// in one of them is located by path and span.</param>
/// <param name="Positions">The line and character of the span, worked out from
/// the file's text when the failure is created.</param>
public sealed record GenerationError(
    DiagnosticDescriptor Descriptor,
    string Message,
    SyntaxTree? Tree,
    TextSpan Span,
    EquatableArray<string> MessageArgs,
    string? Path = null,
    LinePositionSpan? Positions = null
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
    ) => At(descriptor, message, node, ImmutableArray<string>.Empty);

    /// <summary>
    /// A failure located at <paramref name="node" />, rendered from the
    /// descriptor's message format with <paramref name="messageArgs" />.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The failure message used when the descriptor has no
    /// message format placeholders.</param>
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
            : new GenerationError(
                descriptor,
                Render(descriptor, message, messageArgs),
                node.SyntaxTree,
                node.Span,
                messageArgs
            );
    }

    /// <summary>
    /// A failure located at <paramref name="node" />, rendered from the
    /// descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="node">The syntax node to blame for the failure.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtFormat(
        DiagnosticDescriptor descriptor,
        SyntaxNode? node,
        params string[] messageArgs
    ) => At(descriptor, string.Empty, node, messageArgs.ToImmutableArray());

    /// <summary>
    /// A failure located in a file that has no syntax tree, such as an
    /// additional file.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file, used to work out the line and
    /// character of the span.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtFile(
        DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        TextSpan span
    ) => AtFile(descriptor, message, path, text, span, ImmutableArray<string>.Empty);

    /// <summary>
    /// A failure located in a file that has no syntax tree, with arguments for
    /// the descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The failure message used when the descriptor has no
    /// message format placeholders.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file, used to work out the line and
    /// character of the span.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtFile(
        DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        TextSpan span,
        ImmutableArray<string> messageArgs
    )
    {
        var start = Math.Min(span.Start, text.Length);
        var end = Math.Min(span.End, text.Length);

        return new GenerationError(
            descriptor,
            Render(descriptor, message, messageArgs),
            null,
            new TextSpan(start, Math.Max(end - start, 0)),
            messageArgs,
            path,
            new LinePositionSpan(Position(text, start), Position(text, end))
        );
    }

    /// <summary>
    /// A failure located at a line of a file that has no syntax tree.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="line">The zero based line to squiggle.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtLine(
        DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        int line
    ) => AtLine(descriptor, message, path, text, line, ImmutableArray<string>.Empty);

    /// <summary>
    /// A failure located at a line of a file that has no syntax tree, rendered
    /// from the descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The failure message used when the descriptor has no
    /// message format placeholders.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="line">The zero based line to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtLine(
        DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        int line,
        ImmutableArray<string> messageArgs
    ) => AtFile(descriptor, message, path, text, LineSpan(text, line), messageArgs);

    /// <summary>
    /// A failure located at the first occurrence of <paramref name="value" /> in
    /// a file that has no syntax tree. The whole file when the value is not
    /// there.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="value">The text to search for.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtValue(
        DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        string value
    ) => AtValue(descriptor, message, path, text, value, ImmutableArray<string>.Empty);

    /// <summary>
    /// A failure located at the first occurrence of <paramref name="value" /> in
    /// a file that has no syntax tree, rendered from the descriptor's message
    /// format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The failure message used when the descriptor has no
    /// message format placeholders.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="value">The text to search for.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtValue(
        DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        string value,
        ImmutableArray<string> messageArgs
    )
    {
        var index = text.ToString().IndexOf(value, StringComparison.Ordinal);
        return index < 0
            ? AtFile(descriptor, message, path, text, new TextSpan(0, text.Length), messageArgs)
            : AtFile(
                descriptor,
                message,
                path,
                text,
                new TextSpan(index, value.Length),
                messageArgs
            );
    }

    /// <summary>
    /// A failure located in a file that has no syntax tree, rendered from the
    /// descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="path">The path of the file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A located <see cref="GenerationError" />.</returns>
    public static GenerationError AtFormatFile(
        DiagnosticDescriptor descriptor,
        string path,
        SourceText text,
        TextSpan span,
        params string[] messageArgs
    ) => AtFile(descriptor, string.Empty, path, text, span, messageArgs.ToImmutableArray());

    /// <summary>
    /// A failure with no syntax node to point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <returns>An unlocated <see cref="GenerationError" />.</returns>
    public static GenerationError Unlocated(DiagnosticDescriptor descriptor, string message) =>
        Unlocated(descriptor, message, ImmutableArray<string>.Empty);

    /// <summary>
    /// A failure with no syntax node to point at, with message arguments.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The failure message used when the descriptor has no
    /// message format placeholders.</param>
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
            Render(descriptor, message, messageArgs),
            null,
            default,
            messageArgs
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
    ) => At(descriptor, exception.Message, origin);

    /// <summary>
    /// A copy of this failure with different message arguments. The message is
    /// rendered again from the descriptor's format.
    /// </summary>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A new <see cref="GenerationError" /> with the same location.</returns>
    public GenerationError WithMessageArgs(params string[] messageArgs)
    {
        return new GenerationError(
            Descriptor,
            Render(Descriptor, Message, messageArgs.ToImmutableArray()),
            Tree,
            Span,
            messageArgs.ToImmutableArray(),
            Path,
            Positions
        );
    }

    /// <summary>
    /// True when the failure can be pointed at something.
    /// </summary>
    public bool IsLocated => Tree is not null || Path is not null;

    private Location LocationFor()
    {
        if (Tree is not null)
        {
            return Tree.GetLocation(Span);
        }

        return Path is null ? Location.None : Location.Create(Path, Span, Positions ?? default);
    }

    /// <summary>
    /// Materialises the failure as a Roslyn diagnostic.
    /// </summary>
    /// <returns>A diagnostic located at the failing node, or <c>Location.None</c>.</returns>
    /// <remarks>
    /// Roslyn builds the diagnostic message from the descriptor's own message
    /// format and the arguments handed to <c>Diagnostic.Create</c>, so the
    /// rendered <see cref="Message" /> is only used when there are no arguments
    /// to fill the format. Passing the message and the arguments at once would
    /// format the descriptor twice and produce a doubled prefix.
    /// </remarks>
    public Diagnostic ToDiagnostic()
    {
        var arguments = MessageArgs.IsEmpty
            ? new object[] { Message }
            : MessageArgs.Select(a => (object)a).ToArray();

        return Diagnostic.Create(Descriptor, LocationFor(), arguments);
    }

    // The descriptor's format is the template, the arguments are the payload. A
    // caller that supplies both a message and arguments is understood as
    // "render the format", so there is only ever one message in the payload.
    private static string Render(
        DiagnosticDescriptor descriptor,
        string message,
        ImmutableArray<string> messageArgs
    )
    {
        var args = messageArgs.IsDefault ? ImmutableArray<string>.Empty : messageArgs;

        if (args.IsEmpty)
        {
            if (!string.IsNullOrEmpty(message))
            {
                return message;
            }

            // the caller asked for the format but had nothing to put in it, so
            // the descriptor's own text is the message the author should see.
            // Formatting with no arguments would throw on any placeholder, so
            // the only thing it adds is unescaping the doubled braces that
            // stand for literal ones; anything else the format holds is a
            // placeholder that cannot be filled, and the raw text is the only
            // thing that can still be read.
            var descriptorFormat = descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture);

            return descriptorFormat.Replace("{{", "{").Replace("}}", "}");
        }

        var format = descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture);

        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args.ToArray());
        }
        catch (FormatException)
        {
            // the format and the arguments do not line up; the caller's own
            // message is the only thing that can still be read
            return string.IsNullOrEmpty(message) ? format : message;
        }
    }

    private static TextSpan LineSpan(SourceText text, int line)
    {
        var lines = text.Lines;
        var index = Math.Max(0, Math.Min(line, lines.Count - 1));
        var current = lines[index];
        return new TextSpan(current.Start, Math.Max(current.End - current.Start, 0));
    }

    // Additional files never become syntax trees, so the line and character have
    // to be worked out from the text when the failure is created. Counting here
    // keeps the payload a plain value, which is what the incremental driver needs
    // to compare two failures. Roslyn's own line collection is used so a lone \r
    // is counted as a line break exactly the way the compiler counts it.
    private static LinePosition Position(SourceText text, int offset)
    {
        var lines = text.Lines;

        if (text.Length == 0 || lines.Count == 0)
        {
            return new LinePosition(0, 0);
        }

        var position = Math.Min(Math.Max(offset, 0), text.Length);
        var index = 0;

        while (index < lines.Count - 1 && lines[index + 1].Start <= position)
        {
            index++;
        }

        var line = lines[index];
        var length = Math.Max(line.End - line.Start, 0);
        var column = Math.Min(Math.Max(position - line.Start, 0), length);

        return new LinePosition(index, column);
    }
}
