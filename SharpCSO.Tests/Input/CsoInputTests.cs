using SharpCSO.Input;

namespace SharpCSO.Tests.Input;

public class CsoInputTests : InputContractTests
{
    protected override string ExpectedFormat => "CISO";

    protected override bool ExpectedIsCompressed => true;

    protected override IReadOnlyList<InputTestCase> Cases => TestData.Valid("cso");
    protected override IReadOnlyList<string> CorruptInputs => TestData.Corrupt("cso");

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
