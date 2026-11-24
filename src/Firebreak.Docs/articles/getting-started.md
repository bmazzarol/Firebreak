# Getting Started

Firebreak is a helper layer for incremental Roslyn source generators. It does
not replace a generator; it gives the generator a way to report failures as
diagnostics instead of throwing through the Roslyn pipeline.

## Add the package

```shell
dotnet add package Firebreak
```

Then import the types:

```csharp
using Firebreak;
```

## Wrap a risky stage

```csharp
var result = FirebreakPipeline.Capture(
    () => ParseTemplate(template),
    originNode,
    MyTemplateDescriptor
);
```

`Capture` returns `Result<T>`. Exceptions become located `Err<T>` values. The
origin node tells Roslyn where the squiggle should appear.

## Emit or report

```csharp
context.AddSourceOrReport("Generated.cs", result);
```

If the result is `Ok<string>`, Firebreak calls `AddSource`. If it is
`Err<T>`, Firebreak reports the diagnostics and does not emit broken source.

## Keep good work alive

```csharp
var partitioned = FirebreakPipeline.Partition(perSymbolResults);

context.AddSource(render(partitioned.Values));

foreach (var diagnostic in partitioned.Errors)
{
    context.ReportDiagnostic(diagnostic.ToDiagnostic());
}
```

One bad symbol does not discard all generated source for the compilation.
