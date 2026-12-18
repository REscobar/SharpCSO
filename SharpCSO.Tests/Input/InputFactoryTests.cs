namespace SharpCSO.Tests.Input;

using SharpCSO.Input;

public sealed class InputFactoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IInputFactory Build(params IInputFormat[] formats)
    {
        var builder = new InputFactoryBuilder();
        foreach (var format in formats) builder.AddFormat(format);
        return builder.Build();
    }

    private static byte[] Sectors(int count, byte firstByte = 0)
    {
        var bytes = new byte[count * 2048];
        if (bytes.Length > 0) bytes[0] = firstByte;
        return bytes;
    }

    // ---- Matching and priority -------------------------------------------

    [Fact]
    public async Task MatchingFormat_ReturnsTheInputItOpened()
    {
        var format = new FakeFormat("A", match: FakeFormat.FirstByte(1));
        var source = new FakeSource(Sectors(1, firstByte: 1));

        var input = await Build(format).CreateAsync(source, Ct);

        Assert.Same(format.Result, input);
        Assert.Equal(1, format.OpenCalls);
    }

    [Fact]
    public async Task FirstMatchingFormat_Wins_AndLaterFormatsAreNotOpened()
    {
        var first = new FakeFormat("First");
        var second = new FakeFormat("Second");

        var input = await Build(first, second).CreateAsync(new FakeSource(Sectors(1)), Ct);

        Assert.Same(first.Result, input);
        Assert.Equal(0, second.OpenCalls);
        Assert.Equal(0, second.IsMatchCalls);
    }

    [Fact]
    public async Task NonMatchingFormats_AreSkipped()
    {
        var a = new FakeFormat("A", match: FakeFormat.FirstByte(9));
        var b = new FakeFormat("B", match: FakeFormat.FirstByte(2));

        var input = await Build(a, b).CreateAsync(new FakeSource(Sectors(1, firstByte: 2)), Ct);

        Assert.Same(b.Result, input);
        Assert.Equal(0, a.CanOpenCalls);
        Assert.Equal(0, a.OpenCalls);
    }

    // ---- Header peeking ---------------------------------------------------

    [Fact]
    public async Task HeaderRead_IsSizedToTheLargestFormatHeader_AndDoneOnce()
    {
        var source = new FakeSource(Sectors(1));
        var factory = Build(
            new FakeFormat("Small", headerSize: 4, match: _ => false),
            new FakeFormat("Large", headerSize: 24, match: _ => false),
            new FakeFormat("Medium", headerSize: 8, match: _ => false));

        await factory.CreateAsync(source, Ct);

        Assert.Equal(1, source.HeaderCalls);
        Assert.Equal(24, source.LastHeaderRequest);
    }

    [Fact]
    public async Task IsMatch_ReceivesExactlyTheBytesThatWereRead()
    {
        var content = Sectors(1);
        for (int i = 0; i < 16; i++) content[i] = (byte)(i + 1);

        var format = new FakeFormat("A", headerSize: 8, match: _ => true);
        await Build(format, new FakeFormat("Wide", headerSize: 16, match: _ => false))
            .CreateAsync(new FakeSource(content), Ct);

        Assert.Equal(content[..16], format.LastHeader);        // the slice is the bytes read, not the whole pooled buffer
    }

    [Fact]
    public async Task SourceShorterThanFormatHeader_FormatIsNotConsulted_AndFallsBackToIso()
    {
        var format = new FakeFormat("Needs8", headerSize: 8);
        var source = new FakeSource([1, 2]) { Length = 2048 };

        var input = await Build(format).CreateAsync(source, Ct);

        Assert.Equal(0, format.IsMatchCalls);
        Assert.Equal("ISO", input.Info.Format);
    }

    // ---- CanOpenAsync / OpenAsync wiring ---------------------------------

    [Fact]
    public async Task MatchingFormatThatCannotOpen_ThrowsNamingTheFormat_AndNeverOpens()
    {
        var format = new FakeFormat("CHD", canOpen: false);

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            async () => await Build(format).CreateAsync(new FakeSource(Sectors(1)), Ct));

        Assert.Contains("CHD", ex.Message);
        Assert.Equal(0, format.OpenCalls);
    }

    [Fact]
    public async Task CanOpenAsync_IsOnlyAskedOfFormatsThatMatched()
    {
        var nonMatching = new FakeFormat("A", match: _ => false);
        var matching = new FakeFormat("B");

        await Build(nonMatching, matching).CreateAsync(new FakeSource(Sectors(1)), Ct);

        Assert.Equal(0, nonMatching.CanOpenCalls);
        Assert.Equal(1, matching.CanOpenCalls);
    }

    [Fact]
    public async Task OpenAsync_ReceivesTheSameSourceAndToken()
    {
        var format = new FakeFormat("A");
        var source = new FakeSource(Sectors(1));
        using var cts = new CancellationTokenSource();

        await Build(format).CreateAsync(source, cts.Token);

        Assert.Same(source, format.LastOpenSource);
        Assert.Equal(cts.Token, format.LastOpenToken);
    }

    [Fact]
    public async Task OpenAsyncFailure_PropagatesUnchanged()
    {
        var failure = new InvalidDataException("bad index");
        var format = new FakeFormat("A") { OpenBehavior = (_, _) => throw failure };

        var thrown = await Assert.ThrowsAsync<InvalidDataException>(
            async () => await Build(format).CreateAsync(new FakeSource(Sectors(1)), Ct));

        Assert.Same(failure, thrown);
    }

    // ---- Plain ISO fallback ----------------------------------------------

    [Fact]
    public async Task NoFormatMatches_FallsBackToPlainIso()
    {
        var source = new FakeSource(Sectors(2)) { Length = 4096 };

        await using var input = await Build(new FakeFormat("A", match: _ => false)).CreateAsync(source, Ct);

        Assert.Equal("ISO", input.Info.Format);
        Assert.Equal(4096, input.Info.UncompressedLength);
        Assert.Equal((long?)4096, input.Info.CompressedLength);
    }

    [Fact]
    public async Task NoFormatsRegistered_StillFallsBackToPlainIso()
    {
        await using var input = await Build().CreateAsync(new FakeSource(Sectors(1)), Ct);
        Assert.Equal("ISO", input.Info.Format);
    }

    [Fact]
    public async Task Fallback_UnknownLength_ThrowsWithoutOpeningTheStream()
    {
        var source = new FakeSource(Sectors(1)) { Length = null };

        await Assert.ThrowsAsync<NotSupportedException>(async () => await Build().CreateAsync(source, Ct));

        Assert.Equal(0, source.OpenCalls);                      // don't open what you can't use
    }

    [Fact]
    public async Task Fallback_InvalidLength_ThrowsAndDoesNotLeakTheStream()
    {
        var source = new FakeSource(new byte[10]);              // not a multiple of 2048

        await Assert.ThrowsAsync<ArgumentException>(async () => await Build().CreateAsync(source, Ct));

        Assert.All(source.OpenedStreams, s => Assert.True(s.WasDisposed, "stream leaked when StreamInput rejected the length"));
    }

    [Fact]
    public async Task Fallback_DisposingTheInputDisposesTheStream()
    {
        var source = new FakeSource(Sectors(1));
        var input = await Build().CreateAsync(source, Ct);

        await input.DisposeAsync();

        Assert.Single(source.OpenedStreams);
        Assert.True(source.OpenedStreams[0].WasDisposed);
    }

    // ---- Arguments, cancellation, reuse ----------------------------------

    [Fact]
    public async Task NullSource_Throws()
        => await Assert.ThrowsAsync<ArgumentNullException>(async () => await Build().CreateAsync(null!, Ct));

    [Fact]
    public async Task PreCancelledToken_Throws_AndNothingIsOpened()
    {
        var format = new FakeFormat("A");
        var source = new FakeSource(Sectors(1));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await Build(format).CreateAsync(source, cts.Token));

        Assert.Equal(0, format.OpenCalls);
        Assert.Equal(0, source.OpenCalls);
    }

    [Fact]
    public async Task Factory_IsReusableAndThreadSafe()
    {
        var a = new FakeFormat("A", match: FakeFormat.FirstByte(1));
        var b = new FakeFormat("B", match: FakeFormat.FirstByte(2));
        var factory = Build(a, b);

        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(i => Task.Run(async () =>
        {
            byte marker = (byte)(i % 2 + 1);
            var input = await factory.CreateAsync(new FakeSource(Sectors(1, marker)), Ct);
            return (marker, input);
        }, Ct)));

        Assert.All(results, r => Assert.Same(r.marker == 1 ? a.Result : b.Result, r.input));
        Assert.Equal(32, a.OpenCalls);
        Assert.Equal(32, b.OpenCalls);
    }
    [Fact]
    public void NullFormats_Throws()
        => Assert.Throws<ArgumentNullException>("formats", () => new InputFactory(null!));

    [Fact]
    public void NullElement_Throws()
        => Assert.Throws<ArgumentException>("formats", () => new InputFactory([new FakeFormat("A"), null!]));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonPositiveHeaderSize_ThrowsNamingTheFormat(int headerSize)
    {
        var ex = Assert.Throws<ArgumentException>("formats", () => new InputFactory([new FakeFormat("Broken", headerSize)]));
        Assert.Contains("Broken", ex.Message);
    }

    [Fact]
    public void NoFormats_IsValid()
        => Assert.NotNull(new InputFactory([]));

    [Fact]
    public async Task NoFormats_SkipsTheHeaderRead()
    {
        var source = new FakeSource(new byte[2048]);

        await using var input = await new InputFactory([]).CreateAsync(source, Ct);

        Assert.Equal(0, source.HeaderCalls);                   // nothing to detect, so nothing to peek
        Assert.Equal("ISO", input.Info.Format);
    }

    [Fact]
    public async Task Sequence_IsSnapshottedAtConstruction()
    {
        var formats = new List<IInputFormat>();
        var factory = new InputFactory(formats);

        formats.Add(new FakeFormat("Late"));                   // must not affect the factory

        await using var input = await factory.CreateAsync(new FakeSource(new byte[2048]), Ct);
        Assert.Equal("ISO", input.Info.Format);
    }

    [Fact]
    public void LazySequence_IsEnumeratedExactlyOnce()
    {
        int enumerations = 0;
        IEnumerable<IInputFormat> Lazy()
        {
            enumerations++;
            yield return new FakeFormat("A");
            yield return new FakeFormat("B", headerSize: 8);
        }

        _ = new InputFactory(Lazy());

        Assert.Equal(1, enumerations);
    }
}
