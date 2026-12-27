# SharpCSO

A fast CSO/ZSO compressor/decompressor library.

Inspired by maxcso's design it leverages multicore/multi-algorithm compression, decompression and checksumming of CSOv1 and ZSOv1 files.

Checksum calculation work is distributed among the available cores/threads when using hashing multiple algorithms and/or checksumming a compressed input yielding multi-gig speeds for some configurations.  

Compression and decompression is also distributed among available cores/threads.  
The following table shows some results obtained using an AMD 5900X 12c/16T and ram resident files compared to the popular tool maxcso

| Source     | Operation  | Final size | Speed     | Notes                                                                                                                                                          |
| ---------- | ---------- | ---------- | --------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| PS2DVD.iso | iso -> zso | ~7.08GB    | ~700MB/s  | Level 12 (expressed as 100 in library) ZSO compression, smaller than maxcso                                                                                    |
| PS2DVD.iso | iso -> zso | ~7.16GB    | ~3.29GB/s | Level 1 (expressed as 0 in library) ZSO compression, maxcso's default for zso, byte for byte identical                                                         |
| PS2DVD.iso | iso -> cso | ~6.61GB    | ~220MB/s  | maxcso compresses around 1% slower, but also around 1% smaller when using `--only-zlib`                                                                        |
| PS2DVD.iso | iso -> cso | ~6.61GB    | ~430MB/s  | Using the fastest deflate implementation included (`SharpCompress`) maxcso compressed around 1% faster, but also around a few bytes larger when using `--fast` |
| PS2DVD.zso | zso -> iso | ~7.75GB    | ~4.25GB/s | 7.75GB dvd                                                                                                                                                     |
| PS2DVD.cso | cso -> iso | ~7.75GB    | ~3.08GB/s | ~14 times faster than maxcso                                                                                                                                   |
| PS2DVD.cso | cso -> zso | ~7.16GB    | ~2.42GB/s | ~10 times faster than maxcso                                                                                                                                   |
| PS2DVD.iso | crc32      | N/A        | ~5.96GB/s | ~8 times faster than maxcso                                                                                                                                    |
| PS2DVD.cso | crc32      | N/A        | ~3.1GB/s  | ~16 times faster than maxcso                                                                                                                                   |



## Basic Usage
All operations support progress reporting through `IProgress<>`, are cancellable with a `CancellationToken` and are configurable using their respective `Options` class.
`CompressorOptions` and `ChecksumOptions` have builders to customize the process and the output.

### Compression

Compress an ISO using defaults (format = cso and blocksize = 2048 or 16384 for files over 2GB)
The input stream is read sequentially, in a forward-only manner, no seeking required on the input.
```csharp
using SharpCSO.Compression;
using SharpCSO.Input;

await using var fileInput = new FileInput("path/to/file.iso");
await using var output = new FileStream("path/to/output.cso", FileMode.OpenOrCreate); // Or any writable stream
var compressionSummary = await IsoCompressor.CompressAsync(fileInput, output);
```

### Decompression

Decompress a CSO/ZSO back into an ISO (the decompression can detect the format).
The input stream is read sequentially, in a forward-only manner, no seeking required on the input.

```csharp
using SharpCSO.Decompression;

await using var compressedStream = new FileStream("path/to/input.cso", FileMode.Open, FileAccess.Read);
await using var plainOutput = new FileStream("path/to/output.cso", FileMode.OpenOrCreate); // Or any writable stream
var decompressionSummary = await IsoDecompressor.DecompressAsync(compressedStream, compressedStream.Length, plainOutput); // Input stream isn't required to be seekable, but it's length is required to be known
```

### Checksum

Checksuming an Input, it can checksum compressed or uncompressed files.


```csharp
using SharpCSO.Input;
using SharpCSO.Checksums;

await using var compressedStream = new FileStream("path/to/input.cso", FileMode.Open, FileAccess.Read);
await using var checksumInput = await CsoZsoInput.CreateAsync(compressedStream, compressedStream.Length, leaveOpen: false); // Input stream isn't required to be seekable, but it's length is required to be known
// await using var checksumInput = new FileInput("path/to/file.iso"); // A regular, uncompressed ISO can also be checksummed
var checksumOptions = new ChecksumOptionsBuilder().AddCrc32().AddSha1().Build();
var checksumSummary = await Checksum.ComputeChecksumAsync(checksumInput, checksumOptions, progress: null, cancellationToken: default);
foreach (var checksum in checksumSummary.Results)
{
    Console.WriteLine($"{checksum.Key}: {checksum.Value}");
}
```

### Input format detection

When using input format detection, the resulting input can be used to get the checksum or compress/recompress in any of the supported formats.
```csharp
using SharpCSO.Input;

var inputFactory = new InputFactoryBuilder().AddStandardFormats().Build();
await using var input = await inputFactory.CreateAsync(
                                new FileInputSource("path/to/file"),
                                cancellationToken: default); // May be a compressed or uncompressed file
//await using var input = await inputFactory.CreateAsync(new StreamInputSource(/* any existing readable stream */), cancellationToken: default);
Console.WriteLine($"Format: {input.Info.Format}, Is Compressed: {input.Info.IsCompressed}, Compressed Length: {input.Info.CompressedLength}, Uncompressed Length: {input.Info.UncompressedLength}");
```

## File block and sector operations
The library also supports reading and decompressing on the fly block and sector data as well as providing a SeekableStream and a ForwardOnlyStream.


Reading a sector from a compressed file
```csharp

var file = await CsoFile.OpenAsync("path/to/file");
var header = file.Header;
var index = file.Index;
var block = await file.ReadBlockAsync(blockNumber: 0, cancellationToken: default); // A block is at most header.BlockSize, only last block may be smaller
var sector = await file.ReadSectorAsync(sectorNumber: 0, cancellationToken: default); // A sector is always 2048 bytes
await using var seekableStream = await file.OpenRandomAccessStream(leaveOpen: true, cancellationToken: default);
await using var forwardOnlyStream = await file.OpenForwardOnlyStream(workerCount: 4, leaveOpen: true, cancellationToken: default);
```

### Streams
#### RandomAccessStream aka Seekable
A stream may be opened to access any range of bytes of the decompressed image.

For example: you may use it to read it's filesystem using `DiscUtils.Iso9660`
```csharp
using DiscUtils.Iso9660;
using SharpCSO.Files;

var file = await CsoFile.OpenAsync("path/to/file");
await using var seekableStream = await file.OpenRandomAccessStream(leaveOpen: true, cancellationToken: default);
using var reader = new CDReader(seekableStream, joliet: false, hideVersions: true);
await EnumerateDirectory(reader, "\\");
async Task EnumerateDirectory(CDReader reader, string dir)
{
    foreach (var file in reader.GetFiles(dir))
    {
        Console.WriteLine($"File: {file}");
        //await using var f = reader.OpenFile(file, FileMode.Open, FileAccess.Read);        
    }

    foreach (var dirName in reader.GetDirectories(dir))
    {
        Console.WriteLine($"Dir : {dirName}");
        await EnumerateDirectory(reader, dirName);
    }
}
```
#### ForwardOnlyStream aka Non-Seekable

> [!WARNING]
> When using ForwardOnlyStream, reading the file through CsoFile or any other stream is unsupported due to it sharing the same underlying stream and it being decoded and buffered in parallel, doing so will guarantee corupt or incomplete data to be read.


```csharp
var file = await CsoFile.OpenAsync("path/to/file");
await using var forwardOnlyStream = await file.OpenForwardOnlyStream(workerCount: 4, leaveOpen: true, cancellationToken: default);
await forwardOnlyStream.CopyTo(/* maybe other stream */);
```
