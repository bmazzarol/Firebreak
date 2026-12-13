using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Firebreak;

/// <summary>
/// Analyzer configuration helpers for <see cref="AnalyzerConfigOptions" />.
/// </summary>
/// <remarks>
/// An editor config value has no syntax tree and no span the compiler can
/// squiggle, so a bad option is reported as an unlocated failure that names the
/// key and the value the user actually wrote.
/// </remarks>
public static class FirebreakConfigExtensions
{
    /// <summary>
    /// The boolean value of <paramref name="key" />, or a located failure when
    /// the option is missing or cannot be parsed.
    /// </summary>
    /// <param name="options">The analyzer configuration.</param>
    /// <param name="key">The editor config key.</param>
    /// <param name="descriptor">The descriptor to report with.</param>
    /// <returns>A result holding the option value.</returns>
    public static Result<bool> TryGetBool(
        this AnalyzerConfigOptions options,
        string key,
        DiagnosticDescriptor descriptor
    )
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (descriptor is null)
        {
            throw new ArgumentNullException(nameof(descriptor));
        }

        if (!options.TryGetValue(key, out var value))
        {
            return descriptor.FailMissingOption(key);
        }

        if (!bool.TryParse(value, out var parsed))
        {
            return descriptor.FailOption(key, value);
        }

        return new Ok<bool>(parsed);
    }

    /// <summary>
    /// The string value of <paramref name="key" />, or a located failure when the
    /// option is missing.
    /// </summary>
    /// <param name="options">The analyzer configuration.</param>
    /// <param name="key">The editor config key.</param>
    /// <param name="descriptor">The descriptor to report with.</param>
    /// <returns>A result holding the option value.</returns>
    public static Result<string> TryGetString(
        this AnalyzerConfigOptions options,
        string key,
        DiagnosticDescriptor descriptor
    )
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (descriptor is null)
        {
            throw new ArgumentNullException(nameof(descriptor));
        }

        if (!options.TryGetValue(key, out var value) || string.IsNullOrEmpty(value))
        {
            return descriptor.FailMissingOption(key);
        }

        return new Ok<string>(value);
    }

    /// <summary>
    /// Whether an option is present and set to true, without reporting anything.
    /// </summary>
    /// <param name="options">The analyzer configuration.</param>
    /// <param name="key">The editor config key.</param>
    /// <param name="fallback">The value used when the key is absent.</param>
    /// <returns>The option value.</returns>
    public static bool IsEnabled(
        this AnalyzerConfigOptions options,
        string key,
        bool fallback = false
    )
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        return options.TryGetValue(key, out var value)
            && bool.TryParse(value, out var parsed)
            ? parsed
            : fallback;
    }
}
