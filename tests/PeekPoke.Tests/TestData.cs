namespace PeekPoke.Tests;

/// <summary>
/// Finds the third-party test data that scripts/fetch-test-data.ps1 pulls
/// into the git-ignored testdata/ directory.
/// </summary>
internal static class TestData
{
    /// <summary>The directory that holds the solution file.</summary>
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    private static readonly string Root = Path.Combine(RepositoryRoot, "testdata");

    /// <summary>
    /// Returns the full path of a test data file. If the file isn't there,
    /// the calling test is skipped, unless PEEKPOKE_REQUIRE_TESTDATA is set
    /// to 1, in which case it fails. CI sets that so a missing download can't
    /// quietly turn the suite green.
    /// </summary>
    public static string Require(params string[] relativePath)
    {
        var path = Path.Combine([Root, .. relativePath]);
        if (File.Exists(path))
        {
            return path;
        }

        var message = $"Test data not found at {path}. Run scripts/fetch-test-data.ps1 to fetch it.";
        if (Environment.GetEnvironmentVariable("PEEKPOKE_REQUIRE_TESTDATA") == "1")
        {
            Assert.Fail(message);
        }

        Assert.Skip(message);
        return path;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PeekPoke.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Couldn't find the repository root from the test output directory.");
    }
}
