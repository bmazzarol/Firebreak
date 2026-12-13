using System;
using System.Collections.Generic;
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

/// <summary>
/// Tests for the reporting surface: options, additional files and the failure
/// constructors a generator reaches for when a stage cannot continue
/// </summary>
public class ReportingTests
{
    private static readonly DiagnosticDescriptor ReportDescriptor = new DiagnosticDescriptor(
        "TEST018",
        "Reporting failure",
        "Reporting failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor FormatDescriptor = new DiagnosticDescriptor(
        "TEST019",
        "Reporting format failure",
        "the {0} file is missing {1}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly Dictionary<string, string> EmitOn = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["emit"] = "true",
    };

    private static readonly Dictionary<string, string> OutputSet = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["output"] = "src",
    };

    private static readonly Dictionary<string, string> OutputEmpty = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["output"] = string.Empty,
    };

    private static readonly Dictionary<string, string> NoOptions = new Dictionary<string, string>(
        StringComparer.Ordinal
    );

    private sealed class FixedOptions : AnalyzerConfigOptions
    {
        private readonly Dictionary<string, string> _values;

        public FixedOptions(Dictionary<string, string> values) => _values = values;

        public override bool TryGetValue(string key, out string value)
        {
            if (_values.TryGetValue(key, out var found))
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }

    private sealed class TextFile : AdditionalText
    {
        private readonly SourceText? _text;

        public TextFile(string path, SourceText? text)
        {
            Path = path;
            _text = text;
        }

        public override string Path { get; }

        public override SourceText? GetText(CancellationToken cancellationToken = default) => _text;
    }

    private static SyntaxNode RootOf(string source) =>
        CSharpSyntaxTree
            .ParseText(source, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot();

    private static MethodDeclarationSyntax MethodOf(string source) =>
        RootOf(source).DescendantNodes().OfType<MethodDeclarationSyntax>().First();

    private static string FirstMessage<T>(Result<T> result) =>
        result.ToDiagnostics().First().GetMessage();

    [Fact(DisplayName = "an option that is set to a boolean is read as one")]
    public Task ABooleanOptionIsReadAsABoolean() =>
        Arrange(() => new FixedOptions(EmitOn))
            .Act(options => options.TryGetBool("emit", ReportDescriptor).Unwrap())
            .Assert(value => Assert.True(value));

    [Fact(DisplayName = "an option without a value is reported as missing")]
    public Task AnAbsentOptionIsReportedAsMissing() =>
        Arrange(() => new FixedOptions(NoOptions))
            .Act(options => FirstMessage(options.TryGetBool("emit", ReportDescriptor)))
            .Assert(message =>
                Assert.Equal("Reporting failure: The emit option is not set.", message)
            );

    [Fact(DisplayName = "an option helper needs a descriptor to report with")]
    public Task AnOptionHelperNeedsADescriptor() =>
        Arrange(() => new FixedOptions(EmitOn))
            .Act(options => options.TryGetBool("emit", null!))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("descriptor", exception.ParamName));

    [Fact(DisplayName = "a string helper needs a descriptor to report with")]
    public Task AStringHelperNeedsADescriptor() =>
        Arrange(() => new FixedOptions(OutputSet))
            .Act(options => options.TryGetString("output", null!))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("descriptor", exception.ParamName));

    [Fact(DisplayName = "reading an option from no options is refused")]
    public Task ReadingAnOptionFromNoOptionsIsRefused() =>
        Arrange(() => RootOf("class Target {}"))
            .Act(node =>
                FirstMessage(
                    FirebreakPipeline.Capture(
                        () => ((AnalyzerConfigOptions)null!).IsEnabled("emit", false),
                        node,
                        ReportDescriptor
                    )
                )
            )
            .Assert(message => Assert.Contains("options", message, StringComparison.Ordinal));

    [Fact(DisplayName = "a string option is a value when it is there")]
    public Task AStringOptionIsAValueWhenItIsThere() =>
        Arrange(() => new FixedOptions(OutputSet))
            .Act(options => options.TryGetString("output", ReportDescriptor).Unwrap())
            .Assert(value => Assert.Equal("src", value));

    [Fact(DisplayName = "an empty string option is treated as absent")]
    public Task AnEmptyStringOptionIsTreatedAsAbsent() =>
        Arrange(() => new FixedOptions(OutputEmpty))
            .Act(options => FirstMessage(options.TryGetString("output", ReportDescriptor)))
            .Assert(message =>
                Assert.Equal("Reporting failure: The output option is not set.", message)
            );

    [Fact(DisplayName = "an enabled option is honoured, an absent one falls back")]
    public Task EnabledOptionsFallBackWhenAbsent() =>
        Arrange(() =>
                new FixedOptions(
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["emit"] = "true",
                        ["suppress"] = "false",
                    }
                )
            )
            .Act(options =>
                (
                    emit: options.IsEnabled("emit"),
                    suppress: options.IsEnabled("suppress"),
                    absent: options.IsEnabled("nothing", true),
                    junk: options.IsEnabled("emit2", false)
                )
            )
            .Assert(outcome =>
            {
                Assert.True(outcome.emit);
                Assert.False(outcome.suppress);
                Assert.True(outcome.absent);
                Assert.False(outcome.junk);
            });

    [Fact(DisplayName = "a failure can be located in an additional file by line")]
    public Task AFailureCanBeLocatedByLine() =>
        Arrange(() =>
                ReportDescriptor.FailLine(
                    new TextFile("generated.g.cs", SourceText.From("class A {}\nclass B {}")),
                    1,
                    "the second declaration"
                )
            )
            .Act(error => (error.Path, error.Message))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal("Reporting failure: the second declaration", outcome.Item2);
            });

    [Fact(DisplayName = "a line failure on a file with no content blames the file")]
    public Task ALineFailureOnAnEmptyFileBlamesTheFile() =>
        Arrange(() => ReportDescriptor.FailLine(new TextFile("empty.g.cs", null), 0, "nothing"))
            .Act(error => (error.Path, error.Message))
            .Assert(outcome =>
            {
                Assert.Null(outcome.Item1);
                Assert.Equal("The file empty.g.cs has no content.", outcome.Item2);
            });

    [Fact(DisplayName = "a failure can be located in an additional file by value")]
    public Task AFailureCanBeLocatedByValue() =>
        Arrange(() =>
                ReportDescriptor.FailValue(
                    new TextFile("generated.g.cs", SourceText.From("int Value = 42;")),
                    "42",
                    "the value"
                )
            )
            .Act(error => (error.Path, error.Span, error.Message))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal(new TextSpan(12, 2), outcome.Item2);
                Assert.Equal("Reporting failure: the value", outcome.Item3);
            });

    [Fact(DisplayName = "a value failure on a file with no content blames the file")]
    public Task AValueFailureOnAnEmptyFileBlamesTheFile() =>
        Arrange(() => ReportDescriptor.FailValue(new TextFile("empty.g.cs", null), "x", "nothing"))
            .Act(error => error.Message)
            .Assert(message => Assert.Equal("The file empty.g.cs has no content.", message));

    [Fact(DisplayName = "a failure at a node can be rendered from the descriptor format")]
    public Task AFormatFailureAtANodeUsesTheDescriptorFormat() =>
        Arrange(() => FormatDescriptor.Fail(RootOf("class Target {}"), "generated", "the hint"))
            .Act(error => error.ToDiagnostic().GetMessage())
            .Assert(message => Assert.Equal("the generated file is missing the hint", message));

    [Fact(DisplayName = "an additional file failure can be rendered from the format")]
    public Task AnAdditionalFileFormatFailureUsesTheFormat() =>
        Arrange(() =>
                FormatDescriptor.FailFile(
                    "generated.g.cs",
                    SourceText.From("class Generated {}"),
                    new TextSpan(0, 16),
                    "generated",
                    "the body"
                )
            )
            .Act(error => (error.Path, error.ToDiagnostic().GetMessage()))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal("the generated file is missing the body", outcome.Item2);
            });

    [Fact(DisplayName = "a format failure located in a file carries the file span")]
    public Task AFormatFileFailureCarriesTheSpan() =>
        Arrange(() =>
                GenerationError.AtFormatFile(
                    FormatDescriptor,
                    "generated.g.cs",
                    SourceText.From("class Generated {}"),
                    new TextSpan(6, 9),
                    "generated",
                    "the body"
                )
            )
            .Act(error => (error.Path, error.Span, error.Message))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal(new TextSpan(6, 9), outcome.Item2);
                Assert.Equal("the generated file is missing the body", outcome.Item3);
            });

    [Fact(DisplayName = "a failure can be moved to another file and position")]
    public Task AFailureCanBeMovedToAnotherFile() =>
        Arrange(() =>
                GenerationError.Unlocated(ReportDescriptor, "the stage declined") with
                {
                    Path = "generated.g.cs",
                    Positions = new LinePositionSpan(
                        new LinePosition(1, 2),
                        new LinePosition(1, 8)
                    ),
                }
            )
            .Act(error => (error.Path, error.Positions))
            .Assert(outcome =>
            {
                Assert.Equal("generated.g.cs", outcome.Item1);
                Assert.Equal(
                    new LinePositionSpan(new LinePosition(1, 2), new LinePosition(1, 8)),
                    outcome.Item2
                );
            });

    [Fact(DisplayName = "a validation guard that throws a located failure is kept")]
    public Task AValidationGuardThrowingALocatedFailureIsKept() =>
        Arrange(() =>
                FirebreakPipeline.Validate(
                    RootOf("class Target {}"),
                    node =>
                    {
                        throw new LocatedFailureException(
                            ReportDescriptor.Fail("the guard rejected the node", node)
                        );
                    }
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("Reporting failure: the guard rejected the node", outcome.Item2);
            });

    [Fact(DisplayName = "a guard list holding nothing is refused")]
    public Task AGuardListHoldingNothingIsRefused() =>
        Arrange(() => RootOf("class Target {}"))
            .Act(node =>
                FirebreakPipeline.Validate(node, (Func<SyntaxNode, GenerationError?>)null!)
            )
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("guards", exception.ParamName));

    [Fact(DisplayName = "a value guarded by nothing is refused")]
    public Task AValueGuardedByNothingIsRefused() =>
        Arrange(() => FirebreakPipeline.Ok("class Target {}"))
            .Act(result => result.Guard(null!))
            .Throw<ArgumentNullException>()
            .Assert(exception => Assert.Equal("guard", exception.ParamName));

    [Fact(DisplayName = "a value that fails a guard becomes an error")]
    public Task AValueThatFailsAGuardBecomesAnError() =>
        Arrange(() => FirebreakPipeline.Ok("class Target {}"))
            .Act(result =>
            {
                var guarded = result.Guard(value =>
                    value.Length > 10 ? ReportDescriptor.Fail("the source is too long") : null
                );

                return (guarded.IsErr, FirstMessage(guarded));
            })
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("Reporting failure: the source is too long", outcome.Item2);
            });

    [Fact(DisplayName = "a guard that throws a located failure is captured as an error")]
    public Task AGuardThrowingALocatedFailureIsCaptured() =>
        Arrange(() => FirebreakPipeline.Ok("class Target {}"))
            .Act(result =>
            {
                var guarded = result.Guard(value =>
                {
                    throw new LocatedFailureException(ReportDescriptor.Fail("declined"));
                });

                return (guarded.IsErr, FirstMessage(guarded));
            })
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal("Reporting failure: declined", outcome.Item2);
            });

    [Fact(DisplayName = "a guard that throws anything else is still reported")]
    public Task AGuardThrowingAnythingElseIsReported() =>
        Arrange(() => FirebreakPipeline.Ok("class Target {}"))
            .Act(result =>
            {
                var guarded = result.Guard(value =>
                {
                    throw new InvalidOperationException("the guard blew up");
                });

                return (guarded.IsErr, FirstMessage(guarded));
            })
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Contains("the guard blew up", outcome.Item2, StringComparison.Ordinal);
            });

    [Fact(DisplayName = "an error keeps its own failure when guarded again")]
    public Task AnErrorKeepsItsFailureWhenGuardedAgain() =>
        Arrange(() => FirebreakPipeline.Err<string>(ReportDescriptor.Fail("the stage declined")))
            .Act(error =>
                error.Guard(value => ReportDescriptor.Fail("the second guard")).ErrorCount
            )
            .Assert(count => Assert.Equal(1, count));

    [Fact(DisplayName = "an attribute is found however it is written")]
    public Task AnAttributeIsFoundWhateverTheQualification() =>
        Arrange(() => MethodOf("class Target { [Marker] void Method() {} }"))
            .Act(method =>
                (
                    plain: FirebreakAttributeHelpers.TryGetAttribute(method, "Marker").IsOk,
                    qualified: FirebreakAttributeHelpers
                        .TryGetAttribute(
                            MethodOf("class Target { [System.Marker] void Method() {} }"),
                            "Marker"
                        )
                        .IsOk,
                    aliased: FirebreakAttributeHelpers
                        .TryGetAttribute(
                            MethodOf("class Target { [global::Marker] void Method() {} }"),
                            "Marker"
                        )
                        .IsOk,
                    wrong: FirebreakAttributeHelpers.TryGetAttribute(method, "Other").IsOk
                )
            )
            .Assert(outcome =>
            {
                Assert.True(outcome.plain);
                Assert.True(outcome.qualified);
                Assert.True(outcome.aliased);
                Assert.False(outcome.wrong);
            });

    [Fact(DisplayName = "an attribute with no name is never a match")]
    public Task AnAttributeWithNoNameIsNeverAMatch() =>
        Arrange(() => MethodOf("class Target { [Marker] void Method() {} }"))
            .Act(method => FirebreakAttributeHelpers.AttributesOf(method).First().IsNamed(null!))
            .Assert(isNamed => Assert.False(isNamed));
}
