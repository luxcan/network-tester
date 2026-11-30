namespace NetworkTester.Spike.Proofs;

/// <summary>
/// Prints the steps only a person may do (UAC, a second Windows user, answering the firewall prompt) and waits for
/// Enter. With no console attached (redirected input, an agent) it returns false and the proof records "not run".
/// </summary>
internal static class HumanStep
{
    public static bool Ask(string title, params string[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        Console.WriteLine();
        Console.WriteLine($"  >>> {title}");
        for (var i = 0; i < steps.Length; i++)
        {
            Console.WriteLine($"  {i + 1}. {steps[i]}");
        }

        if (Console.IsInputRedirected)
        {
            Console.WriteLine("  (no interactive console: these steps need a person at this PC; nothing was done)");
            return false;
        }

        Console.WriteLine("  Press Enter when done (or Ctrl+C to stop).");
        Console.ReadLine();
        return true;
    }
}
