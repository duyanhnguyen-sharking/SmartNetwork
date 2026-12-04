using System.Net;

namespace SmartNetwork;

public sealed class OperationsWorker(Store db,ILogger<OperationsWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        await Task.Yield();
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false})
            {Timeout=TimeSpan.FromSeconds(4)};
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        var nextArchive=DateTime.MinValue;
        do
        {
            try
            {
                db.Init();
                var services=db.Read("SELECT s.DeviceId,d.IP,s.Port,s.Path,s.Tls FROM ServiceWatch s JOIN Devices d ON d.Id=s.DeviceId",
                    r=>(Id:r.GetInt32(0),IP:r.GetString(1),Port:r.GetInt32(2),Path:r.GetString(3),Tls:r.GetBoolean(4)));
                await Parallel.ForEachAsync(services,new ParallelOptions{MaxDegreeOfParallelism=8,CancellationToken=token},async (s,ct)=>{
                    string result="Địa chỉ ngoài LAN";
                    if(IPAddress.TryParse(s.IP,out var ip) && LanSegment.Private(ip))
                    {
                        var uri=new UriBuilder(s.Tls?"https":"http",ip.ToString(),s.Port,s.Path).Uri;
                        try
                        {
                            using var reply=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,ct);
                            result=$"HTTP {(int)reply.StatusCode}";
                        }
                        catch(HttpRequestException){result="Lỗi kết nối hoặc TLS";}
                        catch(OperationCanceledException) when(!ct.IsCancellationRequested){result="Hết thời gian chờ";}
                    }
                    await db.RunAsync("""
                        SET XACT_ABORT ON; BEGIN TRAN;
                        DECLARE @changes TABLE(DeviceId int,OldResult nvarchar(100),NewResult nvarchar(100),At datetime2);
                        UPDATE ServiceWatch SET Result=@p1,CheckedAt=SYSUTCDATETIME()
                        OUTPUT inserted.DeviceId,deleted.Result,inserted.Result,inserted.CheckedAt INTO @changes
                        WHERE DeviceId=@p0 AND Port=@p2 AND Path=@p3 AND Tls=@p4
                          AND EXISTS(SELECT 1 FROM Devices WHERE Id=@p0 AND IP=@p5);
                        INSERT ServiceEvent(DeviceId,Url,Result,At)
                        SELECT DeviceId,CONCAT(IIF(@p4=1,'https://','http://'),@p5,':',@p2,@p3),NewResult,At
                        FROM @changes WHERE OldResult IS NULL OR OldResult<>NewResult;
                        COMMIT;
                        """,s.Id,result,s.Port,s.Path,s.Tls,s.IP);
                });
                if(DateTime.UtcNow>=nextArchive)
                {
                    await db.RunAsync(Archive);
                    nextArchive=DateTime.UtcNow.AddMinutes(1);
                }
            }
            catch(Exception ex) when(!token.IsCancellationRequested){logger.LogWarning(ex,"Không hoàn tất lượt vận hành LAN");}
        }while(await timer.WaitForNextTickAsync(token));
    }

    // Each batch is removed and accumulated in one transaction. Keep recent samples for charts and alert transitions.
    const string Archive="""
        SET XACT_ABORT ON;
        DECLARE @days int=(SELECT KeepDays FROM LanOptions WHERE Id=1);
        IF @days<=0 RETURN;
        BEGIN TRAN;
        DECLARE @batch table(DeviceId int,Bucket datetime2,RTT bigint);
        ;WITH expired AS (
          SELECT TOP (5000) c.* FROM Checks c WITH(UPDLOCK,READPAST)
          WHERE c.At<DATEADD(day,-@days,SYSUTCDATETIME())
          AND c.Id<(SELECT MIN(t.Id) FROM (SELECT TOP(40) Id FROM Checks WHERE DeviceId=c.DeviceId ORDER BY Id DESC)t)
          ORDER BY c.Id
        )
        DELETE FROM expired OUTPUT deleted.DeviceId,DATEADD(hour,DATEDIFF(hour,0,deleted.At),0),deleted.RTT INTO @batch;
        MERGE HourlyPing WITH(HOLDLOCK) AS h USING
          (SELECT DeviceId,Bucket,COUNT_BIG(*) Total,COUNT_BIG(RTT) Replies,ISNULL(SUM(RTT),0) RttSum FROM @batch GROUP BY DeviceId,Bucket) AS b
          ON h.DeviceId=b.DeviceId AND h.Bucket=b.Bucket
        WHEN MATCHED THEN UPDATE SET Total=h.Total+b.Total,Replies=h.Replies+b.Replies,RttSum=h.RttSum+b.RttSum
        WHEN NOT MATCHED THEN INSERT VALUES(b.DeviceId,b.Bucket,b.Total,b.Replies,b.RttSum);
        COMMIT;
        """;
}
