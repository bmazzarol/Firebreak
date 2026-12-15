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

## Two declarations, one file name

`AddSource` throws when a generator adds the same hint name twice. Roslyn reports
that throw as `AD0001` and drops the generator's whole output, so one colliding
name costs every file the generator produced.

Claim the name before you emit it:

```csharp
context.RegisterSourceOutput(templates.Collect(), (productionContext, results) =>
{
    var hintNames = new HintNameRegistry();

    foreach (var result in results)
    {
        productionContext.AddSourceOrReport(
            hintNames,
            $"{result.Name}.g.cs",
            result,
            result.Node
        );
    }
});
```

The second collision is reported as `FB0002` at the declaration that would have
produced it, and the first file is still emitted.

Scope the registry to the pass. Create it inside the collected action, not in the
generator's constructor: a registry that survives the run claims the same name in
every incremental pass and reports a collision that never happened.

If a colliding name is fine as long as it is unique, `Unique` returns a free name
instead of a diagnostic:

```csharp
var hintName = hintNames.Unique("Test.Test.g.cs"); // Test.Test-2.g.cs the second time
```

A generated file that is empty is not emitted. A stage that produced nothing has
nothing to write, and an empty file in the output compilation is noise the driver
has to carry.

The registry overload takes `Result<SourceText>` as well as `Result<string>`, so
a render stage that builds its output as text can claim a hint name without
converting to a string first.
