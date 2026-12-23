using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

public sealed class PrgFileTests
{
    [Fact]
    public void FirstTwoBytesAreTheLoadAddressLowByteFirst()
    {
        var file = PrgFile.Parse([0x01, 0x08, 0xAA, 0xBB, 0xCC]);

        Assert.Equal(0x0801, file.LoadAddress);
        Assert.Equal([0xAA, 0xBB, 0xCC], file.Data.ToArray());
    }

    [Fact]
    public void FileCanBeNothingButALoadAddress()
    {
        var file = PrgFile.Parse([0x00, 0xC0]);

        Assert.Equal(0xC000, file.LoadAddress);
        Assert.True(file.Data.IsEmpty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void FileTooShortToHaveALoadAddressIsRejected(int length)
    {
        Assert.Throws<ArgumentException>(() => PrgFile.Parse(new byte[length]));
    }

    [Fact]
    public void KeepsItsOwnCopyOfTheData()
    {
        byte[] bytes = [0x00, 0xC0, 0x11, 0x22];
        var file = PrgFile.Parse(bytes);

        bytes[2] = 0x99;

        Assert.Equal(0x11, file.Data[0]);
    }

    [Fact]
    public void SingleFileSourceAnswersToAnyName()
    {
        var file = new PrgFile(0x0801, [0x01]);
        var source = new SingleFileSource(file);

        Assert.Same(file, source.Find("ANYTHING"u8));
        Assert.Same(file, source.Find("*"u8));
        Assert.Same(file, source.Find([]));
    }
}
