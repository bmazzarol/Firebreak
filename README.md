![Firebreak](firebreak-icon.png)

# Firebreak

**A firebreak for Roslyn source generators.**

Firebreak turns generator pipeline failures into located diagnostics instead of
AD0001 crashes, so one bad template or bad semantic lookup does not silently
drop the whole generator output.

[![CI Build](https://github.com/bmazzarol/Firebreak/actions/workflows/ci-build.yml/badge.svg)](https://github.com/bmazzarol/Firebreak/actions/workflows/ci-build.yml) [![Check Markdown](https://github.com/bmazzarol/Firebreak/actions/workflows/check-markdown.yml/badge.svg)](https://github.com/bmazzarol/Firebreak/actions/workflows/check-markdown.yml)

[:running: **_Getting Started_**](https://bmazzarol.github.io/Firebreak/articles/getting-started.html) | [:books: **_Documentation_**](https://bmazzarol.github.io/Firebreak/)

## Why

When a source generator throws mid-pipeline, Roslyn reports `AD0001` and
silently drops that generator's entire output for the pass. The user sees a
stack trace, not a compile error at their code. Firebreak makes every failure a
*value* that flows through the pipeline and becomes a precise, located
`Diagnostic` at the point of failure — a firebreak, not a wildfire.

## Shape

- `netstandard2.0` helper layer for incremental Roslyn source generators.
- `Result<T>` union with implicit conversions (`T -> Ok<T>`,
  `GenerationError -> Result<T>`).
- Everything carried through the incremental pipeline is value-equatable
  (records, `EquatableArray`, and a located `GenerationError` payload).
- No opinionated combinators — only what real dogfooding on
  [Cutout](https://github.com/bmazzarol/Cutout) and
  [Tuxedo](https://github.com/bmazzarol/Tuxedo) demands.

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

Use `Unwrap()` only when failure should be surfaced loudly, for tests or trusted
boundary code. Inside incremental generators, prefer `AddSourceOrReport`,
`Report`, `Partition`, `Zip`, and `Match` so failures become diagnostics instead
of `AD0001`.

## Status

The core v1 API is implemented in `src/Firebreak/Firebreak.cs`, with xUnit
coverage in `src/Firebreak.Tests/`. The repository is wired for the bmazzarol
monorepo release process and docfx docs.

## Development

```sh
nix-shell shell.nix --run 'dotnet test'
nix-shell shell.nix --run 'dotnet pack src/Firebreak/Firebreak.csproj -o .packages'
```

## Attributions

[Fireproof icons created by Magnific](https://www.flaticon.com/free-icons/fireproof)
