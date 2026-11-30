using System.Windows;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Tests.Support.Wpf;

namespace NetworkTester.App.Tests.Infrastructure;

/// <summary>The clipboard payload only: the real clipboard belongs to the user and is never touched by a test (Level 3 checks Win + V).</summary>
[Collection(WpfCollection.Name)]
public sealed class WpfClipboardServiceTests
{
    private static readonly string[] s_exclusionFormats =
    [
        WpfClipboardService.CanIncludeInClipboardHistory,
        WpfClipboardService.CanUploadToCloudClipboard,
        WpfClipboardService.ExcludeClipboardContentFromMonitorProcessing,
    ];

    [Fact]
    public async Task CreateDataObject_Sensitive_CarriesTextAndEveryExclusionFormatAsDwordZero()
    {
        var formats = await WpfThread.InvokeAsync(() =>
        {
            var data = WpfClipboardService.CreateDataObject("Address: hq.example.lan\r\nCode: 4829 1375", sensitive: true);
            return (Text: data.GetData(DataFormats.UnicodeText) as string,
                Values: s_exclusionFormats.Select(format => ((MemoryStream)data.GetData(format)!).ToArray()).ToList());
        });

        formats.Text.Should().Be("Address: hq.example.lan\r\nCode: 4829 1375");
        formats.Values.Should().HaveCount(3).And.OnlyContain(bytes => bytes.SequenceEqual(new byte[4]));
    }

    [Fact]
    public async Task CreateDataObject_Plain_HasNoExclusionFormat()
    {
        var present = await WpfThread.InvokeAsync(() =>
        {
            var data = WpfClipboardService.CreateDataObject("summary", sensitive: false);
            return s_exclusionFormats.Where(data.GetDataPresent).ToList();
        });

        present.Should().BeEmpty();
    }
}
