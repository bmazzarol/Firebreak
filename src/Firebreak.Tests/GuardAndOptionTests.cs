using System;
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class GuardAndOptionTests
{
    private static readonly DiagnosticDescriptor GuardDescriptor = new DiagnosticDescriptor(
        "TEST014",
        "Guard failure",
        "Guard failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static SemanticModel ModelOf(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(
            source,
            cancellationToken: TestContext.Current.CancellationToken
        );

        return CSharpCompilation
            .Create(
                "Guards",
                new[] { tree },
                new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
            )
            .GetSemanticModel(tree);
    }

    private static string FirstMessage<T>(Result<T> result) =>
        result.ToDiagnostics().First().GetMessage();

    [Fact(DisplayName = "a stage that failed with nothing located is still a failure")]
    public Task AnEmptyErrIsStillAFailure() =>
        Arrange(() => new Err<object>(EquatableArray<GenerationError>.Empty))
            .Act(error =>
                (error.IsErr, error.ErrorCount, error.UnwrapOr(-1), error.ToDiagnostics().Length)
            )
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.Equal(0, outcome.Item2);
                Assert.Equal(-1, outcome.Item3);
                Assert.Equal(1, outcome.Item4);
            });

    [Fact(DisplayName = "a guard that rejects its input is reported, not swallowed")]
    public Task GuardFailuresAreReportedWhereTheyWereCaught() =>
        Arrange(() =>
                FirebreakPipeline.Capture(
                    () =>
                    {
                        FirebreakPipeline.Validate(1, null!);
                        return (object)"never reached";
                    },
                    CSharpSyntaxTree
                        .ParseText(
                            "class Target {}",
                            cancellationToken: TestContext.Current.CancellationToken
                        )
                        .GetRoot(),
                    GuardDescriptor
                )
            )
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.NotEqual(string.Empty, outcome.Item2, StringComparer.Ordinal);
            });

    [Fact(DisplayName = "a symbol that cannot be resolved is a located failure")]
    public Task AnUnresolvableSymbolIsALocatedFailure() =>
        Arrange(() =>
            {
                var model = ModelOf("class Target { int Field = 1; }");
                var target = model
                    .SyntaxTree.GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .First();

                return (
                    FirebreakSemanticHelpers.GetDeclaredSymbol<IMethodSymbol>(
                        target,
                        model,
                        TestContext.Current.CancellationToken,
                        GuardDescriptor
                    ),
                    FirebreakSemanticHelpers.GetDeclaredSymbol<INamedTypeSymbol>(
                        target,
                        model,
                        TestContext.Current.CancellationToken
                    )
                );
            })
            .Act(outcome => (outcome.Item1.IsErr, outcome.Item2.IsOk, FirstMessage(outcome.Item1)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.True(outcome.Item2);
                Assert.NotEqual(
                    -1,
                    outcome.Item3.IndexOf("declared symbol", StringComparison.Ordinal)
                );
            });

    [Fact(DisplayName = "a node with no type is a located failure")]
    public Task ANodeWithNoTypeIsALocatedFailure() =>
        Arrange(() =>
            {
                var model = ModelOf("class Target { void Method() { Field = 1; } }");
                var root = model.SyntaxTree.GetRoot();
                var declaration = root.DescendantNodes().OfType<ClassDeclarationSyntax>().First();
                var literal = root.DescendantNodes().OfType<LiteralExpressionSyntax>().First();

                return (
                    FirebreakSemanticHelpers.GetTypeInfo(
                        declaration,
                        model,
                        TestContext.Current.CancellationToken,
                        GuardDescriptor
                    ),
                    FirebreakSemanticHelpers.GetConstantValue(
                        literal,
                        model,
                        TestContext.Current.CancellationToken,
                        GuardDescriptor
                    )
                );
            })
            .Act(outcome => (outcome.Item1.IsErr, outcome.Item2.IsOk))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.True(outcome.Item2);
            });

    [Fact(DisplayName = "a missing attribute is blamed on the declaration searched")]
    public Task AMissingAttributeIsBlamedOnTheDeclaration() =>
        Arrange(() =>
            {
                var model = ModelOf(
                    """
                    class Target
                    {
                        void Method()
                        {
                            var local = 1;
                        }
                    }
                    """
                );

                var method = model
                    .SyntaxTree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .First();

                return FirebreakAttributeHelpers.TryGetAttribute(
                    method,
                    "Anything",
                    GuardDescriptor
                );
            })
            .Act(result => (result.IsErr, FirstMessage(result)))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.NotEqual(-1, outcome.Item2.IndexOf("Anything", StringComparison.Ordinal));
            });

    [Fact(DisplayName = "an attribute argument that is not there is a located failure")]
    public Task AMissingArgumentIsALocatedFailure() =>
        Arrange(() =>
            {
                var model = ModelOf(
                    """
                    [Anything]
                    class Target
                    {
                    }
                    """
                );

                var attribute = model
                    .SyntaxTree.GetRoot()
                    .DescendantNodes()
                    .OfType<AttributeSyntax>()
                    .First();

                return (
                    FirebreakAttributeHelpers.TryGetArgument(attribute, 0, GuardDescriptor),
                    FirebreakAttributeHelpers.IsNamed(attribute, "Anything"),
                    FirebreakAttributeHelpers.IsNamed(null!, "Anything")
                );
            })
            .Act(outcome => (outcome.Item1.IsErr, outcome.Item2, outcome.Item3))
            .Assert(outcome =>
            {
                Assert.True(outcome.Item1);
                Assert.True(outcome.Item2);
                Assert.False(outcome.Item3);
            });
}
