using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SmartNetwork;

public record LanSegment(string Adapter, string AdapterId, IPAddress Address, int Prefix, IPAddress? Gateway)
{
    static uint Number(IPAddress ip) => BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
    static IPAddress AddressOf(uint value) => new(new byte[]{(byte)(value>>24),(byte)(value>>16),(byte)(value>>8),(byte)value});
    uint Mask => uint.MaxValue << (32-Prefix);
    public string Cidr => $"{AddressOf(Number(Address)&Mask)}/{Prefix}";
    public string Key => AdapterId+"|"+Cidr;
    public int HostCount => (1<<(32-Prefix))-2;
    public static bool Private(IPAddress ip) => ip.GetAddressBytes() is [10,_,_,_] or [192,168,_,_] or [172,>=16 and <=31,_,_];
    public IEnumerable<IPAddress> Batch(int offset)
    {
        for(var n=0;n<Math.Min(32,HostCount);n++)
        {
            var ip=AddressOf((Number(Address)&Mask)+(uint)((offset+n)%HostCount+1));
            if(Private(ip) && !ip.Equals(Address) && !ip.Equals(Gateway))yield return ip;
        }
    }
    public static IEnumerable<LanSegment> Available()
    {
        foreach(var card in NetworkInterface.GetAllNetworkInterfaces().Where(c=>c.OperationalStatus==OperationalStatus.Up &&
            c.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet))
        {
            var props=card.GetIPProperties();
            foreach(var local in props.UnicastAddresses.Where(u=>Private(u.Address) && u.PrefixLength is >=8 and <=30))
            {
                var gateway=props.GatewayAddresses.Select(g=>g.Address).FirstOrDefault(g=>g.AddressFamily==AddressFamily.InterNetwork);
                yield return new(card.Name,card.Id,local.Address,local.PrefixLength,gateway);
            }
        }
    }
}
