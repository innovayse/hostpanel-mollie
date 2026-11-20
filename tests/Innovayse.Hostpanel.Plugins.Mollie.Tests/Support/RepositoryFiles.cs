namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>Finds the files of the repository as they are written, for the tests that read them.</summary>
internal static class RepositoryFiles
{
    /// <summary>Finds the repository root: the nearest folder above the test output with a solution file.</summary>
    /// <returns>The repository root folder.</returns>
    public static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException(
            "The repository root was not found above the test output.");
    }
}
