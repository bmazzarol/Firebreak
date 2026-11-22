![Firebreak](firebreak-icon.png)

# Firebreak

A source-only Result/diagnostics layer for building **incremental Roslyn source generators**.

## Why

When a source generator throws mid-pipeline, Roslyn reports `AD0001` and silently
drops that generator's entire output for the pass. The user sees a stack trace, not
a compile error at their code. Firebreak makes every failure a *value* that flows
through the pipeline and becomes a precise, located `Diagnostic` at the point of
failure — a firebreak, not a wildfire.

## Shape (v1, design phase)

- Single-file, source-only delivery (netstandard2.0, injected via a
  `buildTransitive` props file — the PolySharp pattern).
- `Result<T>` union with implicit conversions (`T -> Ok<T>`, `GenerationError -> Result<T>`).
- Everything carried through the incremental pipeline is value-equatable
  (records; `EquatableArray`; `SourceRef` instead of `SyntaxNode`/`Location`).
- No opinionated combinators — only what real dogfooding on
  [Cutout](https://github.com/bmazzarol/Cutout) and [Tuxedo](https://github.com/bmazzarol/Tuxedo) demands.

## Usage pattern

Use `Result<T>` monadically inside the generator pipeline, then unwrap only at
clear boundaries: source output, diagnostic reporting, tests, or fallback
rendering.

Typical pipeline:

```csharp
var result = FirebreakPipeline
    .Capture(() => ParseTemplate(template))
    .Map(analysis => analysis.GetSymbols())
    .Map(render);

context.AddSourceOrReport("Generated.cs", result);
```

Unwrap helpers:

```csharp
result.Match(value => Render(value), errors => "/* failed */");

if (result.Try(out var value))
{
    Emit(value);
}

var value = result.UnwrapOr(defaultValue);
var rendered = result.UnwrapOrElse(errors => Fallback(errors));
```

Use `Unwrap()` only when failure should loudly throw, for tests or trusted
boundary code. Inside incremental generators, prefer `AddSourceOrReport`,
`Report`, `Partition`, `Zip`, and `Match` so failures become diagnostics instead
of `AD0001`.

## Status

Core v1 API is implemented in `src/Firebreak/Firebreak.cs`, with a local smoke
test in `src/Firebreak.Tests/`. The API is still moving toward the real
monorepo integration; no shipped NuGet package yet.

## Dev

```sh
nix-shell shell.nix --run 'dotnet build src/Firebreak/Firebreak.csproj'
```

## Attributions

[Fireproof icons created by Magnific](https://www.flaticon.com/free-icons/fireproof)
