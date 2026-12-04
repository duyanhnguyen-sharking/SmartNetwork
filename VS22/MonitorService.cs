using System.Net.NetworkInformation;
namespace SmartNetwork;
public class MonitorService(Store db,ILogger<MonitorService> log):BackgroundService
{
 private long lastLogin;
 private void ImportLanDevices()
 {
     var entries = db.Read("SELECT Id,SourceIP FROM AuditLog WHERE Id>@p0 AND Action=N'Đăng nhập' AND SourceIP IS NOT NULL ORDER BY Id",
         r => (Id:r.GetInt64(0), IP:r.GetString(1)), lastLogin);
     foreach (var entry in entries)
     {
         if (System.Net.IPAddress.TryParse(entry.IP, out var address))
         {
             if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
             var bytes = address.GetAddressBytes();
             if (bytes.Length == 4 && (bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >=16 and <=31) || (bytes[0] == 192 && bytes[1] == 168)))
                 db.Run("INSERT Devices(Name,IP,Room,Monitored) SELECT CONCAT(N'Thiết bị LAN ',@p0),@p0,N'Chưa xác định',1 WHERE NOT EXISTS(SELECT 1 FROM Devices WITH(UPDLOCK,HOLDLOCK) WHERE IP=@p0)",address.ToString());
         }
         lastLogin = entry.Id;
     }
 }
 protected override async Task ExecuteAsync(CancellationToken stoppingToken){
 using var timer=new PeriodicTimer(TimeSpan.FromSeconds(3));
 do {
 try{
 db.Init();
 ImportLanDevices();
 var targets=db.Read("SELECT d.Id,d.IP FROM Devices d OUTER APPLY(SELECT TOP(1) At FROM Checks WHERE DeviceId=d.Id ORDER BY Id DESC)c WHERE Monitored=1 AND (c.At IS NULL OR DATEADD(second,IntervalSec,c.At)<=DATEADD(millisecond,250,SYSUTCDATETIME()))",r=>(Id:r.GetInt32(0),IP:r.GetString(1)));
 await Parallel.ForEachAsync(targets,new ParallelOptions{MaxDegreeOfParallelism=64,CancellationToken=stoppingToken},async (d,token)=>{
     using var ping=new Ping();
     long? delay=null;
     try{
         var reply=await ping.SendPingAsync(d.IP,1500);
         if(reply.Status==IPStatus.Success)delay=reply.RoundtripTime;
     }catch(PingException){}
     token.ThrowIfCancellationRequested();
     await db.RunAsync("INSERT Checks(DeviceId,RTT) SELECT Id,@p1 FROM Devices WHERE Id=@p0 AND IP=@p2 AND Monitored=1",d.Id,(object?)delay??DBNull.Value,d.IP);
 });
 }catch(Exception ex) when(!stoppingToken.IsCancellationRequested){log.LogWarning(ex,"Lỗi chu kỳ giám sát");}
 } while(await timer.WaitForNextTickAsync(stoppingToken));
 }
}
