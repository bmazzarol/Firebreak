using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Firebreak;

/// <summary>
/// Failure constructors that hang off the descriptor a generator already has.
/// </summary>
/// <remarks>
/// A <see cref="GenerationError" /> converts to <see cref="Result{T}" />
/// implicitly, so a stage can return a failure without naming the type it would
/// have produced.
/// <para>
/// Two shapes are supported and they are deliberately different.
/// <c>Fail(message, node)</c> states the message outright, which suits a
/// descriptor whose format is a single <c>{0}</c>.
/// <c>Fail(node, args...)</c> uses the descriptor's own message format as the
/// template, which suits a descriptor that describes the failure once and lets
/// the caller supply the values. Never pass both.
/// </para>
/// </remarks>
public static class FirebreakDescriptorExtensions
{
    /// <summary>
    /// A failure described by this descriptor, located at
    /// <paramref name="node" /> when one is given.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="node">The syntax node to blame, if any.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError Fail(
        this DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node = null
    ) => GenerationError.At(descriptor, message, node);

    /// <summary>
    /// A failure described by this descriptor whose message is rendered from the
    /// descriptor's own format, located at <paramref name="node" /> when one is
    /// given.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="node">The syntax node to blame, if any.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError Fail(
        this DiagnosticDescriptor descriptor,
        SyntaxNode? node,
        params string[] messageArgs
    ) => GenerationError.AtFormat(descriptor, node, messageArgs);

    /// <summary>
    /// A failure located in an additional file, which has no syntax tree to
    /// point at.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The human readable failure message.</param>
    /// <param name="path">The path of the additional file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailFile(
        this DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        TextSpan span
    ) => GenerationError.AtFile(descriptor, message, path, text, span);

    /// <summary>
    /// A failure located in an additional file, with a message and arguments for
    /// the descriptor's message format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="message">The failure message used when the descriptor has no
    /// message format placeholders.</param>
    /// <param name="path">The path of the additional file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailFile(
        this DiagnosticDescriptor descriptor,
        string message,
        string path,
        SourceText text,
        TextSpan span,
        ImmutableArray<string> messageArgs
    ) => GenerationError.AtFile(descriptor, message, path, text, span, messageArgs);

    /// <summary>
    /// A failure located in an additional file whose message is rendered from the
    /// descriptor's own format.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="path">The path of the additional file to blame.</param>
    /// <param name="text">The text of that file.</param>
    /// <param name="span">The span inside that file to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailFile(
        this DiagnosticDescriptor descriptor,
        string path,
        SourceText text,
        TextSpan span,
        params string[] messageArgs
    ) => GenerationError.AtFormatFile(descriptor, path, text, span, messageArgs);

    /// <summary>
    /// A failure located at a line of an additional file.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="file">The additional file to blame.</param>
    /// <param name="line">The zero based line to squiggle.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailLine(
        this DiagnosticDescriptor descriptor,
        AdditionalText file,
        int line,
        params string[] messageArgs
    )
    {
        var text = file.GetText();
        return text is null
            ? GenerationError.Unlocated(descriptor, $"The file {file.Path} has no content.")
            : GenerationError.AtLine(
                descriptor,
                string.Empty,
                file.Path,
                text,
                line,
                messageArgs.ToImmutableArray()
            );
    }

    /// <summary>
    /// A failure located at the first occurrence of <paramref name="value" /> in
    /// an additional file.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="file">The additional file to blame.</param>
    /// <param name="value">The text to point at.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailValue(
        this DiagnosticDescriptor descriptor,
        AdditionalText file,
        string value,
        params string[] messageArgs
    )
    {
        var text = file.GetText();
        return text is null
            ? GenerationError.Unlocated(descriptor, $"The file {file.Path} has no content.")
            : GenerationError.AtValue(
                descriptor,
                string.Empty,
                file.Path,
                text,
                value,
                messageArgs.ToImmutableArray()
            );
    }

    /// <summary>
    /// A failure caused by an analyzer configuration option. Editor config
    /// values have no syntax tree and no location the compiler can squiggle, so
    /// the message is the only thing the user can act on.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="key">The option that is wrong.</param>
    /// <param name="value">The value the option has.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailOption(
        this DiagnosticDescriptor descriptor,
        string key,
        string value
    ) => GenerationError.Unlocated(descriptor, $"The {key} option is set to '{value}'.");

    /// <summary>
    /// A failure caused by an option the user forgot to set.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="key">The option that is missing.</param>
    /// <returns>A <see cref="GenerationError" /> ready to return from a stage.</returns>
    public static GenerationError FailMissingOption(
        this DiagnosticDescriptor descriptor,
        string key
    ) => GenerationError.Unlocated(descriptor, $"The {key} option is not set.");

    /// <summary>
    /// A failure whose message comes from the descriptor's own format, filled
    /// with <paramref name="messageArgs" />, located nowhere.
    /// </summary>
    /// <param name="descriptor">The descriptor to report the failure with.</param>
    /// <param name="messageArgs">Arguments for the descriptor's message format.</param>
    /// <returns>An unlocated <see cref="GenerationError" />.</returns>
    public static GenerationError FailFormat(
        this DiagnosticDescriptor descriptor,
        params string[] messageArgs
    ) => GenerationError.Unlocated(descriptor, string.Empty, messageArgs.ToImmutableArray());
}
