using System.Net.NetworkInformation;

namespace PortWatch.Core;

/// <summary>
/// Inspects active local TCP/UDP listeners and TCP connections using <see cref="IPGlobalProperties"/>.
/// </summary>
public sealed class ListenerInspector
{
    /// <summary>
    /// Returns active local TCP (and optionally UDP) listeners sorted by port and protocol.
    /// </summary>
    public IReadOnlyList<ListenerInfo> GetActiveListeners(int? portFilter = null, bool includeUdp = true)
    {
        ValidatePortFilter(portFilter);

        var properties = IPGlobalProperties.GetIPGlobalProperties();
        var items = new List<ListenerInfo>();

        foreach (var endpoint in properties.GetActiveTcpListeners())
        {
            if (portFilter.HasValue && endpoint.Port != portFilter.Value)
            {
                continue;
            }

            items.Add(new ListenerInfo(
                Protocol: "TCP",
                LocalAddress: endpoint.Address.ToString(),
                LocalPort: endpoint.Port,
                RemoteAddress: null,
                RemotePort: null,
                State: "Listen"));
        }

        if (includeUdp)
        {
            foreach (var endpoint in properties.GetActiveUdpListeners())
            {
                if (portFilter.HasValue && endpoint.Port != portFilter.Value)
                {
                    continue;
                }

                items.Add(new ListenerInfo(
                    Protocol: "UDP",
                    LocalAddress: endpoint.Address.ToString(),
                    LocalPort: endpoint.Port,
                    RemoteAddress: null,
                    RemotePort: null,
                    State: "Listening"));
            }
        }

        return items
            .OrderBy(item => item.LocalPort)
            .ThenBy(item => item.Protocol, StringComparer.Ordinal)
            .ThenBy(item => item.LocalAddress, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Returns active TCP connections optionally filtered by local or remote port.
    /// </summary>
    public IReadOnlyList<ListenerInfo> GetActiveConnections(int? portFilter = null)
    {
        ValidatePortFilter(portFilter);

        var properties = IPGlobalProperties.GetIPGlobalProperties();
        var items = new List<ListenerInfo>();

        foreach (var connection in properties.GetActiveTcpConnections())
        {
            if (portFilter.HasValue &&
                connection.LocalEndPoint.Port != portFilter.Value &&
                connection.RemoteEndPoint.Port != portFilter.Value)
            {
                continue;
            }

            items.Add(new ListenerInfo(
                Protocol: "TCP",
                LocalAddress: connection.LocalEndPoint.Address.ToString(),
                LocalPort: connection.LocalEndPoint.Port,
                RemoteAddress: connection.RemoteEndPoint.Address.ToString(),
                RemotePort: connection.RemoteEndPoint.Port,
                State: connection.State.ToString()));
        }

        return items
            .OrderBy(item => item.LocalPort)
            .ThenBy(item => item.RemotePort ?? 0)
            .ThenBy(item => item.LocalAddress, StringComparer.Ordinal)
            .ToList();
    }

    private static void ValidatePortFilter(int? portFilter)
    {
        if (portFilter.HasValue && (portFilter.Value < 1 || portFilter.Value > 65535))
        {
            throw new ArgumentOutOfRangeException(nameof(portFilter), portFilter.Value, "Port filter must be between 1 and 65535.");
        }
    }
}
