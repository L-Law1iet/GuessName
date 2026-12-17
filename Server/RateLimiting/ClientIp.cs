using System.Net;
using System.Net.Sockets;

namespace Server.RateLimiting;

internal static class ClientIp
{
    /// <summary>
    /// 取得限流用的分組鍵。IPv6 以 /64 網段為單位，
    /// 因為單一使用者通常擁有整個網段，只看完整位址的話換個位址就能繞過。
    /// </summary>
    public static string GetPartitionKey(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }
}
