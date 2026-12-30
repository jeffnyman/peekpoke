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
    public void WhenBothWouldGoBothAreNamed()
    {
        var question = UnsavedWork.Question(disk: true, tape: true);

        Assert.NotNull(question);
        Assert.Contains("Save disk as", question, StringComparison.Ordinal);
        Assert.Contains("Save tape as", question, StringComparison.Ordinal);
    }
}
