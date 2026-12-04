using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using System.Net.NetworkInformation;
namespace SmartNetwork;
public abstract class NetworkPage : ComponentBase, IDisposable
{
    private CancellationTokenSource? refreshCancellation;
    protected virtual bool AutoRefresh => false;
    protected string? refreshMessage;

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender && admin && AutoRefresh)
        {
            refreshCancellation = new CancellationTokenSource();
            _ = RefreshPeriodicallyAsync(refreshCancellation.Token);
        }
    }

    private async Task RefreshPeriodicallyAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await InvokeAsync(() =>
                {
                    if (cancellationToken.IsCancellationRequested) return;
                    try
                    {
                        Db.Init();
                        Reload();
                        refreshMessage = null;
                    }
                    catch (Microsoft.Data.SqlClient.SqlException)
                    {
                        refreshMessage = "Chưa cập nhật được dữ liệu. Hệ thống sẽ tự thử lại.";
                    }
                    StateHasChanged();
                });
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        refreshCancellation?.Cancel();
        refreshCancellation?.Dispose();
    }

    protected static string VietnamTime(DateTime utc) =>
        utc.AddHours(7).ToString("dd/MM/yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    protected void LoadPingHistory() =>
        history = Db.Read("SELECT TOP 20 Name,At,RTT FROM Checks JOIN Devices ON Devices.Id=DeviceId ORDER BY Checks.Id DESC",
            r => $"{VietnamTime(r.GetDateTime(1))} · {r.GetString(0)} · {(r.IsDBNull(2) ? "Không phản hồi" : r.GetInt64(2) + " ms")}");

    protected void LoadAccessHistory() =>
        audit = Db.Read("SELECT TOP 15 Username,Action,At,BrowserId,SourceIP,UserAgent FROM AuditLog ORDER BY Id DESC",
            r => new AuditEntry(r.GetString(0),r.GetString(1),r.GetDateTime(2),r.IsDBNull(3)?null:r.GetGuid(3),r.IsDBNull(4)?null:r.GetString(4),r.IsDBNull(5)?null:r.GetString(5)));

[Inject] protected Store Db { get; set; } = null!;
[Inject] protected AuthenticationStateProvider Auth { get; set; } = null!;

 protected List<Device> devices=[];protected List<Edge> edges=[];protected List<string> history=[];
 protected string query="",name="",ip="",room="",message="",route="";protected int id,pending,a,b,cost=1;
 protected bool admin;
 protected string username="";
 protected static bool IsLoopback(string? value) => System.Net.IPAddress.TryParse(value, out var ip) && System.Net.IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);
 protected record AuditEntry(string User,string Action,DateTime At,Guid? BrowserId,string? IP,string? UserAgent);
 protected List<AuditEntry> audit=[];protected HashSet<int> monitored=[];
 protected override async Task OnInitializedAsync(){
 var user=(await Auth.GetAuthenticationStateAsync()).User;
 admin=user.IsInRole("Admin");username=user.Identity?.Name??"";
 if(admin)Act(()=>Db.Init());
 }
 protected void RequireEdit(){if(!admin)throw new UnauthorizedAccessException();}
 protected void Monitor(Device d)=>Act(()=>{RequireEdit();Db.Run("UPDATE Devices SET Monitored=1-Monitored WHERE Id=@p0",d.Id);});
 protected void Act(Action action){try{action();Reload();message="";route="";}catch(Exception){message="Không thể lưu hoặc tải dữ liệu. Kiểm tra giá trị nhập, địa chỉ IP trùng và kết nối SQL Server."; }}
 protected virtual void Reload(){
 monitored=Db.Read("SELECT Id FROM Devices WHERE Monitored=1",r=>r.GetInt32(0)).ToHashSet();
 devices=Db.Read("SELECT d.Id,Name,IP,Room,CASE WHEN EXISTS(SELECT 1 FROM MaintenanceWindow w WHERE w.DeviceId=d.Id AND SYSUTCDATETIME()>=w.Starts AND SYSUTCDATETIME()<w.Ends) THEN N'Đang bảo trì' WHEN d.Monitored=0 THEN N'Đã dừng định kỳ' WHEN c.At<DATEADD(second,-3*d.IntervalSec-3,SYSUTCDATETIME()) THEN N'Dữ liệu đã cũ' WHEN c.Id IS NULL THEN N'Chưa kiểm tra' WHEN RTT IS NULL THEN N'Không phản hồi' ELSE CONCAT(RTT,' ms') END,Kind,Maker,Model,AssetTag,Installed,Warranty,NextMaintenance FROM Devices d OUTER APPLY(SELECT TOP 1 Id,RTT,At FROM Checks WHERE DeviceId=d.Id ORDER BY Id DESC)c",r=>new Device(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetString(8),r.IsDBNull(9)?null:r.GetDateTime(9),r.IsDBNull(10)?null:r.GetDateTime(10),r.IsDBNull(11)?null:r.GetDateTime(11)));
 edges=Db.Read("SELECT A,B,Cost FROM Links ORDER BY A,B",r=>new Edge(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2)));
 }
 protected string kind="",maker="",model="",assetTag="";
 protected DateTime? installed,warranty,nextMaintenance;
 protected void Reset(){
    id=0;
    name=ip=room=kind=maker=model=assetTag="";
    installed=warranty=nextMaintenance=null;
 }
 protected void Edit(Device d){id=d.Id;name=d.Name;ip=d.IP;room=d.Room;kind=d.Kind;maker=d.Maker;model=d.Model;assetTag=d.AssetTag;installed=d.Installed;warranty=d.Warranty;nextMaintenance=d.NextMaintenance;}
 protected void Save()=>Act(()=>{RequireEdit();if(string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(room)||!System.Net.IPAddress.TryParse(ip,out var address)||address.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)throw new Exception("Nhập tên, vị trí và IPv4 hợp lệ.");
 Db.Run(id==0?"INSERT Devices(Name,IP,Room,Kind,Maker,Model,AssetTag,Installed,Warranty,NextMaintenance) VALUES(@p0,@p1,@p2,@p4,@p5,@p6,@p7,@p8,@p9,@p10)":"SET XACT_ABORT ON; BEGIN TRAN; DELETE DeviceLocation WHERE DeviceId=@p3 AND EXISTS(SELECT 1 FROM Devices WHERE Id=@p3 AND Room<>@p2); UPDATE Devices SET Name=@p0,IP=@p1,Room=@p2,Kind=@p4,Maker=@p5,Model=@p6,AssetTag=@p7,Installed=@p8,Warranty=@p9,NextMaintenance=@p10 WHERE Id=@p3;COMMIT;",name.Trim(),address.ToString(),room.Trim(),id,kind.Trim(),maker.Trim(),model.Trim(),assetTag.Trim(),(object?)installed??DBNull.Value,(object?)warranty??DBNull.Value,(object?)nextMaintenance??DBNull.Value);Reset();});
 protected void Delete()=>Act(()=>{if(!admin)throw new UnauthorizedAccessException();Db.Run("SET XACT_ABORT ON; BEGIN TRAN; DELETE CableInventory WHERE Src=@p0 OR Dst=@p0; DELETE Links WHERE A=@p0 OR B=@p0; DELETE Devices WHERE Id=@p0; COMMIT",pending);pending=0;Reset();});
 protected async Task PingDevice(Device d){if(!admin)return;try{using var ping=new Ping();var reply=await ping.SendPingAsync(d.IP,1500);Act(()=>Db.Run("INSERT Checks(DeviceId,RTT) VALUES(@p0,@p1)",d.Id,reply.Status==IPStatus.Success?(object)reply.RoundtripTime:DBNull.Value));}catch(PingException){Act(()=>Db.Run("INSERT Checks(DeviceId,RTT) VALUES(@p0,NULL)",d.Id));}}
 protected string Label(int key)=>devices.First(d=>d.Id==key).Name;
 protected void Link()=>Act(()=>{RequireEdit();if(a==b||a*b==0||cost<1)throw new Exception("Chọn hai thiết bị khác nhau và chi phí dương.");Db.Run("UPDATE Links SET Cost=@p2 WHERE A=@p0 AND B=@p1; IF @@ROWCOUNT=0 INSERT Links VALUES(@p0,@p1,@p2)",Math.Min(a,b),Math.Max(a,b),cost);});
 protected HashSet<int> Reach(int root,int excluded){
 return new Topology(edges).Reach(root,excluded);
 }
 protected void Impact(){
 if(a==b||!devices.Any(d=>d.Id==a)||!devices.Any(d=>d.Id==b)){route="Chọn hai thiết bị khác nhau.";return;}
 var lost=Reach(a,0);lost.ExceptWith(Reach(a,b));lost.Remove(b);
 route=lost.Count==0?"Các thiết bị còn lại vẫn giữ được kết nối ban đầu.":"Mất kết nối với "+Label(a)+": "+string.Join(", ",lost.Select(Label));
 }
 protected void Route(bool weighted){
 if(!devices.Any(d=>d.Id==a)||!devices.Any(d=>d.Id==b)){route="Chọn đủ hai thiết bị.";return;}
 var graph=devices.ToDictionary(d=>d.Id,d=>new List<(int Next,int Cost)>());
 foreach(var e in edges){graph[e.A].Add((e.B,e.Cost));graph[e.B].Add((e.A,e.Cost));}
 var parent=new Dictionary<int,int>();var distance=new Dictionary<int,long>{{a,0}};
 var fifo=new Queue<int>();var priority=new PriorityQueue<int,long>();fifo.Enqueue(a);priority.Enqueue(a,0);
 var visited=new HashSet<int>();
 while(weighted?priority.Count>0:fifo.Count>0){
 int u=weighted?priority.Dequeue():fifo.Dequeue();if(!visited.Add(u))continue;if(u==b)break;
 foreach(var edge in graph[u]){long next=distance[u]+(weighted?edge.Cost:1);if(distance.TryGetValue(edge.Next,out var old)&&old<=next)continue;
 distance[edge.Next]=next;parent[edge.Next]=u;if(weighted)priority.Enqueue(edge.Next,next);else fifo.Enqueue(edge.Next);}
 }
 if(!distance.ContainsKey(b)){route="Hai thiết bị chưa liên thông.";return;}
 var path=new Stack<string>();for(int u=b;;u=parent[u]){path.Push(Label(u));if(u==a)break;}
 route=string.Join(" → ",path)+" · "+distance[b]+(weighted?" đơn vị chi phí":" chặng");
 }
}
