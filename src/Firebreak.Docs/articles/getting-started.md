# Getting Started

Firebreak is a helper layer for Roslyn source generators and diagnostic
analyzers. It does not replace a generator; it gives a generator a way to express
failure as a value so a bad declaration produces a diagnostic at the declaration
instead of an `AD0001` at the compilation.

## Install

```shell
dotnet add package Firebreak
```

Roslyn compiles generators inside the compiler process, so a generator's
dependencies are resolved by that process rather than by the compilation being
built. Firebreak ships its dll in `analyzers/dotnet/cs`, the folder NuGet hands
to the compiler, so generator code can use the types from a plain package
reference.

```xml
<ItemGroup>
  <PackageReference Include="Firebreak" PrivateAssets="all" />
</ItemGroup>
```

`PrivateAssets="all"` keeps the reference private to the generator project. The
generated code never mentions Firebreak, so the consuming compilation does not
need it.

## The first pipeline

Every stage returns a `Result<T>`, so a failure travels to the output as a value
instead of taking the generator down with it.

```csharp
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;

[Generator]
public class HelloGenerator : ISourceGenerator
{
    public void Initialize(GeneratorInitializationContext context) { }

    public void Execute(GeneratorExecutionContext context)
    {
        var root = context.Compilation.SyntaxTrees.First().Root;

        var rendered = FirebreakPipeline
            .Capture(() => FindTarget(root), root)
            .Map(target => BuildModel(target))
            .Map(model => Render(model));

        context.AddSourceOrReport("Hello.g.cs", rendered);
    }
}
```

`Capture` returns `Ok<T>` when the stage succeeds. If the stage throws, the
exception is converted into `Err<T>` located at the node that was being
processed. If the stage throws a `LocatedFailureException`, its own payload is
used unchanged, and a failure handler that itself throws is reported rather than
left to crash the driver.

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

Not every input is syntax. A generator may read an additional file, or
configuration that has no node to point at. `AtFile` takes a path, the text of
that file and the span to squiggle:

```csharp
var text = file.GetText();

return descriptor.FailFile(
    ex.Message,
    file.Path,
    text,
    new TextSpan(20, 12)
);
```

The line and character are worked out from the span, a span that runs off the end
of the file is clamped, and nothing in the payload is a syntax node, so the driver
can still compare the failure by value. The diagnostic is squiggled in the file
that failed instead of the compilation.

When the failure is "this file is malformed", `FailLine` points at a whole line
and `FailValue` at the first occurrence of a string.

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

return MissingTemplate.Fail($"the method '{model.Name}' has no template string", node);
```

A `GenerationError` converts to `Result<T>` for any `T`, so the failure does not
have to name the type it would have produced. `FirebreakPipeline.Fail<T>` is the
same thing written out, and it is still the right tool where the compiler cannot
infer the type, for example a ternary that mixes an `Ok` with an `Err`, or a
collection literal of results.

`FirebreakDescriptors.InternalError` (`FB0001`) is the fallback used when no
descriptor is supplied.
