// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Cli;

using System.Buffers;
using System.Buffers.Binary;
using System.CommandLine;
using System.IO.Pipelines;
using System.Numerics;
using System.Threading.Channels;
using CHDSharp;
using SharpCSO.CHD;
using SharpCSO.Checksums;
using SharpCSO.Compression;
using SharpCSO.Decompression;
using SharpCSO.Input;
using File = System.IO.File;

/// <summary>
/// Cli entry point.
/// </summary>
internal class Program
{
    private static readonly Dictionary<string, (Action<CompressorOptionsBuilder> Add, Action<CompressorOptionsBuilder> Remove)> Methods = new()
    {
        ["zlib"] = (x => x.AddAllDeflateStrategies(), x => x.RemoveAllDeflateStrategies()),
        ["sharpcompress"] = (x => x.AddSharpCompressAllStrategies(), x => x.RemoveSharpCompressAllStrategies()),
        ["sharpziplib"] = (x => x.AddSharpZipLibAllStrategies(), x => x.RemoveSharpZipLibAllStrategies()),
        ["zopfli"] = (x => x.AddZopfli(), x => x.RemoveZopfli()),
        ["lz4"] = (x => x.AddLz4(), x => x.RemoveLz4()),
        ["lz4brute"] = (x => x.AddLz4Brute(), x => x.RemoveLz4Brute()),
    };

    private static readonly Dictionary<string, (string Name, Action<ChecksumOptionsBuilder> Add)> Checksums = new()
    {
        ["crc"] = ("CRC32", x => x.AddCrc32()),
        ["adler32"] = ("Adler32", x => x.AddAdler32()),
        ["xxhash3"] = ("XxHash3", x => x.AddXxHash3()),
        ["xxhash32"] = ("XxHash32", x => x.AddXxHash32()),
        ["xxhash64"] = ("XxHash64", x => x.AddXxHash64()),
        ["xxhash128"] = ("XxHash128", x => x.AddXxHash128()),
        ["sha1"] = ("SHA1", x => x.AddSha1()),
        ["sha256"] = ("SHA-256", x => x.AddSha256()),
        ["sha384"] = ("SHA-384", x => x.AddSha384()),
        ["sha512"] = ("SHA-512", x => x.AddSha512()),
        ["sha3_256"] = ("SHA3-256", x => x.AddSha3_256()),
        ["sha3_384"] = ("SHA3-384", x => x.AddSha3_384()),
        ["sha3_512"] = ("SHA3-512", x => x.AddSha3_512()),
        ["md5"] = ("MD5", x => x.AddMd5()),
        ["hashall"] = ("All hashes", x => x.AddDefaultHashes()),
    };

    /// <summary>
    /// Main entry point.
    /// </summary>
    /// <param name="args">The arguments.</param>
    /// <returns>An object representing the task completion.</returns>
    public static async Task Main(string[] args)
    {
        // Compression methods; --use-X, --only-X and --no-X are generated for each.
        var methods = new List<(string Name, string Desc)>
        {
            ("zlib",       "zlib for deflate compression"),
            ("sharpcompress",       "SharpCompress for deflate compression"),
            ("sharpziplib",       "SharpZipLib for deflate compression"),
            ("zopfli",     "Zopfli for deflate compression"),
            ("lz4",        "lz4hc for lz4 compression"),
            ("lz4brute",   "bruteforce trials with lz4hc for lz4 compression"),
        };

        // Positional input(s): "Multiple files may be specified"
        var inputsArg = new Argument<FileInfo[]>("input")
        {
            Description = "Input iso, cso or zso file(s)",
            Arity = ArgumentArity.OneOrMore,
        };

        inputsArg.AcceptExistingOnly();

        // Value options
        var outputOpt = new Option<FileInfo[]>("-o")
        {
            Description = "Output file (cso). May be repeated; matched to inputs by position",
            Arity = ArgumentArity.ZeroOrMore,
            AllowMultipleArgumentsPerToken = false,
        };

        var threadsOpt = new Option<int?>("--threads")
        {
            Description = "Specify N threads for I/O and compression",
        };
        var blockOpt = new Option<uint?>("--block")
        {
            Description = "Specify a block size (default depends on iso size). Many readers only support the 2048 size",
        };
        var formatOpt = new Option<string>("--format")
        {
            Description = "Specify cso version (experimental, default is cso1)",
            DefaultValueFactory = _ => "cso1",
        };

        formatOpt.AcceptOnlyFromAmong("cso1", "cso", "zso");

        var origCostOpt = new Option<int?>("--orig-cost")
        {
            Description = "Allow uncompressed to increase block size by N% at most",
        };

        var outputPathOpt = new Option<DirectoryInfo?>("--output-path")
        {
            Description = "Output to path X/, use basename for default outputs",
        };

        // Flags
        var quietOpt = new Option<bool>("--quiet") { Description = "Suppress status output" };
        var measureOpt = new Option<bool>("--measure") { Description = "Measure compressed size without saving output" };
        var fastOpt = new Option<bool>("--fast") { Description = "Use only basic zlib for fastest result" };
        var decompressOpt = new Option<bool>("--decompress") { Description = "Write out to raw ISO, decompressing as needed" };
        var levelOpt = new Option<int>("--level")
        {
            Description = "Specify the compression level in a 0-100 range, it will be scaled to a value between min and max for each corresponding trial (1-9 on most deflate implementations, 0-12 on lz4), default is 100 (max)",
            DefaultValueFactory = _ => 100,
        };

        levelOpt.Validators.Add(result =>
        {
            var value = result.GetValueOrDefault<int>();
            if (value is < 0 or > 100)
            {
                result.AddError("--level must be between 0 and 100.");
            }
        });

        // Per-method options
        var useOpts = new Dictionary<string, Option<bool>>();
        var onlyOpts = new Dictionary<string, Option<bool>>();
        var noOpts = new Dictionary<string, Option<bool>>();

        foreach (var (name, desc) in methods)
        {
            useOpts[name] = new Option<bool>($"--use-{name}") { Description = $"Enable trials with {desc}" };
            onlyOpts[name] = new Option<bool>($"--only-{name}") { Description = $"Only allow {name}" };
            noOpts[name] = new Option<bool>($"--no-{name}") { Description = $"Disable {name}" };
        }

        var checksumOptions = new Dictionary<string, Option<bool>>();

        foreach (var item in Checksums)
        {
            checksumOptions[item.Key] = new Option<bool>($"--{item.Key}") { Description = $"Log {item.Value.Name} checksums, ignore output files and methods" };
        }

        var root = new RootCommand(
            "Compress or decompress iso/cso/zso files. Multiple files may be specified. \n\r" +
            "The default is to use zlib only.");

        root.Arguments.Add(inputsArg);
        root.Options.Add(outputOpt);
        root.Options.Add(threadsOpt);
        root.Options.Add(quietOpt);
        root.Options.Add(measureOpt);
        root.Options.Add(fastOpt);
        root.Options.Add(decompressOpt);
        root.Options.Add(blockOpt);
        root.Options.Add(formatOpt);
        root.Options.Add(levelOpt);
        foreach (var o in useOpts.Values)
        {
            root.Options.Add(o);
        }

        foreach (var o in onlyOpts.Values)
        {
            root.Options.Add(o);
        }

        foreach (var o in noOpts.Values)
        {
            root.Options.Add(o);
        }

        foreach (var item in checksumOptions.Values)
        {
            root.Options.Add(item);
        }

        root.Options.Add(origCostOpt);
        root.Options.Add(outputPathOpt);

        root.Validators.Add(result =>
        {
            var ins = result.GetValue(inputsArg)?.Length ?? 0;
            var outs = result.GetValue(outputOpt)?.Length ?? 0;

            if (result.GetValue(measureOpt) && outs > 0)
            {
                result.AddError("-o cannot be used together with --measure.");
            }

            if (outs > ins)
            {
                result.AddError("too many output files.");
            }
        });

        blockOpt.Validators.Add(result =>
        {
            var value = result.GetValueOrDefault<uint?>();
            if (value is not { } size)
            {
                return;
            }

            if (size < 2048)
            {
                result.AddError("Block size too small, must be at least 2048");
            }
            else if (size > 0x40000)
            {
                result.AddError("Block size too large");
            }
            else if ((size & (size - 1)) != 0)
            {
                result.AddError("Block size must be a power of two");
            }
        });

        origCostOpt.Validators.Add(result =>
        {
            var value = result.GetValueOrDefault<int?>();

            if (value is not { } cost)
            {
                return;
            }

            if (cost < 0)
            {
                result.AddError("Cost increase can't be negative");
            }
            else if (cost > 100)
            {
                result.AddError("Cost increase can't be larger than 100%");
            }
        });

        root.SetAction(async (parseResult, ct) =>
        {
            var inputs = parseResult.GetValue(inputsArg)!;

            var enabled = methods.Where(m => parseResult.GetValue(useOpts[m.Name])).Select(m => m.Name).ToList();
            var only = methods.Where(m => parseResult.GetValue(onlyOpts[m.Name])).Select(m => m.Name).ToList();
            var disabled = methods.Where(m => parseResult.GetValue(noOpts[m.Name])).Select(m => m.Name).ToList();
            var outputs = parseResult.GetValue(outputOpt) ?? Array.Empty<FileInfo>();
            var pairs = PairFiles(inputs, outputs, parseResult.GetValue(outputPathOpt), parseResult.GetValue(formatOpt)!, parseResult.GetValue(decompressOpt));

            var checksumAlgorithms = checksumOptions.Where(c => parseResult.GetValue(checksumOptions[c.Key])).Select(c => c.Key).ToList();

            var options = new CommandLineOptions(
                InputOutputPairs: pairs,
                OutputPath: parseResult.GetValue(outputPathOpt),
                Threads: parseResult.GetValue(threadsOpt),
                BlockSize: parseResult.GetValue(blockOpt),
                Format: parseResult.GetValue(formatOpt)!,
                Quiet: parseResult.GetValue(quietOpt),
                Checksum: checksumAlgorithms.Count != 0,
                ChecksumAlgorithms: checksumAlgorithms,
                Measure: parseResult.GetValue(measureOpt),
                Fast: parseResult.GetValue(fastOpt),
                Decompress: parseResult.GetValue(decompressOpt),
                Enabled: enabled,
                Only: only,
                Disabled: disabled,
                CompressionLevel: parseResult.GetValue(levelOpt),
                OrigCost: parseResult.GetValue(origCostOpt));

            await RunAsync(options, ct);
        });

        await root.Parse(args).InvokeAsync();
        return;
    }

    private static async Task<int> RunAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        if (options.Checksum)
        {
            await ChecksumAsync(options, cancellationToken);
            return 0;
        }

        if (options.Decompress)
        {
            await DecompressAsync(options, cancellationToken);
            return 0;
        }

        await CompressAsync(options, cancellationToken);

        return 0;
    }

    private static async Task CompressAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        var compressionOptions = CreateOptions(options);
        foreach (var (input, output) in options.InputOutputPairs)
        {
            await CompressIsoAsync(input, output, compressionOptions, options, cancellationToken);
        }
    }

    private static int GetStreamBufferSize(CommandLineOptions o) => 1024 * 64 * (o.Threads ?? Environment.ProcessorCount);

    private static async Task<IInput> OpenInput(FileInfo file, CommandLineOptions o, CancellationToken cancellationToken, FileOptions fileOptions = FileOptions.Asynchronous | FileOptions.SequentialScan)
    {
        var factory = new InputFactoryBuilder()
            .AddFormat<CisoInputFormat>()
            .AddFormat<ZisoInputFormat>()
            .AddFormat<ChdInputFormat>().Build();
        var streamOptions = new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = fileOptions,
            BufferSize = GetStreamBufferSize(o),
        };

        var input = await factory.CreateAsync(new FileInputSource(file.FullName, streamOptions), cancellationToken);

        return input;
    }

    private static Stream OpenStream(FileInfo file, CommandLineOptions o, FileOptions fileOptions = FileOptions.Asynchronous | FileOptions.SequentialScan)
    {
        var fileStream = new FileStream(file.FullName, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = fileOptions,
            BufferSize = GetStreamBufferSize(o),
        });

        return fileStream;
    }

    private static Stream CreateOutput(FileInfo file, CommandLineOptions o) =>
        o.Measure ? new MeasureStream() : File.Create(file.FullName, GetStreamBufferSize(o));

    private static async Task ChecksumAsync(CommandLineOptions commandLineOptions, CancellationToken cancellationToken)
    {
        var options = CreateChecksumOptions(commandLineOptions);

        foreach (var item in commandLineOptions.InputOutputPairs)
        {
            await using var input = await OpenInput(item.Input, commandLineOptions, cancellationToken);

            var reporter = commandLineOptions.Quiet ? null : new ChecksumReporter(item.Input.Name);

            var crc = await Checksum.ComputeChecksumAsync(input, options, reporter?.Progress, cancellationToken);

            if (reporter != null)
            {
                await reporter.CompleteAsync(_ => string.Join(", ", crc.Results.Select(c => $"{c.Key}: {c.Value}")));
            }
        }
    }

    private static ChecksumOptions CreateChecksumOptions(CommandLineOptions commandLineOptions)
    {
        var builder = new ChecksumOptionsBuilder()
            .WithWorkerCount(commandLineOptions.Threads ?? Environment.ProcessorCount);

        foreach (var item in commandLineOptions.ChecksumAlgorithms)
        {
            Checksums[item].Add(builder);
        }

        return builder.Build();
    }

    private static async Task DecompressAsync(CommandLineOptions commandLineOptions, CancellationToken cancellationToken)
    {
        var decompressionOptions = new DecompressionOptions { WorkerCount = commandLineOptions.Threads };

        foreach (var item in commandLineOptions.InputOutputPairs)
        {
            await using var input = OpenStream(item.Input, commandLineOptions);
            await using var output = CreateOutput(item.Output, commandLineOptions);
            var reporter = commandLineOptions.Quiet ? null : new DecompressionReporter(item.Input.Name);

            await IsoDecompressor.DecompressAsync(input, input.Length, output, decompressionOptions, reporter?.Progress, cancellationToken);

            if (reporter != null)
            {
                await reporter.CompleteAsync(p => $"{p.TotalBytes} -> {p.CurrentSize} byte ({p.Ratio:F1}%)");
            }
        }
    }

    private static async Task RunCompressionAsync(
        FileInfo input,
        FileInfo output,
        CommandLineOptions commandLineOptions,
        Func<Stream, IProgress<CompressionProgress>?, Task> compressAsync,
        Func<CompressionProgress, string>? summary = null)
    {
        await using Stream outputStream = commandLineOptions.Measure
            ? new MeasureStream()
            : CreateOutput(output, commandLineOptions);

        var reporter = commandLineOptions.Quiet ? null : new CompressionProgressReporter(input.Name);

        await compressAsync(outputStream, reporter?.Progress);

        if (reporter != null)
        {
            await reporter.CompleteAsync(summary ?? (p => $"{p.TotalBytes} -> {p.CurrentSize} byte ({p.Ratio:F1}%)"));
        }
    }

    private static async Task CompressIsoAsync(FileInfo input, FileInfo output, CompressorOptions options, CommandLineOptions commandLineOptions, CancellationToken cancellationToken)
    {
        await using var inputStream = await OpenInput(input, commandLineOptions, cancellationToken);
        await CompressIsoStreamAsync(inputStream, input, output, options, commandLineOptions, cancellationToken);
    }

    private static Task CompressIsoStreamAsync(IInput inputStream, FileInfo input, FileInfo output, CompressorOptions options, CommandLineOptions commandLineOptions, CancellationToken cancellationToken)
    {
        Func<CompressionProgress, string>? summary = null;

        if (inputStream.Info.IsCompressed)
        {
            summary = p => $"{input.Length} -> {p.TotalBytes} -> {p.CurrentSize} byte ({(double)input.Length / p.TotalBytes * 100:F1}%) -> (100%) -> ({p.Ratio:F1}%)";
        }

        return RunCompressionAsync(
            input,
            output,
            commandLineOptions,
            (outputStream, progress) => IsoCompressor.CompressAsync(inputStream, outputStream, options, progress, cancellationToken),
            summary);
    }

    private static CompressorOptions CreateOptions(CommandLineOptions o)
    {
        var compressionFormat = o.Format switch
        {
            "cso" => IsoCompressionFormat.CSO,
            "cso1" => IsoCompressionFormat.CSO,
            "zso" => IsoCompressionFormat.ZSO,
            _ => throw new NotSupportedException($"Format {o.Format} is not supported"),
        };

        var optionsBuilder = CompressorOptionsBuilder.Create(compressionFormat)
            .WithCompressionLevel(o.CompressionLevel);

        if (o.Threads.HasValue)
        {
            optionsBuilder.WithWorkerCount(o.Threads.Value);
        }

        if (o.BlockSize.HasValue)
        {
            optionsBuilder.WithBlockSize(o.BlockSize.Value);
        }

        foreach (var name in o.Enabled)
        {
            Methods[name].Add(optionsBuilder);
        }

        if (o.Only.Count > 0)
        {
            optionsBuilder.ClearCompressors();
            foreach (var name in o.Only)
            {
                Methods[name].Add(optionsBuilder);
            }
        }

        foreach (var name in o.Disabled)
        {
            Methods[name].Remove(optionsBuilder);
        }

        if (o.Fast)
        {
            optionsBuilder.ClearCompressors().AddSharpCompressDefault();
        }

        if (o.OrigCost.HasValue)
        {
            optionsBuilder.WithStoredUncompressedThresholdPercent(o.OrigCost.Value);
        }

        return optionsBuilder.Build();
    }

    private static (FileInfo Input, FileInfo Output)[] PairFiles(FileInfo[] inputs, FileInfo[] outputs, DirectoryInfo? outputPath, string format, bool decompress)
    {
        var ext = decompress
            ? ".iso"
            : format switch { "cso2" => ".cso", "zso" => ".zso", "dax" => ".dax", _ => ".cso", };

        var pairs = new (FileInfo, FileInfo)[inputs.Length];
        for (int i = 0; i < inputs.Length; i++)
        {
            if (i < outputs.Length)
            {
                pairs[i] = (inputs[i], outputs[i]);
                continue;
            }

            var baseName = Path.GetFileNameWithoutExtension(inputs[i].Name);
            var dir = outputPath?.FullName
                      ?? inputs[i].DirectoryName
                      ?? Directory.GetCurrentDirectory();
            pairs[i] = (inputs[i], new FileInfo(Path.Combine(dir, baseName + ext)));
        }

        return pairs;
    }

    private record CommandLineOptions(
        IEnumerable<(FileInfo Input,
        FileInfo Output)> InputOutputPairs,
        DirectoryInfo? OutputPath,
        int? Threads,
        uint? BlockSize,
        string Format,
        bool Quiet,
        bool Checksum,
        IReadOnlyList<string> ChecksumAlgorithms,
        bool Measure,
        bool Fast,
        bool Decompress,
        IReadOnlyList<string> Enabled,
        IReadOnlyList<string> Only,
        IReadOnlyList<string> Disabled,
        int CompressionLevel,
        int? OrigCost);
}
