# Firebreak

![Firebreak](images/firebreak-icon.png)

**Generator failures that point at the code that caused them.**

Located failures and Result pipelines for Roslyn source generators, so one bad declaration reports a diagnostic instead of crashing the compiler, and the good declarations still generate.

```shell
dotnet add package Firebreak
```

## The problem

A source generator that throws is reported as:

```text
AD0001 The generator ... failed with an uncaught exception
```

That diagnostic has no location, no declaration, and no way to tell which of the
twenty declarations in the file caused it. The usual workaround is worse: `if
(x == null) continue;`. That silences the failure and lets the generator emit
`class  { }` with an empty name.

Firebreak makes every stage of a generator pipeline a value. Failures carry the
syntax node they came from, compare by value so the incremental driver can cache
them, and never discard the declarations that succeeded.

## The shape

```csharp
Result<T> = Ok<T>(value) | Err<T>(EquatableArray<GenerationError>)
```

| Type | Purpose |
| --- | --- |
| `Result<T>` | The pipeline type. `Map`, `FlatMap`, `Guard`, `Where`, `ToDiagnostics`, and the Result primitives (`OrElse`, `UnwrapOr`, `UnwrapOrElse`) - see the [pipeline pattern article](articles/pipeline-pattern.md) |
| `GenerationError` | Descriptor, message, syntax tree, span |
| `EquatableArray<T>` | `ImmutableArray` that compares by value |
| `PartitionedResult<T>` | Values that succeeded, failures that did not |

## Articles

- [Getting started](articles/getting-started.md)
- [The pipeline pattern](articles/pipeline-pattern.md)
- [Incremental generators](articles/incremental-generators.md)
- [Diagnostic analyzers](articles/diagnostic-analyzers.md)

## Breaking changes carried by the next release

The 1.0 surface carried members with no call site across the monorepo's on-main
repos. This change removes them, and the next release off main - the tag after
1.0.5 - ships without them. A consumer still calling one of them pins 1.0.5
until it migrates; for that consumer the removal is the breaking change the
next major announces.

- `Result<T>.Match` - the fold is covered by `IsOk`, `Try`, `UnwrapOr` and
  `UnwrapOrElse`, and the boundary helpers consume a result for you.
- `Result.Zip`, `Combine`, `CombineMany` - genuinely dead; `Partition`
  already keeps every value and every failure from a collection.
- `MapResult`, `FlatMapResult` - superseded by `Select` over `Result.Map` and
  `Result.FlatMap`, and by the query syntax planned for the provider extensions.
- The analyzer-context `Report` extensions - an analyzer reports with
  `ReportDiagnostic` over `result.ToDiagnostics()`, which is what the
  [diagnostic analyzers article](articles/diagnostic-analyzers.md) shows.
- `Result<T>.FlatMap` gains an optional `DiagnosticDescriptor` parameter, so a
  throwing selector can name the diagnostic it becomes. The parameter is
  source-compatible - every existing `FlatMap(selector)` call keeps compiling -
  but it changes the compiled signature, so a consumer compiled against 1.0.x
  and linked against the new assembly needs a recompile. That recompile rides
  the same next release as the removals above.
- `EquatableArray<T>.GetEnumerator` returns the immutable array's struct
  enumerator (`ImmutableArray<T>.Enumerator`) instead of `IEnumerator<T>`,
  dropping the per-element bounds check and the iterator allocation.
  `foreach` binds statically to the method it finds, so code compiled against
  1.0.5 that iterates an `EquatableArray<T>` throws `MissingMethodException`
  against the new assembly until it recompiles - stronger than the `FlatMap`
  note above, where only the compiled signature changes and the call site
  keeps working.
- `FirebreakPipeline` is gone, and with it `Result<T>.Ok` and `Result<T>.Err`.
  `Result` is now a non-generic companion class beside `Result<T>`, and it is
  the single way to build a result: `Result.Ok(value)`, `Result.Err<T>(error)`,
  `Result.Capture(...)`, `Result.Partition(...)`. It is not generic, so
  `Result.Ok(value)` still infers `T` from the value - which is the one thing
  `FirebreakPipeline` was for. `Result<T>` keeps its implicit conversions from
  a value, a `GenerationError` and an `EquatableArray<GenerationError>`, which
  is what a `return` inside a method whose signature already names `T` uses.
  Migration is mechanical: `FirebreakPipeline.X(...)` becomes `Result.X(...)`,
  and `Result<T>.Ok(x)` becomes `Result.Ok(x)`.

`Guard`, `Validate`, `OrElse`, `UnwrapOr` and `UnwrapOrElse` stay: the first two
have wave-3 adopters, and the last three are the standard Result primitives,
documented in the [pipeline pattern article](articles/pipeline-pattern.md).
