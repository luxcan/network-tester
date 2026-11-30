using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Support;

public sealed class AsyncAssertTests
{
    [Fact]
    public async Task CompletesAsync_TaskNeverCompletes_ThrowsTimeoutNamingCaller()
    {
        var never = new TaskCompletionSource<int>().Task;

        var act = () => AsyncAssert.CompletesAsync(never, TimeSpan.FromMilliseconds(50));

        (await act.Should().ThrowAsync<TimeoutException>())
            .WithMessage("*" + nameof(CompletesAsync_TaskNeverCompletes_ThrowsTimeoutNamingCaller) + "*");
    }

    [Fact]
    public async Task CompletesAsync_CompletedTask_ReturnsItsResult()
    {
        (await AsyncAssert.CompletesAsync(Task.FromResult(7))).Should().Be(7);
    }

    [Fact]
    public void DefaultTimeout_IsTenSeconds()
    {
        AsyncAssert.DefaultTimeout.Should().Be(TimeSpan.FromSeconds(10));
    }
}
