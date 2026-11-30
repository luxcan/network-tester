using System.Text.RegularExpressions;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Pairing;

/// <summary>Codes, CPace values, tags and keys never reach the Logs table or an Activity row (P-7.6, CLAUDE.md § Security).</summary>
public sealed partial class PairingSecretsTests
{
    [Fact]
    public async Task PairingSecrets_NeverAppearInLogs()
    {
        var time = TestTimes.NewFakeTime();
        await using var server = await TestDevice.StartAsync("HQ", time);
        await using var client = await TestDevice.StartAsync("Branch-02", time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        var wrong = await client.PairWithAsync(server, code.Digits[..7] + (code.Digits[7] == '0' ? '1' : '0'));
        var outcome = await client.PairWithAsync(server, code.Digits);
        await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        wrong.Should().BeOfType<PairingOutcome.Failed>();
        outcome.Should().BeOfType<PairingOutcome.Succeeded>();
        var text = string.Join("\n", server.Logs.Lines.Concat(client.Logs.Lines)
            .Concat(server.Activity.Entries.Concat(client.Activity.Entries).Select(e => e.ToString())));
        text.Should().NotBeEmpty();
        text.Should().NotContain(code.Digits).And.NotContain(code.DisplayText);
        LongBase64().Matches(text).Select(m => m.Value).Should().BeEmpty("no share, tag, key or certificate is ever logged");
        LongHex().Matches(text).Select(m => m.Value).Should().BeEmpty("fingerprints appear in their short form only");
        server.Pairing.Window.ToString().Should().NotContain(code.Digits);
    }

    // 32 bytes of base64 = 43 characters before padding; nothing legitimate in a log line is that long and that shaped.
    [GeneratedRegex("[A-Za-z0-9+/]{40,}={0,2}", RegexOptions.CultureInvariant)]
    private static partial Regex LongBase64();

    [GeneratedRegex("[0-9A-Fa-f]{32,}", RegexOptions.CultureInvariant)]
    private static partial Regex LongHex();
}
