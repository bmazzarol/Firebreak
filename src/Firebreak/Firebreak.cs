using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Firebreak;

/// <summary>
/// A pipeline value that is either success or located failure.
///
/// Firebreak is source-only and intentionally small: it turns generator
/// exceptions into value-equatable diagnostics so incremental Roslyn generators
/// can cache failures and report precise errors without crashing the whole
/// generator with AD0001.
/// </summary>
public abstract record Result<T>
{
    public static implicit operator Result<T>(T value) => new Ok<T>(value);

    public static implicit operator Result<T>(GenerationError error) =>
        new Err<T>(EquatableArray<GenerationError>.Create(error));

    public static implicit operator Result<T>(EquatableArray<GenerationError> errors) =>
        new Err<T>(errors);

    public abstract Result<U> Map<U>(
        Func<T, U> selector,
        Func<T, SyntaxNode>? originSelector = null,
        DiagnosticDescriptor? fallbackDescriptor = null
    );
}

/// <summary>
/// A successful pipeline value.
/// </summary>
public sealed record Ok<T>(T Value) : Result<T>
{
    public override Result<U> Map<U>(
        Func<T, U> selector,
        Func<T, SyntaxNode>? originSelector = null,
        DiagnosticDescriptor? fallbackDescriptor = null
    )
    {
        try
        {
            return new Ok<U>(selector(Value));
        }
        catch (LocatedFailureException located)
        {
            return new Err<U>(EquatableArray<GenerationError>.Create(located.Error));
        }
        catch (Exception ex)
        {
            var descriptor = fallbackDescriptor ?? FirebreakDescriptors.InternalError;
            var origin = originSelector == null ? null : originSelector(Value);
            return new Err<U>(
                EquatableArray<GenerationError>.Create(
                    GenerationError.FromException(descriptor, ex, origin)
                )
            );
        }
    }
}

/// <summary>
/// A failed pipeline item carrying located diagnostics.
///
/// Err payloads are value-equatable so incremental Roslyn caching can re-use
/// the same failure data across driver runs without duplicate diagnostics.
/// </summary>
public sealed record Err<T>(EquatableArray<GenerationError> Errors) : Result<T>
{
    public override Result<U> Map<U>(
        Func<T, U> selector,
        Func<T, SyntaxNode>? originSelector = null,
        DiagnosticDescriptor? fallbackDescriptor = null
    )
    {
        return new Err<U>(Errors);
    }

    public ImmutableArray<Diagnostic> ToDiagnostics()
    {
        var diagnostics = new Diagnostic[Errors.Count];
        var index = 0;
        foreach (var error in Errors)
        {
            diagnostics[index++] = error.ToDiagnostic();
        }
        return diagnostics.ToImmutableArray();
    }
}

/// <summary>
/// Static helpers for composing Firebreak results.
/// </summary>
public static class FirebreakPipeline
{
    public static Result<T> Ok<T>(T value) => new Ok<T>(value);

    public static Result<T> Err<T>(GenerationError error) =>
        new Err<T>(EquatableArray<GenerationError>.Create(error));

    public static Result<T> Err<T>(IEnumerable<GenerationError> errors) =>
        new Err<T>(EquatableArray<GenerationError>.Create(errors));

    /// <summary>
    /// Creates a located failure from a descriptor and syntax node.
    /// </summary>
    public static Result<T> Fail<T>(DiagnosticDescriptor descriptor, string message, SyntaxNode node)
    {
        return new Err<T>(EquatableArray<GenerationError>.Create(GenerationError.At(descriptor, message, node)));
    }

    /// <summary>
    /// Creates a failure without a syntax-node location.
    /// </summary>
    public static Result<T> Fail<T>(DiagnosticDescriptor descriptor, string message)
    {
        return new Err<T>(EquatableArray<GenerationError>.Create(GenerationError.At(descriptor, message, null)));
    }

    /// <summary>
    /// Combines two independent lanes. Both Ok gives the pair; any Err lanes merge
    /// their diagnostics so each failing lane reports its own failures.
    /// </summary>
    public static Result<(A, B)> Zip<A, B>(Result<A> left, Result<B> right)
    {
        if (left is Ok<A> a && right is Ok<B> b)
        {
            return new Ok<(A, B)>((a.Value, b.Value));
        }

        var errors = new List<GenerationError>();
        if (left is Err<A> leftError)
        {
            errors.AddRange(leftError.Errors);
        }
        if (right is Err<B> rightError)
        {
            errors.AddRange(rightError.Errors);
        }

        return new Err<(A, B)>(EquatableArray<GenerationError>.Create(errors));
    }

    /// <summary>
    /// Merges two results of the same type. If either fails, all errors are kept.
    /// If both succeed, the left value wins.
    /// </summary>
    public static Result<T> Combine<T>(Result<T> left, Result<T> right)
    {
        if (left is Ok<T> leftOk && right is Ok<T>)
        {
            return leftOk;
        }

        var errors = new List<GenerationError>();
        if (left is Err<T> leftError)
        {
            errors.AddRange(leftError.Errors);
        }
        if (right is Err<T> rightError)
        {
            errors.AddRange(rightError.Errors);
        }

        return new Err<T>(EquatableArray<GenerationError>.Create(errors));
    }
}

/// <summary>
/// A failure that is fully describable as data.
///
/// The SyntaxTree reference is intentionally part of the payload: it is
/// reference-stable enough for incremental caching, while still allowing a
/// precise Location to be materialised when diagnostics are emitted.
/// </summary>
public sealed record GenerationError(
    DiagnosticDescriptor Descriptor,
    string Message,
    SyntaxTree? Tree,
    TextSpan Span,
    ImmutableArray<string> MessageArgs = default)
{
    public static GenerationError At(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node)
    {
        return node == null
            ? new GenerationError(descriptor, message, null, default, ImmutableArray<string>.Empty)
            : new GenerationError(descriptor, message, node.SyntaxTree, node.Span, ImmutableArray<string>.Empty);
    }

    public static GenerationError At(
        DiagnosticDescriptor descriptor,
        string message,
        SyntaxNode? node,
        ImmutableArray<string> messageArgs)
    {
        return node == null
            ? new GenerationError(descriptor, message, null, default, messageArgs)
            : new GenerationError(descriptor, message, node.SyntaxTree, node.Span, messageArgs);
    }

    public GenerationError WithMessageArgs(params string[] messageArgs)
    {
        return new GenerationError(Descriptor, Message, Tree, Span, messageArgs.ToImmutableArray());
    }

    public static GenerationError FromException(
        DiagnosticDescriptor descriptor,
        Exception exception,
        SyntaxNode? origin)
    {
        return At(descriptor, exception.Message, origin);
    }

    public Diagnostic ToDiagnostic()
    {
        var location = Tree == null ? Location.None : Tree.GetLocation(Span);
        return Diagnostic.Create(
            Descriptor,
            location,
            MessageArgs.Length == 0 ? Message : MessageArgs.ToArray());
    }
}

/// <summary>
/// Static helpers for Roslyn source-generator output callbacks.
/// </summary>
public static class FirebreakSourceOutputExtensions
{
    public static void ReportDiagnostics<T>(this SourceProductionContext context, Result<T> result)
    {
        if (result is Err<T> error)
        {
            foreach (var diagnostic in error.ToDiagnostics())
            {
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    public static void AddSourceOrReport(this SourceProductionContext context, string hintName, Result<string> result)
    {
        if (result is Ok<string> ok)
        {
            context.AddSource(hintName, SourceText.From(ok.Value ?? string.Empty, Encoding.UTF8));
            return;
        }

        if (result is Err<string> error)
        {
            foreach (var diagnostic in error.ToDiagnostics())
            {
                context.ReportDiagnostic(diagnostic);
            }
        }
    }
}

/// <summary>
/// Generic descriptors used when a consumer does not provide a more specific
/// fallback descriptor. Consumer-specific descriptors should normally be static
/// singletons defined by the generator project.
/// </summary>
public static class FirebreakDescriptors
{
    #pragma warning disable RS2008

    public static readonly DiagnosticDescriptor InternalError = new DiagnosticDescriptor(
        "FIREBREAK999",
        "Generator pipeline error",
        "The generator caught an internal failure: {0}",
        "Firebreak",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    #pragma warning restore RS2008
}

/// <summary>
/// Value-equatable array wrapper. ImmutableArray does not provide structural
/// equality, so Err payloads need this to cache successfully.
/// </summary>
public sealed class EquatableArray<T> : IEnumerable<T>, IEquatable<EquatableArray<T>>
    where T : class
{
    private readonly ImmutableArray<T> _items;
    private readonly int _hashCode;

    public EquatableArray(ImmutableArray<T> items)
    {
        _items = items;
        var hash = 0;
        foreach (var item in items)
        {
            hash = hash * 17 + (item == null ? 0 : item.GetHashCode());
        }
        _hashCode = hash;
    }

    public static EquatableArray<T> Create(params T[] items) =>
        new EquatableArray<T>(items.ToImmutableArray());

    public static EquatableArray<T> Create(IEnumerable<T> items) =>
        new EquatableArray<T>(items.ToImmutableArray());

    public int Count => _items.Length;

    public bool Equals(EquatableArray<T> other)
    {
        if (other == null)
        {
            return false;
        }
        if (_items.Length != other._items.Length)
        {
            return false;
        }
        for (var i = 0; i < _items.Length; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(_items[i], other._items[i]))
            {
                return false;
            }
        }
        return true;
    }

    public override bool Equals(object obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode() => _hashCode;

    public IEnumerator<T> GetEnumerator()
    {
        foreach (var item in _items)
        {
            yield return item;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Pipeline-local failure that already carries its located diagnostic payload.
/// Map surfaces it directly as Err instead of treating it as an internal bug.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Roslynator", "RCS1194:Implement exception constructors")]
public sealed class LocatedFailureException : Exception
{
    public GenerationError Error { get; }

    public LocatedFailureException(GenerationError error) : base(error.Message)
    {
        Error = error;
    }

    public LocatedFailureException(GenerationError error, Exception cause) : base(error.Message, cause)
    {
        Error = error;
    }

    public LocatedFailureException(string message) : base(message)
    {
        Error = new GenerationError(FirebreakDescriptors.InternalError, message, null, default);
    }

    public LocatedFailureException(string message, Exception cause) : base(message, cause)
    {
        Error = new GenerationError(FirebreakDescriptors.InternalError, message, null, default);
    }
}