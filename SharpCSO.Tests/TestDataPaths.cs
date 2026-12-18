namespace SharpCSO.Tests;

public static class TestDataPaths
{
    public static string ProjectDirectory { get; } =
        GetProjectDirectory();

    public static string DataDirectory { get; } =
        Path.Combine(ProjectDirectory, "TestData");

    public static string GetFilePath(string relativePath) =>
        Path.Combine(DataDirectory, relativePath);

    private static string GetProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null)
        {
            if (directory.EnumerateFiles("*.csproj").Any())
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not locate the project directory.");
    }
}