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

## Status

Scaffold only. The API is under design discussion; nothing in `src/` is shipped
yet. A validated spike (2026-10) proved the caching, diagnostics-location, and
zip/combine behaviours this design needs.

## Dev

```sh
nix-shell shell.nix --run 'dotnet build src/Firebreak/Firebreak.csproj'
```

## Attributions

[Fireproof icons created by Magnific](https://www.flaticon.com/free-icons/fireproof)
