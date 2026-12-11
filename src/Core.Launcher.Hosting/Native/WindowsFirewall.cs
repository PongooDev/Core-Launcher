using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Hosting.Native;

/// <summary>
/// Reads Windows Firewall's rules and this PC's network profiles through its COM interfaces (HNetCfg.FwPolicy2 and the
/// Network List Manager), which any user may read, and runs the one elevated step that changes rules. Nothing here
/// changes the firewall without <see cref="RunElevatedAsync"/>, which the launcher calls only after the player agreed.
/// </summary>
public static class WindowsFirewall
{
    private const int NetFwRuleDirIn = 1;
    private const int NetFwActionBlock = 0;
    private const int NlmEnumNetworkConnected = 1;
    private const int ErrorCancelled = 1223;

    private static readonly string[] CorePrograms = ["node.exe", "FortniteClient-Win64-Shipping.exe"];

    /// <summary>The group's rules and the programs blocked; null when Windows Firewall couldn't be read.</summary>
    public static FirewallState? Read()
    {
        try
        {
            var policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
            var rules = new List<ExistingFirewallRule>();
            var blocked = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (dynamic rule in (System.Collections.IEnumerable)((dynamic)policy).Rules)
                {
                    try
                    {
                        string? grouping = rule.Grouping;
                        int direction = rule.Direction;
                        int action = rule.Action;
                        bool enabled = rule.Enabled;
                        if (string.Equals(grouping, HostingFirewall.Group, StringComparison.OrdinalIgnoreCase))
                        {
                            int protocol = rule.Protocol;
                            string? ports = rule.LocalPorts;
                            int profiles = rule.Profiles;
                            rules.Add(new ExistingFirewallRule((string?)rule.Name ?? "", Enum.IsDefined((FirewallProtocol)protocol) ? (FirewallProtocol)protocol : null,
                                ports ?? "", (FirewallProfiles)profiles & FirewallProfiles.All, enabled, direction == NetFwRuleDirIn, action != NetFwActionBlock));
                        }
                        else if (enabled && direction == NetFwRuleDirIn && action == NetFwActionBlock && rule.ApplicationName is string program
                            && CorePrograms.FirstOrDefault(name => string.Equals(Path.GetFileName(program), name, StringComparison.OrdinalIgnoreCase)) is { } match)
                        {
                            blocked.Add(match);
                        }
                    }
                    finally
                    {
                        Release((object)rule);
                    }
                }
            }
            finally
            {
                Release(policy);
            }

            return new FirewallState(rules, [.. blocked]);
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or ArgumentException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or TypeLoadException)
        {
            return null;
        }
    }

    /// <summary>The profiles of the networks this PC is connected to (NLM_NETWORK_CATEGORY 0 Public, 1 Private, 2 Domain); null when Windows couldn't say.</summary>
    public static FirewallProfiles? ConnectedProfiles()
    {
        try
        {
            // CLSID_NetworkListManager.
            var manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), throwOnError: true)!)!;
            try
            {
                var profiles = FirewallProfiles.None;
                foreach (dynamic network in (System.Collections.IEnumerable)((dynamic)manager).GetNetworks(NlmEnumNetworkConnected))
                {
                    try
                    {
                        int category = network.GetCategory();
                        profiles |= category switch
                        {
                            2 => FirewallProfiles.Domain,
                            1 => FirewallProfiles.Private,
                            _ => FirewallProfiles.Public,
                        };
                    }
                    finally
                    {
                        Release((object)network);
                    }
                }

                return profiles == FirewallProfiles.None ? null : profiles;
            }
            finally
            {
                Release(manager);
            }
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or ArgumentException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or TypeLoadException)
        {
            return null;
        }
    }

    /// <summary>
    /// Runs <paramref name="script"/> as administrator (<see cref="HostingFirewall.ElevatedStartInfo"/>): true when it
    /// finished with exit code 0, false when it failed or the UAC prompt was declined.
    /// </summary>
    public static async Task<bool> RunElevatedAsync(string script, CancellationToken cancellation = default)
    {
        Process? process;
        try
        {
            process = Process.Start(HostingFirewall.ElevatedStartInfo(script));
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }

        if (process is null)
        {
            return false;
        }

        using (process)
        {
            await process.WaitForExitAsync(cancellation);
            return process.ExitCode == 0;
        }
    }

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
        {
            Marshal.ReleaseComObject(com);
        }
    }
}
