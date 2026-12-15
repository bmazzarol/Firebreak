namespace Firebreak.Tests;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using static BunsenBurner.ArrangeActAssert;

/// <summary>
/// Tests for the failure paths in the pipeline, the capture helpers and the
/// descriptor helpers
/// </summary>
public class FailurePathTests
{
    private static readonly DiagnosticDescriptor PlainDescriptor = new DiagnosticDescriptor(
        "TEST016",
        "Failure Path Test",
        "{0}",
        "Firebreak",
        DiagnosticSeverity.Error,
        true
    );

    private static readonly DiagnosticDescriptor FormatDescriptor = new DiagnosticDescriptor(
        "TEST017",
        "Failure Path Format Test",
        "the {0} stage failed on {1}",
        "Firebreak",
        DiagnosticSeverity.Error,
        true
    );

    private static readonly DiagnosticDescriptor StaticDescriptor = new DiagnosticDescriptor(
        "TEST020",
        "Failure Path Static Test",
        "nothing in this file is wrong",
        "Firebreak",
        DiagnosticSeverity.Error,
        true
    );

    private static SyntaxNode Root(string source) =>
        CSharpSyntaxTree
            .ParseText(source, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot();

    private static string FirstMessage<T>(Result<T> result) =>
        result.ToDiagnostics().First().GetMessage();

    [Fact(DisplayName = "a known failure inside a typed capture is reported")]
    public Task KnownFailureInsideATypedCaptureIsReported() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () =>
                        throw new LocatedFailureException(
                            PlainDescriptor.Fail("the stage declined", Root("class Target {}"))
                        ),
                    _ => PlainDescriptor.Fail("the expected exception"),
                    Root("class Target {}")
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("the stage declined", outcome.Item2);
            });

    [Fact(DisplayName = "a typed capture reports an unlocated failure")]
    public Task TypedCaptureReportsAnUnlocatedFailure() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () =>
                        throw new LocatedFailureException(
                            GenerationError.Unlocated(PlainDescriptor, "no origin")
                        ),
                    _ => PlainDescriptor.Fail("the expected exception")
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("no origin", outcome.Item2);
            });

    [Fact(DisplayName = "an unexpected exception in a typed capture falls back")]
    public Task UnexpectedExceptionInATypedCaptureFallsBack() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () => throw new TimeoutException("the stage timed out"),
                    _ => PlainDescriptor.Fail("the expected exception"),
                    Root("class Target {}"),
                    PlainDescriptor
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("the stage timed out", outcome.Item2);
            });

    [Fact(DisplayName = "a cancelled capture rethrows instead of reporting")]
    public Task CancelledCaptureRethrows() =>
        Arrange(() => Root("class Target {}"))
            .Act(node =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new OperationCanceledException(TestContext.Current.CancellationToken);
                    },
                    node,
                    PlainDescriptor
                )
            )
            .Throw<OperationCanceledException>()
            .Assert(exception => Assert.NotNull(exception));

    [Fact(DisplayName = "a capture with an on failure handler reports that failure")]
    public Task CaptureWithOnFailureHandlerReports() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    ex => PlainDescriptor.Fail($"handled: {ex.Message}"),
                    Root("class Target {}")
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("handled: the stage declined", outcome.Item2);
            });

    [Fact(DisplayName = "a capture with no descriptor falls back to the internal error")]
    public Task CaptureWithNoDescriptorUsesTheInternalError() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    Root("class Target {}"),
                    null
                )
            )
            .Act(result => (result.IsErr, result.ToDiagnostics().First().Id))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("FB0001", outcome.Item2);
            });

    [Fact(DisplayName = "a handler that throws is reported instead of crashing the driver")]
    public Task AHandlerThatThrowsIsReported() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    _ =>
                    {
                        throw new InvalidOperationException(
                            "the handler could not build the failure"
                        );
                    },
                    Root("class Target {}"),
                    PlainDescriptor
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("the handler could not build the failure", outcome.Item2);
            });

    [Fact(DisplayName = "a null handler is refused before the stage runs")]
    public Task ANullHandlerIsRefused() =>
        Arrange(() => Root("class Target {}"))
            .Act(node => FirebreakPipeline.Capture<int>(() => 1, null!, node, null))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("onFailure", exception.ParamName));

    [Fact(DisplayName = "a typed capture reports a handler that throws")]
    public Task ATypedCaptureReportsAHandlerThatThrows() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    _ =>
                    {
                        throw new NotSupportedException("the handler cannot describe this");
                    },
                    Root("class Target {}"),
                    PlainDescriptor
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("the handler cannot describe this", outcome.Item2);
            });

    [Fact(DisplayName = "a capture fallback can carry message arguments")]
    public Task CaptureFallbackCarriesMessageArguments() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    Root("class Target {}"),
                    FormatDescriptor,
                    ImmutableArray.Create("render", "42")
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("the render stage failed on 42", outcome.Item2);
            });

    [Fact(DisplayName = "a guard that declines is reported")]
    public Task AGuardThatDeclinesIsReported() =>
        Arrange(() =>
                FirebreakPipeline.Validate(
                    Root("class Target { void Method() {} }"),
                    _ => GenerationError.Unlocated(PlainDescriptor, "the node is not allowed")
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("the node is not allowed", outcome.Item2);
            });

    [Fact(DisplayName = "every declining guard is reported")]
    public Task EveryDecliningGuardIsReported() =>
        Arrange(() =>
                FirebreakPipeline.Validate(
                    Root("class Target {}"),
                    _ => GenerationError.Unlocated(PlainDescriptor, "first"),
                    _ => GenerationError.Unlocated(PlainDescriptor, "second")
                )
            )
            .Act(result => result.ErrorCount)
            .Assert(count => Assert.Equal(2, count));

    [Fact(DisplayName = "no guards means everything is valid")]
    public Task NoGuardsMeansEverythingIsValid() =>
        Arrange(() =>
                FirebreakPipeline.Validate(
                    Root("class Target {}"),
                    Array.Empty<Func<SyntaxNode, GenerationError?>>()
                )
            )
            .Act(result => result.IsOk)
            .Assert(isOk => Assert.True(isOk));

    [Fact(DisplayName = "a guard that throws becomes a located failure")]
    public Task GuardThatThrowsBecomesAFailure() =>
        Arrange(() =>
                FirebreakPipeline.Validate(
                    Root("class Target {}"),
                    node =>
                    {
                        throw new InvalidOperationException("the guard declined");
                    }
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Contains("the guard declined", outcome.Item2, StringComparison.Ordinal);
            });

    [Fact(DisplayName = "a null guard list is rejected")]
    public Task ANullGuardListIsRejected() =>
        Arrange(() => Root("class Target {}"))
            .Act(node => FirebreakPipeline.Validate(node, null!))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.NotNull(exception));

    [Fact(DisplayName = "a guard that is cancelled rethrows instead of reporting")]
    public Task AGuardThatIsCancelledRethrows() =>
        Arrange(() => Root("class Target {}"))
            .Act(node =>
                FirebreakPipeline.Validate(
                    node,
                    _ =>
                    {
                        throw new OperationCanceledException();
                    }
                )
            )
            .Throw<OperationCanceledException>()
            .Assert(exception => Assert.NotNull(exception));

    [Fact(DisplayName = "a format only failure fills the descriptor format")]
    public Task AFormatOnlyFailureFillsTheDescriptorFormat() =>
        Arrange(() => FormatDescriptor.FailFormat("render", "42"))
            .Act(error => error.ToDiagnostic().GetMessage())
            .Assert(message => Assert.Equal("the render stage failed on 42", message));

    [Fact(DisplayName = "a format failure with no arguments keeps the descriptor text")]
    public Task AFormatFailureWithNoArgumentsKeepsTheDescriptorText() =>
        Arrange(() => GenerationError.AtFormat(StaticDescriptor, Root("class Target {}")))
            .Act(error => (error.Message, error.ToDiagnostic().GetMessage()))
            .Assert(outcome =>
            {
                Assert.Equal("nothing in this file is wrong", outcome.Item1);
                Assert.Equal("nothing in this file is wrong", outcome.Item2);
            });

    [Fact(DisplayName = "a format failure with no arguments keeps the format unfilled")]
    public Task AFormatFailureWithNoArgumentsKeepsTheFormatUnfilled() =>
        Arrange(() => GenerationError.AtFormat(FormatDescriptor, Root("class Target {}")))
            .Act(error => error.Message)
            .Assert(message => Assert.Equal("the {0} stage failed on {1}", message));

    [Fact(DisplayName = "an additional file failure carries its path and span")]
    public Task AdditionalFileFailureCarriesPathAndSpan() =>
        Arrange(() =>
                PlainDescriptor.FailFile(
                    "the emitted file is invalid",
                    "generated.g.cs",
                    SourceText.From("class Generated {}"),
                    new TextSpan(6, 9)
                )
            )
            .Act(error => (error.Path, error.Span, error.Message))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal(new TextSpan(6, 9), outcome.Item2);
                Assert.Equal("the emitted file is invalid", outcome.Item3);
            });

    [Fact(DisplayName = "an unlocated failure has no path or span")]
    public Task AnUnlocatedFailureHasNoPathOrSpan() =>
        Arrange(() => GenerationError.Unlocated(PlainDescriptor, "no origin"))
            .Act(error => (error.Path, error.Span))
            .Assert(outcome =>
            {
                Assert.Null(outcome.Item1);
                Assert.Equal(new TextSpan(0, 0), outcome.Item2);
            });

    [Fact(DisplayName = "a failure located at a value in a file is reported")]
    public Task AFailureAtAValueIsReported() =>
        Arrange(() =>
                GenerationError.AtValue(
                    PlainDescriptor,
                    "the value is wrong",
                    "generated.g.cs",
                    SourceText.From("int Value = 42;"),
                    "42"
                )
            )
            .Act(error => (error.Span, error.Path))
            .Assert(outcome =>
            {
                Assert.Equal(new TextSpan(12, 2), outcome.Item1);
                Assert.Equal("generated.g.cs", outcome.Item2);
            });

    [Fact(DisplayName = "a value that is not in the file blames the whole file")]
    public Task AMissingValueBlamesTheWholeFile() =>
        Arrange(() =>
                GenerationError.AtValue(
                    PlainDescriptor,
                    "the value is missing",
                    "generated.g.cs",
                    SourceText.From("int Value = 42;"),
                    "99"
                )
            )
            .Act(error => (error.Span, error.Message))
            .Assert(outcome =>
            {
                Assert.Equal(new TextSpan(0, 15), outcome.Item1);
                Assert.Equal("the value is missing", outcome.Item2);
            });

    [Fact(DisplayName = "a failure located at a line is reported")]
    public Task AFailureAtALineIsReported() =>
        Arrange(() =>
                GenerationError.AtLine(
                    PlainDescriptor,
                    "the line is wrong",
                    "generated.g.cs",
                    SourceText.From("class A {}\nclass B {}"),
                    1
                )
            )
            .Act(error => (error.Path, error.Message))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal("the line is wrong", outcome.Item2);
            });

    [Fact(DisplayName = "a line in a file with carriage returns is found")]
    public Task ALineInAFileWithCarriageReturnsIsFound() =>
        Arrange(() =>
                GenerationError.AtLine(
                    PlainDescriptor,
                    "the second line is wrong",
                    "generated.g.cs",
                    SourceText.From("class A {}\r\nclass B {}"),
                    1
                )
            )
            .Act(error => (error.Span.Start, error.Span.End, error.Positions))
            .Assert(outcome =>
            {
                Assert.Equal(12, outcome.Item1);
                Assert.Equal(22, outcome.Item2);
                Assert.NotNull(outcome.Item3);
                Assert.Equal(1, outcome.Item3.Value.Start.Line);
                Assert.Equal(0, outcome.Item3.Value.Start.Character);
                Assert.Equal(1, outcome.Item3.Value.End.Line);
                Assert.Equal(10, outcome.Item3.Value.End.Character);
            });

    [Fact(DisplayName = "a span across a carriage return is located on both lines")]
    public Task ASpanAcrossACarriageReturnIsLocatedOnBothLines() =>
        Arrange(() =>
                GenerationError.AtFile(
                    PlainDescriptor,
                    "the line is wrong",
                    "generated.g.cs",
                    SourceText.From("class A {}\r\nclass B {}"),
                    new TextSpan(6, 10)
                )
            )
            .Act(error => error.Positions)
            .Assert(positions =>
            {
                Assert.NotNull(positions);
                Assert.Equal(0, positions.Value.Start.Line);
                Assert.Equal(6, positions.Value.Start.Character);
                Assert.Equal(1, positions.Value.End.Line);
                Assert.Equal(4, positions.Value.End.Character);
            });

    [Fact(DisplayName = "a failure from an exception is located at the origin")]
    public Task AFailureFromAnExceptionIsLocatedAtTheOrigin() =>
        Arrange(() =>
                GenerationError.FromException(
                    PlainDescriptor,
                    new InvalidOperationException("the stage declined"),
                    Root("class Target {}")
                )
            )
            .Act(error => (error.Message, error.Path, error.Tree))
            .Assert(outcome =>
            {
                Assert.Equal("the stage declined", outcome.Item1);
                Assert.Null(outcome.Item2);
                Assert.NotNull(outcome.Item3);
            });

    [Fact(DisplayName = "unwrapping an error throws the failure message")]
    public Task UnwrappingAnErrorThrows() =>
        Arrange(() =>
                FirebreakPipeline.Err<string>(
                    PlainDescriptor.Fail("cannot unwrap", Root("class Target {}"))
                )
            )
            .Act(error => error.Unwrap())
            .Throw<LocatedFailureException>()
            .Assert(exception =>
                Assert.Contains("cannot unwrap", exception.Message, StringComparison.Ordinal)
            );

    [Fact(DisplayName = "an error with no errors still reports an internal failure")]
    public Task AnErrorWithNoErrorsStillReports() =>
        Arrange(() =>
                new Err<string>(
                    EquatableArray<GenerationError>.Create(Array.Empty<GenerationError>())
                )
            )
            .Act(error => error.ToDiagnostics().Length)
            .Assert(count => Assert.Equal(1, count));

    [Fact(DisplayName = "identical failures are reported once")]
    public Task IdenticalFailuresAreReportedOnce() =>
        Arrange(() =>
            {
                var root = Root("class Target {}");
                return FirebreakPipeline.Err<string>(
                    new[]
                    {
                        PlainDescriptor.Fail("the same failure", root),
                        PlainDescriptor.Fail("the same failure", root),
                    }
                );
            })
            .Act(error => error.ToDiagnostics().Length)
            .Assert(count => Assert.Equal(1, count));

    [Fact(DisplayName = "different failures are both reported")]
    public Task DifferentFailuresAreBothReported() =>
        Arrange(() =>
            {
                var root = Root("class Target {}");
                return FirebreakPipeline.Err<string>(
                    new[]
                    {
                        PlainDescriptor.Fail("first failure", root),
                        PlainDescriptor.Fail("second failure", root),
                    }
                );
            })
            .Act(error => error.ToDiagnostics().Length)
            .Assert(count => Assert.Equal(2, count));

    [Fact(DisplayName = "a missing option is reported without a location")]
    public Task AMissingOptionIsReportedWithoutALocation() =>
        Arrange(() => PlainDescriptor.FailMissingOption("output"))
            .Act(error => (error.Message, error.Path, error.Tree))
            .Assert(outcome =>
            {
                Assert.Equal("The output option is not set.", outcome.Item1);
                Assert.Null(outcome.Item2);
                Assert.Null(outcome.Item3);
            });

    [Fact(DisplayName = "an option failure reports the key and value")]
    public Task AnOptionFailureReportsKeyAndValue() =>
        Arrange(() => PlainDescriptor.FailOption("output", "off"))
            .Act(error => error.Message)
            .Assert(message => Assert.Equal("The output option is set to 'off'.", message));

    [Fact(DisplayName = "a handler that returns nothing is reported as an internal failure")]
    public Task AHandlerThatReturnsNothingIsReported() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    _ => null!,
                    Root("class Target {}"),
                    PlainDescriptor
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result), result.ToDiagnostics().First().Id))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Contains("the stage declined", outcome.Item2, StringComparison.Ordinal);
                Assert.Equal("TEST016", outcome.Item3);
            });

    [Fact(DisplayName = "a typed handler that returns nothing falls back to the fallback")]
    public Task ATypedHandlerThatReturnsNothingFallsBack() =>
        Arrange(() =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () =>
                    {
                        throw new InvalidOperationException("the stage declined");
                    },
                    _ => null!,
                    Root("class Target {}"),
                    PlainDescriptor
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Contains("the stage declined", outcome.Item2, StringComparison.Ordinal);
            });

    [Fact(DisplayName = "a typed capture refuses a missing handler")]
    public Task ATypedCaptureRefusesAMissingHandler() =>
        Arrange(() => Root("class Target {}"))
            .Act(node =>
                FirebreakPipeline.Capture<int, InvalidOperationException>(
                    () => 1,
                    null!,
                    node,
                    null
                )
            )
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("onFailure", exception.ParamName));

    [Fact(DisplayName = "a cancelled capture is not turned into a failure")]
    public Task ACancelledCaptureIsNotTurnedIntoAFailure() =>
        Arrange(() => Root("class Target {}"))
            .Act(node =>
                FirebreakPipeline.Capture<int>(
                    () =>
                    {
                        throw new OperationCanceledException();
                    },
                    _ => PlainDescriptor.Fail("should never be reached"),
                    node,
                    PlainDescriptor
                )
            )
            .Throw<OperationCanceledException>()
            .Assert(exception => Assert.NotNull(exception));

    [Fact(DisplayName = "a cancelled flat map is not turned into a failure")]
    public Task ACancelledFlatMapIsNotTurnedIntoAFailure() =>
        Arrange(() => FirebreakPipeline.Ok(42))
            .Act(result =>
                result.FlatMap<int>(_ =>
                {
                    throw new OperationCanceledException();
                })
            )
            .Throw<OperationCanceledException>()
            .Assert(exception => Assert.NotNull(exception));

    [Fact(DisplayName = "a located failure refuses a payload with nothing in it")]
    public Task ALocatedFailureRefusesAnEmptyPayload() =>
        Arrange(() => Array.Empty<GenerationError>())
            .Act(errors => new LocatedFailureException(errors.FirstOrDefault()!))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("error", exception.ParamName));

    [Fact(DisplayName = "a located failure with a cause refuses an empty payload")]
    public Task ALocatedFailureWithACauseRefusesAnEmptyPayload() =>
        Arrange(() => Array.Empty<GenerationError>())
            .Act(errors => new LocatedFailureException(
                errors.FirstOrDefault()!,
                new InvalidOperationException("the stage declined")
            ))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("error", exception.ParamName));

    [Fact(DisplayName = "an error with no errors names the failure it cannot show")]
    public Task AnErrorWithNoErrorsNamesTheFailureItCannotShow() =>
        Arrange(() =>
                new Err<string>(
                    EquatableArray<GenerationError>.Create(Array.Empty<GenerationError>())
                )
            )
            .Act(error => (error.First.Message, error.ToDiagnostics().First().Id))
            .Assert(outcome =>
            {
                Assert.Equal("Unknown generator failure.", outcome.Item1);
                Assert.Equal("FB0001", outcome.Item2);
            });

    [Fact(DisplayName = "a failure in a file with no text is located at the start")]
    public Task AFailureInAFileWithNoTextIsLocatedAtTheStart() =>
        Arrange(() =>
                GenerationError.AtFile(
                    PlainDescriptor,
                    "there is nothing to blame",
                    "generated.g.cs",
                    SourceText.From(string.Empty),
                    new TextSpan(0, 10)
                )
            )
            .Act(error => (error.Span.Start, error.Positions))
            .Assert(outcome =>
            {
                Assert.Equal(0, outcome.Item1);
                Assert.NotNull(outcome.Item2);
                Assert.Equal(0, outcome.Item2.Value.Start.Line);
                Assert.Equal(0, outcome.Item2.Value.Start.Character);
            });
}
