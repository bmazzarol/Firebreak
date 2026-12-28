using System.Collections.Immutable;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class OkErrTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST008",
        "Stage error",
        "Stage failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    [Fact(DisplayName = "a success ignores its fallbacks")]
    public Task SuccessIgnoresFallbacks() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                (
                    result.UnwrapOr(9),
                    result.UnwrapOrElse(errors => errors.Count),
                    result.OrElse(9).Unwrap(),
                    result.Try(out int value),
                    value
                )
            )
            .Assert(outcome =>
                outcome.Item1 == 1
                && outcome.Item2 == 1
                && outcome.Item3 == 1
                && outcome.Item4
                && outcome.Item5 == 1
            );

    [Fact(DisplayName = "Map refuses a missing selector instead of failing silently")]
    public Task MapRequiresASelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
            {
                try
                {
                    result.Map<int>(null!, TestDescriptor);
                    return "no exception";
                }
                catch (ArgumentNullException exception)
                {
                    return exception.ParamName;
                }
            })
            .Assert(parameter => parameter == "selector");

    [Fact(DisplayName = "a stage cancelled by the driver is not reported as a failure")]
    public Task ACancelledStageIsNotAFailure() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.Map<int>(_ =>
                {
                    throw new OperationCanceledException("the compilation stopped");
                })
            )
            .Throw<OperationCanceledException>()
            .Assert(exception => Assert.Equal("the compilation stopped", exception.Message));

    [Fact(DisplayName = "a guard cancelled by the driver is not reported as a failure")]
    public Task ACancelledGuardIsNotAFailure() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.Guard(_ =>
                {
                    throw new OperationCanceledException("the compilation stopped");
                })
            )
            .Throw<OperationCanceledException>()
            .Assert(exception => Assert.Equal("the compilation stopped", exception.Message));

    [Fact(DisplayName = "Map keeps the payload of a located failure it catches")]
    public Task MapKeepsLocatedPayload() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline
                    .Ok(1)
                    .Map<int>(value =>
                        throw new LocatedFailureException(
                            GenerationError.At(
                                TestDescriptor,
                                "rendering is impossible",
                                tree.GetRoot()
                            )
                        )
                    )
            )
            .Assert(
                (_, result) =>
                {
                    Assert.True(result.IsErr);
                    Assert.Equal(
                        "Stage failure: rendering is impossible",
                        result.ToDiagnostics()[0].GetMessage()
                    );
                }
            );

    [Fact(DisplayName = "Map reports an unexpected exception with the supplied descriptor")]
    public Task MapReportsUnexpectedException() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.Map<int>(
                    value => throw new InvalidOperationException("unexpected"),
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST008", diagnostic.Id);
                Assert.Equal("Stage failure: unexpected", diagnostic.GetMessage());
            });

    [Fact(DisplayName = "FlatMap refuses a missing selector")]
    public Task FlatMapRequiresASelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
            {
                try
                {
                    result.FlatMap<int>(null!);
                    return "no exception";
                }
                catch (ArgumentNullException exception)
                {
                    return exception.ParamName;
                }
            })
            .Assert(parameter => parameter == "selector");

    [Fact(DisplayName = "FlatMap catches a located failure and keeps its payload")]
    public Task FlatMapKeepsLocatedPayload() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline
                    .Ok(1)
                    .FlatMap<int>(value =>
                        throw new LocatedFailureException(
                            GenerationError.At(
                                TestDescriptor,
                                "the next stage declined",
                                tree.GetRoot()
                            )
                        )
                    )
            )
            .Assert(
                (_, result) =>
                {
                    Assert.True(result.IsErr);
                    Assert.Equal(
                        "Stage failure: the next stage declined",
                        result.ToDiagnostics()[0].GetMessage()
                    );
                }
            );

    [Fact(DisplayName = "FlatMap turns an unexpected exception into an internal error")]
    public Task FlatMapCapturesUnexpectedException() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.FlatMap<int>(value => throw new InvalidOperationException("boom"))
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("FB0001", diagnostic.Id);
            });

    [Fact(DisplayName = "FlatMap reports a throwing selector with the supplied descriptor")]
    public Task FlatMapCapturesAThrowingSelectorWithItsDescriptor() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.FlatMap<int>(
                    value => throw new InvalidOperationException("boom"),
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                // the caller's descriptor, not the FB0001 fallback the
                // descriptor-less form reports
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST008", diagnostic.Id);
                Assert.Equal("Stage failure: boom", diagnostic.GetMessage());
            });

    [Fact(DisplayName = "a failure cannot be read with Try")]
    public Task FailureCannotBeReadWithTry() =>
        Arrange(() => FirebreakPipeline.Fail<int>(TestDescriptor, "bad"))
            .Act(result =>
            {
                var succeeded = result.Try(out int value);
                return (succeeded, value);
            })
            .Assert((_, outcome) => !outcome.Item1 && outcome.Item2 == 0);

    [Fact(DisplayName = "a failure stays a failure through FlatMap")]
    public Task FailureShortCircuitsFlatMap() =>
        Arrange(() => FirebreakPipeline.Fail<int>(TestDescriptor, "bad"))
            .Act(result => result.FlatMap(value => FirebreakPipeline.Ok(value + 1)))
            .Assert(result => result.IsErr && result.ErrorCount == 1);

    [Fact(DisplayName = "the Err factory accepts a single located error")]
    public Task ErrFactoryWithASingleError() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Err<int>(
                    GenerationError.At(TestDescriptor, "single error", tree.GetRoot())
                )
            )
            .Assert(
                (_, result) =>
                {
                    Assert.Equal(1, result.ErrorCount);
                    Assert.NotEqual(Location.None, result.ToDiagnostics()[0].Location);
                }
            );

    [Fact(DisplayName = "a failure can carry message arguments for its descriptor")]
    public Task FailWithMessageArgs() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Fail<int>(
                    TestDescriptor,
                    "ignored",
                    tree.GetRoot(),
                    ImmutableArray.Create("named argument")
                )
            )
            .Assert(
                (_, result) =>
                    Assert.Equal(
                        "Stage failure: named argument",
                        result.ToDiagnostics()[0].GetMessage()
                    )
            );

    [Fact(DisplayName = "the same failure reported twice is only reported once")]
    public Task DuplicateFailuresAreReportedOnce() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
            {
                var error = GenerationError.At(
                    TestDescriptor,
                    "cannot be generated",
                    tree.GetRoot()
                );
                return new Err<int>(EquatableArray<GenerationError>.Create(error, error, error));
            })
            .Assert(result =>
            {
                Assert.Equal(3, result.ErrorCount);
                Assert.Single(result.ToDiagnostics());
            });

    [Fact(DisplayName = "a generation error can be copied with a new message")]
    public Task GenerationErrorsAreCopied() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
            {
                var original = GenerationError.At(TestDescriptor, "original", tree.GetRoot());
                return original with
                {
                    Message = "rewritten",
                    MessageArgs = ImmutableArray.Create("copy"),
                };
            })
            .Assert(
                (_, copy) =>
                {
                    Assert.Equal("rewritten", copy.Message);
                    Assert.True(copy.IsLocated);
                    Assert.Equal("Stage failure: copy", copy.ToDiagnostic().GetMessage());
                }
            );

    [Fact(DisplayName = "a failure in an additional file is located in that file")]
    public Task FailuresWithoutATreeCanBeLocatedByPath() =>
        Arrange(() =>
                GenerationError.AtFile(
                    TestDescriptor,
                    "the file names a method that does not exist",
                    "Templates/Greet.txt",
                    SourceText.From("template_method = Templates.NotThere\nsecond line\n"),
                    new TextSpan(16, 19)
                )
            )
            .Act(error => (error, error.ToDiagnostic()))
            .Assert(
                (_, located) =>
                {
                    var diagnostic = located.Item2;
                    var lineSpan = diagnostic.Location.GetLineSpan();
                    Assert.True(located.Item1.IsLocated);
                    Assert.Equal("Templates/Greet.txt", lineSpan.Path);
                    Assert.Equal(0, lineSpan.StartLinePosition.Line);
                    Assert.Equal(16, lineSpan.StartLinePosition.Character);
                    Assert.Equal(
                        "Stage failure: the file names a method that does not exist",
                        diagnostic.GetMessage()
                    );
                }
            );

    [Fact(DisplayName = "a line in an additional file is squiggled in full")]
    public Task FailuresInAdditionalFilesCanBeLocatedByLine() =>
        Arrange(() =>
                GenerationError.AtLine(
                    TestDescriptor,
                    "the template names a method that does not exist",
                    "Templates/Greet.txt",
                    SourceText.From("first line\nsecond line\n"),
                    1
                )
            )
            .Act(error => error.ToDiagnostic().Location.GetLineSpan())
            .Assert(span =>
                span.StartLinePosition.Line == 1
                && span.StartLinePosition.Character == 0
                && span.EndLinePosition.Character == 11
            );

    [Fact(DisplayName = "a line past the end of a file is clamped to the last line")]
    public Task LineNumbersPastTheEndOfAFileAreClamped() =>
        Arrange(() =>
                GenerationError.AtLine(
                    TestDescriptor,
                    "the line number does not exist",
                    "Templates/Greet.txt",
                    SourceText.From("first line\nsecond line\n"),
                    99
                )
            )
            .Act(error => error.ToDiagnostic().Location.GetLineSpan())
            .Assert(span => span.StartLinePosition.Line == 2);

    [Fact(DisplayName = "a bad value in a file is squiggled over the value")]
    public Task FailuresCanBeLocatedByValue() =>
        Arrange(() =>
                GenerationError.AtValue(
                    TestDescriptor,
                    "the template is missing a closing brace",
                    "Templates/Greet.txt",
                    SourceText.From("greet() { name }\n"),
                    "name"
                )
            )
            .Act(error => error.ToDiagnostic().Location.GetLineSpan())
            .Assert(span =>
                span.StartLinePosition.Line == 0
                && span.EndLinePosition.Character - span.StartLinePosition.Character == 4
            );

    [Fact(DisplayName = "a value that is not in the file blames the whole file")]
    public Task MissingValuesBlameTheWholeFile() =>
        Arrange(() =>
                (
                    text: SourceText.From("greet() { }\n"),
                    error: GenerationError.AtValue(
                        TestDescriptor,
                        "the value is not in the file",
                        "Templates/Greet.txt",
                        SourceText.From("greet() { }\n"),
                        "name"
                    )
                )
            )
            .Act(outcome => (outcome.error.Span.Length, outcome.text.Length))
            .Assert(outcome => outcome.Item1 == outcome.Item2 && outcome.Item1 > 0);

    [Fact(DisplayName = "arguments that do not fit the format fall back to the message")]
    public Task UnrenderableFormatsFallBackToTheMessage() =>
        Arrange(() =>
                new DiagnosticDescriptor(
                    "TEST010",
                    "Broken descriptor",
                    "Stage failure: {0",
                    "Tests",
                    DiagnosticSeverity.Error,
                    isEnabledByDefault: true
                )
            )
            .Act(descriptor =>
                (
                    noMessage: GenerationError.AtFormat(
                        descriptor,
                        null,
                        "the message the author wrote"
                    ),
                    withMessage: GenerationError.At(
                        descriptor,
                        "the message the author wrote",
                        null,
                        ImmutableArray.Create("argument")
                    )
                )
            )
            .Assert(outcome =>
                outcome.noMessage.Message == "Stage failure: {0"
                && outcome.withMessage.Message == "the message the author wrote"
            );

    [Fact(DisplayName = "a failure with no message falls back to the descriptor format")]
    public Task FailuresWithoutAMessageFallBackToTheDescriptorFormat() =>
        Arrange(() => CSharpSyntaxTree.ParseText("class Bad {}").GetRoot())
            .Act(root =>
                (
                    withMessage: GenerationError.At(
                        TestDescriptor,
                        "written by hand",
                        root,
                        ImmutableArray<string>.Empty
                    ),
                    withDefaultArgs: GenerationError.At(
                        TestDescriptor,
                        "written by hand",
                        root,
                        default
                    ),
                    withoutMessage: GenerationError.At(TestDescriptor, null!, root)
                )
            )
            .Assert(outcome =>
                outcome.withMessage.Message == "written by hand"
                && outcome.withDefaultArgs.Message == "written by hand"
                && outcome.withoutMessage.Message == "Stage failure: {0}"
            );

    [Fact(DisplayName = "escaped braces in a descriptor format render as literal braces")]
    public Task EscapedBracesInDescriptorFormatsRenderAsLiterals() =>
        Arrange(() =>
                (
                    escapedOnly: new DiagnosticDescriptor(
                        "TEST011",
                        "Escaped braces",
                        "the template is {{literal}} text",
                        "Tests",
                        DiagnosticSeverity.Error,
                        isEnabledByDefault: true
                    ),
                    mixed: new DiagnosticDescriptor(
                        "TEST012",
                        "Escaped braces with a placeholder",
                        "{{literal}} {0}",
                        "Tests",
                        DiagnosticSeverity.Error,
                        isEnabledByDefault: true
                    )
                )
            )
            // a format that holds only escaped braces unescapes to literals, the
            // same result string.Format gave; a format that also holds a real
            // placeholder keeps the placeholder text, because there is nothing
            // to fill it with and the raw text is the only thing readable
            .Act(pair =>
                (
                    escapedOnly: GenerationError.At(pair.escapedOnly, null!, null).Message,
                    mixed: GenerationError.At(pair.mixed, null!, null).Message
                )
            )
            .Assert(outcome =>
                outcome.escapedOnly == "the template is {literal} text"
                && outcome.mixed == "{literal} {0}"
            );

    [Fact(DisplayName = "partitions of different lengths are not equal")]
    public Task PartitionsOfDifferentLengthAreNotEqual() =>
        Arrange(() =>
                (
                    first: new PartitionedResult<int>(
                        ImmutableArray.Create(1),
                        EquatableArray<GenerationError>.Empty
                    ),
                    second: new PartitionedResult<int>(
                        ImmutableArray.Create(1, 2),
                        EquatableArray<GenerationError>.Empty
                    )
                )
            )
            .Act(partitions => partitions.first.Equals(partitions.second))
            .Assert(equal => !equal);

    [Fact(DisplayName = "an equatable array can be enumerated through IEnumerable")]
    public Task EquatableArrayAsEnumerable() =>
        Arrange(() => EquatableArray<int>.Create(1, 2, 3))
            .Act(array =>
            {
                var count = 0;
                var enumerator = ((System.Collections.IEnumerable)array).GetEnumerator();
                while (enumerator.MoveNext())
                {
                    count++;
                }

                return (count, array.Equals(null!));
            })
            .Assert(outcome => outcome.Item1 == 3 && !outcome.Item2);

    [Fact(DisplayName = "pipeline payloads can be copied with a new payload")]
    public Task PipelinePayloadsAreCopyable() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                (
                    ok: new Ok<int>(1) with
                    {
                        Value = 2,
                    },
                    err: new Err<int>(EquatableArray<GenerationError>.Empty) with
                    {
                        Errors = EquatableArray<GenerationError>.Create(
                            GenerationError.Unlocated(TestDescriptor, "added")
                        ),
                    },
                    partition: new PartitionedResult<int>(
                        ImmutableArray<int>.Empty,
                        EquatableArray<GenerationError>.Empty
                    ) with
                    {
                        Values = ImmutableArray.Create(1),
                        Errors = EquatableArray<GenerationError>.Create(
                            GenerationError.Unlocated(TestDescriptor, "one")
                        ),
                    },
                    error: GenerationError.At(TestDescriptor, "located", tree.GetRoot()) with
                    {
                        Descriptor = TestDescriptor,
                        Tree = null,
                        Span = default,
                    }
                )
            )
            .Assert(payloads =>
            {
                Assert.Equal(2, payloads.ok.Unwrap());
                Assert.Equal(1, payloads.err.ErrorCount);
                Assert.True(payloads.partition.HasErrors);
                Assert.False(payloads.partition.Equals(null!));
                Assert.False(payloads.error.IsLocated);
            });
}
