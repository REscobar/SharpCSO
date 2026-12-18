using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using SharpCSO.Tests;
using System.Formats.Tar;

[assembly: AssemblyFixture(typeof(TestDataFixture))]
namespace SharpCSO.Tests;

internal class TestDataFixture : IAsyncLifetime
{
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public async ValueTask InitializeAsync()
    {
        await using var testDataContainer = new ContainerBuilder("docker.io/library/sharpcsotest")
               .Build();

        await testDataContainer.StartAsync();

        string destination = Path.Combine(TestDataPaths.ProjectDirectory, "TestData");

        if (!Directory.Exists(destination) ||
            !Directory.EnumerateFileSystemEntries(destination).Any())
        {
            Directory.CreateDirectory(destination);

            await using var container = new ContainerBuilder("docker.io/library/sharpcsotest")
                .Build();

            await container.StartAsync();

            byte[] archive = await container.ReadFileAsync(
                "/TestData.tar");

            using var stream = new MemoryStream(archive);

            TarFile.ExtractToDirectory(
                stream,
                destination,
                overwriteFiles: true);
        }
    }
}
