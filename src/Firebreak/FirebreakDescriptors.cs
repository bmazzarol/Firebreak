using Microsoft.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// The descriptors Firebreak uses when a consumer has not supplied one.
/// </summary>
/// <remarks>
/// A generator should define its own descriptors for the failures it expects.
/// These exist so an unexpected exception still produces a readable diagnostic
/// instead of <c>AD0001</c>.
/// </remarks>
public static class FirebreakDescriptors
{
    /// <summary>
    /// Reported when a pipeline stage threw something the generator did not
    /// expect.
    /// </summary>
    public static readonly DiagnosticDescriptor InternalError = new DiagnosticDescriptor(
        "FB0001",
        "Generator pipeline failure",
        "The generator caught a failure it could not recover from: {0}",
        "Firebreak",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
}
