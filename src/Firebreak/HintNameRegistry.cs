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
    // Roslyn compares hint names without regard to case, so the registry has to
    // as well. "Report.g.cs" and "report.g.cs" are the same file to the driver
    private readonly HashSet<string> _claimed = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase
    );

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

        // "Test.Test.g.cs" becomes "Test.Test-2.g.cs" and "Foo.cs" becomes
        // "Foo-2.cs". The counter goes in front of the extension, so the name
        // still reads as the declaration it came from.
        var lastDot = hintName.LastIndexOf('.');
        string stem;
        string rest;

        if (lastDot <= 0)
        {
            // no extension to protect, so the counter goes on the end
            stem = hintName;
            rest = string.Empty;
        }
        else
        {
            var previousDot = hintName.LastIndexOf('.', lastDot - 1);
            var insertAt = previousDot >= 0 ? previousDot : lastDot;
            stem = hintName.Substring(0, insertAt);
            rest = hintName.Substring(insertAt);
        }

        var index = 2;
        while (true)
        {
            var candidate = stem + "-" + index + rest;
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
