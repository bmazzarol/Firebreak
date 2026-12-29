using System;
using System.Collections.Immutable;
using System.Globalization;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class PipelineTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST002",
        "Pipeline error",
        "Pipeline failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor TypedDescriptor = new DiagnosticDescriptor(
        "TEST013",
        "Typed capture error",
        "Typed capture failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor ContextDescriptor = new DiagnosticDescriptor(
        "TEST004",
        "Pipeline error",
        "{0}.{1} failed: {2}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    [Fact(DisplayName = "Capture returns the value of a stage that succeeds")]
    public Task CaptureReturnsValue() =>
        Arrange(() => FirebreakPipeline.Capture(() => "generated", null, TestDescriptor))
            .Act(result => result.Unwrap())
            .Assert(value => value == "generated");

    [Fact(DisplayName = "Capture turns an escaping exception into a located failure")]
    public Task CaptureLocatesException() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Capture<int>(
                    () => throw new InvalidOperationException("bad declaration"),
                    tree.GetRoot(),
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST002", diagnostic.Id);
                Assert.NotEqual(Location.None, diagnostic.Location);
            });

    [Fact(DisplayName = "Capture keeps the payload of a LocatedFailureException")]
    public Task CaptureKeepsLocatedPayload() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Capture<int>(
                    () =>
                        throw new LocatedFailureException(
                            GenerationError.At(TestDescriptor, "explicit failure", tree.GetRoot())
                        ),
                    tree.GetRoot(),
                    TestDescriptor
                )
            )
            .Assert(result => result.ToDiagnostics()[0].Id == "TEST002");

    [Fact(DisplayName = "a failure with no args uses its own message for a formatted descriptor")]
    public Task MessageIsTheFallbackArgument() =>
        Arrange(() =>
                GenerationError.Unlocated(TestDescriptor, "no template argument").ToDiagnostic()
            )
            .Act(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture))
            .Assert(message => message == "Pipeline failure: no template argument");

    [Fact(DisplayName = "a capture fallback names the declaration the stage was working on")]
    public Task CaptureFallbackCarriesMessageArgs() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Widget { void Render() {} }",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Capture<int>(
                    () => throw new InvalidOperationException("stage exploded"),
                    tree.GetRoot(),
                    ContextDescriptor,
                    ImmutableArray.Create("Widget", "Render")
                )
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("Widget.Render failed: stage exploded", diagnostic.GetMessage());
                Assert.NotEqual(Location.None, diagnostic.Location);
            });

    [Fact(DisplayName = "Partition keeps the good declarations and reports the bad ones")]
    public Task PartitionKeepsGoodWork() =>
        Arrange(() =>
                new Result<string>[]
                {
                    FirebreakPipeline.Ok("first"),
                    FirebreakPipeline.Fail<string>(TestDescriptor, "second is bad"),
                    FirebreakPipeline.Ok("third"),
                }
            )
            .Act(results => FirebreakPipeline.Partition(results))
            .Assert(
                (_, partition) =>
                {
                    Assert.Equal(2, partition.Values.Length);
                    Assert.Equal(1, partition.Errors.Count);
                    Assert.True(partition.HasErrors);
                }
            );

    [Fact(DisplayName = "Generation errors are value equal across passes")]
    public Task GenerationErrorsCompareByValue() =>
        Arrange(() =>
                (
                    GenerationError.Unlocated(TestDescriptor, "same message"),
                    GenerationError.Unlocated(TestDescriptor, "same message")
                )
            )
            .Act(pair => pair.Item1.Equals(pair.Item2))
            .Assert(equal => equal);

    [Fact(DisplayName = "a failure with message args renders the formatted message")]
    public Task MessageArgsAreRendered() =>
        Arrange(() =>
                GenerationError
                    .Unlocated(
                        TestDescriptor,
                        string.Empty,
                        ImmutableArray.Create("missing template")
                    )
                    .ToDiagnostic()
            )
            .Act(diagnostic => diagnostic.GetMessage())
            .Assert(message => message == "Pipeline failure: missing template");

    [Fact(DisplayName = "a guard that is happy leaves the value alone")]
    public Task GuardPassesTheValueThrough() =>
        Arrange(() => FirebreakPipeline.Ok("template"))
            .Act(result => result.Guard(value => value.Length > 0, TestDescriptor, "empty"))
            .Assert(result => result.IsOk && result.Unwrap() == "template");

    [Fact(DisplayName = "a guard that rejects turns the value into a located failure")]
    public Task GuardRejectsWithLocation() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Empty {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline
                    .Ok(string.Empty)
                    .Guard(value => value.Length > 0, TestDescriptor, "the template is empty")
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST002", diagnostic.Id);
                Assert.Equal("Pipeline failure: the template is empty", diagnostic.GetMessage());
            });

    [Fact(DisplayName = "a guard never runs against a value that was never produced")]
    public Task GuardIsSkippedForAFailure() =>
        Arrange(() =>
                (
                    FirebreakPipeline.Fail<string>(TestDescriptor, "already failed"),
                    new GuardRunCounter()
                )
            )
            .Act(pair =>
                (
                    pair.Item1.Guard(
                        value =>
                        {
                            pair.Item2.Count++;
                            return value.Length > 0;
                        },
                        TestDescriptor,
                        "unused"
                    ),
                    pair.Item2.Count
                )
            )
            .Assert(outcome =>
                outcome.Item1.IsErr && outcome.Item1.ErrorCount == 1 && outcome.Item2 == 0
            );

    [Fact(DisplayName = "a cancelled stage is rethrown, not reported as a generator bug")]
    public Task CancellationIsNotSwallowed() =>
        Arrange(() => new OperationCanceledException("compilation stopped"))
            .Act(exception =>
            {
                var rethrown = false;

                try
                {
                    FirebreakPipeline.Capture<int>(() => throw exception, null, TestDescriptor);
                }
                catch (OperationCanceledException)
                {
                    rethrown = true;
                }

                return rethrown;
            })
            .Assert(rethrown => rethrown);

    [Fact(DisplayName = "a stage can name the code it was working on when it fails")]
    public Task CaptureCanRenderItsOwnFailure() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Widget { void Render() {} }",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () => throw new InvalidOperationException("no template named Greet"),
                    exception =>
                        GenerationError.AtFormat(
                            ContextDescriptor,
                            tree.GetRoot(),
                            "Widget",
                            "Render",
                            exception.Message
                        ),
                    tree.GetRoot()
                )
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST004", diagnostic.Id);
                Assert.Equal(
                    "Widget.Render failed: no template named Greet",
                    diagnostic.GetMessage()
                );
            });

    [Fact(DisplayName = "validation reports every guard that fails, not just the first")]
    public Task ValidationCollectsEveryGuardFailure() =>
        Arrange(() => "xyz")
            .Act(value =>
                FirebreakPipeline.Validate(
                    value,
                    text => text.Length < 4 ? TestDescriptor.Fail("the name is too short") : null,
                    text =>
                        text.Contains("class", StringComparison.Ordinal)
                            ? null
                            : TestDescriptor.Fail("the name is not a class name"),
                    text =>
                        text.EndsWith(';')
                            ? null
                            : TestDescriptor.Fail("the name is missing a semicolon")
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal(3, result.ErrorCount);
                Assert.Equal(3, result.ToDiagnostics().Length);
            });

    [Fact(DisplayName = "a stage that throws with no fallback arguments is still captured")]
    public Task StageThrowingWithNoFallbackArgumentsIsCaptured() =>
        Arrange(() =>
                CSharpSyntaxTree
                    .ParseText(
                        "class Test {}",
                        cancellationToken: TestContext.Current.CancellationToken
                    )
                    .GetRoot()
            )
            .Act(node =>
                FirebreakPipeline.Capture<int>(
                    () => throw new InvalidOperationException("the template is unbalanced"),
                    node,
                    TestDescriptor,
                    default(ImmutableArray<string>)
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Contains(
                    "the template is unbalanced",
                    result.ToDiagnostics()[0].GetMessage(),
                    StringComparison.Ordinal
                );
            });

    [Fact(DisplayName = "a single fallback message replaces the ImmutableArray wrapping")]
    public Task CaptureAcceptsASingleFallbackMessage() =>
        Arrange(() => Root("class Widget { void Render() {} }"))
            .Act(node =>
                FirebreakPipeline.Capture<int>(
                    () => throw new InvalidOperationException("stage exploded"),
                    node,
                    TestDescriptor,
                    "Widget"
                )
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("Pipeline failure: Widget", diagnostic.GetMessage());
                Assert.NotEqual(Location.None, diagnostic.Location);
            });

    [Fact(DisplayName = "a null fallback message stays unambiguous and adds nothing")]
    public Task CaptureNullFallbackMessageIsUnambiguous() =>
        Arrange(() => Root("class Widget { void Render() {} }"))
            .Act(node =>
                (
                    // the bare null literal only converts to the string overload,
                    // so the call stays unambiguous next to the array overload
                    FirebreakPipeline.Capture<int>(
                        () => throw new InvalidOperationException("stage exploded"),
                        node,
                        TestDescriptor,
                        null
                    ),
                    FirebreakPipeline.Capture<int>(
                        () => throw new InvalidOperationException("stage exploded"),
                        node,
                        TestDescriptor,
                        ImmutableArray<string>.Empty
                    ),
                    FirebreakPipeline.Capture<int>(
                        () => throw new InvalidOperationException("stage exploded"),
                        node,
                        TestDescriptor
                    )
                )
            )
            .Assert(results =>
            {
                // the string overload with null, the array overload with an empty
                // array and the three argument overload all report the exception
                // message alone
                var expected = "Pipeline failure: stage exploded";
                Assert.Equal(expected, results.Item1.ToDiagnostics()[0].GetMessage());
                Assert.Equal(expected, results.Item2.ToDiagnostics()[0].GetMessage());
                Assert.Equal(expected, results.Item3.ToDiagnostics()[0].GetMessage());
            });

    [Fact(DisplayName = "a typed capture handles the exception it was told about")]
    public Task TypedCaptureHandlesTheExpectedException() =>
        Arrange(() => Root("class Bad {}"))
            .Act(node =>
                (
                    FirebreakPipeline.Capture<int, FormatException>(
                        () => throw new FormatException("the template was malformed"),
                        exception =>
                            GenerationError.AtFormat(
                                TypedDescriptor,
                                node,
                                "handled " + exception.Message
                            ),
                        node
                    ),
                    FirebreakPipeline.Capture<int, FormatException>(
                        () =>
                            throw new LocatedFailureException(
                                GenerationError.AtFormat(TypedDescriptor, node, "already located")
                            ),
                        exception => GenerationError.AtFormat(TypedDescriptor, node, "handled"),
                        node
                    )
                )
            )
            .Assert(results =>
            {
                Assert.Equal(
                    "Typed capture failure: handled the template was malformed",
                    results.Item1.ToDiagnostics()[0].GetMessage()
                );
                Assert.Equal(
                    "Typed capture failure: already located",
                    results.Item2.ToDiagnostics()[0].GetMessage()
                );
            });

    [Fact(DisplayName = "a typed capture reports anything else with the fallback descriptor")]
    public Task TypedCaptureReportsUnexpectedExceptions() =>
        Arrange(() => Root("class Bad {}"))
            .Act(node =>
                FirebreakPipeline.Capture<int, LocatedFailureException>(
                    () => throw new InvalidOperationException("unexpected failure"),
                    exception => GenerationError.AtFormat(TypedDescriptor, node, "handled"),
                    node,
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.Equal("TEST002", result.ToDiagnostics()[0].Id);
                Assert.Contains(
                    "unexpected failure",
                    result.ToDiagnostics()[0].GetMessage(),
                    StringComparison.Ordinal
                );
            });

    [Fact(DisplayName = "a typed capture leaves a cancellation alone")]
    public Task TypedCaptureRethrowsCancellation() =>
        Arrange(() => Root("class Bad {}"))
            .Act(node =>
                Catch(() =>
                    FirebreakPipeline.Capture<int, LocatedFailureException>(
                        () => throw new OperationCanceledException("cancelled"),
                        exception => GenerationError.AtFormat(TypedDescriptor, node, "handled"),
                        node
                    )
                )
            )
            .Assert(exceptionName => exceptionName == "OperationCanceledException");

    [Fact(DisplayName = "From keeps the value when it exists")]
    public Task FromKeepsTheValueWhenItExists() =>
        Arrange(() => GenerationError.Unlocated(TestDescriptor, "missing"))
            .Act(error => FirebreakPipeline.From("template", error))
            .Assert(result => result.IsOk && result.Unwrap() == "template");

    [Fact(DisplayName = "From fails with the given failure when the value is null")]
    public Task FromFailsWhenTheValueIsNull() =>
        Arrange(() => GenerationError.Unlocated(TestDescriptor, "no symbol"))
            .Act(error => FirebreakPipeline.From<string>(null, error))
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("TEST002", result.ToDiagnostics()[0].Id);
                Assert.Equal(
                    "Pipeline failure: no symbol",
                    result.ToDiagnostics()[0].GetMessage(CultureInfo.InvariantCulture)
                );
            });

    [Fact(DisplayName = "From keeps a nullable struct value and fails without one")]
    public Task FromHandlesANullableStructValue() =>
        Arrange(() => (Some: 5, None: (int?)null))
            .Act(pair =>
                (
                    Some: FirebreakPipeline.From(pair.Some, GenerationError.Unlocated(TestDescriptor, "none")),
                    None: FirebreakPipeline.From(pair.None, GenerationError.Unlocated(TestDescriptor, "none"))
                )
            )
            .Assert(pair => pair.Some.IsOk && pair.Some.Unwrap() == 5 && pair.None.IsErr);

    [Fact(DisplayName = "Cast narrows a value of the type the stage needs")]
    public Task CastNarrowsAValueOfTheType() =>
        Arrange(() =>
                Root("class Saver { void Save() { } }")
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .First()
            )
            .Act(node =>
                FirebreakPipeline.Cast<MethodDeclarationSyntax>(
                    node,
                    GenerationError.Unlocated(TestDescriptor, "not a method")
                )
            )
            .Assert(result => result.IsOk && result.Unwrap().Identifier.Text == "Save");

    [Fact(DisplayName = "Cast fails with the given failure when the value is not of the type")]
    public Task CastFailsWhenTheValueIsNotOfTheType() =>
        Arrange(() => Root("class Saver { }"))
            .Act(root =>
                FirebreakPipeline.Cast<MethodDeclarationSyntax>(
                    root,
                    GenerationError.Unlocated(TestDescriptor, "not a method")
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("Pipeline failure: not a method", result.ToDiagnostics()[0].GetMessage(CultureInfo.InvariantCulture));
            });

    [Fact(DisplayName = "Collect keeps every value when every stage succeeded")]
    public Task CollectKeepsEveryValueWhenEveryStageSucceeds() =>
        Arrange(() =>
                new Result<string>[]
                {
                    FirebreakPipeline.Ok("first"),
                    FirebreakPipeline.Ok("second"),
                }
            )
            .Act(results => FirebreakPipeline.Collect(results))
            .Assert(result =>
                result.IsOk
                && result.Unwrap().Length == 2
                && result.Unwrap()[0] == "first"
                && result.Unwrap()[1] == "second"
            );

    [Fact(DisplayName = "Collect keeps every failure and drops the values when any stage failed")]
    public Task CollectKeepsEveryFailureWhenAnyStageFails() =>
        Arrange(() =>
                new Result<string>[]
                {
                    FirebreakPipeline.Ok("first"),
                    FirebreakPipeline.Fail<string>(TestDescriptor, "second is bad"),
                    FirebreakPipeline.Fail<string>(TestDescriptor, "third is bad"),
                }
            )
            .Act(results => FirebreakPipeline.Collect(results))
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal(2, result.ErrorCount);
            });

    [Fact(DisplayName = "Collect of nothing is an empty success")]
    public Task CollectOfNothingIsAnEmptySuccess() =>
        Arrange(() => Array.Empty<Result<string>>())
            .Act(results => FirebreakPipeline.Collect(results))
            .Assert(result => result.IsOk && result.Unwrap().IsEmpty);

    private static string Catch(Action action)
    {
        try
        {
            action();
            return "no exception";
        }
        catch (Exception exception)
        {
            return exception.GetType().Name;
        }
    }

    private static SyntaxNode Root(string source) =>
        CSharpSyntaxTree
            .ParseText(source, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot();

    private sealed class GuardRunCounter
    {
        public int Count { get; set; }
    }
}
