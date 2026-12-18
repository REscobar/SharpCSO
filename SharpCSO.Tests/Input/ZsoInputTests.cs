using SharpCSO.Input;

namespace SharpCSO.Tests.Input;

public class ZsoInputTests : InputContractTests
{
    protected override string ExpectedFormat => "ZISO";

    protected override bool ExpectedIsCompressed => true;

    protected override IReadOnlyList<InputTestCase> Cases => TestData.Valid("zso");

    protected override IReadOnlyList<string> CorruptInputs => TestData.Corrupt("zso");

    protected override async ValueTask<IInput> OpenAsync(string inputPath, CancellationToken ct)
    {
        var stream = new FileStream(inputPath, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1024 * 64,
        });

        return await CsoZsoInput.CreateAsync(stream, stream.Length, false, ct);
    }
}
