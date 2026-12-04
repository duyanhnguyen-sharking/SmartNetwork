using System.Net;
using System.Net.NetworkInformation;
namespace SmartNetwork;
public sealed class HostSecurity(Store db, ILogger<HostSecurity> log):BackgroundService
{
    internal static string Configuration() => string.Join("\n", NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
        .Select(n=>{
            var p=n.GetIPProperties();
            return $"{n.Name} · Gateway {string.Join(", ",p.GatewayAddresses.Select(g=>g.Address.ToString()).Order())} · DNS {string.Join(", ",p.DnsAddresses.Select(d=>d.ToString()).Order())}";
        }).Order());
    internal static bool PublicEndpoint(IPAddress ip){
        if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
        if(IPAddress.IsLoopback(ip))return false;
        var b=ip.GetAddressBytes();
        if(b.Length==16)return (b[0]&0xe0)==0x20;
        return b[0] is >0 and <224 && b[0]!=10 && !(b[0]==172 && b[1] is >=16 and <=31)
            && !(b[0]==192 && b[1]==168) && !(b[0]==169 && b[1]==254) && !(b[0]==100 && b[1] is >=64 and <=127);
    }
    protected override async Task ExecuteAsync(CancellationToken token){
        var previousPeers=new HashSet<string>();
        await Task.Yield();
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do{
            try{
                db.Init();
                string config=Configuration();
                await db.RunAsync(@"SET XACT_ABORT ON; BEGIN TRAN;
                    IF EXISTS(SELECT 1 FROM HostBaseline WITH(UPDLOCK,HOLDLOCK) WHERE Id=1 AND LastObserved<>@p0)
                    BEGIN
                        INSERT SecurityEvents(Subject,Detail,Actor) SELECT N'Máy chủ',CONCAT(N'Cấu hình trước: ',LastObserved,CHAR(10),N'Cấu hình mới: ',@p0),N'Hệ thống' FROM HostBaseline WHERE Id=1;
                        UPDATE HostBaseline SET LastObserved=@p0 WHERE Id=1;
                    END; COMMIT;",config);
                var active=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections()
                    .Where(c=>c.State==TcpState.Established && PublicEndpoint(c.RemoteEndPoint.Address))
                    .Select(c=>c.RemoteEndPoint.ToString()).ToHashSet();
                foreach(var peer in active.Except(previousPeers).ToList()){
                    await db.RunAsync("INSERT SecurityEvents(Subject,Detail,Actor) VALUES(N'Máy chủ',CONCAT(N'Quan sát thấy kết nối TCP với ',@p0),N'Hệ thống')",peer);
                    previousPeers.Add(peer);
                }
                previousPeers.IntersectWith(active);
            }catch(Exception ex) when(!token.IsCancellationRequested){log.LogWarning(ex,"Không thể kiểm tra cấu hình máy chủ");}
        }while(await timer.WaitForNextTickAsync(token));
    }
}