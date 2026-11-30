using System.Threading.Channels;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The runners' <c>IProgress&lt;RunSample&gt;</c>: writes synchronously into a bounded channel (G5: never
/// <c>Progress&lt;T&gt;</c>, which posts to a captured context). Samples are never dropped; a full channel (which the
/// ≤ 1-per-second-per-kind producers never reach) makes the reporting thread wait.
/// </summary>
internal sealed class ChannelProgress : IProgress<RunSample>
{
    private const int Capacity = 1_024;

    private readonly Channel<RunSample> _channel = Channel.CreateBounded<RunSample>(new BoundedChannelOptions(Capacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
    });

    public ChannelReader<RunSample> Reader => _channel.Reader;

    public void Report(RunSample value)
    {
        ArgumentNullException.ThrowIfNull(value);
        while (!_channel.Writer.TryWrite(value))
        {
            // Back-pressure only. False = the channel is completed: the run is over and a late report has nowhere to go.
            if (!_channel.Writer.WaitToWriteAsync().AsTask().GetAwaiter().GetResult())
            {
                return;
            }
        }
    }

    public void Complete() => _channel.Writer.TryComplete();
}
