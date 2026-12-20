using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Core.Launcher.Hosting.Native;

internal static partial class TcpTable
{
    private const int AF_INET = 2;
    private const int TCP_TABLE_OWNER_PID_LISTENER = 3;
    private const uint ERROR_INSUFFICIENT_BUFFER = 122;

    [LibraryImport("iphlpapi.dll")]
    private static partial uint GetExtendedTcpTable(nint pTcpTable, ref int pdwSize, [MarshalAs(UnmanagedType.Bool)] bool bOrder, int ulAf, int TableClass, uint Reserved);

    /// <summary>The process listening on an IPv4 TCP port (any address), or null when none is or Windows won't say.</summary>
    public static int? ListenerOf(int port)
    {
        var size = 0;
        var result = GetExtendedTcpTable(0, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
        while (result == ERROR_INSUFFICIENT_BUFFER)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                result = GetExtendedTcpTable(buffer, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
                if (result == 0)
                {
                    return Find(buffer, port);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return null;
    }

    private static int? Find(nint table, int port)
    {
        // MIB_TCPTABLE_OWNER_PID: DWORD dwNumEntries, then MIB_TCPROW_OWNER_PID { dwState, dwLocalAddr, dwLocalPort,
        // dwRemoteAddr, dwRemotePort, dwOwningPid }.
        var count = Marshal.ReadInt32(table);
        for (var index = 0; index < count; ++index)
        {
            var row = table + 4 + index * 24;
            if (BinaryPrimitives.ReverseEndianness((ushort)Marshal.ReadInt32(row + 8)) == port)
            {
                return Marshal.ReadInt32(row + 20);
            }
        }

        return null;
    }
}
