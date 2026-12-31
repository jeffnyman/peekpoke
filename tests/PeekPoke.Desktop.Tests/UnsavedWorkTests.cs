namespace PeekPoke.Desktop.Tests;

public sealed class UnsavedWorkTests
{
    [Fact]
    public void WithNothingToLoseThereIsNothingToAsk()
    {
        Assert.Null(UnsavedWork.Question(disk: false, tape: false));
    }

    [Fact]
    public void AChangedDiskIsNamedAlongWithWhereToSaveIt()
    {
        var question = UnsavedWork.Question(disk: true, tape: false);

        Assert.NotNull(question);
        Assert.Contains("disk", question, StringComparison.Ordinal);
        Assert.Contains("Save disk as", question, StringComparison.Ordinal);
        Assert.DoesNotContain("tape", question, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARecordedTapeIsNamedAlongWithWhereToSaveIt()
    {
        var question = UnsavedWork.Question(disk: false, tape: true);

        Assert.NotNull(question);
        Assert.Contains("tape", question, StringComparison.Ordinal);
        Assert.Contains("Save tape as", question, StringComparison.Ordinal);
        Assert.DoesNotContain("disk", question, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AWrittenCartridgeIsNamedAlongWithWhereToSaveIt()
    {
        var question = UnsavedWork.Question(disk: false, tape: false, cartridge: true);

        Assert.NotNull(question);
        Assert.StartsWith("The cartridge", question, StringComparison.Ordinal);
        Assert.Contains("Save cartridge as on the Machine menu", question, StringComparison.Ordinal);
        Assert.DoesNotContain("disk", question, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tape", question, StringComparison.OrdinalIgnoreCase);
    }

    // The wording for a disk and a tape together, in full, since it's
    // put together from parts and has to still read as a sentence.
    [Fact]
    public void ADiskAndATapeTogetherReadAsOneSentence()
    {
        Assert.Equal(
            "The disk has been written to and the tape has a new recording on it, and neither has been saved. "
            + "Carry on and both are lost. To keep them, go back and use Save disk as on the Drive menu and Save tape as on the Tape menu.",
            UnsavedWork.Question(disk: true, tape: true));
    }

    [Theory]
    [InlineData(true, false, "The disk has been written to and the cartridge has been written to, and neither", "Save disk as on the Drive menu and Save cartridge as on the Machine menu.")]
    [InlineData(false, true, "The tape has a new recording on it and the cartridge has been written to, and neither", "Save tape as on the Tape menu and Save cartridge as on the Machine menu.")]
    public void ACartridgeAndOneOtherThingAreBothNamed(bool disk, bool tape, string start, string end)
    {
        var question = UnsavedWork.Question(disk, tape, cartridge: true);

        Assert.NotNull(question);
        Assert.StartsWith(start, question, StringComparison.Ordinal);
        Assert.EndsWith(end, question, StringComparison.Ordinal);
        Assert.DoesNotContain(disk ? "tape" : "disk", question, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WhenAllThreeWouldGoAllThreeAreNamed()
    {
        Assert.Equal(
            "The disk has been written to, the tape has a new recording on it, and the cartridge has been written to, and none of that has been saved. "
            + "Carry on and all of it is lost. To keep it, go back and use Save disk as on the Drive menu, Save tape as on the Tape menu, and Save cartridge as on the Machine menu.",
            UnsavedWork.Question(disk: true, tape: true, cartridge: true));
    }

    [Fact]
    public void WhenBothWouldGoBothAreNamed()
    {
        var question = UnsavedWork.Question(disk: true, tape: true);

        Assert.NotNull(question);
        Assert.Contains("Save disk as", question, StringComparison.Ordinal);
        Assert.Contains("Save tape as", question, StringComparison.Ordinal);
    }
}
