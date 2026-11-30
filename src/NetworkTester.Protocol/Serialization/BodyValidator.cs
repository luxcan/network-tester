using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Protocol.Serialization;

/// <summary>
/// Structural limits of every body (PRP 06 § 5 table): sizes of binary fields, string lengths, list counts, port
/// and version ranges. Each violation is an <see cref="InvalidDataException"/> whose message is the JSON field
/// name. Semantic limits (rates, durations, link speed) belong to <c>LimitPolicy</c> (PRP 02), not here.
/// </summary>
internal static class BodyValidator
{
    public const int MaxShortText = 256;
    public const int MaxLongText = 1_024;
    public const int MaxFeatureStrings = 64;
    public const int MaxGrantReasons = 16;
    public const int MaxBadges = 32;
    public const int MaxStreams = 16;
    public const int NonceLength = 16;
    public const int CPacePointLength = 32;
    public const int CPaceTagLength = 64;
    public const int MaxAssociatedDataLength = 64;
    public const int MaxCertificateDerLength = 8_192;
    public const int MaxVarintBytes = 10;
    public const int MaxUtcOffsetMinutes = 24 * 60;

    /// <summary>The largest run time a <see cref="TimeSpan"/> can hold, in whole milliseconds.</summary>
    public static readonly long MaxStoppedAtMs = (long)TimeSpan.MaxValue.TotalMilliseconds;

    public static int MaxBitmapBytes { get; } = ResultEncoding.BitmapLength(ResultBody.MaxProbesPerChunk);

    public static int MaxReceiveTimesBytes { get; } = MaxVarintBytes * ResultBody.MaxProbesPerChunk;

    public static void Validate<T>(T body)
    {
        switch (body)
        {
            case HelloBody b: Hello(b); break;
            case HelloAckBody b: HelloAck(b); break;
            case TestRequestBody b: Person(b.RequestedBy.UserName, b.RequestedBy.DeviceName); break;
            case TestAcceptBody b: TestAccept(b); break;
            case TestRejectBody b: TestReject(b); break;
            case ProgressBody b: Progress(b); break;
            case StopBody b: Stop(b); break;
            case ResultBody b: Result(b); break;
            case ResultAckBody b: Outcome(b.Outcome); break;
            case ErrorBody b: Error(b); break;
            case AddressAnnounceBody b: Text(b.Address, "address", MaxShortText, required: true); break;
            case PeerStatusBody b: PeerStatus(b); break;
            case ReachabilityRequestBody b: Ports(b.ControlPort, b.DataPort); break;
            case MonitoringMinuteBody b: MonitoringMinute(b); break;
            case PairStartBody b: PairStart(b); break;
            case PairChallengeBody b: PairChallenge(b); break;
            case PairConfirmBody b: Bytes(b.TagA, "tagA", CPaceTagLength, CPaceTagLength); break;
            case PairIdentityBody b: PairIdentity(b); break;
            case PairResultBody b: Text(b.ObservedSourceAddress, "observedSourceAddress", MaxShortText, required: false); break;
            default: break;
        }
    }

    private static void Hello(HelloBody b)
    {
        AtLeast(b.MinVersion, 1, "minVersion");
        if (b.MaxVersion < b.MinVersion)
        {
            throw new InvalidDataException("maxVersion");
        }

        Identity(b.AppVersion, b.DeviceName, b.Hostname, b.Nonce, b.StopwatchFrequency, b.OsBuild, b.OsFeatures, b.Capabilities);
        Text(b.UserName, "userName", MaxShortText, required: false);
        Text(b.AdvertisedAddress, "advertisedAddress", MaxShortText, required: false);
        Ports(b.ControlPort, b.DataPort);
        UtcOffset(b.UtcOffsetMinutes);
    }

    private static void HelloAck(HelloAckBody b)
    {
        AtLeast(b.ChosenVersion, 1, "chosenVersion");
        Identity(b.AppVersion, b.DeviceName, b.Hostname, b.Nonce, b.StopwatchFrequency, b.OsBuild, b.OsFeatures, b.Capabilities);
        Text(b.ObservedSourceAddress, "observedSourceAddress", MaxShortText, required: false);
        Clock(b.Clock);
        UtcOffset(b.UtcOffsetMinutes);
    }

    private static void Identity(
        string appVersion, string deviceName, string hostname, byte[] nonce, long stopwatchFrequency, string osBuild,
        IReadOnlyList<string> osFeatures, IReadOnlyList<string> capabilities)
    {
        Text(appVersion, "appVersion", MaxShortText, required: true);
        Text(deviceName, "deviceName", MaxShortText, required: true);
        Text(hostname, "hostname", MaxShortText, required: true);
        Bytes(nonce, "nonce", NonceLength, NonceLength);
        AtLeast(stopwatchFrequency, 1, "stopwatchFrequency");
        Text(osBuild, "osBuild", MaxShortText, required: false);
        Strings(osFeatures, "osFeatures", MaxFeatureStrings, MaxShortText);
        Strings(capabilities, "capabilities", MaxFeatureStrings, MaxShortText);
    }

    private static void TestAccept(TestAcceptBody b)
    {
        var preflight = b.SessionToken.Length == 0;
        Bytes(b.SessionToken, "sessionToken", preflight ? 0 : SessionToken.Length, SessionToken.Length);
        Bytes(b.MacKey, "macKey", preflight ? 0 : ProbeMac.KeyLength, preflight ? 0 : ProbeMac.KeyLength);

        Strings(b.GrantReasons, "grantReasons", MaxGrantReasons, MaxLongText);
        AtLeast(b.ExpiresAfterMs, 0, "expiresAfterMs");
        if (b.DataPort is { } dataPort)
        {
            Port(dataPort, "dataPort");
        }
    }

    private static void TestReject(TestRejectBody b)
    {
        Text(b.Detail, "detail", MaxLongText, required: false);
        Busy(b.Busy);
    }

    private static void Progress(ProgressBody b)
    {
        AtLeast(b.Second, 0, "second");
        if (b.Responder is { } r)
        {
            AtLeast(r.Received, 0, "received");
            AtLeast(r.Duplicates, 0, "duplicates");
            AtLeast(r.DroppedBadMac, 0, "droppedBadMac");
            AtLeast(r.DroppedRateLimited, 0, "droppedRateLimited");
        }

        Host(b.Host);
        if (b.Throughput is { } t)
        {
            AtLeast(t.ReceivedBytes, 0, "receivedBytes");
            Count(t.StreamBytes.Count, MaxStreams, "streamBytes");
            foreach (var bytes in t.StreamBytes)
            {
                AtLeast(bytes, 0, "streamBytes");
            }
        }

        if (b.Mtu is { } m)
        {
            AtLeast(m.SizeBytes, 0, "sizeBytes");
        }
    }

    private static void Stop(StopBody b)
    {
        Text(b.AtDevice, "atDevice", MaxShortText, required: true);
        Text(b.By, "by", MaxShortText, required: false);
    }

    private static void Result(ResultBody b)
    {
        var responder = b.Responder;
        AtLeast(responder.Received, 0, "received");
        Bytes(responder.ReceivedBitmap, "receivedBitmap", 0, MaxBitmapBytes);
        Bytes(responder.ReceiveTimesNs, "receiveTimesNs", 0, MaxReceiveTimesBytes);
        foreach (var badge in Items(b.Badges, "badges", MaxBadges))
        {
            Text(badge.Kind, "kind", MaxShortText, required: true);
            Text(badge.Text, "text", MaxLongText, required: false);
            if (!Enum.IsDefined(badge.Level))
            {
                throw new InvalidDataException("level");
            }
        }

        if (b.TcpStreams is { } streams)
        {
            foreach (var stream in Items(streams, "tcpStreams", MaxStreams))
            {
                Text(stream.CongestionControl, "congestionControl", MaxShortText, required: false);
            }
        }

        Host(b.HostSummary);
        if (b.Chunk is { } chunk)
        {
            AtLeast(chunk, 0, "chunk");
        }
    }

    /// <summary>Counts that fit one minute of probes; the histogram is decoded (and refused) by the receiver.</summary>
    private static void MonitoringMinute(MonitoringMinuteBody b)
    {
        AtLeast(b.Sent, 0, "sent");
        AtLeast(b.Received, 0, "received");
        AtMost(b.Received, b.Sent, "received");
        AtMost(b.Sent, int.MaxValue, "sent");
        if (b.LostForward is { } forward)
        {
            AtLeast(forward, 0, "lostForward");
            AtMost(forward, b.Sent - b.Received, "lostForward");
        }

        if (b.LostReverse is { } reverse)
        {
            AtLeast(reverse, 0, "lostReverse");
            AtMost(reverse, b.Sent - b.Received - (b.LostForward ?? 0), "lostReverse");
        }

        if (b.MinUs is { } minUs)
        {
            AtLeast(minUs, 0, "minUs");
        }

        if (b.JitterMeanUs is { } jitter)
        {
            AtLeast(jitter, 0, "jitterMeanUs");
        }

        Bytes(b.Histogram, "histogram", 1, MonitoringMinuteBody.MaxHistogramBytes);
        AtLeast(b.LongestGapMs, 0, "longestGapMs");
        AtMost(b.LongestGapMs, int.MaxValue, "longestGapMs");
        AtLeast(b.RatePps, 1, "ratePps");
        AtMost(b.RatePps, 1_000, "ratePps");
        Text(b.Label, "label", MaxShortText, required: false);
    }

    private static void Outcome(OutcomeDto o)
    {
        Text(o.Reason, "reason", MaxLongText, required: false);
        Text(o.StoppedBy, "stoppedBy", MaxShortText, required: false);
        if (o.StoppedAtMs is { } stoppedAt)
        {
            AtLeast(stoppedAt, 0, "stoppedAtMs");
            AtMost(stoppedAt, MaxStoppedAtMs, "stoppedAtMs");
        }
    }

    private static void Error(ErrorBody b)
    {
        Text(b.Code, "code", MaxShortText, required: true);
        Text(b.Detail, "detail", MaxLongText, required: false);
        if (b.TriesLeft is { } tries)
        {
            AtLeast(tries, 0, "triesLeft");
        }
    }

    private static void PeerStatus(PeerStatusBody b)
    {
        Clock(b.Clock);
        Text(b.AppVersion, "appVersion", MaxShortText, required: true);
        Busy(b.Busy);
    }

    private static void PairStart(PairStartBody b)
    {
        Bytes(b.Ya, "ya", CPacePointLength, CPacePointLength);
        Bytes(b.AdA, "adA", 1, MaxAssociatedDataLength);
    }

    private static void PairChallenge(PairChallengeBody b)
    {
        Bytes(b.Yb, "yb", CPacePointLength, CPacePointLength);
        Bytes(b.AdB, "adB", 1, MaxAssociatedDataLength);
        Bytes(b.TagB, "tagB", CPaceTagLength, CPaceTagLength);
    }

    private static void PairIdentity(PairIdentityBody b)
    {
        Text(b.DeviceName, "deviceName", MaxShortText, required: true);
        Text(b.Hostname, "hostname", MaxShortText, required: true);
        Text(b.AppVersion, "appVersion", MaxShortText, required: true);
        Text(b.AdvertisedAddress, "advertisedAddress", MaxShortText, required: false);
        Ports(b.ControlPort, b.DataPort);
        Bytes(b.CertificateDer, "certificateDer", 1, MaxCertificateDerLength);
    }

    private static void Clock(ClockStatusDto clock)
    {
        Text(clock.Reason, "reason", MaxLongText, required: false);
        Finite(clock.BoundMs, "boundMs");
        Finite(clock.OwnOffsetMs, "ownOffsetMs");
        Finite(clock.OwnBoundMs, "ownBoundMs");
    }

    private static void Busy(BusyInfoDto? busy)
    {
        if (busy is not null)
        {
            Person(busy.UserName, busy.FromDevice);
        }
    }

    private static void Person(string userName, string deviceName)
    {
        Text(userName, "userName", MaxShortText, required: true);
        Text(deviceName, "deviceName", MaxShortText, required: true);
    }

    private static void Host(HostMetricsDto? host)
    {
        if (host is not null)
        {
            Text(host.NicName, "nicName", MaxShortText, required: false);
            Text(host.ClockText, "clockText", MaxShortText, required: false);
            Finite(host.CpuTotalPct, "cpuTotalPct");
            Finite(host.BusiestCorePct, "busiestCorePct");
            Finite(host.OwnCpuPct, "ownCpuPct");
            Finite(host.TcpRetransmitPct, "tcpRetransmitPct");
        }
    }

    private static void Ports(int controlPort, int dataPort)
    {
        Port(controlPort, "controlPort");
        Port(dataPort, "dataPort");
    }

    private static void Port(int port, string field)
    {
        if (port is < 1 or > 65_535)
        {
            throw new InvalidDataException(field);
        }
    }

    private static void UtcOffset(int? minutes)
    {
        if (minutes is { } m && Math.Abs(m) > MaxUtcOffsetMinutes)
        {
            throw new InvalidDataException("utcOffsetMinutes");
        }
    }

    private static void AtLeast(long value, long minimum, string field)
    {
        if (value < minimum)
        {
            throw new InvalidDataException(field);
        }
    }

    private static void AtMost(long value, long maximum, string field)
    {
        if (value > maximum)
        {
            throw new InvalidDataException(field);
        }
    }

    private static void Count(int count, int maximum, string field)
    {
        if (count > maximum)
        {
            throw new InvalidDataException(field);
        }
    }

    /// <summary>NaN and infinities have no JSON form (STJ throws <see cref="ArgumentException"/> on write).</summary>
    private static void Finite(double? value, string field)
    {
        if (value is { } v && !double.IsFinite(v))
        {
            throw new InvalidDataException(field);
        }
    }

    /// <summary>The count limit, plus no <c>null</c> element: nullable annotations do not reach collection elements on read.</summary>
    private static IReadOnlyList<T> Items<T>(IReadOnlyList<T> values, string field, int maxCount)
        where T : class
    {
        Count(values.Count, maxCount, field);
        foreach (var value in values)
        {
            if (value is null)
            {
                throw new InvalidDataException(field);
            }
        }

        return values;
    }

    private static void Bytes(byte[] value, string field, int minimum, int maximum)
    {
        if (value.Length < minimum || value.Length > maximum)
        {
            throw new InvalidDataException(field);
        }
    }

    private static void Strings(IReadOnlyList<string> values, string field, int maxCount, int maxLength)
    {
        Count(values.Count, maxCount, field);
        foreach (var value in values)
        {
            Text(value, field, maxLength, required: true);
        }
    }

    private static void Text(string? value, string field, int maxLength, bool required)
    {
        if (value is null)
        {
            if (required)
            {
                throw new InvalidDataException(field);
            }

            return;
        }

        if ((required && value.Length == 0) || value.Length > maxLength)
        {
            throw new InvalidDataException(field);
        }
    }
}
