using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SmartNetwork;

public sealed class HotspotDiscovery(Store db, ILogger<HotspotDiscovery> log) : BackgroundService
{
    private int offset;
    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern int SendARP(uint destination, uint source, [Out] byte[] hardware, ref uint length);

    private static byte[]? Resolve(IPAddress destination, IPAddress source)
    {
        byte[] hardware = new byte[6];
        uint length = (uint)hardware.Length;
        int result = SendARP(BitConverter.ToUInt32(destination.GetAddressBytes()),
            BitConverter.ToUInt32(source.GetAddressBytes()), hardware, ref length);
        return result == 0 && length == 6 ? hardware : null;
    }

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) return;
        await Task.Yield();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        do
        {
            try
            {
                db.Init();
                var key=db.Read("SELECT NetworkKey FROM LanOptions WHERE Id=1",r=>r.IsDBNull(0)?null:r.GetString(0)).Single();
                var network=LanSegment.Available().FirstOrDefault(n=>key==null?n.Cidr=="172.20.10.0/28" && n.Gateway?.ToString()=="172.20.10.1":n.Key==key);
                if(network==null)continue;
                var source=network.Address;
                var gatewayHardware=network.Gateway==null?null:Resolve(network.Gateway,source);
                if(network.Gateway!=null && gatewayHardware==null)continue;
                var targets=network.Batch(offset).ToList();
                offset=(offset+32)%network.HostCount;
                await Parallel.ForEachAsync(targets, new ParallelOptions
                {
                    CancellationToken = token,
                    MaxDegreeOfParallelism = 6
                }, async (target, cancel) =>
                {
                    var hardware = Resolve(target, source);
                    if (hardware is null || (gatewayHardware!=null && hardware.SequenceEqual(gatewayHardware))) return;
                    cancel.ThrowIfCancellationRequested();
                    await db.RunAsync("""
                        SET XACT_ABORT ON; BEGIN TRAN;
                        INSERT Devices(Name,IP,Room,Monitored)
                        SELECT CONCAT(N'Thiết bị LAN ',@p0),@p0,N'Chưa xác định',1
                        WHERE NOT EXISTS(SELECT 1 FROM Devices WITH(UPDLOCK,HOLDLOCK) WHERE IP=@p0)
                        DECLARE @old varchar(45);
                        SELECT @old=IP FROM LanIdentity WITH(UPDLOCK,HOLDLOCK) WHERE Mac=@p1;
                        IF @old IS NULL BEGIN
                           INSERT LanIdentity(Mac,IP) VALUES(@p1,@p0);
                           INSERT SecurityEvents(Subject,Detail,Actor) VALUES(@p1,CONCAT(N'Phát hiện tại ',@p0),N'Hệ thống');
                        END ELSE BEGIN
                           IF @old<>@p0 INSERT SecurityEvents(Subject,Detail,Actor) VALUES(@p1,CONCAT(N'Đổi IP ',@old,N' → ',@p0),N'Hệ thống');
                           UPDATE LanIdentity SET IP=@p0,LastSeen=SYSUTCDATETIME() WHERE Mac=@p1;
                        END; COMMIT;
                        """, target.ToString(), BitConverter.ToString(hardware));
                });
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                log.LogWarning(ex, "Không thể cập nhật thiết bị trên mạng đã chọn.");
            }
        } while (await timer.WaitForNextTickAsync(token));
    }
}
