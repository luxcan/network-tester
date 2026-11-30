using System.Net;
using Microsoft.Extensions.Options;

namespace NetworkTester.Engine.Hosting;

/// <summary>Ports 1–65535 and different, a parseable interface address, positive log and disk sizes (the limits check themselves).</summary>
public sealed class EngineOptionsValidator : IValidateOptions<EngineOptions>
{
    private const int MaxPort = 65_535;

    public ValidateOptionsResult Validate(string? name, EngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.ControlPort is < 1 or > MaxPort)
        {
            failures.Add("The control port must be 1 to 65535.");
        }

        if (options.DataPort is < 1 or > MaxPort)
        {
            failures.Add("The data port must be 1 to 65535.");
        }

        if (options.ControlPort == options.DataPort)
        {
            failures.Add("The control and data ports must differ.");
        }

        if (options.InterfaceAddress is { } address && !IPAddress.TryParse(address, out _))
        {
            failures.Add("The interface address is not an IP address.");
        }

        if (options.LogMaxRows < 1)
        {
            failures.Add("The log row cap must be at least 1.");
        }

        if (options.DiskBudgetBytes < 1 || options.FreeFloorBytes < 0)
        {
            failures.Add("The disk budget must be positive and the free floor not negative.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
