using System.Runtime.InteropServices;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// The Wi-Fi signal quality (0–100) of one interface through Native Wifi (<c>wlan_intf_opcode_current_connection</c>).
/// Windows 11 24H2+ may answer ACCESS_DENIED without location permission (PRP 13 G8): the signal is then null and the
/// user is never prompted. A PC without the WLAN service (wlanapi missing or the service off) stops asking. Thread-safe.
/// </summary>
internal sealed class WlanSignalReader : IDisposable
{
    private readonly Lock _lock = new();
    private nint _handle;
    private bool _unavailable;

    /// <summary>Null when the interface is not connected, the answer is refused or Native Wifi is not there.</summary>
    public int? Signal(Guid interfaceGuid)
    {
        lock (_lock)
        {
            if (_unavailable || !EnsureHandle())
            {
                return null;
            }

            if (HostMetricsNativeMethods.WlanQueryInterface(
                    _handle, interfaceGuid, HostMetricsNativeMethods.WlanIntfOpcodeCurrentConnection, 0, out var size, out var data, out _)
                != HostMetricsNativeMethods.NoError)
            {
                return null;
            }

            try
            {
                return size >= HostMetricsNativeMethods.WlanSignalQualityOffset + sizeof(uint)
                    ? Math.Clamp(Marshal.ReadInt32(data, HostMetricsNativeMethods.WlanSignalQualityOffset), 0, 100)
                    : null;
            }
            finally
            {
                HostMetricsNativeMethods.WlanFreeMemory(data);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_handle != 0)
            {
                // Closing at shutdown: nothing to do if Windows refuses.
                _ = HostMetricsNativeMethods.WlanCloseHandle(_handle, 0);
                _handle = 0;
            }

            _unavailable = true;
        }
    }

    private bool EnsureHandle()
    {
        if (_handle != 0)
        {
            return true;
        }

        try
        {
            if (HostMetricsNativeMethods.WlanOpenHandle(HostMetricsNativeMethods.WlanClientVersion, 0, out _, out var handle) == HostMetricsNativeMethods.NoError)
            {
                _handle = handle;
                return true;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // No Native Wifi on this PC (a server without the WLAN feature): the signal stays null for good.
            _unavailable = true;
        }

        return false;
    }
}
