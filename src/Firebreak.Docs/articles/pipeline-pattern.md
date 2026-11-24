# Pipeline Pattern

Firebreak is designed for incremental Roslyn pipelines. The goal is simple:
failures should be values, not exceptions.

## Inside the pipeline

Use `Result<T>` for every stage.

```csharp
var pipeline = context.SyntaxProvider
    .CreateSyntaxProvider(IsCandidate, TryBuildDetails)
    .Select((details, token) => details
        .Map(ParseTemplate)
        .Map(RenderSource));
```

When a stage throws, `Map` turns it into `Err<T>`. When a result is already
`Err<T>`, the next `Map` short-circuits. That avoids re-running a stage for an
item that already failed.

## At the boundary

Only unwrap when the code has to choose between emitting source, reporting a
diagnostic, or falling back.

```csharp
context.RegisterSourceOutput(pipeline, (sourceContext, result) =>
{
    sourceContext.AddSourceOrReport("output.g.cs", result);
});
```

## Cache stability

Incremental providers compare values. `ImmutableArray<T>` does not compare
structurally, so Firebreak uses `EquatableArray<T>` in error payloads.

```csharp
var error = GenerationError.At(descriptor, message, node);
var cacheableFailure = new Err<string>(EquatableArray<GenerationError>.Create(error));
```

The same failure across two generator runs compares equal, so Roslyn does not
re-run the output stage just because the exception object changed.

## Prefer static descriptors

Diagnostic descriptors should be static singletons. Building a descriptor per
failure makes failures cache-unstable and makes the diagnostic stream harder to
reason about.
