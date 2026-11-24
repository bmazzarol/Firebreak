using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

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

  private class SampleGenerator : IIncrementalGenerator
  {
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
      var classResults = context.SyntaxProvider.CreateSyntaxProvider(
        (node, token) => node is ClassDeclarationSyntax,
        (context, token) =>
        {
          var classDeclaration = (ClassDeclarationSyntax)context.Node;

          return FirebreakPipeline.Capture(
            () =>
            {
              if (classDeclaration.Identifier.Text == "Bad")
              {
                throw new LocatedFailureException(
                  GenerationError.At(SampleDescriptor, "bad template", classDeclaration)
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

  [Fact]
  public void GeneratorReportsLocatedFailureInsteadOfAd0001()
  {
    var compilation = CSharpCompilation.Create(
      "Sample",
      new[]
      {
        CSharpSyntaxTree.ParseText(
          @"
class Bad {}
class Good {}
",
          cancellationToken: TestContext.Current.CancellationToken
        ),
      },
      new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
    );

    var driver = CSharpGeneratorDriver.Create(new SampleGenerator());
    driver.RunGeneratorsAndUpdateCompilation(
      compilation,
      out var outputCompilation,
      out var diagnostics,
      TestContext.Current.CancellationToken
    );

    Assert.All(diagnostics, diagnostic => Assert.NotEqual("AD0001", diagnostic.Id));
    Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FIREBREAKSAMPLE001");
    Assert.True(outputCompilation.SyntaxTrees.Count() > 1);
  }
}
