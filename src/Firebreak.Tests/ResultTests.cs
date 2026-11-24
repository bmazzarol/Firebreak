using System;
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Firebreak.Tests;

public class ResultTests
{
  private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
    "TEST001",
    "Test error",
    "Test failure: {0}",
    "Tests",
    DiagnosticSeverity.Error,
    isEnabledByDefault: true
  );

  [Fact]
  public void ImplicitValueBecomesOk()
  {
    Result<int> result = 42;

    Assert.IsType<Ok<int>>(result);
    Assert.True(result.IsOk);
    Assert.Equal(42, ((Ok<int>)result).Value);
  }

  [Fact]
  public void ImplicitGenerationErrorBecomesErr()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    Result<int> result = GenerationError.At(
      TestDescriptor,
      "bad template",
      tree.GetRoot(TestContext.Current.CancellationToken)
    );

    Assert.IsType<Err<int>>(result);
    Assert.True(result.IsErr);
  }

  [Fact]
  public void ErrMapShortCircuitsAndPreservesErrors()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var result = FirebreakPipeline.Fail<int>(
      TestDescriptor,
      "bad",
      tree.GetRoot(TestContext.Current.CancellationToken)
    );
    var selectorCalls = 0;

    var mapped = result.Map(value =>
    {
      selectorCalls++;
      return value;
    });

    Assert.Equal(0, selectorCalls);
    Assert.IsType<Err<int>>(mapped);
  }

  [Fact]
  public void OkMapTransformsValue()
  {
    Result<int> result = 42;
    var mapped = result.Map(value => value + 1);

    Assert.IsType<Ok<int>>(mapped);
    Assert.Equal(43, ((Ok<int>)mapped).Value);
  }

  [Fact]
  public void ExceptionInMapBecomesLocatedErr()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var result = ((Ok<int>)42).Map<int>(
      value => throw new InvalidOperationException("boom"),
      _ => root,
      TestDescriptor
    );

    Assert.IsType<Err<int>>(result);
    var diagnostic = ((Err<int>)result).ToDiagnostics().First();
    Assert.Equal("TEST001", diagnostic.Id);
    Assert.NotEqual(Location.None, diagnostic.Location);
    Assert.Contains("boom", diagnostic.GetMessage());
  }

  [Fact]
  public void GenerationErrorWithDefaultMessageArgsUsesMessage()
  {
    var error = new GenerationError(TestDescriptor, "plain message", null, default, default);
    var diagnostic = error.ToDiagnostic();

    Assert.Equal("TEST001", diagnostic.Id);
    Assert.Contains("plain message", diagnostic.GetMessage());
  }

  [Fact]
  public void ZipCombinesOkValues()
  {
    var result = FirebreakPipeline.Zip<int, int>(1, 2);

    Assert.IsType<Ok<(int, int)>>((Ok<(int, int)>)result);
    Assert.Equal((1, 2), ((Ok<(int, int)>)result).Value);
  }

  [Fact]
  public void ZipMergesErrPayloads()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var left = FirebreakPipeline.Fail<int>(TestDescriptor, "left failed", root);
    var right = FirebreakPipeline.Fail<int>(TestDescriptor, "right failed", root);
    var result = FirebreakPipeline.Zip(left, right);

    Assert.IsType<Err<(int, int)>>((Err<(int, int)>)result);
    Assert.Equal(2, ((Err<(int, int)>)result).Errors.Count);
  }

  [Fact]
  public void CombineReturnsLeftOkWhenBothOk()
  {
    var result = FirebreakPipeline.Combine<int>(1, 2);

    Assert.IsType<Ok<int>>((Ok<int>)result);
    Assert.Equal(1, ((Ok<int>)result).Value);
  }

  [Fact]
  public void CombineManyPreservesErrors()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var result = FirebreakPipeline.CombineMany<int>(
      new Result<int>[]
      {
        FirebreakPipeline.Ok<int>(1),
        FirebreakPipeline.Fail<int>(TestDescriptor, "bad", root),
      }
    );

    Assert.IsType<Err<int>>((Err<int>)result);
    Assert.Equal(1, ((Err<int>)result).Errors.Count);
  }

  [Fact]
  public void CaptureTurnsExceptionsIntoErr()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var result = FirebreakPipeline.Capture<int>(
      () => throw new InvalidOperationException("capture boom"),
      tree.GetRoot(TestContext.Current.CancellationToken),
      TestDescriptor
    );

    Assert.IsType<Err<int>>((Err<int>)result);
    Assert.Contains("capture boom", ((Err<int>)result).Errors.First().Message);
  }

  [Fact]
  public void CapturePreservesLocatedFailureException()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var result = FirebreakPipeline.Capture<int>(
      () =>
        throw new LocatedFailureException(
          GenerationError.At(TestDescriptor, "explicit located", root)
        ),
      root,
      TestDescriptor
    );

    Assert.IsType<Err<int>>((Err<int>)result);
    Assert.Single(((Err<int>)result).Errors);
  }

  [Fact]
  public void PartitionKeepsGoodValuesAndCollectsBadValues()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var result = FirebreakPipeline.Partition<int>(
      new Result<int>[]
      {
        FirebreakPipeline.Ok<int>(1),
        FirebreakPipeline.Fail<int>(TestDescriptor, "bad", root),
        FirebreakPipeline.Ok<int>(2),
      }
    );

    Assert.Equal(2, result.Values.Length);
    Assert.Equal(1, result.Errors.Count);
  }

  [Fact]
  public void EquatableArrayIsValueEquatable()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var first = EquatableArray<GenerationError>.Create(
      GenerationError.At(TestDescriptor, "same", root)
    );
    var second = EquatableArray<GenerationError>.Create(
      GenerationError.At(TestDescriptor, "same", root)
    );

    Assert.True(first.Equals(second));
    Assert.Equal(first.GetHashCode(), second.GetHashCode());
  }

  [Fact]
  public void PartitionedResultIsValueEquatable()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var first = FirebreakPipeline.Partition<int>(
      new Result<int>[]
      {
        FirebreakPipeline.Ok<int>(1),
        FirebreakPipeline.Fail<int>(TestDescriptor, "same", root),
      }
    );
    var second = FirebreakPipeline.Partition<int>(
      new Result<int>[]
      {
        FirebreakPipeline.Ok<int>(1),
        FirebreakPipeline.Fail<int>(TestDescriptor, "same", root),
      }
    );

    Assert.True(first.Equals(second));
    Assert.Equal(first.GetHashCode(), second.GetHashCode());
  }

  [Fact]
  public void SemanticHelpersResolveDeclaredSymbol()
  {
    var tree = CSharpSyntaxTree.ParseText(
      @"
using System.Text;

class Foo
{
    public void Bar() {}
}
",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var compilation = CSharpCompilation.Create(
      "helpers",
      new[] { tree },
      new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
    );
    var model = compilation.GetSemanticModel(tree);
    var classDeclaration = tree.GetRoot(TestContext.Current.CancellationToken)
      .DescendantNodes()
      .OfType<ClassDeclarationSyntax>()
      .First();

    var result = FirebreakSemanticHelpers.GetDeclaredSymbol<ITypeSymbol>(
      classDeclaration,
      model,
      TestContext.Current.CancellationToken
    );

    Assert.IsType<Ok<ITypeSymbol>>((Ok<ITypeSymbol>)result);
  }

  [Fact]
  public void AttributeHelpersFindAttributeAndConstantArgument()
  {
    var tree = CSharpSyntaxTree.ParseText(
      @"
using System.Text;

class Foo
{
    [MyAttribute(""hello"")]
    public void Bar() {}
}
",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var compilation = CSharpCompilation.Create(
      "helpers",
      new[] { tree },
      new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) }
    );
    var model = compilation.GetSemanticModel(tree);
    var root = tree.GetRoot(TestContext.Current.CancellationToken);
    var attribute = root.DescendantNodes().OfType<AttributeSyntax>().First();

    var found = FirebreakAttributeHelpers.TryGetAttribute(root, "MyAttribute");
    var missing = FirebreakAttributeHelpers.TryGetAttribute(root, "MissingAttribute");
    var argument = FirebreakAttributeHelpers.GetConstantStringArgument(
      attribute,
      0,
      model,
      TestContext.Current.CancellationToken
    );
    var missingArgument = FirebreakAttributeHelpers.TryGetArgument(attribute, 1);

    Assert.IsType<Ok<AttributeSyntax>>((Ok<AttributeSyntax>)found);
    Assert.IsType<Err<AttributeSyntax>>((Err<AttributeSyntax>)missing);
    Assert.IsType<Ok<string>>((Ok<string>)argument);
    Assert.Equal("hello", ((Ok<string>)argument).Value);
    Assert.IsType<Err<AttributeArgumentSyntax>>((Err<AttributeArgumentSyntax>)missingArgument);
  }

  [Fact]
  public void UnwrapHelpersBehaveAsExpected()
  {
    var tree = CSharpSyntaxTree.ParseText(
      "class Test { void Foo() {} }",
      cancellationToken: TestContext.Current.CancellationToken
    );
    var failed = FirebreakPipeline.Fail<int>(
      TestDescriptor,
      "bad",
      tree.GetRoot(TestContext.Current.CancellationToken)
    );

    Assert.Equal(42, FirebreakPipeline.Ok<int>(42).Unwrap());
    Assert.Equal(-1, failed.UnwrapOr(-1));
    Assert.Equal(1, failed.UnwrapOrElse(err => err.Errors.Count));
    Assert.IsType<Ok<int>>((Ok<int>)failed.OrElse(7));
    Assert.Equal(1, failed.Match(value => value, err => err.Errors.Count));

    Assert.True(FirebreakPipeline.Ok<int>(5).Try(out int okValue));
    Assert.Equal(5, okValue);

    Assert.False(failed.Try(out int badValue));
    Assert.Equal(0, badValue);

    var throws = false;
    try
    {
      failed.Unwrap();
    }
    catch (LocatedFailureException)
    {
      throws = true;
    }

    Assert.True(throws);
  }
}
