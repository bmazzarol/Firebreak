using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class GeneratorTests
{
    private static readonly DiagnosticDescriptor SampleDescriptor = new DiagnosticDescriptor(
        "FIREBREAKSAMPLE001",
        "Sample generator failure",
        "Sample generator failed: {0}",
        "FirebreakTests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private sealed class SampleGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var classResults = context.SyntaxProvider.CreateSyntaxProvider(
                (node, _) => node is ClassDeclarationSyntax,
                (semanticContext, _) =>
                {
                    var classDeclaration = (ClassDeclarationSyntax)semanticContext.Node;

                    return FirebreakPipeline.Capture(
                        () =>
                        {
                            if (
                                string.Equals(
                                    classDeclaration.Identifier.Text,
                                    "Bad",
                                    StringComparison.Ordinal
                                )
                            )
                            {
                                throw new LocatedFailureException(
                                    GenerationError.At(
                                        SampleDescriptor,
                                        "the declaration cannot be generated",
                                        classDeclaration
                                    )
                                );
                            }

                            return "class Generated" + classDeclaration.Identifier.Text + " {}";
                        },
                        classDeclaration,
                        SampleDescriptor
                    );
                }
            );

            context.RegisterSourceOutput(
                classResults,
                (sourceContext, result) => sourceContext.AddSourceOrReport("sample.g.cs", result)
            );
        }
    }

    private static CSharpCompilation SampleCompilation() =>
        CSharpCompilation.Create(
            "Sample",
            new[]
            {
                CSharpSyntaxTree.ParseText(
                    "class Bad {}\nclass Good {}",
                    cancellationToken: TestContext.Current.CancellationToken
                ),
            },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
        );

    private sealed class SameNameGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var names = context.SyntaxProvider.CreateSyntaxProvider(
                (node, _) => node is ClassDeclarationSyntax,
                (semanticContext, _) =>
                    ((ClassDeclarationSyntax)semanticContext.Node).Identifier.Text
            );

            context.RegisterSourceOutput(
                names.Collect(),
                (sourceContext, values) =>
                {
                    var claimed = new HintNameRegistry();

                    foreach (var name in values)
                    {
                        sourceContext.AddSourceOrReport(
                            claimed,
                            "generated.g.cs",
                            FirebreakPipeline.Ok("class " + name + "Generated {}")
                        );
                    }
                }
            );
        }
    }

    private sealed class NothingToEmitGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var declarations = context.SyntaxProvider.CreateSyntaxProvider(
                (node, _) => node is ClassDeclarationSyntax,
                (semanticContext, _) =>
                    ((ClassDeclarationSyntax)semanticContext.Node).Identifier.Text
            );

            context.RegisterSourceOutput(
                declarations,
                (sourceContext, name) =>
                    sourceContext.AddSourceOrReport(
                        "empty.g.cs",
                        FirebreakPipeline.Ok(string.Empty)
                    )
            );
        }
    }

    [Fact(DisplayName = "a failing generator reports a located diagnostic instead of AD0001")]
    public Task GeneratorReportsLocatedFailureInsteadOfAd0001() =>
        Arrange(SampleCompilation)
            .Act(compilation =>
            {
                var driver = CSharpGeneratorDriver.Create(new SampleGenerator());
                driver.RunGeneratorsAndUpdateCompilation(
                    compilation,
                    out var outputCompilation,
                    out var diagnostics
                );

                return (diagnostics, trees: outputCompilation.SyntaxTrees.Count());
            })
            .Assert(
                (_, outcome) =>
                {
                    Assert.All(
                        outcome.diagnostics,
                        diagnostic => Assert.NotEqual("AD0001", diagnostic.Id)
                    );
                    Assert.Contains(
                        outcome.diagnostics,
                        diagnostic =>
                            string.Equals(
                                diagnostic.Id,
                                "FIREBREAKSAMPLE001",
                                StringComparison.Ordinal
                            )
                    );
                    Assert.Equal(2, outcome.trees);
                }
            );

    [Fact(DisplayName = "one bad declaration does not discard the generated source")]
    public Task BadDeclarationDoesNotDiscardGoodSource() =>
        Arrange(SampleCompilation)
            .Act(compilation =>
            {
                var driver = CSharpGeneratorDriver.Create(new SampleGenerator());
                driver.RunGeneratorsAndUpdateCompilation(
                    compilation,
                    out var outputCompilation,
                    out _
                );

                return outputCompilation.SyntaxTrees.Skip(1).First().ToString();
            })
            .Assert(generated =>
                generated.Contains("class GeneratedGood", StringComparison.Ordinal)
            );

    [Fact(DisplayName = "a repeated hint name is a diagnostic, not an analyzer crash")]
    public Task DuplicateHintNameIsReported() =>
        Arrange(SampleCompilation)
            .Act(compilation =>
            {
                var driver = CSharpGeneratorDriver.Create(new SameNameGenerator());
                driver.RunGeneratorsAndUpdateCompilation(
                    compilation,
                    out var outputCompilation,
                    out var diagnostics
                );

                return (diagnostics, trees: outputCompilation.SyntaxTrees.Count());
            })
            .Assert(
                (_, outcome) =>
                {
                    Assert.All(
                        outcome.diagnostics,
                        diagnostic => Assert.NotEqual("AD0001", diagnostic.Id)
                    );
                    Assert.Contains(
                        outcome.diagnostics,
                        diagnostic =>
                            string.Equals(diagnostic.Id, "FB0002", StringComparison.Ordinal)
                    );
                    Assert.Equal(2, outcome.trees);
                }
            );

    [Fact(DisplayName = "a successful stage with nothing to say emits no file")]
    public Task EmptySourceIsNotEmitted() =>
        Arrange(SampleCompilation)
            .Act(compilation =>
            {
                var driver = CSharpGeneratorDriver.Create(new NothingToEmitGenerator());
                driver.RunGeneratorsAndUpdateCompilation(
                    compilation,
                    out var outputCompilation,
                    out var diagnostics
                );

                return (diagnostics, trees: outputCompilation.SyntaxTrees.Count());
            })
            .Assert(
                (_, outcome) =>
                {
                    Assert.Empty(outcome.diagnostics);
                    Assert.Equal(1, outcome.trees);
                }
            );
}
