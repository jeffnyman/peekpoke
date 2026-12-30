using Avalonia.Input;

namespace PeekPoke.Desktop;

/// <summary>
/// Keys that do something once each time they're pressed, however long
/// they're held.
/// </summary>
/// <remarks>
/// A key that's held down repeats: the window is told it went down
/// again and again until it comes up. That's wanted for typing and
/// ruinous for a key that flips something, since holding it a moment
/// too long flips it straight back. This remembers which keys are down
/// and only counts the first time.
/// </remarks>
internal sealed class OneShotKeys
{
    private readonly HashSet<PhysicalKey> _down = [];

    /// <summary>Notes that a key went down.</summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether this is a new press and not the same one repeating.</returns>
    public bool Press(PhysicalKey key) => _down.Add(key);

    /// <summary>Notes that a key came up, so its next press counts again.</summary>
    /// <param name="key">The key.</param>
    public void Release(PhysicalKey key) => _down.Remove(key);

    /// <summary>Forgets every key, for when the window can no longer hear them come up.</summary>
    public void ReleaseAll() => _down.Clear();
}
