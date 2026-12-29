using System.Globalization;
using Firebreak;
using Microsoft.CodeAnalysis;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class QuerySyntaxTests
{
    private static readonly string[] FirstStageTrace = new[] { "a" };

    private static readonly string[] FirstTwoStageTrace = new[] { "a", "b" };

    private static readonly string[] FirstThreeStageTrace = new[] { "a", "b", "c" };

    private static readonly DiagnosticDescriptor StageDescriptor = new DiagnosticDescriptor(
        "STAGE001",
        "Stage error",
        "Stage failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static Result<int> StageA() => FirebreakPipeline.Ok(42);

    private static Result<string> StageB(int value) =>
        FirebreakPipeline.Ok(value.ToString(CultureInfo.InvariantCulture));

    private static Result<int> StageC(string text) => FirebreakPipeline.Ok(text.Length);

    [Fact(DisplayName = "a three-stage query-syntax pipeline runs and selects")]
    public Task QuerySyntaxPipelineRuns() =>
        Arrange(() => StageA())
            .Act(source =>
            {
                var pipeline =
                    from a in source
                    from b in StageB(a)
                    from c in StageC(b)
                    select c * 2;
                return pipeline;
            })
            .Assert(result => result.IsOk && result.Unwrap() == 4);

    [Fact(DisplayName = "a failure at the first stage short-circuits the rest")]
    public Task FailureAtFirstStageShortCircuits() =>
        Arrange(() => new List<string>())
            .Act(trace =>
            {
                Result<int> A()
                {
                    trace.Add("a");
                    return FirebreakPipeline.Fail<int>(StageDescriptor, "nope");
                }

                Result<string> B(int value)
                {
                    trace.Add("b");
                    return FirebreakPipeline.Ok(value.ToString(CultureInfo.InvariantCulture));
                }

                Result<int> C(string text)
                {
                    trace.Add("c");
                    return FirebreakPipeline.Ok(text.Length);
                }

                var pipeline = from a in A() from b in B(a) from c in C(b) select c * 2;
                return (Pipeline: pipeline, Trace: trace);
            })
            .Assert(pair =>
                pair.Pipeline.IsErr
                && pair.Pipeline.ErrorCount == 1
                && pair.Trace.SequenceEqual(FirstStageTrace)
            );

    [Fact(DisplayName = "a failure at a middle stage short-circuits the rest")]
    public Task FailureAtMiddleStageShortCircuits() =>
        Arrange(() => new List<string>())
            .Act(trace =>
            {
                Result<int> A()
                {
                    trace.Add("a");
                    return FirebreakPipeline.Ok(42);
                }

                Result<string> B(int value)
                {
                    trace.Add("b");
                    return FirebreakPipeline.Fail<string>(
                        StageDescriptor,
                        $"the second stage failed for {value}"
                    );
                }

                Result<int> C(string text)
                {
                    trace.Add("c");
                    return FirebreakPipeline.Ok(text.Length);
                }

                var pipeline = from a in A() from b in B(a) from c in C(b) select c * 2;
                return (Pipeline: pipeline, Trace: trace);
            })
            .Assert(pair =>
                pair.Pipeline.IsErr
                && pair.Pipeline.ErrorCount == 1
                && pair.Trace.SequenceEqual(FirstTwoStageTrace)
            );

    [Fact(DisplayName = "a failure at the third stage short-circuits the select")]
    public Task FailureAtThirdStageShortCircuits() =>
        Arrange(() => new List<string>())
            .Act(trace =>
            {
                Result<int> A()
                {
                    trace.Add("a");
                    return FirebreakPipeline.Ok(42);
                }

                Result<string> B(int value)
                {
                    trace.Add("b");
                    return FirebreakPipeline.Ok(value.ToString(CultureInfo.InvariantCulture));
                }

                Result<int> C(string text)
                {
                    trace.Add("c");
                    return FirebreakPipeline.Fail<int>(
                        StageDescriptor,
                        $"the third stage rejected {text}"
                    );
                }

                var pipeline = from a in A() from b in B(a) from c in C(b) select c * 2;
                return (Pipeline: pipeline, Trace: trace);
            })
            .Assert(pair =>
                pair.Pipeline.IsErr
                && pair.Pipeline.ErrorCount == 1
                && pair.Trace.SequenceEqual(FirstThreeStageTrace)
            );

    [Fact(DisplayName = "a query whose select is a plain value still compiles")]
    public Task QuerySyntaxSelectsPlainValue() =>
        Arrange(() => StageA())
            .Act(source =>
            {
                var pipeline = from a in source from b in StageB(a) select b.Length;
                return pipeline;
            })
            .Assert(result => result.IsOk && result.Unwrap() == 2);

    [Fact(DisplayName = "Select delegates to Map and transforms the value")]
    public Task SelectDelegatesToMap() =>
        Arrange(() => FirebreakPipeline.Ok(21))
            .Act(result => result.Select(value => value * 2))
            .Assert(result => result.IsOk && result.Unwrap() == 42);

    [Fact(DisplayName = "SelectMany delegates to FlatMap and flattens the stage")]
    public Task SelectManyDelegatesToFlatMap() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result => result.SelectMany(value => FirebreakPipeline.Ok(value + 41)))
            .Assert(result => result.IsOk && result.Unwrap() == 42);

    [Fact(DisplayName = "a throwing SelectMany selector with a descriptor is a located failure")]
    public Task SelectManyCapturesThrowingSelectorWithDescriptor() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<int>(
                    value => throw new InvalidOperationException("boom"),
                    StageDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("STAGE001", result.ToDiagnostics()[0].Id);
            });

    [Fact(DisplayName = "a throwing Select selector with a descriptor is a located failure")]
    public Task SelectCapturesThrowingSelectorWithDescriptor() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.Select<int>(
                    value => throw new InvalidOperationException("boom"),
                    StageDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("STAGE001", result.ToDiagnostics()[0].Id);
            });

    [Fact(
        DisplayName = "a throwing collection selector in a three-argument SelectMany is a located failure"
    )]
    public Task SelectManyCapturesThrowingCollectionSelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<string, int>(
                    value => throw new InvalidOperationException("boom"),
                    (value, element) => element.Length,
                    StageDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("STAGE001", result.ToDiagnostics()[0].Id);
            });

    [Fact(
        DisplayName = "a throwing result selector in a three-argument SelectMany is a located failure"
    )]
    public Task SelectManyCapturesThrowingResultSelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<string, int>(
                    value => FirebreakPipeline.Ok(value.ToString(CultureInfo.InvariantCulture)),
                    (value, element) => throw new InvalidOperationException("boom"),
                    StageDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("STAGE001", result.ToDiagnostics()[0].Id);
            });

    [Fact(
        DisplayName = "a throwing FlatMap selector without a descriptor keeps the internal error"
    )]
    public Task FlatMapWithoutDescriptorKeepsInternalError() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.FlatMap<int>(value => throw new InvalidOperationException("boom"))
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("FB0001", result.ToDiagnostics()[0].Id);
            });

    [Fact(
        DisplayName = "a throwing SelectMany selector without a descriptor keeps the internal error"
    )]
    public Task SelectManyWithoutDescriptorKeepsInternalError() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<int>(value => throw new InvalidOperationException("boom"))
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("FB0001", result.ToDiagnostics()[0].Id);
            });

    [Fact(DisplayName = "a query whose select returns a Result uses the Result-returning overload")]
    public Task QuerySyntaxSelectResultUsesResultReturningOverload() =>
        Arrange(() => StageA())
            .Act(source =>
            {
                var pipeline = from a in source from b in StageB(a) select StageC(b);
                return pipeline;
            })
            .Assert(result => result.IsOk && result.Unwrap() == 2);

    [Fact(DisplayName = "Where delegates to Guard and keeps the value")]
    public Task WhereDelegatesToGuard() =>
        Arrange(() => FirebreakPipeline.Ok(42))
            .Act(result =>
                result.Where(
                    value =>
                        value > 0
                            ? null
                            : GenerationError.At(StageDescriptor, "the value is negative", null)
                )
            )
            .Assert(result => result.IsOk && result.Unwrap() == 42);

    [Fact(DisplayName = "a Where on a failure passes the failure through untouched")]
    public Task WhereOnFailurePassesThrough() =>
        Arrange(() => new List<string>())
            .Act(trace =>
            {
                var result = FirebreakPipeline
                    .Fail<int>(StageDescriptor, "nope")
                    .Where(value =>
                    {
                        trace.Add("guard");
                        return GenerationError.At(StageDescriptor, "should not run", null);
                    });
                return (Result: result, Trace: trace);
            })
            .Assert(pair =>
                pair.Result.IsErr
                && pair.Result.ErrorCount == 1
                && pair.Trace.Count == 0
                && string.Equals(
                    pair.Result.ToDiagnostics()[0].GetMessage(CultureInfo.InvariantCulture),
                    "Stage failure: nope",
                    StringComparison.Ordinal
                )
            );

    [Fact(DisplayName = "a where clause inside a query guards the value")]
    public Task QuerySyntaxWhereGuardsTheValue() =>
        Arrange(() => StageA())
            .Act(source =>
            {
                var pipeline =
                    from a in source
                    where a > 0
                        ? null
                        : GenerationError.At(StageDescriptor, "the value is not positive", null)
                    from b in StageB(a)
                    select b.Length;
                return pipeline;
            })
            .Assert(result => result.IsOk && result.Unwrap() == 2);

    [Fact(DisplayName = "a failing where clause inside a query is a located failure")]
    public Task QuerySyntaxWhereFails() =>
        Arrange(() => StageA())
            .Act(source =>
            {
                var pipeline =
                    from a in source
                    where a > 100
                        ? null
                        : GenerationError.At(StageDescriptor, $"the value {a} is too small", null)
                    from b in StageB(a)
                    select b.Length;
                return pipeline;
            })
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal("STAGE001", result.ToDiagnostics()[0].Id);
            });

    [Fact(DisplayName = "a failing where clause short-circuits the rest of the query")]
    public Task FailingWhereShortCircuits() =>
        Arrange(() => new List<string>())
            .Act(trace =>
            {
                Result<int> A()
                {
                    trace.Add("a");
                    return FirebreakPipeline.Ok(42);
                }

                Result<string> B(int value)
                {
                    trace.Add("b");
                    return FirebreakPipeline.Ok(value.ToString(CultureInfo.InvariantCulture));
                }

                var pipeline =
                    from a in A()
                    where a > 100
                        ? null
                        : GenerationError.At(StageDescriptor, $"the value {a} is too small", null)
                    from b in B(a)
                    select b;

                return (Pipeline: pipeline, Trace: trace);
            })
            .Assert(pair =>
                pair.Pipeline.IsErr
                && pair.Pipeline.ErrorCount == 1
                && pair.Trace.SequenceEqual(FirstStageTrace)
            );

    [Fact(DisplayName = "the plain SelectMany overload refuses a null collection selector")]
    public Task PlainSelectManyRefusesNullCollectionSelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<int, int>(
                    (Func<int, Result<int>>)null!,
                    (Func<int, int, int>)((value, element) => element)
                )
            )
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("collectionSelector", exception.ParamName));

    [Fact(DisplayName = "the plain SelectMany overload refuses a null result selector")]
    public Task PlainSelectManyRefusesNullResultSelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<int, int>(
                    (Func<int, Result<int>>)(value => FirebreakPipeline.Ok(value)),
                    (Func<int, int, int>)null!
                )
            )
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("resultSelector", exception.ParamName));

    [Fact(
        DisplayName = "the Result-returning SelectMany overload refuses a null collection selector"
    )]
    public Task ResultSelectManyRefusesNullCollectionSelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<int, int>(
                    (Func<int, Result<int>>)null!,
                    (Func<int, int, Result<int>>)((value, element) => FirebreakPipeline.Ok(element))
                )
            )
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("collectionSelector", exception.ParamName));

    [Fact(DisplayName = "the Result-returning SelectMany overload refuses a null result selector")]
    public Task ResultSelectManyRefusesNullResultSelector() =>
        Arrange(() => FirebreakPipeline.Ok(1))
            .Act(result =>
                result.SelectMany<int, int>(
                    (Func<int, Result<int>>)(value => FirebreakPipeline.Ok(value)),
                    (Func<int, int, Result<int>>)null!
                )
            )
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("resultSelector", exception.ParamName));
}
