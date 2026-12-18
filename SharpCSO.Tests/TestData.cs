using System.Text.Json;
using SharpCSO.Tests.Input;
using static SharpCSO.Tests.IsoDecompressorTests;

namespace SharpCSO.Tests;

public static class TestData
{
    public static string Root { get; } = TestDataPaths.DataDirectory;

    /// <summary>Compressed inputs with a same-named reference ISO. A missing reference is a setup error, not a skip.</summary>
    public static IReadOnlyList<InputTestCase> Valid(string extension)
    {
        var caseFiles = GetTestCaseFilesData();

        return caseFiles
            .Where(p => p.Files.ContainsKey(extension))
            .OrderBy(p => p.Files["iso"], StringComparer.OrdinalIgnoreCase)
            .Select(p => new InputTestCase(Path.GetFileName(p.Files[extension]), TestDataPaths.GetFilePath(p.Files[extension]), TestDataPaths.GetFilePath(p.Files["iso"]), p.Hashes))
            .ToList();
    }

    /// <summary>Plain ISOs, where the input is its own reference (for StreamInput).</summary>
    public static IReadOnlyList<InputTestCase> References()
    {
        var caseFiles = GetTestCaseFilesData();

        return caseFiles
            .OrderBy(p => p.Files["iso"], StringComparer.OrdinalIgnoreCase)
            .Select(p => new InputTestCase(Path.GetFileName(p.Files["iso"]), TestDataPaths.GetFilePath(p.Files["iso"]), TestDataPaths.GetFilePath(p.Files["iso"]), p.Hashes))
            .ToList();
    }

    public static IReadOnlyList<string> Corrupt(string extension)
    {
        var dir = Path.Combine(TestDataPaths.DataDirectory, "INVALID", extension.ToUpperInvariant());
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, $"*.{extension}").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
    }
    public static IReadOnlyList<string> Unsupported(string extension)
    {
        var dir = Path.Combine(TestDataPaths.DataDirectory, "UNSUPPORTED", extension.ToUpperInvariant());
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, $"*.{extension}").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
    }

    public static IEnumerable<TestCaseFile> GetTestCaseFilesData()
    {
        foreach (string file in Directory.EnumerateFiles(
              TestDataPaths.DataDirectory,
              "*.json",
              SearchOption.TopDirectoryOnly))
        {
            var fileContent = System.IO.File.ReadAllText(file);
            var testCaseFile = JsonSerializer.Deserialize<TestCaseFile>(
                fileContent,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                }) ?? throw new InvalidDataException("No test cases found.");

            testCaseFile = testCaseFile with
            {
                Hashes = testCaseFile.Hashes.ToDictionary(t => t.Key, t => t.Value, StringComparer.OrdinalIgnoreCase)
            };

            yield return testCaseFile;
        }
    }
}