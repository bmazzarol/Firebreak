using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class SourceOutputTests
{
    private static readonly DiagnosticDescriptor OutputDescriptor = new DiagnosticDescriptor(
        "TEST015",
        "Source output error",
        "Source output failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly string[] ExpectedFailures =
    {
        "the render failed",
        "no text to emit",
        "the stage declined",
        "loose collection failure",
        "a single failure",
        "a partition failed",
        "source text declined",
        "guard: result",
        "guard: hintNames",
        "text-and-source.g.cs",
    };

    // Every shape the source output helpers offer, exercised in one pass, so a
    // test can see which of them emitted a file and which reported instead.
    private sealed class EverythingGenerator : IIncrementalGenerator
    {
        // Runs a helper that is meant to refuse a missing argument, and turns
        // the refusal into a reportable failure naming the argument.
        private static GenerationError GuardFailure(Action action) =>
            FirebreakPipeline
                .Capture(
                    () =>
                    {
                        action();
                        return true;
                    },
                    exception =>
                        GenerationError.AtFormat(
                            OutputDescriptor,
                            null,
                            "guard: "
                                + (
                                    exception is ArgumentNullException argumentException
                                        ? argumentException.ParamName
                                        : exception.GetType().Name
                                )
                        ),
                    null
                )
                .Match<GenerationError>(
                    _ => GenerationError.Unlocated(OutputDescriptor, "the guard did not fire"),
                    errors => errors.First()
                );

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var declarations = context.SyntaxProvider.CreateSyntaxProvider(
                (node, _) => node is ClassDeclarationSyntax,
                (semanticContext, _) => (ClassDeclarationSyntax)semanticContext.Node
            );

            context.RegisterSourceOutput(
                declarations.Collect(),
                (sourceContext, values) =>
                {
                    var origin = values[0];
                    var registry = new HintNameRegistry();

                    // the plain text shape
                    sourceContext.AddSourceOrReport(
                        "text.g.cs",
                        FirebreakPipeline.Ok("class FromText {}")
                    );
                    sourceContext.AddSourceOrReport(
                        "blank.g.cs",
                        FirebreakPipeline.Ok(string.Empty)
                    );
                    sourceContext.AddSourceOrReport(
                        "failed.g.cs",
                        FirebreakPipeline.Err<string>(
                            GenerationError.At(OutputDescriptor, "the render failed", origin)
                        )
                    );

                    // the SourceText shape
                    sourceContext.AddSourceOrReport(
                        "sourcetext.g.cs",
                        FirebreakPipeline.Ok(
                            SourceText.From("class FromSourceText {}", Encoding.UTF8)
                        )
                    );
                    sourceContext.AddSourceOrReport(
                        "blank-sourcetext.g.cs",
                        FirebreakPipeline.Ok(SourceText.From(string.Empty, Encoding.UTF8))
                    );
                    sourceContext.AddSourceOrReport(
                        "failed-sourcetext.g.cs",
                        FirebreakPipeline.Err<SourceText>(
                            GenerationError.At(OutputDescriptor, "no text to emit", origin)
                        )
                    );

                    // the registry shape
                    sourceContext.AddSourceOrReport(
                        registry,
                        "unique.g.cs",
                        FirebreakPipeline.Ok("class Unique {}"),
                        origin
                    );
                    sourceContext.AddSourceOrReport(
                        registry,
                        "unique.g.cs",
                        FirebreakPipeline.Ok("class Duplicate {}"),
                        values[1]
                    );
                    sourceContext.AddSourceOrReport(
                        registry,
                        "nothing.g.cs",
                        FirebreakPipeline.Ok(string.Empty),
                        origin
                    );
                    sourceContext.AddSourceOrReport(
                        registry,
                        "declined.g.cs",
                        FirebreakPipeline.Err<string>(
                            GenerationError.At(OutputDescriptor, "the stage declined", origin)
                        ),
                        origin
                    );

                    // the registry shape renders SourceText too
                    sourceContext.AddSourceOrReport(
                        registry,
                        "text-and-source.g.cs",
                        FirebreakPipeline.Ok(
                            SourceText.From("class TextAndSource {}", Encoding.UTF8)
                        ),
                        origin
                    );
                    sourceContext.AddSourceOrReport(
                        registry,
                        "text-and-source.g.cs",
                        FirebreakPipeline.Ok(
                            SourceText.From("class TextAndSourceAgain {}", Encoding.UTF8)
                        ),
                        values[1]
                    );
                    sourceContext.AddSourceOrReport(
                        registry,
                        "empty-source.g.cs",
                        FirebreakPipeline.Ok(SourceText.From(string.Empty, Encoding.UTF8)),
                        origin
                    );
                    sourceContext.AddSourceOrReport(
                        registry,
                        "declined-source.g.cs",
                        FirebreakPipeline.Err<SourceText>(
                            GenerationError.At(OutputDescriptor, "source text declined", origin)
                        ),
                        origin
                    );

                    // a single failure, reported without wrapping it in a collection
                    sourceContext.ReportDiagnostics(
                        GenerationError.At(OutputDescriptor, "a single failure", origin)
                    );

                    // failures handed over as a collection, and as a partition
                    sourceContext.ReportDiagnostics(
                        new[]
                        {
                            GenerationError.AtFormat(
                                OutputDescriptor,
                                origin,
                                "loose collection failure"
                            ),
                        }
                    );
                    sourceContext.ReportDiagnostics(
                        FirebreakPipeline.Partition(
                            new Result<string>[]
                            {
                                FirebreakPipeline.Ok("class Fine {}"),
                                FirebreakPipeline.Err<string>(
                                    GenerationError.At(
                                        OutputDescriptor,
                                        "a partition failed",
                                        origin
                                    )
                                ),
                            }
                        )
                    );

                    // the guards on the helpers are real guards
                    sourceContext.ReportDiagnostics(
                        new[]
                        {
                            GuardFailure(() =>
                                sourceContext.AddSourceOrReport("guard.g.cs", (Result<string>)null!)
                            ),
                            GuardFailure(() =>
                                sourceContext.AddSourceOrReport(
                                    "guard.g.cs",
                                    (Result<SourceText>)null!
                                )
                            ),
                            GuardFailure(() =>
                                sourceContext.AddSourceOrReport(
                                    null!,
                                    "guard.g.cs",
                                    FirebreakPipeline.Ok("class Guarded {}"),
                                    origin
                                )
                            ),
                            GuardFailure(() =>
                                sourceContext.AddSourceOrReport(
                                    registry,
                                    "guard.g.cs",
                                    (Result<string>)null!,
                                    origin
                                )
                            ),
                            GuardFailure(() =>
                                sourceContext.AddSourceOrReport(
                                    null!,
                                    "guard.g.cs",
                                    FirebreakPipeline.Ok(
                                        SourceText.From("class Guarded {}", Encoding.UTF8)
                                    ),
                                    origin
                                )
                            ),
                            GuardFailure(() =>
                                sourceContext.AddSourceOrReport(
                                    registry,
                                    "guard.g.cs",
                                    (Result<SourceText>)null!,
                                    origin
                                )
                            ),
                        }
                    );
                }
            );
        }
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, List<string> Emitted) Run(
        IIncrementalGenerator generator
    )
    {
        var driver = CSharpGeneratorDriver.Create(generator);
        driver.RunGeneratorsAndUpdateCompilation(
            CSharpCompilation.Create(
                "Output",
                new[]
                {
                    CSharpSyntaxTree.ParseText(
                        "class First {}\nclass Second {}",
                        cancellationToken: TestContext.Current.CancellationToken
                    ),
                },
                new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
            ),
            out var outputCompilation,
            out var diagnostics
        );

        return (
            diagnostics,
            outputCompilation.SyntaxTrees.Skip(1).Select(tree => tree.FilePath).ToList()
        );
    }

    private static List<string> Messages(ImmutableArray<Diagnostic> diagnostics) =>
        diagnostics.Select(diagnostic => diagnostic.GetMessage()).ToList();

    [Fact(DisplayName = "the source output helpers emit what succeeds and report what does not")]
    public Task SourceOutputHelpersEmitAndReport() =>
        Arrange(() => Run(new EverythingGenerator()))
            .Act(outcome => (Messages(outcome.Diagnostics), outcome.Emitted))
            .Assert(outcome =>
            {
                var text = string.Join("\n", outcome.Item1);

                foreach (var expected in ExpectedFailures)
                {
                    Assert.NotEqual(-1, text.IndexOf(expected, StringComparison.Ordinal));
                }

                // only the stages that had something to emit produced a file
                Assert.Equal(4, outcome.Item2.Count);
            });

    [Fact(DisplayName = "a duplicate hint name is blamed on the declaration it came from")]
    public Task DuplicateHintNamePointsAtTheDeclaration() =>
        Arrange(() => Run(new EverythingGenerator()).Diagnostics)
            .Act(diagnostics =>
                diagnostics
                    .Where(diagnostic =>
                        diagnostic
                            .GetMessage()
                            .Contains("generated more than once", StringComparison.Ordinal)
                    )
                    .ToList()
            )
            .Assert(duplicates =>
            {
                Assert.Equal(2, duplicates.Count);
                Assert.Contains(
                    "unique.g.cs would be generated more than once, so the second one was skipped",
                    duplicates.Select(diagnostic => diagnostic.GetMessage()).ToList()
                );
                Assert.Contains(
                    "text-and-source.g.cs would be generated more than once, so the second one was skipped",
                    duplicates.Select(diagnostic => diagnostic.GetMessage()).ToList()
                );
                Assert.NotEqual(Location.None, duplicates[0].Location);
                Assert.Equal(1, duplicates[0].Location.GetLineSpan().StartLinePosition.Line);
            });
}
