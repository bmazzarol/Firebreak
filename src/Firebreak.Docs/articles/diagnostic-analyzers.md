# Diagnostic Analyzers

The same `Result<T>` works in a diagnostic analyzer. The difference is who
reports: a generator reports through `SourceProductionContext`, an analyzer
reports through the analysis context it was given.

```csharp
public class MissingFailureMessageAnalyzer : DiagnosticAnalyzer
{
    public void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableCompilationScoped();

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var result = CheckTarget(ctx.Node, ctx.SemanticModel, ctx.CancellationToken);
            ctx.Report(result);
        }, SyntaxKind.IfStatement);
    }
}
```

`Report` is defined for `SyntaxNodeAnalysisContext`, `OperationAnalysisContext`
and `CompilationAnalysisContext`. Each one walks the `Err` payload and calls
`ReportDiagnostic` with the diagnostic materialised from the stored descriptor
and span. For an `Ok` it does nothing, which is what makes it safe to call at
the end of a stage.

## Rules that must carry a message

A descriptor without a message is a bad rule. Every descriptor in this
repository is constructed with a message and a help link, and the analyzer that
enforces it is
[Tuxedo's `MissingFailureMessageAnalyzer`](https://github.com/bmazzarol/Tuxedo).
