using System.Collections.Immutable;
using System.Linq;
using System.Text;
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

public class ExtensionTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST007",
        "Extension error",
        "Extension failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static CSharpCompilation Compile(string source) =>
        CSharpCompilation.Create(
            "Extensions",
            new[]
            {
                CSharpSyntaxTree.ParseText(
                    source,
                    cancellationToken: TestContext.Current.CancellationToken
                ),
            },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
        );

    private sealed class ProviderGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var names = context.SyntaxProvider.CreateSyntaxProvider(
                (node, _) => node is ClassDeclarationSyntax,
                (semanticContext, _) =>
                    FirebreakPipeline.Capture(
                        () => ((ClassDeclarationSyntax)semanticContext.Node).Identifier.Text,
                        semanticContext.Node,
                        TestDescriptor
                    )
            );

            var rendered = names
                .MapResult(name => "class " + name + "Generated {}", TestDescriptor)
                .FlatMapResult(text =>
                    text.Contains("Bad", StringComparison.Ordinal)
                        ? FirebreakPipeline.Fail<string>(
                            TestDescriptor,
                            text + " cannot be emitted"
                        )
                        : FirebreakPipeline.Ok(text)
                );

            var partition = rendered.PartitionResults();

            context.RegisterSourceOutput(
                partition,
                (sourceContext, outcome) =>
                {
                    sourceContext.ReportDiagnostics(outcome);

                    foreach (var value in outcome.Values)
                    {
                        sourceContext.AddSourceOrReport(
                            "generated.g.cs",
                            FirebreakPipeline.Ok(SourceText.From(value, Encoding.UTF8))
                        );
                    }
                }
            );
        }
    }

    private sealed class EmittingGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var source = context.SyntaxProvider.CreateSyntaxProvider(
                (node, _) => node is ClassDeclarationSyntax,
                (semanticContext, _) =>
                    FirebreakPipeline.Capture(
                        () =>
                            "// " + ((ClassDeclarationSyntax)semanticContext.Node).Identifier.Text,
                        semanticContext.Node,
                        TestDescriptor
                    )
            );

            var text = source.Select(
                (result, _) =>
                    result.Map(value => SourceText.From(value, Encoding.UTF8), TestDescriptor)
            );

            context.RegisterSourceOutput(
                text,
                (sourceContext, result) =>
                {
                    sourceContext.AddSourceOrReport("emitted.g.cs", result);
                    sourceContext.AddSourceOrReport(
                        "failed.g.cs",
                        FirebreakPipeline.Fail<SourceText>(TestDescriptor, "the stage declined")
                    );
                    sourceContext.ReportDiagnostics(result);
                }
            );
        }
    }

#pragma warning disable RS1036 // test only analyzer, not shipped to the compiler
#pragma warning disable RS1041 // test only analyzer, not shipped to the compiler
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    private sealed class ReportingAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(TestDescriptor);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterSyntaxNodeAction(
                syntaxContext =>
                    syntaxContext.Report(
                        FirebreakPipeline.Fail<int>(
                            TestDescriptor,
                            "the declaration is unusable",
                            syntaxContext.Node
                        )
                    ),
                SyntaxKind.ClassDeclaration
            );

            context.RegisterOperationAction(
                operationContext => operationContext.Report(FirebreakPipeline.Ok(1)),
                OperationKind.Invocation
            );

            context.RegisterCompilationAction(compilationContext =>
                compilationContext.Report(
                    FirebreakPipeline.Fail<int>(TestDescriptor, "the compilation is unusable")
                )
            );
        }
    }
#pragma warning restore RS1041
#pragma warning restore RS1036

    [Fact(DisplayName = "the provider extensions map, flatten and partition without throwing")]
    public Task ProviderExtensionsComposeThePipeline() =>
        Arrange(() => Compile("class Bad {}\nclass Good {}"))
            .Act(compilation =>
            {
                var driver = CSharpGeneratorDriver.Create(new ProviderGenerator());
                driver.RunGeneratorsAndUpdateCompilation(
                    compilation,
                    out var outputCompilation,
                    out var diagnostics
                );

                return (diagnostics, generated: outputCompilation.SyntaxTrees.Skip(1).ToList());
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
                            string.Equals(diagnostic.Id, "TEST007", StringComparison.Ordinal)
                    );
                    Assert.Contains(
                        outcome.generated,
                        tree =>
                            tree.ToString()
                                .Contains("class GoodGenerated {}", StringComparison.Ordinal)
                    );
                    Assert.DoesNotContain(
                        outcome.generated,
                        tree => tree.ToString().Contains("Bad", StringComparison.Ordinal)
                    );
                }
            );

    [Fact(DisplayName = "reporting a result through an analysis context locates the diagnostic")]
    public Task AnalysisContextsReportLocatedDiagnostics() =>
        Arrange(() => Compile("class Bad { void M() { M(); } }"))
            .Act(async compilation =>
                await compilation
                    .WithAnalyzers(
                        ImmutableArray.Create<DiagnosticAnalyzer>(new ReportingAnalyzer())
                    )
                    .GetAllDiagnosticsAsync(TestContext.Current.CancellationToken)
            )
            .Assert(diagnostics =>
            {
                var reported = diagnostics
                    .Where(diagnostic =>
                        string.Equals(diagnostic.Id, "TEST007", StringComparison.Ordinal)
                    )
                    .ToList();
                Assert.Equal(2, reported.Count);
                Assert.Contains(reported, diagnostic => diagnostic.Location != Location.None);
            });

    [Fact(DisplayName = "AddSourceOrReport emits a success and reports the failure beside it")]
    public Task AddSourceOrReportEmitsSuccessAndReportsFailure() =>
        Arrange(() => Compile("class Good {}"))
            .Act(compilation =>
            {
                var driver = CSharpGeneratorDriver.Create(new EmittingGenerator());
                driver.RunGeneratorsAndUpdateCompilation(
                    compilation,
                    out var outputCompilation,
                    out var diagnostics
                );

                return (
                    diagnostics,
                    generated: outputCompilation.SyntaxTrees.Skip(1).First().ToString()
                );
            })
            .Assert(
                (_, outcome) =>
                {
                    Assert.Contains("// Good", outcome.generated, StringComparison.Ordinal);
                    Assert.Contains(
                        outcome.diagnostics,
                        diagnostic =>
                            string.Equals(diagnostic.Id, "TEST007", StringComparison.Ordinal)
                    );
                }
            );

    [Fact(DisplayName = "a descriptor fails a stage without naming the value type")]
    public Task DescriptorFailConvertsToAResult() =>
        Arrange(() => Compile("class Template {}"))
            .Act(compilation => FailTemplate(compilation.SyntaxTrees.First().GetRoot()))
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST007", diagnostic.Id);
                Assert.NotEqual(Location.None, diagnostic.Location);
            });

    private static Result<string> FailTemplate(SyntaxNode node) =>
        TestDescriptor.Fail("the template argument is missing", node);

    [Fact(DisplayName = "a descriptor can fail a stage at a span in an additional file")]
    public Task DescriptorFailIsLocatedInAnAdditionalFile() =>
        Arrange(() => SourceText.From("template_method = Templates.NotThere\n"))
            .Act(text => FailFile(text))
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                var lineSpan = result.ToDiagnostics()[0].Location.GetLineSpan();
                Assert.Equal("Templates/Greet.txt", lineSpan.Path);
                Assert.Equal(0, lineSpan.StartLinePosition.Line);
                Assert.Equal(16, lineSpan.StartLinePosition.Character);
            });

    [Fact(DisplayName = "an additional file failure can carry message arguments")]
    public Task AdditionalFileFailuresCarryMessageArguments() =>
        Arrange(() => SourceText.From("Hello {% if name %}\n"))
            .Act(text => FailFileWithArguments(text))
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("Extension failure: Templates.Greet", diagnostic.GetMessage());
                Assert.Equal("Templates/Greet.txt", diagnostic.Location.GetLineSpan().Path);
            });

    [Fact(DisplayName = "the same failure from two stages is reported once")]
    public Task IdenticalFailuresAreReportedOnce() =>
        Arrange(() => Compile("[Marker] class Test {}"))
            .Act(compilation =>
            {
                var node = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Single();

                var first = GenerationError.At(
                    TestDescriptor,
                    "Test.Test.g.cs",
                    node,
                    ImmutableArray.Create("Test.Test.g.cs")
                );

                var second = GenerationError.At(
                    TestDescriptor,
                    "Test.Test.g.cs",
                    node,
                    ImmutableArray.Create("Test.Test.g.cs")
                );

                return new Err<string>(EquatableArray<GenerationError>.Create(first, second));
            })
            .Assert(result => Assert.Single(result.ToDiagnostics()));

    [Fact(DisplayName = "failures that only differ in their arguments are both reported")]
    public Task FailuresWithDifferentArgumentsAreNotCollapsed() =>
        Arrange(() => Compile("[Marker] class Test {}"))
            .Act(compilation =>
            {
                var node = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Single();

                var first = GenerationError.At(
                    TestDescriptor,
                    "ignored",
                    node,
                    ImmutableArray.Create("Test.A")
                );

                var second = GenerationError.At(
                    TestDescriptor,
                    "ignored",
                    node,
                    ImmutableArray.Create("Test.B")
                );

                return new Err<string>(EquatableArray<GenerationError>.Create(first, second));
            })
            .Assert(result => Assert.Equal(2, result.ToDiagnostics().Length));

    [Fact(DisplayName = "the same failure in two files is reported in both files")]
    public Task TheSameFailureInTwoTreesIsReportedTwice() =>
        Arrange(() =>
                (
                    CSharpSyntaxTree.ParseText(
                        "[Marker] class A {}",
                        cancellationToken: TestContext.Current.CancellationToken
                    ),
                    CSharpSyntaxTree.ParseText(
                        "[Marker] class B {}",
                        cancellationToken: TestContext.Current.CancellationToken
                    )
                )
            )
            .Act(trees =>
            {
                var first = trees
                    .Item1.GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Single();

                var second = trees
                    .Item2.GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Single();

                // the same descriptor, the same message and the same span, but in
                // two different files, so the author has two things to fix
                var firstFailure = GenerationError.At(
                    TestDescriptor,
                    "ignored",
                    first,
                    ImmutableArray.Create("Test.Test.g.cs")
                );

                var secondFailure = GenerationError.At(
                    TestDescriptor,
                    "ignored",
                    second,
                    ImmutableArray.Create("Test.Test.g.cs")
                );

                return new Err<string>(
                    EquatableArray<GenerationError>.Create(firstFailure, secondFailure)
                );
            })
            .Assert(result => Assert.Equal(2, result.ToDiagnostics().Length));

    private static Result<string> FailFile(SourceText text) =>
        TestDescriptor.FailFile(
            "the method does not exist",
            "Templates/Greet.txt",
            text,
            new TextSpan(16, 19)
        );

    private static Result<string> FailFileWithArguments(SourceText text) =>
        TestDescriptor.FailFile(
            "missing end block",
            "Templates/Greet.txt",
            text,
            new TextSpan(6, 13),
            ImmutableArray.Create("Templates.Greet", "is missing an end block")
        );
}
