# Incremental Generators

An incremental generator caches the output of every provider and only recomputes
a step when its input has changed. The driver decides whether something has
changed by comparing values, so every value that flows through a provider has to
compare by value.

## Why `ImmutableArray` is not enough

`ImmutableArray<T>` compares by reference. Two arrays with identical contents
produced by two passes of the same provider are not equal, so the driver
recomputes, re-reports, and re-reports.

`EquatableArray<T>` solves that. It wraps an `ImmutableArray<T>` and implements
`Equals` and `GetHashCode` over the elements, so `Err<T>` payloads are stable:

```csharp
var a = new Err<Model>(EquatableArray<GenerationError>.Create(error));
var b = new Err<Model>(EquatableArray<GenerationError>.Create(error));

a == b; // true, provided GenerationError is equal too
```

`GenerationError` is a record whose fields are a descriptor reference, a message
string, a syntax tree reference and a span. All of those are stable across
passes, which is why the error is kept as a syntax tree plus a span rather than
a `Location` object.

## The canonical chain

```csharp
public void Initialize(IncrementalGeneratorInitializationContext context)
{
    var targets = context.SyntaxProvider
        .CreateSyntaxFilterPredicate((node, _) => node is ClassDeclarationSyntax)
        .Select((node, cancellationToken) => Inspect(node, cancellationToken)); // Result<Model>

    var partitioned = targets.PartitionResults();

    context.RegisterSourceOutput(partitioned, (productionContext, partition) =>
    {
        if (!partition.HasErrors)
        {
            productionContext.AddSource("Generated.g.cs", Render(partition.Values));
        }

        productionContext.ReportDiagnostics(partition);
    });
}
```

`PartitionResults` is `Collect().Select(Partition)`, which is the shape the
driver wants when a single output depends on all the inputs.

## Choosing between `Combine` and `Collect`

- `Combine` merges two independent lanes into one value. Use it when the
  generator needs both halves at once.
- `Collect` gathers every result of a provider into an array. Use it before
  `Partition` when the output is a single file built from many declarations.
