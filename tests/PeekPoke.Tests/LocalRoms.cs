using PeekPoke.Machines.C64;
using PeekPoke.Roms;

namespace PeekPoke.Tests;

/// <summary>
/// Finds the original Commodore ROMs for the tests that can't run without
/// them.
/// </summary>
/// <remarks>
/// Those ROMs are under copyright, so they're never in the repo and CI never
/// has them. They're looked for in the directory named by the PEEKPOKE_ROMS
/// environment variable, or failing that, in the git-ignored roms/ directory
/// at the top of the repo. A test that asks for them when they aren't there
/// is skipped.
/// </remarks>
internal static class LocalRoms
{
    public static C64RomSet RequireC64()
    {
        var directory = Environment.GetEnvironmentVariable("PEEKPOKE_ROMS");
        if (string.IsNullOrEmpty(directory))
        {
            directory = Path.Combine(TestData.RepositoryRoot, "roms");
        }

        try
        {
            return C64RomSet.Load(new DirectoryRomProvider(directory));
        }
        catch (RomNotFoundException error)
        {
            Assert.Skip($"This test needs the original C64 ROMs. {error.Message}");
            throw;
        }
    }
}
