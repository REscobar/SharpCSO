using DiscUtils.Iso9660;
using SharpCSO.CHD;
using SharpCSO.Checksums;
using SharpCSO.Compression;
using SharpCSO.Decompression;
using SharpCSO.Files;
using SharpCSO.Input;
using System.Buffers;
using System.Diagnostics;

//CsoFile file = await GetFile(args);

//var block16 = file.ReadBlock(2);
//file = await GetFile(args);
//StartsWith(block16);
//file = await GetFile(args);
//block16 = await file.ReadBlockAsync(2, default);
//StartsWith(block16);
//file = await GetFile(args);
//block16 = await file.ReadSectorAsync(16, default);
//StartsWith(block16);
//file = await GetFile(args);
//block16 = file.ReadSector(16);
//StartsWith(block16);
//file = await GetFile(args);
//StartsWith(block16);

//Stopwatch sw = Stopwatch.StartNew();
//using var str = await file.OpenRandomAccessStream(false, default);
////using var str = new FileStream(@"R:\Temp\ULUS10277_SHARP_CH.iso", FileMode.Open, FileAccess.Read);
//using var reader = new CDReader(str, false, false);
//await EnumerateDirectory(reader, "\\");
//Console.WriteLine(sw.Elapsed);

//await using var fileInput = new FileInput("path/to/file.iso");
//await using var output = new FileStream("path/to/output.cso", FileMode.OpenOrCreate); // Or any writable stream
//await IsoCompressor.CompressAsync(fileInput, output);

//await using var compressedStream = new FileStream("path/to/input.cso", FileMode.Open, FileAccess.Read);
//await using var plainOutput = new FileStream("path/to/output.cso", FileMode.OpenOrCreate); // Or any writable stream
//var decompressionSummary = await IsoDecompressor.DecompressAsync(compressedStream, compressedStream.Length, plainOutput); // Input stream isn't required to be seekable, but it's length is required to be known


//await using var csoInput = await CsoZsoInput.CreateAsync(compressedStream, compressedStream.Length, leaveOpen: false); // Input stream isn't required to be seekable, but it's length is required to be known
//var checksumOptions = new ChecksumOptionsBuilder().AddCrc32().AddSha1().Build();
//var checksumSummary = await Checksum.ComputeChecksumAsync(csoInput, checksumOptions, progress: null, cancellationToken: default);
//foreach (var checksum in checksumSummary.Results)
//{
//    Console.WriteLine($"{checksum.Key}: {checksum.Value}");
//}


//var inputFactory = new InputFactoryBuilder().AddStandardFormats().Build();
//await using var input = await inputFactory.CreateAsync(new FileInputSource("path/to/file"), cancellationToken: default);
////await using var input = await inputFactory.CreateAsync(new StreamInputSource(/* any existing readable stream */), cancellationToken: default);
//Console.WriteLine($"Format: {input.Info.Format}, Is Compressed: {input.Info.IsCompressed}, Compressed Length: {input.Info.CompressedLength}, Uncompressed Length: {input.Info.UncompressedLength}");

//var file = await CsoFile.OpenAsync("path/to/file");
//var header = file.Header;
//var index = file.Index;
//var block = await file.ReadBlockAsync(blockNumber: 0, cancellationToken: default); // A block is at most header.BlockSize, only last block may be smaller
//var sector = await file.ReadSectorAsync(sectorNumber: 0, cancellationToken: default); // A sector is always 2048 bytes
//await using var seekableStream = await file.OpenRandomAccessStreamAsync(leaveOpen: true, cancellationToken: default);
//await using var forwardOnlyStream = await file.OpenForwardOnlyStreamAsync(workerCount: 4, leaveOpen: true, cancellationToken: default);


//var outFile = File.Create("r:\\temp\\test.iso", 65536);
//Stopwatch sw = Stopwatch.StartNew();
//await str.CopyToAsync(outFile, 65536);
//outFile.Dispose();
//Console.WriteLine(sw.Elapsed);

//var random = await file.OpenRandomAccessStream(true, default);

//random.Seek(16 * 2048, SeekOrigin.Begin);
//random.Read(block16);
//StartsWith(block16);
//random.Seek(16 * 2048, SeekOrigin.Begin);
//random.Read(block16.AsSpan());
//StartsWith(block16);

async Task EnumerateDirectory(CDReader reader, string dir)
{
    foreach (var file in reader.GetFiles(dir))
    {
        Console.WriteLine($"File: {file}");
        using var f = reader.OpenFile(file, FileMode.Open, FileAccess.Read);
        using var mem = MemoryPool<byte>.Shared.Rent(1024 * 32);
        await f.ReadAtLeastAsync(mem.Memory, mem.Memory.Length, throwOnEndOfStream:false);
    }

    foreach (var dirName in reader.GetDirectories(dir))
    {
        Console.WriteLine($"Dir : {dirName}");
        await EnumerateDirectory(reader, dirName);
    }
}

void StartsWith(byte[] bytes)
{
    ReadOnlySpan<byte> ISO9660_HEADER = new byte[] { 0x01, 0x43, 0x44, 0x30, 0x30, 0x31, 0x01, };
    ReadOnlySpan<byte> PSP_GAME_SYSTEM_ID = "PSP GAME"u8;
    ReadOnlySpan<byte> PLAYSTATION = "PLAYSTATION"u8;
    ReadOnlySpan<byte> BeginExtendedArea = "BEA01"u8;
    ReadOnlySpan<byte> Nsr02 = "NSR02"u8;
    ReadOnlySpan<byte> Nsr03 = "NSR03"u8;
    ReadOnlySpan<byte> TerminatingExtendedArea = "TEA01"u8;

    bool isoHeader = bytes.StartsWith(ISO9660_HEADER);
    bool pspGame = bytes.AsSpan(8).StartsWith(PSP_GAME_SYSTEM_ID);
    bool isPlaystation = bytes.AsSpan(8).StartsWith(PLAYSTATION);

    Console.WriteLine($"{isoHeader} {pspGame} {isPlaystation}");
}

static async Task<CsoFile> GetFile(string[] args)
{
    return await CsoFile.OpenAsync(args[0]);
}

static async Task ProcessItem(string item)
{
    string tempPath = Path.Combine(@"r:\temp", Path.GetRandomFileName() + ".zso");
    try
    {
        await using var input = await ChdInput.CreateAsync(item, default);
        //if (input.Info.UncompressedLength < (1L << 31))
        //{
        //    Console.WriteLine($"Skipped {item} due to length {input.Info.UncompressedLength / 1024d / 1024d / 1024d:F2} GB being below threshold");
        //    return;
        //}


        await using var tempFile = new FileStream(tempPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1024 * 64, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        var options = CompressorOptionsBuilder.Create(IsoCompressionFormat.ZSO).WithWorkerCount(16).WithBlockSize(65536).Build();
        await IsoCompressor.CompressAsync(input, tempFile, options);

        tempFile.Position = 0;
        await IsoDecompressor.DecompressAsync(tempFile, tempFile.Length, new MeasureStream());
        Console.WriteLine($"Done with {item}");
    }
    catch (NotSupportedException ex)
    {
        Console.WriteLine($"Skipped {item} due to ex {ex.Message}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Failed on {item} with {ex}");

    }
    finally
    {
    }
}

internal class MeasureStream : Stream
{
    private long position;

    /// <inheritdoc/>
    public override bool CanRead => throw new NotImplementedException();

    /// <inheritdoc/>
    public override bool CanSeek => true;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotImplementedException();

    /// <inheritdoc/>
    public override long Position { get => this.position; set => this.position = value; }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        this.position += count;
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        this.position += count;
        return Task.CompletedTask;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        this.position += buffer.Length;
        return ValueTask.CompletedTask;
    }
}

