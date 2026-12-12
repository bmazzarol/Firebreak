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
    public void Execute(Compilation compilation, SourceProductionContext context)
    {
        var results = compilation.Root
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Select(node => Inspect(node))                      // Result<DeclarationInfo>
            .Partition();                                       // values + located failures

        context.AddSource("Generated.cs", results.Render());    // the good ones still emit
        context.ReportDiagnostics(results);                     // the bad ones point at the code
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
var result = FirebreakPipeline
    .Capture(() => GetAttribute(node))
    .Map(attribute => Parse(attribute))
    .Map(model => Render(model))
    .Match(
        value => context.AddSource("Generated.cs", value),
        errors => context.ReportDiagnostic(errors.Select(e => e.ToDiagnostic()))
    );
```

Nothing in the chain throws. `Capture` turns an unexpected exception into an
`Err` located at the node that was being processed, and a `LocatedFailureException`
keeps its own located payload.

## API

| Type | What it gives you |
| --- | --- |
| `Result<T>` | `Ok<T>` or `Err<T>`, with `Map`, `FlatMap`, `Guard`, `Match`, `ToDiagnostics` |
| `GenerationError` | descriptor, message, syntax tree and span, materialised with `ToDiagnostic()` |
| `EquatableArray<T>` | an `ImmutableArray<T>` that compares by value |
| `PartitionedResult<T>` | the values that succeeded and the failures that did not |
| `LocatedFailureException` | an exception that already carries its located error |
| `FirebreakPipeline` | `Capture`, `Partition`, `Combine`, `CombineMany`, `Zip` |
| `FirebreakDescriptorExtensions` | `descriptor.Fail(message, node)` for a located failure |
| `FirebreakSemanticHelpers` | null-safe `GetDeclaredSymbol`, `GetTypeInfo`, `GetConstantValue` |
| `FirebreakAttributeHelpers` | attribute and argument access that fails with a location |
| `FirebreakSourceOutputExtensions` | `AddSourceOrReport`, `ReportDiagnostics` |
| `IncrementalValuesProviderExtensions` | `MapResult`, `FlatMapResult`, `PartitionResults` |

## Using it in a generator

Firebreak is delivered as source. Roslyn runs generators inside the compiler
process, and a generator cannot depend on a library the consuming compilation
does not reference, so the helper layer is injected into the generator project
as source files.

```xml
<ItemGroup>
  <PackageReference Include="Firebreak" PrivateAssets="all" />
</ItemGroup>
```

Then include the source in the generator project:

```xml
<ItemGroup>
  <Compile Include="path\to\Firebreak\*.cs" />
</ItemGroup>
```

## Documentation

Full documentation is published at
[bmazzarol.github.io/Firebreak](https://bmazzarol.github.io/Firebreak/).
