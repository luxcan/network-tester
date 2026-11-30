using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// firewall-prompt (interactive): listen on a LAN address (TCP 47200 and 47201, UDP 47201) so Windows shows its
/// first-listen prompt (G7); the person answers it; then the rules Windows created for this exe are recorded.
/// Run it once per answer (Allow / Cancel / as a non-admin) and again after IT-style port rules were added.
/// </summary>
internal sealed class FirewallPromptProof : IProof
{
    private const int ListenSeconds = 60;

    public string Name => "firewall-prompt";

    public bool Interactive => true;

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var program = Environment.ProcessPath!;
        result.Measure("Rules for this exe before", Join(FirewallRules.ForProgram(program)));
        var address = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        if (address is null)
        {
            result.Decide(null, "Not run: no LAN IPv4 address is up.");
            return result;
        }

        if (!HumanStep.Ask(
            "firewall-prompt: Windows will ask about this program when it starts listening",
            "Use a FRESH copy of the published spike folder (a copy Windows has not seen), so the prompt appears.",
            $"After Enter, the spike listens for {ListenSeconds} s on TCP 47200/47201 and UDP 47201 on the LAN address.",
            "Answer the Windows Security prompt as this case needs: Allow, or Cancel, or run as a non-admin user.",
            "For the 'IT port rules' case, first add inbound port rules (no program) for TCP 47200-47201 and UDP 47201 as an admin."))
        {
            result.Decide(null, "Not run: needs a person to answer the firewall prompt.");
            return result;
        }

        using var control = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using var dataTcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using var dataUdp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        control.Bind(new IPEndPoint(address, 47200));
        dataTcp.Bind(new IPEndPoint(address, 47201));
        dataUdp.Bind(new IPEndPoint(address, 47201));
        control.Listen(1);
        dataTcp.Listen(1);
        Console.WriteLine($"  Listening for {ListenSeconds} s - answer the prompt now.");
        await Task.Delay(TimeSpan.FromSeconds(ListenSeconds), cancellationToken);

        var after = FirewallRules.ForProgram(program);
        result.Measure("Rules for this exe after", Join(after));
        result.Note("Record by hand whether the prompt was shown and which answer was given; the rule names Windows uses are the exe's FileDescription.");
        result.Decide(null, $"Recorded {after.Count} rule(s) for this exe (no pass bar). Delete them with the firewall-remove proof.");
        return result;
    }

    private static string Join(List<string> rules) => rules.Count == 0 ? "none" : string.Join(" | ", rules);
}
