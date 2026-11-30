using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Tests.Runs;

public sealed class LoadContextTests
{
    [Fact]
    public void MarkLoadedThenIdle_SpanRecordedWithDirection()
    {
        var load = new LoadContext();

        load.MarkLoaded(TestDirection.ResponderToInitiator, 2_000_000_000);
        var during = load.CurrentLoad;
        var openSpans = load.Spans.Count;
        load.MarkIdle(12_000_000_000);

        during.Should().Be(TestDirection.ResponderToInitiator);
        openSpans.Should().Be(0, "the open span is listed only once it is closed");
        load.CurrentLoad.Should().BeNull();
        load.Spans.Should().Equal(new LoadedSpan(2_000_000_000, 12_000_000_000, TestDirection.ResponderToInitiator));
    }
}
