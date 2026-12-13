using System;
using System.Collections.Generic;

namespace Firebreak;

/// <summary>
/// Tracks the hint names a generator has already emitted.
/// </summary>
/// <remarks>
/// Roslyn throws when two files are added under the same hint name, and the
/// compiler reports that as <c>AD0001</c> with the whole output dropped. A
/// generator that renders one file per input can collide without doing anything
/// unusual - two files with the same name, or two declarations that produce the
/// same constant - so the collision is claimed here and reported as a
/// diagnostic instead of crashing the driver.
/// </remarks>
public sealed class HintNameRegistry
{
    private readonly HashSet<string> _claimed = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Claims <paramref name="hintName" /> for this generation pass.
    /// </summary>
    /// <param name="hintName">The hint name the generator wants to emit.</param>
    /// <returns>
    /// True when the name was free, false when it has already been claimed.
    /// </returns>
    public bool TryClaim(string hintName)
    {
        if (hintName is null || hintName.Length == 0)
        {
            return false;
        }

        return _claimed.Add(hintName);
    }

    /// <summary>
    /// A hint name guaranteed to be free, suffixed when the original is taken.
    /// </summary>
    /// <param name="hintName">The hint name the generator wants to emit.</param>
    /// <returns>The first free name derived from <paramref name="hintName" />.</returns>
    public string Unique(string hintName)
    {
        if (hintName is null || hintName.Length == 0)
        {
            throw new ArgumentException("A hint name is required.", nameof(hintName));
        }

        if (TryClaim(hintName))
        {
            return hintName;
        }

        var dot = hintName.IndexOf('.');
        var stem = dot > 0 ? hintName.Substring(0, dot) : hintName;
        var extension = dot > 0 ? hintName.Substring(dot) : string.Empty;

        var index = 2;
        while (true)
        {
            var candidate = stem + "-" + index + extension;
            if (TryClaim(candidate))
            {
                return candidate;
            }

            index++;
        }
    }

    /// <summary>
    /// The number of names claimed so far.
    /// </summary>
    public int Count => _claimed.Count;
}
