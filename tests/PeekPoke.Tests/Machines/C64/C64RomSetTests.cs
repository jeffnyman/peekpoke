using PeekPoke.Machines.C64;
using PeekPoke.Roms;

namespace PeekPoke.Tests.Machines.C64;

public sealed class C64RomSetTests
{
    [Fact]
    public void AcceptsImagesOfTheRightSizes()
    {
        var roms = TestRoms.Create();

        Assert.Equal(0x2000, roms.Basic.Length);
        Assert.Equal(0x2000, roms.Kernal.Length);
        Assert.Equal(0x1000, roms.Character.Length);
    }

    [Theory]
    [InlineData(0x1FFF, 0x2000, 0x1000, "BASIC")]
    [InlineData(0x2000, 0x4000, 0x1000, "KERNAL")]
    [InlineData(0x2000, 0x2000, 0x0000, "character")]
    public void RejectsAnImageOfTheWrongSizeAndSaysWhichOne(int basic, int kernal, int character, string culprit)
    {
        var error = Assert.Throws<ArgumentException>(
            () => new C64RomSet(new byte[basic], new byte[kernal], new byte[character]));

        Assert.Contains(culprit, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadAsksTheProviderForEachOfTheThreeRoms()
    {
        var provider = new FakeProvider();

        var roms = C64RomSet.Load(provider);

        Assert.Equal([RomKind.C64Basic, RomKind.C64Kernal, RomKind.C64Character], provider.Asked);
        Assert.Equal(TestRoms.BasicFill, roms.Basic.Span[0]);
        Assert.Equal(TestRoms.KernalFill, roms.Kernal.Span[0]);
        Assert.Equal(TestRoms.CharacterFill, roms.Character.Span[0]);
    }

    private sealed class FakeProvider : IRomProvider
    {
        public List<RomKind> Asked { get; } = [];

        public byte[] Load(RomKind kind)
        {
            Asked.Add(kind);
            return kind switch
            {
                RomKind.C64Basic => TestRoms.Filled(C64RomSet.BasicSize, TestRoms.BasicFill),
                RomKind.C64Kernal => TestRoms.Filled(C64RomSet.KernalSize, TestRoms.KernalFill),
                RomKind.C64Character => TestRoms.Filled(C64RomSet.CharacterSize, TestRoms.CharacterFill),
                _ => throw new RomNotFoundException(),
            };
        }
    }
}
