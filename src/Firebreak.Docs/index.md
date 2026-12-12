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
| `Result<T>` | The pipeline type. `Map`, `FlatMap`, `Match`, `ToDiagnostics` |
| `GenerationError` | Descriptor, message, syntax tree, span |
| `EquatableArray<T>` | `ImmutableArray` that compares by value |
| `PartitionedResult<T>` | Values that succeeded, failures that did not |

## Articles

- [Getting started](articles/getting-started.md)
- [The pipeline pattern](articles/pipeline-pattern.md)
- [Incremental generators](articles/incremental-generators.md)
- [Diagnostic analyzers](articles/diagnostic-analyzers.md)
