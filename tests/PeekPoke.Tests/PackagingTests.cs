using PeekPoke.Machines.C64;

namespace PeekPoke.Tests;

public class PackagingTests
{
    // The library is all that ships in the package, so anything built into
    // it ships too. Nothing should be: no ROMs, no data files of any kind.
    [Fact]
    public void TheLibraryHasNothingBuiltIntoItButCode() =>
        Assert.Empty(typeof(Commodore64).Assembly.GetManifestResourceNames());
}
