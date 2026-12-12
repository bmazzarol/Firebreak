# The Pipeline Pattern

A generator pipeline is a sequence of stages: find the syntax, resolve the
semantics, build a model, render source. Each stage can fail. The question is
what the pipeline does when it does.

## Two states

```csharp
Result<T> = Ok<T>(value) | Err<T>(EquatableArray<GenerationError>)
```

`Map` on an `Ok` runs the function and wraps the result. `Map` on an `Err` is a
no-op that keeps the accumulated errors. `Match` is the only place a result is
unwrapped:

```csharp
result.Match(
    value => context.AddSource("out.g.cs", value),
    errors => report(context, errors)
);
```

## Composition rules

| Operation | Input | Result when everything succeeds | Result when something fails |
| --- | --- | --- | --- |
| `Map(f)` | `Result<T>` | `Ok<f(value)>` | `Err` with the original errors |
| `FlatMap(f)` | `Result<T>`, `f` returns `Result<U>` | whatever `f` returns | `Err` with the original errors |
| `Combine(a, b)` | two `Result<T>` | the left value | merged errors from both |
| `CombineMany(xs)` | `IEnumerable<Result<T>>` | the first `Ok` | merged errors from every `Err` |
| `Zip(a, b)` | `Result<A>`, `Result<B>` | `(a, b)` | merged errors from both lanes |
| `Partition(xs)` | `IEnumerable<Result<T>>` | all values | values **and** errors together |

`Partition` is the important one. It is the only operation that refuses to throw
away work: the declarations that succeeded still produce source, the ones that
did not produce diagnostics.

```csharp
var partition = FirebreakPipeline.Partition(
    root.DescendantNodes().OfType<ClassDeclarationSyntax>().Select(Generate)
);

if (!partition.HasErrors)
{
    context.AddSource("Generated.g.cs", render(partition.Values));
}
else
{
    context.ReportDiagnostics(partition);
}
```

## Throwing is still allowed

Stage functions may throw. Two things happen then:

- a `LocatedFailureException` keeps its payload, so the thrown error is reported
  at the location the code already knew
- anything else becomes an `Err` located at the node passed to `Capture`, using
  `FB0001`

That means the generator never surfaces `AD0001`, because the exception never
leaves the stage.
