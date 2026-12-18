namespace SharpCSO.Tests.Input;

using SharpCSO.Input;

public sealed class InputFactoryBuilderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static FakeSource Source() => new(new byte[2048]);

    [Fact]
    public void AddFormat_Null_Throws()
        => Assert.Throws<ArgumentNullException>(() => new InputFactoryBuilder().AddFormat(null!));

    [Fact]
    public void Build_DuplicateNames_Throws()
    {
        var builder = new InputFactoryBuilder()
            .AddFormat(new FakeFormat("Same"))
            .AddFormat(new FakeFormat("same"));                 // names are case-insensitive

        Assert.Throws<InvalidOperationException>(builder.Build);
    }

    [Fact]
    public async Task PrependFormat_TakesPriority()
    {
        var added = new FakeFormat("Added");
        var prepended = new FakeFormat("Prepended");

        var factory = new InputFactoryBuilder().AddFormat(added).PrependFormat(prepended).Build();

        Assert.Same(prepended.Result, await factory.CreateAsync(Source(), Ct));
    }

    [Fact]
    public async Task ReplaceFormat_SwapsInPlace_KeepingPriority()
    {
        var original = new FakeFormat("A");
        var replacement = new FakeFormat("a");                  // same name, different case
        var later = new FakeFormat("B");

        var factory = new InputFactoryBuilder().AddFormat(original).AddFormat(later).ReplaceFormat(replacement).Build();

        Assert.Same(replacement.Result, await factory.CreateAsync(Source(), Ct));
        Assert.Equal(0, original.OpenCalls);
    }

    [Fact]
    public async Task RemoveFormat_RemovesByName()
    {
        var removed = new FakeFormat("Gone");
        var kept = new FakeFormat("Kept");

        var factory = new InputFactoryBuilder().AddFormat(removed).AddFormat(kept).RemoveFormat("gone").Build();

        Assert.Same(kept.Result, await factory.CreateAsync(Source(), Ct));
    }

    [Fact]
    public async Task BuiltFactory_IsNotAffectedByLaterBuilderChanges()
    {
        var builder = new InputFactoryBuilder().AddFormat(new FakeFormat("A", match: _ => false));
        var factory = builder.Build();

        builder.PrependFormat(new FakeFormat("Late"));          // must not leak into the factory that was already built

        await using var input = await factory.CreateAsync(Source(), Ct);
        Assert.Equal("ISO", input.Info.Format);
    }
}
