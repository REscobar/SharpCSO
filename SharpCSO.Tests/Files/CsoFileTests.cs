namespace SharpCSO.Tests.Files;

using System.Buffers.Binary;
using SharpCSO.Files;
using Xunit;

public sealed class CsoFileTests : CsoTestBase
{
    public static TheoryData<string, int, byte> Shapes => new()
    {
        { "CISO", 2048, 0 }, { "CISO", 4096, 0 }, { "CISO", 2048, 2 }, { "CISO", 8192, 3 },
        { "ZISO", 2048, 0 }, { "ZISO", 4096, 2 },
    };

    // ---- Opening ----------------------------------------------------------

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task OpenAsync_ParsesHeaderIndexAndLength(string magic, int blockSize, byte align)
    {
        var image = Image(magic, blockSize, align);

        var cso = await OpenAsync(image);

        Assert.Equal(image.Iso.Length, cso.Length);
        Assert.Equal((long)image.Iso.Length, (long)cso.Header.TotalBytes);
        Assert.Equal((long)blockSize, (long)cso.Header.BlockSize);
        Assert.Equal((int)align, (int)cso.Header.Align);
        Assert.Equal(image.Index, cso.Index);                                   // exact index, including plain flags and the sentinel
    }

    [Fact]
    public async Task OpenAsync_MissingFile_Throws()
        => await Assert.ThrowsAsync<FileNotFoundException>(
            () => CsoFile.OpenAsync(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid():N}.cso"), cancellationToken: Ct));

    public static TheoryData<string> BrokenFiles => new() { "empty", "short-header", "wrong-magic", "truncated-index", "zero-block-size" };

    private static byte[] Break(string kind, CsoImage valid)
    {
        var bytes = valid.File.ToArray();
        switch (kind)
        {
            case "empty": return [];
            case "short-header": return bytes[..10];
            case "wrong-magic": "XXXX"u8.CopyTo(bytes); return bytes;
            case "truncated-index": return bytes[..(24 + 8)];
            case "zero-block-size": BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 0); return bytes;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    [Theory]
    [MemberData(nameof(BrokenFiles))]
    public async Task OpenAsync_InvalidFile_Throws(string kind)
    {
        var path = Write(Break(kind, Image()));

        await Assert.ThrowsAnyAsync<Exception>(() => CsoFile.OpenAsync(path, cancellationToken: Ct));
    }

    // GAP: OpenAsync constructs the FileStream before InitAsync and never disposes it when initialisation throws.
    [Theory]
    [MemberData(nameof(BrokenFiles))]
    public async Task OpenAsync_InvalidFile_DoesNotLeakTheFileHandle(string kind)
    {
        var path = Write(Break(kind, Image()));

        await Record.ExceptionAsync(() => CsoFile.OpenAsync(path, cancellationToken: Ct));

        Assertions.AssertReleased(path);
    }

    [Fact]
    public async Task OpenAsync_PreCancelledToken_Throws_AndDoesNotLeakTheFileHandle()
    {
        var path = Write(Image().File);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CsoFile.OpenAsync(path, cancellationToken: cts.Token));

        Assertions.AssertReleased(path);
    }

    // GAP: no validation, so 0 fails later with IndexOutOfRangeException and a negative size throws OverflowException.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task OpenAsync_NonPositiveCacheSize_ThrowsArgumentOutOfRange(int lru)
    {
        var path = Write(Image().File);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CsoFile.OpenAsync(path, lruBlockCacheSize: lru, cancellationToken: Ct));
    }

    // GAP: without FileOptions.Asynchronous every ReadAsync is synchronous I/O on a thread-pool thread.
    [Fact]
    public async Task OpenAsync_UsesAsynchronousFileIo()
    {
        var cso = await OpenAsync(Image());

        Assert.True(cso.InnerStream.IsAsync);
    }

    // ---- Block reads ------------------------------------------------------

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task ReadBlockAsync_ReturnsEveryBlock_PlainAndCompressed(string magic, int blockSize, byte align)
    {
        var image = Image(magic, blockSize, align);
        var cso = await OpenAsync(image);

        for (int b = 0; b < image.BlockCount; b++)
        {
            var block = await cso.ReadBlockAsync(b, Ct);
            Assertions.SameBytes(image.Iso.AsSpan(b * blockSize, blockSize), block, $"{magic} block {b}");
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task ReadBlock_Sync_ReturnsEveryBlock(string magic, int blockSize, byte align)
    {
        var image = Image(magic, blockSize, align);
        var cso = await OpenAsync(image);

        for (int b = 0; b < image.BlockCount; b++)
            Assertions.SameBytes(image.Iso.AsSpan(b * blockSize, blockSize), cso.ReadBlock(b), $"{magic} block {b}");
    }

    [Fact]
    public async Task Image_Contains_BothPlainAndCompressedBlocks()           // guards the fixture: otherwise a codec path goes untested
    {
        var image = Image("CISO", 2048);

        Assert.Contains(image.Index.Take(image.BlockCount), e => (e & 0x8000_0000) != 0);
        Assert.Contains(image.Index.Take(image.BlockCount), e => (e & 0x8000_0000) == 0);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ReadBlock_ReturnsACopy_CallerMutationDoesNotReachTheCache()
    {
        var image = Image();
        var cso = await OpenAsync(image);

        var first = await cso.ReadBlockAsync(1, Ct);
        Array.Fill(first, (byte)0xFF);
        var second = await cso.ReadBlockAsync(1, Ct);                           // cache hit

        Assertions.SameBytes(image.Iso.AsSpan(1 * image.BlockSize, image.BlockSize), second, "block 1 after mutation");
    }

    [Fact]
    public async Task ReadBlock_ResultsSurviveEvictionOfTheirCacheSlot()
    {
        var image = Image();
        var cso = await OpenAsync(image, lru: 1);

        var first = await cso.ReadBlockAsync(0, Ct);
        for (int b = 1; b < 10; b++) await cso.ReadBlockAsync(b, Ct);           // evicts and disposes block 0's pooled buffer

        Assertions.SameBytes(image.Iso.AsSpan(0, image.BlockSize), first, "block 0 after eviction");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(16)]
    public async Task ReadBlock_RandomOrder_IsCorrectUnderCachePressure(int lru)
    {
        var image = Image("CISO", 2048);
        var cso = await OpenAsync(image, lru);
        var rng = new Random(11);

        for (int i = 0; i < 500; i++)
        {
            int b = rng.Next(image.BlockCount);
            var block = i % 2 == 0 ? await cso.ReadBlockAsync(b, Ct) : cso.ReadBlock(b);   // async and sync share the cache
            Assertions.SameBytes(image.Iso.AsSpan(b * image.BlockSize, image.BlockSize), block, $"read {i}, block {b}, cache {lru}");
        }
    }

    // GAP: no range validation; the index lookup throws IndexOutOfRangeException instead.
    [Fact]
    public async Task ReadBlock_OutOfRange_ThrowsArgumentOutOfRange()
    {
        var image = Image();
        var cso = await OpenAsync(image);

        foreach (var block in new[] { -1, image.BlockCount, image.BlockCount + 10 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => cso.ReadBlock(block));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cso.ReadBlockAsync(block, Ct));
        }
    }

    [Fact]
    public async Task ReadBlockAsync_PreCancelledToken_Throws()
    {
        var cso = await OpenAsync(Image());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cso.ReadBlockAsync(0, cts.Token));
    }

    // ---- Sector reads -----------------------------------------------------

    // GAP (blockSize > 2048): the buffer is blockSize long and the slice starts at the in-block offset,
    // so the method returns a block-sized window that begins at the sector and runs past the block.
    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task ReadSectorAsync_ReturnsExactlyThatSector(string magic, int blockSize, byte align)
    {
        var image = Image(magic, blockSize, align);
        var cso = await OpenAsync(image);

        for (int s = 0; s < Sectors; s++)
        {
            var sector = await cso.ReadSectorAsync(s, Ct);

            Assert.True(sector.Length == 2048, $"{magic}/{blockSize}: sector {s} returned {sector.Length} bytes.");
            Assertions.SameBytes(image.Iso.AsSpan(s * 2048, 2048), sector, $"{magic}/{blockSize} sector {s}");
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task ReadSector_Sync_ReturnsExactlyThatSector(string magic, int blockSize, byte align)
    {
        var image = Image(magic, blockSize, align);
        var cso = await OpenAsync(image);

        for (int s = 0; s < Sectors; s++)
        {
            var sector = cso.ReadSector(s);

            Assert.True(sector.Length == 2048, $"{magic}/{blockSize}: sector {s} returned {sector.Length} bytes.");
            Assertions.SameBytes(image.Iso.AsSpan(s * 2048, 2048), sector, $"{magic}/{blockSize} sector {s}");
        }
    }

    // GAP: no range validation.
    [Fact]
    public async Task ReadSector_OutOfRange_ThrowsArgumentOutOfRange()
    {
        var cso = await OpenAsync(Image());

        foreach (var sector in new[] { -1, Sectors, Sectors + 100 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => cso.ReadSector(sector));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cso.ReadSectorAsync(sector, Ct));
        }
    }

    // ---- Disposal ---------------------------------------------------------

    [Fact]
    public async Task Dispose_ReleasesTheFile()
    {
        var (cso, path) = await OpenWithPathAsync(Image());

        cso.Dispose();

        Assertions.AssertReleased(path);
    }

    [Fact]
    public async Task DisposeAsync_ReleasesTheFile()
    {
        var (cso, path) = await OpenWithPathAsync(Image());

        await cso.DisposeAsync();

        Assertions.AssertReleased(path);
    }

    [Fact]
    public async Task Dispose_IsIdempotent_AcrossSyncAndAsync()
    {
        var cso = await OpenAsync(Image());

        cso.Dispose();
        cso.Dispose();
        await cso.DisposeAsync();
        await cso.DisposeAsync();
        cso.Dispose();
    }

    // GAP: after DisposeAsync the stream field is null, so reads fail with NullReferenceException.
    [Fact]
    public async Task ReadAfterDisposeAsync_ThrowsObjectDisposed()
    {
        var cso = await OpenAsync(Image());
        await cso.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => cso.ReadBlock(5));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => cso.ReadBlockAsync(5, Ct));
    }

    // GAP: a cache hit returns data without touching the (disposed) stream, so reads of cached blocks keep working.
    [Fact]
    public async Task ReadAfterDispose_ThrowsObjectDisposed_EvenForCachedBlocks()
    {
        var cso = await OpenAsync(Image());
        await cso.ReadBlockAsync(0, Ct);                                        // now cached
        cso.Dispose();

        Assert.Throws<ObjectDisposedException>(() => cso.ReadBlock(0));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => cso.ReadBlockAsync(0, Ct));
    }

    // ---- Opening streams --------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task OpenForwardOnlyStream_NonPositiveWorkerCount_Throws(int workers)
    {
        var cso = await OpenAsync(Image());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cso.OpenForwardOnlyStreamAsync(workers, cancellationToken: Ct));
    }

    [Fact]
    public async Task OpenForwardOnlyStream_DefaultWorkerCount_DeliversTheFile()
    {
        var image = Image("CISO", 4096);
        var cso = await OpenAsync(image);

        await using var stream = await cso.OpenForwardOnlyStreamAsync(cancellationToken: Ct);

        var result = await Assertions.ReadToEndAsync(stream, 8192, Ct);
        Assertions.SameBytes(image.Iso, result, "default workers");
    }

    [Fact]
    public async Task OpenRandomAccessStream_IsSeekable_AndForwardOnlyIsNot()
    {
        var cso = await OpenAsync(Image());

        await using var random = await cso.OpenRandomAccessStreamAsync(cancellationToken: Ct);
        await using var forward = await cso.OpenForwardOnlyStreamAsync(1, cancellationToken: Ct);

        Assert.True(random.CanSeek);
        Assert.False(forward.CanSeek);
    }
}
