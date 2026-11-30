using System.Text;

namespace NetworkTester.Engine.Platform;

/// <summary>What <see cref="IKeyStore.TryLoad"/> found (PRP 07 G7).</summary>
public abstract record KeyLoadResult
{
    private KeyLoadResult()
    {
    }

    /// <summary>The decrypted inner blob. The caller zeroes it after parsing; never printed.</summary>
    public sealed record Loaded(byte[] PlaintextBlob) : KeyLoadResult
    {
        protected override bool PrintMembers(StringBuilder builder)
        {
            builder.Append("PlaintextBlob = (redacted, ").Append(PlaintextBlob.Length).Append(" B)");
            return true;
        }
    }

    public sealed record Missing : KeyLoadResult;

    /// <summary>The magic is right but this Windows user on this PC cannot decrypt the blob.</summary>
    public sealed record NotForThisUser : KeyLoadResult;

    /// <summary>Too short, wrong magic or version, or an inner blob that does not parse. <see cref="Reason"/> never holds key bytes.</summary>
    public sealed record Corrupt(string Reason) : KeyLoadResult;
}
