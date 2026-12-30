![Firebreak](firebreak-icon.png)

# Firebreak

**Generator failures that point at the code that caused them.**

Located failures and Result pipelines for Roslyn source generators, so one bad declaration reports a diagnostic instead of crashing the compiler, and the good declarations still generate.

[![Nuget](https://img.shields.io/nuget/v/Firebreak)](https://www.nuget.org/packages/Firebreak/) [![Coverage](https://sonarcloud.io/api/project_badges/measure?project=bmazzarol_Firebreak&metric=coverage)](https://sonarcloud.io/summary/new_code?id=bmazzarol_Firebreak) [![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=bmazzarol_Firebreak&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=bmazzarol_Firebreak) [![CD Build](https://github.com/bmazzarol/Firebreak/actions/workflows/cd-build.yml/badge.svg)](https://github.com/bmazzarol/Firebreak/actions/workflows/cd-build.yml) [![Check Markdown](https://github.com/bmazzarol/Firebreak/actions/workflows/check-markdown.yml/badge.svg)](https://github.com/bmazzarol/Firebreak/actions/workflows/check-markdown.yml)

[:running: **_Getting Started_**](https://bmazzarol.github.io/Firebreak/articles/getting-started.html) | [:books: **_Documentation_**](https://bmazzarol.github.io/Firebreak/)

## Why?

A source generator that throws is reported as `AD0001 The generator ... failed with an uncaught exception`. That tells you nothing about which declaration is broken and which one is fine, and in a real project the diagnostic points at nothing you can click.

The other option is worse: `continue` on null. That is how a generator ends up emitting a `class Foo { }` with a broken name, or silently skipping a declaration because the semantic model returned null.

Firebreak is a small set of value types and helpers that let a generator express every stage of its pipeline as a value, keep the location of the failure, and let one bad declaration fail without taking the good ones with it.

```csharp
[Generator]
public class MyGenerator : ISourceGenerator
{
    public void Initialize(GeneratorInitializationContext context) { }

    public void Execute(GeneratorExecutionContext context)
    {
        var root = context.Compilation.SyntaxTrees.First().Root;

        var partition = Result.Partition(
            root.DescendantNodes()
                .OfType<ClassDeclarationSyntax>()
                .Select(node => Inspect(node))          // Result<DeclarationInfo>
        );

        context.AddSource("Generated.cs", Render(partition.Values)); // the good ones still emit
        context.ReportDiagnostics(partition);                         // the bad ones point at the code
    }
}
```

A failure is a value, so it survives the incremental driver, compares by value,
and carries the syntax node it came from.

## Install

```shell
dotnet add package Firebreak
```

## How it works

`Result<T>` is a two-state type. `Ok<T>` holds the value, `Err<T>` holds an
`EquatableArray<GenerationError>` where every error has a descriptor, a message
and a syntax node location.

```csharp
var rendered = Result
    .Capture(() => GetAttribute(node))
    .Map(attribute => Parse(attribute))
    .Map(model => Render(model));

context.AddSourceOrReport("Generated.cs", rendered);
```

A stage that throws does not take the generator down with it. `Capture` turns an
unexpected exception into an `Err` located at the node that was being processed,
a `LocatedFailureException` keeps its own located payload, and a handler that
throws is reported instead of crashing the driver.

A cancelled compilation is the one exception allowed to propagate. It is not a
failure of the code being generated, and reporting it as one hides the reason the
compilation stopped.

## Query syntax

`Result<T>` also carries the LINQ names: `Select` is `Map`, and `SelectMany` is
`FlatMap`. They delegate to the same implementation, so a pipeline can be written
with the C# query syntax instead of chained calls - each `from` clause lowers to
a `SelectMany` and each `select` to a `Select`:

```csharp
var pipeline =
    from method in candidates
    from symbol in GetDeclaredSymbol(method, model, token)
    from parts in Parse(symbol, token)
    select Render(parts);
```

The compiler fuses the last `from` with the `select`, so the three-argument
`SelectMany(collectionSelector, resultSelector)` overload is what makes a
multi-stage query compile. Like `Map` and `FlatMap`, a selector that throws
becomes a located diagnostic instead of `AD0001`; the optional descriptor says
which one to report, defaulting to `FirebreakDescriptors.InternalError` (FB0001).

A `where` clause lowers to `Where`, the query name for `Guard`: the predicate
returns the located failure that rejects the value, or `null` when the value is
acceptable. Unlike `Where` over a sequence, which drops what the predicate
rejects, it keeps the value and turns the rejection into the result's failure.

## API

| Type | What it gives you |
| --- | --- |
| `Result` | the non-generic companion that builds a `Result<T>`: `Ok`, `Err`, `From`, `Cast`, `Collect`, `Partition`, `Validate`, `Capture`, `Fail`. It is not generic, so `Result.Ok(value)` infers the type the value carries |
| `Result<T>` | `Ok<T>` or `Err<T>`, with `Map`, `FlatMap`, `Guard`, `ToDiagnostics`, the LINQ aliases `Select`/`SelectMany`/`Where`, and the Result primitives (`OrElse`, `UnwrapOr`, `UnwrapOrElse`) - see the [pipeline pattern article](https://bmazzarol.github.io/Firebreak/articles/pipeline-pattern.html) |
| `GenerationError` | descriptor, message, syntax tree and span, materialised with `ToDiagnostic()` |
| `EquatableArray<T>` | an `ImmutableArray<T>` that compares by value |
| `PartitionedResult<T>` | the values that succeeded and the failures that did not |
| `LocatedFailureException` | an exception that already carries its located error |
| `FirebreakDescriptorExtensions` | `descriptor.Fail(message, node)` for a located failure |
| `FirebreakSemanticHelpers` | null-safe `GetDeclaredSymbol`, `GetTypeInfo`, `GetConstantValue` |
| `FirebreakAttributeHelpers` | attribute and argument access that fails with a location |
| `FirebreakSourceOutputExtensions` | `AddSourceOrReport`, `ReportDiagnostics` |
| `IncrementalValuesProviderExtensions` | `PartitionResults` |

## Using it in a generator

Roslyn runs generators inside the compiler process, so the assemblies a
generator touches are resolved by that process, not by the compilation being
built. Firebreak puts its dll in the package's `analyzers/dotnet/cs` folder as
well as the usual `lib` folder, which is the folder NuGet hands to the
compiler, so an ordinary package reference is enough for generator code to use
the types.

```xml
<ItemGroup>
  <PackageReference Include="Firebreak" PrivateAssets="all" />
</ItemGroup>
```

`PrivateAssets="all"` keeps the reference private to the generator project. The
generated code never mentions Firebreak, so the consuming compilation should not
carry it.

When your generator is packaged for other people the same rule applies to it.
NuGet ships the contents of a package, so Firebreak.dll has to travel in your
package's `analyzers/dotnet/cs` folder next to the generator, or the generator
fails to initialise with `CS8784` on the consumer's machine.

## Documentation

Full documentation is published at
[bmazzarol.github.io/Firebreak](https://bmazzarol.github.io/Firebreak/).
