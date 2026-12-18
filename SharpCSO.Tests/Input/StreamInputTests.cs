using SharpCSO.Input;

namespace SharpCSO.Tests.Input;

public class StreamInputTests : InputContractTests
{
    protected override string ExpectedFormat => "ISO";

    protected override bool ExpectedIsCompressed => false;

    protected override IReadOnlyList<InputTestCase> Cases => TestData.References();

    protected override IReadOnlyList<string> CorruptInputs => TestData.Corrupt("iso");

    protected override ValueTask<IInput> OpenAsync(string inputPath, CancellationToken ct)
    {
        var stream = new FileStream(inputPath, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 0,
        });

        return ValueTask.FromResult<IInput>(new StreamInput(stream, stream.Length));
    }
}
