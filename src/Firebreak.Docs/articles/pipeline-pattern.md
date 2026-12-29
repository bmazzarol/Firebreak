# The Pipeline Pattern

A generator pipeline is a sequence of stages: find the syntax, resolve the
semantics, build a model, render source. Each stage can fail. The question is
what the pipeline does when it does.

## Two states

```csharp
Result<T> = Ok<T>(value) | Err<T>(EquatableArray<GenerationError>)
```

`Map` on an `Ok` runs the function and wraps the result. `Map` on an `Err` is a
no-op that keeps the accumulated errors. A result is read at the boundary -
`AddSourceOrReport` and `ReportDiagnostics` emit or report it - or, inside a
stage, through `IsOk`, `Try`, `UnwrapOr` and `UnwrapOrElse`:

```csharp
if (result.IsOk)
{
    context.AddSource("out.g.cs", result.Unwrap());
}
else
{
    context.ReportDiagnostics(result);
}
```

## Composition rules

| Operation | Input | Result when everything succeeds | Result when something fails |
| --- | --- | --- | --- |
| `Map(f)` | `Result<T>` | `Ok<f(value)>` | `Err` with the original errors |
| `FlatMap(f)` | `Result<T>`, `f` returns `Result<U>` | whatever `f` returns | `Err` with the original errors |
| `Partition(xs)` | `IEnumerable<Result<T>>` | all values | values **and** errors together |
| `Validate(v, gs)` | a value and guard functions | `Ok(v)` | `Err` with every guard failure collected |
| `Guard(g)` | `Result<T>`, `g` returns an error or `null` | the same value | the guard's error |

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

## Query syntax: Select, SelectMany and Where

`Map` and `FlatMap` are the Rust names. The LINQ names for the same shapes are
`Select` and `SelectMany`, and `Result<T>` carries both: they delegate to
`Map`/`FlatMap`, which stay the single implementation, so every rule above -
short-circuiting, exception capture, and the optional descriptor, which defaults
to `FirebreakDescriptors.InternalError` (FB0001) - applies to both names. It
carries `Where` too, as the query name for `Guard`.

The reason to keep both is the C# query syntax. It lowers each chained `from`
clause to a `SelectMany` call and each `select` clause to a `Select`, so a whole
pipeline can be written declaratively:

```csharp
var pipeline =
    from method in candidates
    from symbol in GetDeclaredSymbol(method, model, token)
    from parts in Parse(symbol, token)
    select Render(parts);
```

The compiler fuses the last `from` with the `select` into a single call, which
is why the three-argument `SelectMany(collectionSelector, resultSelector)`
overload exists: the two-argument form alone does not compile a multi-stage
query. An error at any stage short-circuits the rest, exactly as the chained
`FlatMap` calls would.

A `where` clause lowers to `Where`, and `Result<T>` carries it as the query name
for `Guard`: the predicate returns the located failure that rejects the value,
or `null` when the value is acceptable. Unlike `Where` over a sequence, which
drops what the predicate rejects, it keeps the value and turns the rejection
into the result's failure, so the squiggle still points at the code:

```csharp
var pipeline =
    from method in candidates
    where method.IsLocal ? null : LocalSymbol.Fail("cannot generate a local", method)
    from symbol in GetDeclaredSymbol(method, model, token)
    select Render(symbol);
```

A guard that rejects the value stops the query there, exactly as the chained
`Guard` calls would; a failure already in the pipeline passes through untouched.

## Guards

`FlatMap` replaces the value with whatever the next stage produces. A guard keeps
it and only decides whether the value is usable, which is the shape most
"is this symbol worth generating" checks actually have:

```csharp
var model = resolved
    .Guard(symbol => symbol.IsLocal ? null : LocalSymbol.Fail("cannot generate a local", symbol))
    .Map(symbol => BuildModel(symbol));
```

A predicate overload exists when the check is a simple boolean and the message
is enough on its own:

```csharp
resolved.Guard(symbol => symbol.Name.Length > 0, EmptyName, "the symbol has no name", node)
```

Inside a query expression the same check is a `where` clause, written with the
`Guard` shape so the rejection keeps its located failure. A guard never runs on
an `Err`: there is no value to validate, so the existing errors pass through
untouched.

## Several questions at once

A guard answers one question and stops at the first problem. When a value has to
pass several checks, `Validate` runs all of them and collects every failure:

```csharp
var checked = FirebreakPipeline.Validate(
    template,
    value => value.Length == 0 ? EmptyTemplate.Fail("the template is empty", node) : null,
    value => value.Contains("{{") ? UnbalancedBraces.Fail("the braces are not balanced", node) : null
);
```

The author gets both diagnostics. Reporting only the first one makes them fix one
problem, recompile, and find the second.

## Value or fail

Generators keep meeting the same three shapes: a symbol or node that may not
exist, a node that may not be the type the stage needs, and a sequence of
per-item results that must all succeed. `From`, `Cast` and `Collect` are the
constructors for them, so the check is a value instead of an early return:

```csharp
var wrapper = FirebreakPipeline.From(
    wrapperType,
    LoadFailure.Fail(attributeNode, target.MethodName)
);

var body = FirebreakPipeline.Cast<MethodDeclarationSyntax>(
    declaration,
    ShapeFailure.Fail("not a method", declaration)
);

var frozen = FirebreakPipeline.Collect(groups.Select(Freeze));
```

`From` is the `ok_or` of the Result world: a reference type fails on null, a
nullable value type fails without a value, and a plain value type always
succeeds. `Cast` narrows a value to the type the stage needs, and fails with
the located error when it is not. `Collect` folds a sequence of results into
one: Ok with every value when every stage succeeded, Err with every failure
when any did not. Where `Partition` keeps the values and the failures together,
`Collect` keeps the values only when there are no failures - partial work is
not worth keeping.

## Result primitives

`OrElse`, `UnwrapOr` and `UnwrapOrElse` are the standard Result primitives. They
stay because a consumer arriving from another Result type should find the shapes
it already knows, not because a Firebreak pipeline needs them:

```csharp
Result<T> recovered = failing.OrElse(fallback);              // a failure becomes a success
T value = result.UnwrapOr(fallback);                        // the value, or a fixed fallback
T value = result.UnwrapOrElse(errors => Count(errors));    // the value, or one computed from the failures
```

`Unwrap` throws on a failure, which is why the fallbacks exist: inside a
generator a failure should become a diagnostic, not an exception.

## Editor config options

An analyzer configuration value has no syntax tree and no span, so a bad option
cannot be squiggled. It is reported as an unlocated failure that names the key
and the value the user actually wrote:

```csharp
var allowEmpty = options.TryGetBool("firebreak_allow_empty", ConfigFailure);

if (allowEmpty.IsErr)
{
    context.ReportDiagnostics(allowEmpty);
    return;
}
```

`TryGetBool` and `TryGetString` return a `Result`, so a missing or unparsable
option is a failure you can report. `IsEnabled` is the quiet version: it returns
a fallback and reports nothing.

## Failing a stage

`GenerationError` converts to `Result<T>` implicitly, so a stage can fail without
naming the type it would have produced:

```csharp
private static Result<TemplateParts> ReadParts(AttributeSyntax attribute)
{
    if (attribute.Arguments.Count == 0)
    {
        return TemplateFailure.Fail("the template argument is missing", attribute);
    }

    return FirebreakPipeline.Ok(Parse(attribute));
}
```

## Where the squiggle goes

`GenerationError` knows how to locate itself:

| factory | squiggle |
| --- | --- |
| `At(descriptor, message, node)` | the node, in the file it came from |
| `AtFile(descriptor, message, path, text, span)` | a span in a file that has no syntax tree |
| `Unlocated(descriptor, message)` | nowhere, `Location.None` |

Additional files never reach Roslyn as syntax trees, so a failure about one of
them is located by path. `AtFile` works the line and character out from the file's
text at the moment the error is created, which keeps the error a plain value —
the incremental driver compares two errors by equality, so a payload holding a
`SyntaxNode` or an `AdditionalText` would break incremental caching.

```csharp
var text = file.GetText(token);

return GenerationError.AtFile(
    TemplateConfigFailure,
    "the file names a method that does not exist",
    file.Path,
    text,
    new TextSpan(optionStart, optionEnd)
);
```

The descriptor extension version reads the same way, and takes message arguments
when the descriptor's format needs them:

```csharp
return TemplateConfigFailure.FailFile(
    "the file names a method that does not exist",
    file.Path,
    text,
    new TextSpan(optionStart, optionEnd),
    ImmutableArray.Create(methodName)
);
```

There is one rule about the two message shapes: a descriptor either takes a
message or takes arguments, never both. `Fail(descriptor, message)` fills the
descriptor's `{0}` with the message. `FailFormat(descriptor, "a", "b")` fills the
descriptor's own format with `a` and `b`. Passing both renders the format twice
and produces a doubled prefix.

## Throwing is still allowed

Stage functions may throw. Two things happen then:

- a `LocatedFailureException` keeps its payload, so the thrown error is reported
  at the location the code already knew
- anything else becomes an `Err` located at the node passed to `Capture`, using
  `FB0001`

That means the generator never surfaces `AD0001`, because the exception never
leaves the stage.

An exception that carries something the descriptor needs - a token position, a
file, a value - is worth handling explicitly. `Capture` takes an `onFailure` that
builds the error from the exception:

```csharp
FirebreakPipeline.Capture<Model, InvalidOperationException>(
    () => Resolve(model),
    exception => ResolveFailure.AtFormat(node, model.Name, exception.Message),
    node
);
```

When every exception from the stage is expected, leave the type argument out. The
handler still comes second, so the two forms read the same way:

```csharp
FirebreakPipeline.Capture(
    () => Resolve(model),
    exception => ResolveFailure.AtFormat(node, model.Name, exception.Message),
    node
);
```

The handler is allowed to be wrong. If it throws, or returns nothing, `Capture`
still reports something: the handler's own exception, or the stage exception, told
with the fallback descriptor and located at the node. A generator that cannot
describe a failure should not add a second failure on top of it.

`OperationCanceledException` is never turned into a diagnostic. A cancelled
compilation is not a generator bug, and reporting it as one hides the reason the
compilation stopped.

An unexpected exception can also name what the stage was working on: the fallback
descriptor's message format takes arguments, and the exception message is
appended as the last one. A single argument does not need the `ImmutableArray`
wrapping - hand over the argument itself, or `null` when there is nothing to add:

```csharp
FirebreakPipeline.Capture(
    () => Resolve(model),
    node,
    ResolveFailure,
    model.Name // the one argument, no ImmutableArray.Create
);
```

## A failure is reported once

`ToDiagnostics` deduplicates by descriptor id, the message the author reads and
where the failure sits - the tree or the file, and the span. Two stages that fail
in the identical way produce one diagnostic, not two, which is what keeps an
incremental pass from repeating the same error on every file. Two different files
that fail at the same offset are two failures, and so are two failures whose
messages differ only in their arguments.

An `Err` with no payload still reports something. A stage that failed silently is
indistinguishable from a stage that never ran, so the empty case is reported as
`FB0001` rather than swallowed.
