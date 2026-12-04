using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SmartNetwork;

public sealed record MetricPoint(DateTime At,double Cpu,double RamUsed,double RamTotal,double? Receive,double? Send,string Adapter);
public sealed class HostMetrics(Store db,ILogger<HostMetrics> log):BackgroundService
{
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [StructLayout(LayoutKind.Sequential)] struct Memory {
        public uint Length,Load;
        public ulong Total,Free,PageTotal,PageFree,VirtualTotal,VirtualFree,Extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
    readonly Queue<MetricPoint> points=new();
    public MetricPoint[] Snapshot(){lock(points)return points.ToArray();}
    protected override async Task ExecuteAsync(CancellationToken stop){
        if(!OperatingSystem.IsWindows())return;
        await Task.Yield();
        ulong lastIdle=0,lastTotal=0;
        long prevRx=0,prevTx=0,lastTick=0;
        string? previousCard=null;
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(5));
        do{
            try{
                db.Init();
                string? key=db.Read("SELECT NetworkKey FROM LanOptions WHERE Id=1",r=>r.IsDBNull(0)?null:r.GetString(0)).Single();
                var segment=LanSegment.Available().FirstOrDefault(n=>key==null?n.Cidr=="172.20.10.0/28":n.Key==key);
                var card=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>n.Id==segment?.AdapterId);
                var stats=card?.GetIPStatistics();
                var tick=Stopwatch.GetTimestamp();
                var mem=new Memory{Length=(uint)Marshal.SizeOf<Memory>()};
                if(!GetSystemTimes(out var idle,out var kernel,out var user)||!GlobalMemoryStatusEx(ref mem))continue;
                var total=kernel+user;
                if(lastTick!=0 && total>lastTotal){
                    double seconds=Stopwatch.GetElapsedTime(lastTick,tick).TotalSeconds;
                    bool comparable=stats!=null && card?.Id==previousCard && stats.BytesReceived>=prevRx && stats.BytesSent>=prevTx;
                    var point=new MetricPoint(DateTime.UtcNow,Math.Clamp(100*(1-(double)(idle-lastIdle)/(total-lastTotal)),0,100),
                        (mem.Total-mem.Free)/1073741824d,mem.Total/1073741824d,
                        comparable?(stats!.BytesReceived-prevRx)*8/seconds/1e6:null,comparable?(stats!.BytesSent-prevTx)*8/seconds/1e6:null,card?.Name??"Chưa có card phù hợp");
                    lock(points){points.Enqueue(point);while(points.Count>0 && points.Peek().At<point.At.AddMinutes(-15))points.Dequeue();}
                }
                lastIdle=idle;lastTotal=total;lastTick=tick;previousCard=card?.Id;
                prevRx=stats?.BytesReceived??0;prevTx=stats?.BytesSent??0;
            }catch(Exception ex) when(!stop.IsCancellationRequested){log.LogWarning(ex,"Không lấy được mẫu hiệu năng");}
        }while(await timer.WaitForNextTickAsync(stop));
    }
}
