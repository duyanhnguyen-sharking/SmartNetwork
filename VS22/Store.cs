using Microsoft.Data.SqlClient;
namespace SmartNetwork;
public record Device(int Id,string Name,string IP,string Room,string Status,
    string Kind, string Maker, string Model, string AssetTag,
    DateTime? Installed, DateTime? Warranty, DateTime? NextMaintenance);
public record Edge(int A,int B,int Cost);
public class Store(IConfiguration config)
{
    string Connection => config.GetConnectionString("SmartNetwork") ?? @"Server=(localdb)\MSSQLLocalDB;Database=SmartNetworkMidterm;Integrated Security=true;TrustServerCertificate=true";
    readonly object gate=new();
    bool ready;
    public async Task<string> ManageBackup(Guid? restoreId,string actor)
    {
        var settings=new SqlConnectionStringBuilder(Connection);
        string source=settings.InitialCatalog;
        var id=restoreId??Guid.NewGuid();
        string filename=$"SmartNetwork_{id:N}.bak";
        if(restoreId.HasValue && !Read("SELECT Id FROM dbo.BackupLog WHERE Id=@p0",r=>r.GetGuid(0),id).Any())
            throw new InvalidOperationException("Bản sao lưu chưa được ghi nhận.");
        settings.InitialCatalog="master";
        using var connection=new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync();
        using var command=connection.CreateCommand();
        command.CommandTimeout=600;
        command.Parameters.AddWithValue("@file",filename);
        if(!restoreId.HasValue)
        {
            command.Parameters.AddWithValue("@source",source);
            command.CommandText="BACKUP DATABASE @source TO DISK=@file WITH COPY_ONLY,CHECKSUM";
            await command.ExecuteNonQueryAsync();
            await RunAsync("INSERT dbo.BackupLog(Id,Actor) VALUES(@p0,@p1)",id,actor);
            return "Đã lưu "+filename;
        }
        string target="SmartNetwork_Test_"+Guid.NewGuid().ToString("N");
        command.CommandText="SELECT CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultDataPath')),CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultLogPath'))";
        string dataPath,logPath;
        using(var paths=await command.ExecuteReaderAsync())
        {
            await paths.ReadAsync();
            if(paths.IsDBNull(0)||paths.IsDBNull(1))throw new InvalidOperationException("SQL Server chưa cung cấp thư mục dữ liệu mặc định.");
            dataPath=paths.GetString(0);
            logPath=paths.GetString(1);
        }
        command.CommandText="RESTORE FILELISTONLY FROM DISK=@file";
        var moves=new List<string>();
        using(var files=await command.ExecuteReaderAsync())
        {
            while(await files.ReadAsync())
            {
                string logical=(string)files["LogicalName"];
                string type=(string)files["Type"];
                if(type!="D" && type!="L")throw new InvalidOperationException("Bản thử chỉ hỗ trợ tệp dữ liệu và nhật ký SQL thông thường.");
                var physical=Path.Combine(type=="L"?logPath:dataPath,target+"_"+moves.Count+(type=="L"?".ldf":".mdf"));
                moves.Add("MOVE N'"+logical.Replace("'","''")+"' TO N'"+physical.Replace("'","''")+"'");
            }
        }
        command.Parameters.AddWithValue("@target",target);
        command.CommandText="RESTORE DATABASE @target FROM DISK=@file WITH CHECKSUM, "+string.Join(", ",moves);
        await command.ExecuteNonQueryAsync();
        return "Đã khôi phục bản thử trong SSMS: "+target;
    }
    public void Init(){
        lock(gate){
            if(ready)return;
            var settings=new SqlConnectionStringBuilder(Connection);
            string name=settings.InitialCatalog;
            settings.InitialCatalog="master";
            using var master=new SqlConnection(settings.ConnectionString);
            master.Open();
            using var create=new SqlCommand("IF DB_ID(@name) IS NULL EXEC('CREATE DATABASE '+@quoted)",master);
            create.Parameters.AddWithValue("@name",name);
            create.Parameters.AddWithValue("@quoted","["+name.Replace("]","]]")+"]");
            create.ExecuteNonQuery();
            Run("SET XACT_ABORT ON; BEGIN TRAN; "+File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Database.sql"))+" COMMIT;");
            ready=true;
        }
    }
    public void Run(string sql, params object[] values){using var db=new SqlConnection(Connection);db.Open();using var cmd=new SqlCommand(sql,db);
        for(int i=0;i<values.Length;i++)cmd.Parameters.AddWithValue("@p"+i,values[i]);cmd.ExecuteNonQuery();}
    public async Task RunAsync(string sql, params object[] values)
    {
        using var db = new SqlConnection(Connection);
        await db.OpenAsync();
        using var cmd = new SqlCommand(sql, db);
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("@p" + i, values[i]);
        await cmd.ExecuteNonQueryAsync();
    }
    public List<T> Read<T>(string sql,Func<SqlDataReader,T> map,params object[] values){using var db=new SqlConnection(Connection);db.Open();using var cmd=new SqlCommand(sql,db);for(int i=0;i<values.Length;i++)cmd.Parameters.AddWithValue("@p"+i,values[i]);using var reader=cmd.ExecuteReader();var rows=new List<T>();while(reader.Read())rows.Add(map(reader));return rows;}
}


