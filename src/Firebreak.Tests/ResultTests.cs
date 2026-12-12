using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class ResultTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST001",
        "Test error",
        "Test failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    [Fact(DisplayName = "a bare value is an Ok result")]
    public Task ImplicitValueBecomesOk() =>
        Arrange(() => (Result<int>)42)
            .Act(result => (result.IsOk, result.ErrorCount, result.Unwrap()))
            .Assert((_, result) => result.Item1 && result.Item2 == 0 && result.Item3 == 42);

    [Fact(DisplayName = "a bare generation error is an Err result")]
    public Task ImplicitGenerationErrorBecomesErr() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Test { void Foo() {} }",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                (Result<int>)GenerationError.At(TestDescriptor, "bad template", tree.GetRoot())
            )
            .Assert(result => result.IsErr && result.ErrorCount == 1);

    [Fact(DisplayName = "Map transforms the value of an Ok result")]
    public Task MapTransformsOk() =>
        Arrange(() => FirebreakPipeline.Ok(21))
            .Act(result => result.Map(value => value * 2))
            .Assert(result => result.IsOk && result.Unwrap() == 42);

    [Fact(DisplayName = "Map is a no-op for an Err result")]
    public Task MapShortCircuitsOnErr() =>
        Arrange(() => FirebreakPipeline.Fail<int>(TestDescriptor, "boom"))
            .Act(result => result.Map(value => value + 1))
            .Assert(result => result.IsErr && result.ErrorCount == 1);

    [Fact(DisplayName = "Map captures an escaping exception as a located failure")]
    public Task MapCapturesException() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result => result.Map<int>(value => throw new InvalidOperationException("kaboom")))
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("FB0001", result.ToDiagnostics()[0].Id);
            });

    [Fact(DisplayName = "FlatMap flattens a stage that already returns a result")]
    public Task FlatMapComposesStages() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result => result.FlatMap(value => FirebreakPipeline.Ok(value + 41)))
            .Assert(result => result.IsOk && result.Unwrap() == 42);

    [Fact(DisplayName = "FlatMap keeps the first failure")]
    public Task FlatMapKeepsFailure() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.FlatMap<int>(value => FirebreakPipeline.Fail<int>(TestDescriptor, "nope"))
            )
            .Assert(result => result.IsErr && result.ErrorCount == 1);

    [Fact(DisplayName = "Match selects the branch that matches the state")]
    public Task MatchFoldsBothStates() =>
        Arrange(() => (FirebreakPipeline.Ok(1), FirebreakPipeline.Fail<int>(TestDescriptor, "bad")))
            .Act(pair =>
                (
                    pair.Item1.Match(value => value, _ => -1),
                    pair.Item2.Match(value => value, errors => errors.Count)
                )
            )
            .Assert((_, folded) => folded.Item1 == 1 && folded.Item2 == 1);

    [Fact(DisplayName = "Unwrap throws a LocatedFailureException for a failure")]
    public Task UnwrapThrowsForFailure() =>
        Arrange(() => FirebreakPipeline.Fail<int>(TestDescriptor, "bad"))
            .Act(result =>
            {
                try
                {
                    result.Unwrap();
                    return "no exception";
                }
                catch (LocatedFailureException exception)
                {
                    return exception.Error.Message;
                }
            })
            .Assert(message => message == "bad");

    [Fact(DisplayName = "UnwrapOr and UnwrapOrElse supply fallbacks")]
    public Task UnwrapFallbacks() =>
        Arrange(() => (FirebreakPipeline.Ok(1), FirebreakPipeline.Fail<int>(TestDescriptor, "bad")))
            .Act(pair => (pair.Item2.UnwrapOr(9), pair.Item2.UnwrapOrElse(errors => errors.Count)))
            .Assert((_, fallbacks) => fallbacks.Item1 == 9 && fallbacks.Item2 == 1);

    [Fact(DisplayName = "Try reads a success without throwing")]
    public Task TryReadsSuccess() =>
        Arrange(() => FirebreakPipeline.Ok("source"))
            .Act(result =>
            {
                var succeeded = result.Try(out string value);
                return (succeeded, value);
            })
            .Assert((_, attempt) => attempt.Item1 && attempt.Item2 == "source");

    [Fact(DisplayName = "OrElse turns a failure into a success")]
    public Task OrElseRecovers() =>
        Arrange(() => FirebreakPipeline.Fail<string>(TestDescriptor, "bad"))
            .Act(result => result.OrElse("fallback"))
            .Assert(result => result.IsOk && result.Unwrap() == "fallback");

    [Fact(DisplayName = "a located failure reports a diagnostic at the offending node")]
    public Task LocatedFailureReportsAtTheNode() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
            {
                var root = tree.GetRoot();
                var declaration = root.DescendantNodes()
                    .First(node => node is ClassDeclarationSyntax);
                return GenerationError
                    .At(TestDescriptor, "bad declaration", declaration)
                    .ToDiagnostic();
            })
            .Assert(diagnostic =>
            {
                Assert.Equal("TEST001", diagnostic.Id);
                Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
                Assert.NotEqual(Location.None, diagnostic.Location);
            });
}
