using System.Net;

namespace SmartNetwork;

internal static class ClientVisit
{
    internal static Task Record(Store store, IPAddress address, string agent)
    {
        bool Has(string token) => agent.Contains(token,StringComparison.OrdinalIgnoreCase);
        string os = Has("iPhone") ? "iOS" : Has("iPad") ? "iPadOS" : Has("Android") ? "Android" :
            Has("Windows") ? "Windows" : Has("Macintosh") ? "macOS" : Has("Linux") ? "Linux" : "Chưa rõ";
        string kind = Has("iPhone") || (Has("Android") && Has("Mobile")) ? "Điện thoại" :
            Has("iPad") || Has("Android") ? "Máy tính bảng" : "Thiết bị LAN";
        string browser = Has("Edg") ? "Edge" : Has("SamsungBrowser/") ? "Samsung Internet" :
            Has("OPR/") ? "Opera" : Has("Firefox/") || Has("FxiOS/") ? "Firefox" :
            Has("Chrome/") || Has("CriOS/") ? "Chrome" : Has("Safari/") ? "Safari" : "Chưa rõ";
        var bytes = address.GetAddressBytes();
        bool local = bytes.Length == 4 && (bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] is >=16 and <=31) || (bytes[0] == 192 && bytes[1] == 168));
        return store.RunAsync("""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            DECLARE @now datetime2=SYSUTCDATETIME();
            UPDATE WebClients WITH(UPDLOCK,SERIALIZABLE)
                SET LastSeen=@now, ClientOS=@p1, Browser=@p2 WHERE IP=@p0;
            IF @@ROWCOUNT=0 INSERT WebClients(IP,FirstSeen,LastSeen,ClientOS,Browser)
                VALUES(@p0,@now,@now,@p1,@p2);
            IF @p4=1 AND NOT EXISTS(SELECT 1 FROM Devices WITH(UPDLOCK,HOLDLOCK) WHERE IP=@p0)
                INSERT Devices(Name,IP,Room,Kind,Monitored)
                VALUES(CONCAT(@p3,N' ',@p0),@p0,N'Chưa xác định',@p3,1);
            COMMIT;
            """,address.ToString(),os,browser,kind,local);
    }
}