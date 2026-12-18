using SharpCSO.Input;

namespace SharpCSO.Tests.Input;

public class FileInputTests : InputContractTests
{
    protected override string ExpectedFormat => "ISO";

    protected override bool ExpectedIsCompressed => false;

    protected override IReadOnlyList<InputTestCase> Cases => TestData.References();
    protected override IReadOnlyList<string> CorruptInputs => TestData.Corrupt("iso");

    protected override ValueTask<IInput> OpenAsync(string inputPath, CancellationToken ct)
    {
        return ValueTask.FromResult<IInput>(new FileInput(inputPath));
    }
}
