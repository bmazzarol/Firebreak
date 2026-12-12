using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class HelpersTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST003",
        "Helper error",
        "Helper failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static CSharpCompilation Compile(string source) =>
        CSharpCompilation.Create(
            "Helpers",
            new[]
            {
                CSharpSyntaxTree.ParseText(
                    source,
                    cancellationToken: TestContext.Current.CancellationToken
                ),
            },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
        );

    [Fact(DisplayName = "the declared symbol of a method is resolved without throwing")]
    public Task DeclaredSymbolIsResolved() =>
        Arrange(() => Compile("class Test { void Foo() {} }"))
            .Act(compilation =>
            {
                var semanticModel = compilation.GetSemanticModel(compilation.SyntaxTrees[0]);
                var method = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Single();

                return FirebreakSemanticHelpers.GetDeclaredSymbol<IMethodSymbol>(
                    method,
                    semanticModel,
                    TestContext.Current.CancellationToken,
                    TestDescriptor
                );
            })
            .Assert(result => result.IsOk && result.Unwrap().Name == "Foo");

    [Fact(DisplayName = "an unresolvable symbol becomes a located diagnostic")]
    public Task MissingSymbolIsReported() =>
        Arrange(() => Compile("class Test { int x; }"))
            .Act(compilation =>
            {
                var semanticModel = compilation.GetSemanticModel(compilation.SyntaxTrees[0]);
                var field = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<FieldDeclarationSyntax>()
                    .Single();

                return FirebreakSemanticHelpers.GetDeclaredSymbol<IMethodSymbol>(
                    field,
                    semanticModel,
                    TestContext.Current.CancellationToken,
                    TestDescriptor
                );
            })
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST003", diagnostic.Id);
                Assert.NotEqual(Location.None, diagnostic.Location);
            });

    [Fact(DisplayName = "attribute arguments are read without Single() blowing up")]
    public Task AttributeArgumentsAreRead() =>
        Arrange(() => Compile("class Test { [Marker(\"template\")] void Foo() {} }"))
            .Act(compilation =>
            {
                var root = compilation.SyntaxTrees[0].GetRoot();
                var semanticModel = compilation.GetSemanticModel(compilation.SyntaxTrees[0]);
                var attribute = root.DescendantNodes().OfType<AttributeSyntax>().Single();

                return FirebreakAttributeHelpers.GetConstantStringArgument(
                    attribute,
                    0,
                    semanticModel,
                    TestContext.Current.CancellationToken,
                    TestDescriptor
                );
            })
            .Assert(result => result.IsOk && result.Unwrap() == "template");

    [Fact(DisplayName = "a missing attribute argument is a located failure")]
    public Task MissingAttributeArgumentIsLocated() =>
        Arrange(() => Compile("class Test { [Marker] void Foo() {} }"))
            .Act(compilation =>
            {
                var root = compilation.SyntaxTrees[0].GetRoot();
                var attribute = root.DescendantNodes().OfType<AttributeSyntax>().Single();

                return FirebreakAttributeHelpers.TryGetArgument(attribute, 0, TestDescriptor);
            })
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal(1, result.ErrorCount);
            });
}
