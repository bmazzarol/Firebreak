using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Firebreak;

/// <summary>
/// Turns located failures into the diagnostics a context should report.
/// </summary>
/// <remarks>
/// Two stages can fail in exactly the same way - the same descriptor, the same
/// message, the same location - and reporting the identical diagnostic twice
/// reads like a compiler bug. Reporting is deduplicated so a failure is only
/// ever seen once.
/// </remarks>
internal static class FirebreakDiagnostics
{
    internal static ImmutableArray<Diagnostic> Distinct(IEnumerable<GenerationError> errors)
    {
        var seen =
            new HashSet<(
                string Id,
                string Message,
                SyntaxTree? Tree,
                string? Path,
                TextSpan Span
            )>();
        var diagnostics = new List<Diagnostic>();

        foreach (var error in errors)
        {
            var diagnostic = error.ToDiagnostic();

            // the rendered message is what the author reads, so two failures
            // that differ only in their arguments are two failures. The tree or
            // file a failure sits in is part of where it is, so the same offset
            // in two files is also two failures
            var key = (
                diagnostic.Id,
                diagnostic.GetMessage(CultureInfo.InvariantCulture),
                error.Tree,
                error.Path,
                error.Span
            );

            if (seen.Add(key))
            {
                diagnostics.Add(diagnostic);
            }
        }

        return diagnostics.ToImmutableArray();
    }
}
