![Firebreak](images/firebreak-icon.png)

# Firebreak

**A firebreak for Roslyn source generators.**

Firebreak turns generator pipeline failures into located diagnostics instead of
AD0001 crashes, so one bad template or bad semantic lookup does not silently
drop the whole generator output.

## Why

A Roslyn source generator is a pipeline. When a stage throws, Roslyn reports
`AD0001` and drops that generator's output for the pass. The user sees a stack
trace, not a compile error at the code that caused the problem.

Firebreak makes each stage return a value:

- `Ok<T>` means the stage produced a usable value.
- `Err<T>` means the stage failed and carries one or more located diagnostics.
- Errors flow through the pipeline as data, so unrelated items can still
  generate successfully.

## Core types

| Type | Use it when |
| --- | --- |
| `Result<T>` | A pipeline stage can succeed or fail. |
| `Ok<T>` | The stage produced a value. |
| `Err<T>` | The stage failed and has diagnostics to report. |
| `GenerationError` | The failure is describable as cache-stable data. |
| `EquatableArray<T>` | Error payloads must compare by value for incremental caching. |
| `PartitionedResult<T>` | Some items succeeded and some failed; report the failures without discarding the successes. |

## Basic pattern

```csharp
var result = FirebreakPipeline
    .Capture(() => ParseTemplate(template))
    .Map(analysis => analysis.GetSymbols())
    .Map(render);

context.AddSourceOrReport("Generated.cs", result);
```

Use the monadic pipeline inside generator code. Unwrap only at a clear boundary:
source output, diagnostics, tests, or a fallback renderer.

## See also

- [Getting Started](articles/getting-started.md)
- [Pipeline Pattern](articles/pipeline-pattern.md)
