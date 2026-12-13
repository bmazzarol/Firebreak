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

    [Fact(DisplayName = "an attribute is found whether it is qualified or not")]
    public Task AttributesAreFoundByName() =>
        Arrange(() => Compile("class Test { [System.Marker(\"value\")] void Foo() {} }"))
            .Act(compilation =>
                FirebreakAttributeHelpers.TryGetAttribute(
                    compilation
                        .SyntaxTrees[0]
                        .GetRoot()
                        .DescendantNodes()
                        .OfType<MethodDeclarationSyntax>()
                        .First(),
                    "Marker",
                    TestDescriptor
                )
            )
            .Assert(attribute =>
            {
                Assert.True(attribute.IsOk);
                Assert.Equal("System.Marker", attribute.Unwrap().Name.ToString());
            });

    [Fact(DisplayName = "an attribute in the body is not the declaration's own attribute")]
    public Task NestedAttributesAreNotBlamedOnTheDeclaration() =>
        Arrange(() => Compile("class Test { void Foo() { [Marker] var x = 1; } }"))
            .Act(compilation =>
                FirebreakAttributeHelpers.TryGetAttribute(
                    compilation
                        .SyntaxTrees[0]
                        .GetRoot()
                        .DescendantNodes()
                        .OfType<MethodDeclarationSyntax>()
                        .First(),
                    "Marker",
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal(1, result.ErrorCount);
            });

    [Fact(DisplayName = "a missing attribute is a located failure, not a null reference")]
    public Task MissingAttributeIsLocated() =>
        Arrange(() => Compile("class Test { void Foo() {} }"))
            .Act(compilation =>
                FirebreakAttributeHelpers.TryGetAttribute(
                    compilation.SyntaxTrees[0].GetRoot(),
                    "Marker",
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                var diagnostic = result.ToDiagnostics()[0];
                Assert.Equal("TEST003", diagnostic.Id);
                Assert.NotEqual(Location.None, diagnostic.Location);
            });

    [Fact(DisplayName = "the type of an expression is resolved without a null dereference")]
    public Task TypeInformationIsResolved() =>
        Arrange(() => Compile("class Test { int Field = 1; }"))
            .Act(compilation =>
            {
                var semanticModel = compilation.GetSemanticModel(compilation.SyntaxTrees[0]);
                var literal = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<LiteralExpressionSyntax>()
                    .Single();

                return FirebreakSemanticHelpers.GetTypeInfo(
                    literal,
                    semanticModel,
                    TestContext.Current.CancellationToken,
                    TestDescriptor
                );
            })
            .Assert(result =>
                result.IsOk && result.Unwrap().SpecialType == SpecialType.System_Int32
            );

    [Fact(DisplayName = "a node with no type produces a located diagnostic")]
    public Task TypeInformationIsMissingForDeclarations() =>
        Arrange(() => Compile("class Test {}"))
            .Act(compilation =>
            {
                var semanticModel = compilation.GetSemanticModel(compilation.SyntaxTrees[0]);
                var declaration = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Single();

                return FirebreakSemanticHelpers.GetTypeInfo(
                    declaration,
                    semanticModel,
                    TestContext.Current.CancellationToken,
                    TestDescriptor
                );
            })
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.NotEqual(Location.None, result.ToDiagnostics()[0].Location);
            });

    [Fact(DisplayName = "a non constant argument is reported, not silently ignored")]
    public Task NonConstantArgumentIsReported() =>
        Arrange(() => Compile("class Test { [Marker(Foo())] void Foo() {} }"))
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
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal(
                    "Expected a compile time constant value.",
                    result.Match(_ => string.Empty, errors => errors[0].Message)
                );
            });

    [Fact(DisplayName = "an argument index beyond the attribute is a located failure")]
    public Task OutOfRangeArgumentIndexIsLocated() =>
        Arrange(() => Compile("class Test { [Marker(\"value\")] void Foo() {} }"))
            .Act(compilation =>
            {
                var attribute = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<AttributeSyntax>()
                    .Single();

                return FirebreakAttributeHelpers.TryGetArgument(attribute, 5, TestDescriptor);
            })
            .Assert(result =>
            {
                Assert.True(result.IsErr);
                Assert.Equal(
                    "Attribute argument 5 is missing.",
                    result.Match(_ => string.Empty, errors => errors[0].Message)
                );
            });

    [Fact(DisplayName = "an alias qualified attribute is still the attribute being looked for")]
    public Task AliasQualifiedAttributesAreFound() =>
        Arrange(() => Compile("class Test { [global::Marker(\"value\")] void Foo() {} }"))
            .Act(compilation =>
                FirebreakAttributeHelpers.TryGetAttribute(
                    compilation
                        .SyntaxTrees[0]
                        .GetRoot()
                        .DescendantNodes()
                        .OfType<MethodDeclarationSyntax>()
                        .Single(),
                    "Marker",
                    TestDescriptor
                )
            )
            .Assert(result =>
            {
                Assert.True(result.IsOk);
                Assert.Equal(
                    "global::Marker",
                    result.Match(attribute => attribute.Name.ToString(), _ => string.Empty)
                );
            });

    [Fact(DisplayName = "a qualified attribute name is matched on its right most part")]
    public Task QualifiedAttributeNamesMatchOnTheRightMostName() =>
        Arrange(() => Compile("class Test { [System.Marker] void Foo() {} }"))
            .Act(compilation =>
            {
                var attribute = compilation
                    .SyntaxTrees[0]
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<AttributeSyntax>()
                    .Single();

                return (attribute.IsNamed("Marker"), attribute.IsNamed("Other"));
            })
            .Assert(names => names.Item1 && !names.Item2);
}
