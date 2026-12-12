using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class PartitionTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST005",
        "Partition error",
        "Partition failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor PlainDescriptor = new DiagnosticDescriptor(
        "TEST006",
        "Plain error",
        "Nothing to format",
        "Tests",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    [Fact(DisplayName = "a partition of successes has nothing to report")]
    public Task AllSuccessesPartitionCleanly() =>
        Arrange(() =>
                new Result<string>[] { FirebreakPipeline.Ok("one"), FirebreakPipeline.Ok("two") }
            )
            .Act(results => FirebreakPipeline.Partition(results))
            .Assert(partition =>
            {
                Assert.False(partition.HasErrors);
                Assert.Equal(2, partition.Values.Length);
                Assert.Empty(partition.ToDiagnostics());
            });

    [Fact(DisplayName = "an empty provider partitions into nothing")]
    public Task EmptyInputPartitionsToNothing() =>
        Arrange(() => ImmutableArray<Result<string>>.Empty)
            .Act(results => FirebreakPipeline.Partition(results))
            .Assert(partition =>
            {
                Assert.False(partition.HasErrors);
                Assert.Empty(partition.Values);
            });

    [Fact(DisplayName = "a partition of failures keeps every located error")]
    public Task AllFailuresPartitionToDiagnostics() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class First {}\nclass Second {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Partition(
                    new Result<string>[]
                    {
                        FirebreakPipeline.Fail<string>(TestDescriptor, "first", tree.GetRoot()),
                        FirebreakPipeline.Fail<string>(TestDescriptor, "second", tree.GetRoot()),
                    }
                )
            )
            .Assert(partition =>
            {
                Assert.True(partition.HasErrors);
                Assert.Empty(partition.Values);
                Assert.Equal(2, partition.ToDiagnostics().Length);
            });

    [Fact(DisplayName = "two identical partitions are equal, so the driver can cache them")]
    public Task PartitionsCompareByValue() =>
        Arrange(() =>
                (
                    first: FirebreakPipeline.Partition(
                        new Result<int>[]
                        {
                            FirebreakPipeline.Ok(1),
                            FirebreakPipeline.Fail<int>(TestDescriptor, "bad"),
                        }
                    ),
                    second: FirebreakPipeline.Partition(
                        new Result<int>[]
                        {
                            FirebreakPipeline.Ok(1),
                            FirebreakPipeline.Fail<int>(TestDescriptor, "bad"),
                        }
                    )
                )
            )
            .Act(partitions =>
                (
                    partitions.first.Equals(partitions.second),
                    partitions.first.GetHashCode() == partitions.second.GetHashCode()
                )
            )
            .Assert(equality => equality.Item1 && equality.Item2);

    [Fact(DisplayName = "partitions with different values are not equal")]
    public Task DifferentPartitionsAreNotEqual() =>
        Arrange(() =>
                (
                    first: FirebreakPipeline.Partition(
                        new Result<int>[] { FirebreakPipeline.Ok(1) }
                    ),
                    second: FirebreakPipeline.Partition(
                        new Result<int>[] { FirebreakPipeline.Ok(2) }
                    )
                )
            )
            .Act(partitions => partitions.first.Equals(partitions.second))
            .Assert(equal => !equal);

    [Fact(DisplayName = "CombineMany on an empty collection is a failure, not a crash")]
    public Task CombineManyWithoutInputFails() =>
        Arrange(() => ImmutableArray<Result<string>>.Empty)
            .Act(results => FirebreakPipeline.CombineMany(results))
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("FB0001", result.ToDiagnostics()[0].Id);
            });

    [Fact(DisplayName = "CombineMany keeps the first value when nothing failed")]
    public Task CombineManyWithAllSuccesses() =>
        Arrange(() =>
                new Result<string>[]
                {
                    FirebreakPipeline.Ok("first"),
                    FirebreakPipeline.Ok("second"),
                }
            )
            .Act(results => FirebreakPipeline.CombineMany(results))
            .Assert(result => result.IsOk && result.Unwrap() == "first");

    [Fact(DisplayName = "Zip merges the failures of both lanes")]
    public Task ZipKeepsEveryFailure() =>
        Arrange(() =>
                (
                    left: FirebreakPipeline.Fail<int>(TestDescriptor, "left"),
                    right: FirebreakPipeline.Fail<string>(TestDescriptor, "right")
                )
            )
            .Act(lanes => FirebreakPipeline.Zip(lanes.left, lanes.right))
            .Assert(zipped => zipped.IsErr && zipped.ErrorCount == 2);

    [Fact(DisplayName = "Combine merges two failures of the same type")]
    public Task CombineMergesFailures() =>
        Arrange(() =>
                (
                    left: FirebreakPipeline.Fail<string>(TestDescriptor, "left"),
                    right: FirebreakPipeline.Fail<string>(TestDescriptor, "right")
                )
            )
            .Act(lanes => FirebreakPipeline.Combine(lanes.left, lanes.right))
            .Assert(combined => combined.IsErr && combined.ErrorCount == 2);

    [Fact(DisplayName = "an Err reports each located error in input order")]
    public Task ErrReportsEveryError() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class A {}\nclass B {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
                FirebreakPipeline.Err<int>(
                    ImmutableArray.Create(
                        GenerationError.At(TestDescriptor, "first", tree.GetRoot()),
                        GenerationError.At(TestDescriptor, "second", tree.GetRoot())
                    )
                )
            )
            .Assert(result =>
            {
                Assert.Equal(2, result.ErrorCount);
                Assert.Equal("first", result.Match(_ => string.Empty, errors => errors[0].Message));
            });

    [Fact(DisplayName = "the Result factories build the same shapes as the pipeline")]
    public Task ResultFactoriesBuildValues() =>
        Arrange(() =>
                (
                    value: Result<int>.Ok(7),
                    singleError: Result<int>.Err(
                        GenerationError.Unlocated(TestDescriptor, "single")
                    ),
                    manyErrors: Result<int>.Err(
                        EquatableArray<GenerationError>.Create(
                            ImmutableArray.Create(
                                GenerationError.Unlocated(TestDescriptor, "one"),
                                GenerationError.Unlocated(TestDescriptor, "two")
                            )
                        )
                    ),
                    implicitError: (Result<int>)
                        EquatableArray<GenerationError>.Create(
                            GenerationError.Unlocated(TestDescriptor, "implicit")
                        )
                )
            )
            .Act(factories =>
                (
                    factories.value.Unwrap(),
                    factories.singleError.ErrorCount,
                    factories.manyErrors.ErrorCount,
                    factories.implicitError.IsErr
                )
            )
            .Assert(outcome =>
                outcome.Item1 == 7 && outcome.Item2 == 1 && outcome.Item3 == 2 && outcome.Item4
            );

    [Fact(DisplayName = "a success carries no diagnostics")]
    public Task SuccessHasNoDiagnostics() =>
        Arrange(() => FirebreakPipeline.Ok("value"))
            .Act(result => result.ToDiagnostics().Length)
            .Assert(count => count == 0);

    [Fact(DisplayName = "an Err with no payload still fails without losing its mind")]
    public Task ErrWithNoPayload() =>
        Arrange(() => new Err<int>(EquatableArray<GenerationError>.Empty))
            .Act(err =>
            {
                var descriptorId = string.Empty;
                try
                {
                    err.Unwrap();
                }
                catch (LocatedFailureException exception)
                {
                    descriptorId = exception.Error.Descriptor.Id;
                }

                return (err.ErrorCount, err.First.Descriptor.Id, descriptorId);
            })
            .Assert(outcome =>
                outcome.Item1 == 0 && outcome.Item2 == "FB0001" && outcome.Item3 == "FB0001"
            );

    [Fact(DisplayName = "Match insists on the failure branch")]
    public Task MatchRequiresTheFailureBranch() =>
        Arrange(() => FirebreakPipeline.Fail<int>(TestDescriptor, "bad"))
            .Act(result =>
            {
                try
                {
                    result.Match(_ => 0, null!);
                    return "no exception";
                }
                catch (ArgumentNullException exception)
                {
                    return exception.ParamName;
                }
            })
            .Assert(parameter => parameter == "onErr");

    [Fact(DisplayName = "an equatable array compares by content, not by reference")]
    public Task EquatableArraysCompareByContent() =>
        Arrange(() =>
                (
                    first: EquatableArray<int>.Create(1, 2, 3),
                    second: EquatableArray<int>.Create(new List<int> { 1, 2, 3 }),
                    nullInput: EquatableArray<int>.Create((IEnumerable<int>)null!),
                    empty: EquatableArray<int>.Empty,
                    shorter: EquatableArray<int>.Create(1, 2)
                )
            )
            .Act(arrays =>
                (
                    arrays.first.Equals(arrays.second),
                    arrays.first.GetHashCode() == arrays.second.GetHashCode(),
                    arrays.nullInput.IsEmpty,
                    arrays.empty.Count == 0,
                    arrays.first.Equals((object)arrays.second),
                    arrays.first.Equals(arrays.shorter),
                    arrays.first[2],
                    arrays.first.ToImmutableArray().Length
                )
            )
            .Assert(outcome =>
                outcome.Item1
                && outcome.Item2
                && outcome.Item3
                && outcome.Item4
                && outcome.Item5
                && !outcome.Item6
                && outcome.Item7 == 3
                && outcome.Item8 == 3
            );

    [Fact(DisplayName = "an equatable array enumerates in order")]
    public Task EquatableArrayEnumerates() =>
        Arrange(() => EquatableArray<int>.Create(1, 2, 3))
            .Act(array =>
            {
                var sum = 0;
                foreach (var value in array)
                {
                    sum += value;
                }

                return sum;
            })
            .Assert(sum => sum == 6);

    [Fact(DisplayName = "a failure located at a node knows where it is")]
    public Task LocatedErrorsCarryTheirNode() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
            {
                var declaration = tree.GetRoot()
                    .DescendantNodes()
                    .First(node => node is ClassDeclarationSyntax);
                return (
                    located: GenerationError.At(TestDescriptor, "located", declaration),
                    unlocated: GenerationError.At(TestDescriptor, "no node", null),
                    fromException: GenerationError.FromException(
                        TestDescriptor,
                        new InvalidOperationException("from exception"),
                        declaration
                    )
                );
            })
            .Assert(errors =>
            {
                Assert.True(errors.located.IsLocated);
                Assert.False(errors.unlocated.IsLocated);
                Assert.Equal(Location.None, errors.unlocated.ToDiagnostic().Location);
                Assert.Equal("from exception", errors.fromException.Message);
            });

    [Fact(DisplayName = "message arguments replace the descriptor placeholders")]
    public Task MessageArgsOverrideTheMessage() =>
        Arrange(() =>
                GenerationError
                    .Unlocated(TestDescriptor, "ignored message")
                    .WithMessageArgs("alpha", "beta")
            )
            .Act(error => error.ToDiagnostic().GetMessage())
            .Assert(message => message == "Partition failure: alpha");

    [Fact(DisplayName = "a descriptor with no placeholders reports its own format")]
    public Task DescriptorsWithoutPlaceholders() =>
        Arrange(() => GenerationError.Unlocated(PlainDescriptor, "the message is unused"))
            .Act(error => error.ToDiagnostic())
            .Assert(diagnostic =>
            {
                Assert.Equal("TEST006", diagnostic.Id);
                Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
                Assert.Equal("Nothing to format", diagnostic.GetMessage());
            });

    [Fact(DisplayName = "a located failure exception keeps its payload")]
    public Task LocatedFailureExceptionConstructors() =>
        Arrange(() =>
                CSharpSyntaxTree.ParseText(
                    "class Bad {}",
                    cancellationToken: TestContext.Current.CancellationToken
                )
            )
            .Act(tree =>
            {
                var error = GenerationError.At(TestDescriptor, "explicit", tree.GetRoot());
                var cause = new InvalidOperationException("cause");
                return (
                    withError: new LocatedFailureException(error),
                    withCause: new LocatedFailureException(error, cause),
                    withMessage: new LocatedFailureException("message only"),
                    withDescriptor: new LocatedFailureException(PlainDescriptor, "described"),
                    messageAndCause: new LocatedFailureException("caused", cause)
                );
            })
            .Assert(exceptions =>
            {
                Assert.Equal("TEST005", exceptions.withError.Error.Descriptor.Id);
                Assert.True(exceptions.withError.Error.IsLocated);
                Assert.Equal("TEST005", exceptions.withCause.Error.Descriptor.Id);
                Assert.NotNull(exceptions.withCause.InnerException);
                Assert.Equal("FB0001", exceptions.withMessage.Error.Descriptor.Id);
                Assert.Equal("TEST006", exceptions.withDescriptor.Error.Descriptor.Id);
                Assert.Equal("caused", exceptions.messageAndCause.Message);
                Assert.NotNull(exceptions.messageAndCause.InnerException);
            });
}
