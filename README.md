# SharpCSO

[![Library](https://img.shields.io/nuget/v/SharpCSO?label=Library&logo=nuget)](https://www.nuget.org/packages/SharpCSOCli) 
[![Cli](https://img.shields.io/nuget/v/SharpCSOCli?label=Cli&logo=nuget)](https://www.nuget.org/packages/SharpCSOCli) 


A fast CSO/ZSO compressor/decompressor library/cli.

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


## Basic Library usage

For the specifics see: [Library read me](./SharpCSO/ReadMe.md)  
### Installation
To install the library
```
dotnet add package SharpCSO
```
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
## Basic cli usage

For the specifics see: [Cli read me](./SharpCSO.Cli/ReadMe.md)
### Instalation
To install the cli

```
dotnet tool install --global sharpcsocli
```

To compress a file
```
sharpcsocli.exe myfile.iso
```

The defaults compresses to .cso, to compress to .zso use

```
sharpcsocli.exe myfile.iso --format=zso
```

Supported inputs include plain .iso, .cso, .zso and experimental support for .chd
Use .zso for real hardware on PSP (newer custom firmware) and PS2 (OPL), .cso for emulators

Decompression is also supported

```
sharpcsocli.exe myfile.cso --decompress
```