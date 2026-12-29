using PeekPoke.Roms;

namespace PeekPoke.Tests.Roms;

public sealed class DirectoryRomProviderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peekpoke-tests-" + Guid.NewGuid().ToString("N"));

    public DirectoryRomProviderTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData(RomKind.C64Basic, "basic")]
    [InlineData(RomKind.C64Basic, "basic-901226-01.bin")]
    [InlineData(RomKind.C64Kernal, "kernal")]
    [InlineData(RomKind.C64Kernal, "kernal.901227-03.bin")]
    [InlineData(RomKind.C64Character, "chargen")]
    [InlineData(RomKind.C64Character, "characters.901225-01.bin")]
    [InlineData(RomKind.Drive1541, "dos1541")]
    [InlineData(RomKind.Drive1541, "dos1541-325302-01+901229-05.bin")]
    public void FindsARomUnderAnyOfItsUsualNames(RomKind kind, string fileName)
    {
        byte[] contents = [0x01, 0x02, 0x03];
        File.WriteAllBytes(Path.Combine(_directory, fileName), contents);
        var provider = new DirectoryRomProvider(_directory);

        Assert.Equal(contents, provider.Load(kind));
    }

    [Fact]
    public void DoesNotMistakeOneRomForAnother()
    {
        File.WriteAllBytes(Path.Combine(_directory, "basic"), [0x01]);
        var provider = new DirectoryRomProvider(_directory);

        Assert.Throws<RomNotFoundException>(() => provider.Load(RomKind.C64Kernal));
    }

    [Fact]
    public void MissingRomErrorSaysWhereItLookedAndWhatFor()
    {
        var provider = new DirectoryRomProvider(_directory);

        var error = Assert.Throws<RomNotFoundException>(() => provider.Load(RomKind.C64Kernal));

        Assert.Contains(_directory, error.Message, StringComparison.Ordinal);
        Assert.Contains("kernal-901227-03.bin", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingDirectoryIsReportedAsAMissingRom()
    {
        var provider = new DirectoryRomProvider(Path.Combine(_directory, "nope"));

        Assert.Throws<RomNotFoundException>(() => provider.Load(RomKind.C64Basic));
    }
}
