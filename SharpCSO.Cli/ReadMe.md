# SharpCSO.Cli

A fast CSO/ZSO compressor/decompressor cli.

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

And hashing, can hash any compatible input, decompressing on the fly when needed without temporary files (supports additional hashing algorithms, see usage below)

```
sharpcso.exe myfile.iso myfile.zso myfile.cso myfile.chd --crc --sha1 --md5
```

The cli options are inspired by maxcso's to provide familiarity



```
Description:
  Compress or decompress iso/cso/zso files. Multiple files may be specified.
The default is to use zlib only.

Usage:
  SharpCSOCli <input>... [options]

Arguments:
  <input>  Input iso, cso o zso file(s)

Options:
  -o <o>                       Output file (cso). May be repeated; matched to inputs by position
  --threads <threads>          Specify N threads for I/O and compression
  --quiet                      Suppress status output
  --measure                    Measure compressed size without saving output
  --fast                       Use only basic zlib for fastest result
  --decompress                 Write out to raw ISO, decompressing as needed
  --block <block>              Specify a block size (default depends on iso size). Many readers only support the 2048
                               size
  --format <cso|cso1|zso>      Specify cso version (experimental, default is cso1) [default: cso1]
  --level <level>              Specify the compression level in a 0-100 range, it will be scaled to a value between min
                               and max for each corresponding trial (1-9 on most deflate implementations, 0-12 on lz4),
                               default is 100 (max) [default: 100]
  --use-zlib                   Enable trials with zlib for deflate compression
  --use-sharpcompress          Enable trials with SharpCompress for deflate compression
  --use-sharpziplib            Enable trials with SharpZipLib for deflate compression
  --use-zopfli                 Enable trials with Zopfli for deflate compression
  --use-lz4                    Enable trials with lz4hc for lz4 compression
  --use-lz4brute               Enable trials with bruteforce trials with lz4hc for lz4 compression
  --only-zlib                  Only allow zlib
  --only-sharpcompress         Only allow sharpcompress
  --only-sharpziplib           Only allow sharpziplib
  --only-zopfli                Only allow zopfli
  --only-lz4                   Only allow lz4
  --only-lz4brute              Only allow lz4brute
  --no-zlib                    Disable zlib
  --no-sharpcompress           Disable sharpcompress
  --no-sharpziplib             Disable sharpziplib
  --no-zopfli                  Disable zopfli
  --no-lz4                     Disable lz4
  --no-lz4brute                Disable lz4brute
  --crc                        Log CRC32 checksums, ignore output files and methods
  --adler32                    Log Adler32 checksums, ignore output files and methods
  --xxhash3                    Log XxHash3 checksums, ignore output files and methods
  --xxhash32                   Log XxHash32 checksums, ignore output files and methods
  --xxhash64                   Log XxHash64 checksums, ignore output files and methods
  --xxhash128                  Log XxHash128 checksums, ignore output files and methods
  --sha1                       Log SHA1 checksums, ignore output files and methods
  --sha256                     Log SHA-256 checksums, ignore output files and methods
  --sha384                     Log SHA-384 checksums, ignore output files and methods
  --sha512                     Log SHA-512 checksums, ignore output files and methods
  --sha3_256                   Log SHA3-256 checksums, ignore output files and methods
  --sha3_384                   Log SHA3-384 checksums, ignore output files and methods
  --sha3_512                   Log SHA3-512 checksums, ignore output files and methods
  --md5                        Log MD5 checksums, ignore output files and methods
  --hashall                    Log All hashes checksums, ignore output files and methods
  --orig-cost <orig-cost>      Allow uncompressed to increase block size by N% at most
  --output-path <output-path>  Output to path X/, use basename for default outputs
  -?, -h, --help               Show help and usage information
  --version                    Show version information
```
