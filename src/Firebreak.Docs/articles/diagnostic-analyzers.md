# Diagnostic Analyzers

The same `Result<T>` works in a diagnostic analyzer. The difference is who
reports: a generator reports through `SourceProductionContext`, an analyzer
reports through the analysis context it was given.

```csharp
public class MissingFailureMessageAnalyser : DiagnosticAnalyzer
{
    public void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableCompilationScoped();

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var result = CheckTarget(ctx.Node, ctx.SemanticModel, ctx.CancellationToken);
            if (result.IsErr)
            {
                foreach (var diagnostic in result.ToDiagnostics())
                {
                    ctx.ReportDiagnostic(diagnostic);
                }
            }
        }, SyntaxKind.IfStatement);
    }
}
```

An analyzer reports through Roslyn's own `ReportDiagnostic`, over the diagnostics
`ToDiagnostics` materialises from the stored descriptor and span. For an `Ok` the
array is empty, so the loop does nothing, which is what makes it safe to run at
the end of a stage. A single located failure does not need the loop: a
`GenerationError` converts straight to a diagnostic with `ToDiagnostic()`.

## Rules that must carry a message

A descriptor without a message is a bad rule. Every descriptor in this
repository is constructed with a message and a help link, and the analyzer that
enforces it is
[Tuxedo's `MissingFailureMessageAnalyser`](https://github.com/bmazzarol/Tuxedo).
