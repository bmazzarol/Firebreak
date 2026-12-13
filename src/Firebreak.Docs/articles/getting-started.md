# Getting Started

Firebreak is a helper layer for Roslyn source generators and diagnostic
analyzers. It does not replace a generator; it gives a generator a way to express
failure as a value so a bad declaration produces a diagnostic at the declaration
instead of an `AD0001` at the compilation.

## Install

```shell
dotnet add package Firebreak
```

Firebreak is delivered as source. Roslyn compiles generators inside the compiler
process, and a generator cannot reference a library that the consuming
compilation does not also reference, so the helper layer is injected into the
generator project as source files.

```xml
<ItemGroup>
  <!-- the package carries build/Firebreak/*.cs and build/Firebreak.props -->
  <PackageReference Include="Firebreak" PrivateAssets="all" />
</ItemGroup>
```

If you vendor the sources instead, include them directly:

```xml
<ItemGroup>
  <Compile Include="Firebreak/*.cs" />
</ItemGroup>
```

## The first pipeline

Every stage returns a `Result<T>`, so nothing throws on the way to the output.

```csharp
using Firebreak;

[Generator]
public class HelloGenerator : ISourceGenerator
{
    public void Execute(Compilation compilation, SourceProductionContext context)
    {
        var rendered = FirebreakPipeline
            .Capture(() => FindTarget(compilation.Root), compilation.Root)
            .Map(target => BuildModel(target))
            .Map(model => Render(model));

        context.AddSourceOrReport("Hello.g.cs", rendered);
    }
}
```

`Capture` returns `Ok<T>` when the stage succeeds. If the stage throws, the
exception is converted into `Err<T>` located at the node that was being
processed. If the stage throws a `LocatedFailureException`, its own payload is
used unchanged.

## Reporting

`AddSourceOrReport` emits the source on success and reports the diagnostics on
failure:

```csharp
context.AddSourceOrReport("Hello.g.cs", rendered);
```

The emitted diagnostic is located at the syntax node captured by
`GenerationError.At`, so the squiggle appears on the declaration that caused the
problem.

## Failures without a syntax tree

Not every input is syntax. A generator may read an additional file, a template
from disk, or configuration that has no node to point at. `AtLocation` takes a
tree and a location, and `AtFile` takes a path and the text behind it:

```csharp
return FirebreakPipeline.FailFile(
    descriptor,
    ex.Message,
    file.Path,
    file.Content,
    new TextSpan(20, 12),
    messageArgs
);
```

`AtFile` works the line and character out of the span, clamps a span that runs off
the end of the file, and returns a plain `Tree` and `Location`. Nothing in the
payload is a syntax node, so the driver can still compare it by value and the
diagnostic is squiggled in the file that failed instead of the compilation.

## Descriptors

A generator should define its own descriptors for the failures it expects:

```csharp
private static readonly DiagnosticDescriptor MissingTemplate = new DiagnosticDescriptor(
    "MYGEN001",
    "Template is missing",
    "The method '{0}' declares [Template] with no template string.",
    "MyGenerator",
    DiagnosticSeverity.Error,
    true,
    "https://example.com/rules/missing-template"
);

return FirebreakPipeline.Fail<Model>(MissingTemplate, model.Name, node);
```

`FirebreakDescriptors.InternalError` (`FB0001`) is the fallback used when no
descriptor is supplied.
