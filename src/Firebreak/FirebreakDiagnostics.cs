using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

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
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var diagnostics = new List<Diagnostic>();

        foreach (var error in errors)
        {
            var diagnostic = error.ToDiagnostic();
            var key =
                error.Descriptor.Id + "|" + error.Message + "|" + error.Path + "|" + error.Span;

            if (seen.Add(key))
            {
                diagnostics.Add(diagnostic);
            }
        }

        return diagnostics.ToImmutableArray();
    }
}
