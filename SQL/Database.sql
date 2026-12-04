IF OBJECT_ID('Devices') IS NULL
BEGIN
CREATE TABLE Devices(Id int IDENTITY PRIMARY KEY, Name nvarchar(100) NOT NULL, IP varchar(45) NOT NULL UNIQUE, Room nvarchar(100) NOT NULL);
CREATE TABLE Links(A int REFERENCES Devices, B int REFERENCES Devices, Cost int NOT NULL CHECK(Cost>0), PRIMARY KEY(A,B),CHECK(A<B));
CREATE TABLE Checks(Id bigint IDENTITY PRIMARY KEY, DeviceId int REFERENCES Devices ON DELETE CASCADE, At datetime2 DEFAULT SYSUTCDATETIME(), RTT bigint NULL);
INSERT Devices(Name,IP,Room) VALUES(N'Router trung tâm','192.0.2.1',N'Nhà A / Phòng máy'),(N'Switch tầng 1','192.0.2.2',N'Nhà A / Tầng 1'),(N'AP thư viện','192.0.2.3',N'Thư viện'),(N'Máy trạm 01','192.0.2.4',N'Phòng B201');
INSERT Links VALUES(1,2,1),(2,3,2),(2,4,3),(1,3,5);
END
IF COL_LENGTH('Devices','Monitored') IS NULL ALTER TABLE Devices ADD Monitored bit NOT NULL DEFAULT 0;
IF OBJECT_ID('Accounts') IS NULL CREATE TABLE Accounts(Username nvarchar(80) PRIMARY KEY, PasswordHash nvarchar(512) NOT NULL, Role varchar(16) NOT NULL CHECK(Role='Admin'));
IF OBJECT_ID('AuditLog') IS NULL CREATE TABLE AuditLog(Id bigint IDENTITY PRIMARY KEY, At datetime2 DEFAULT SYSUTCDATETIME(), Username nvarchar(80), Action nvarchar(200));
IF COL_LENGTH('AuditLog','BrowserId') IS NULL ALTER TABLE AuditLog ADD BrowserId uniqueidentifier NULL;
IF COL_LENGTH('AuditLog','SourceIP') IS NULL ALTER TABLE AuditLog ADD SourceIP varchar(64) NULL;
IF COL_LENGTH('AuditLog','UserAgent') IS NULL ALTER TABLE AuditLog ADD UserAgent nvarchar(512) NULL;



IF OBJECT_ID('MaintenanceJobs') IS NULL
CREATE TABLE MaintenanceJobs(
 Id int IDENTITY PRIMARY KEY, DeviceId int NOT NULL REFERENCES Devices ON DELETE CASCADE,
 Category nvarchar(40) NOT NULL, TaskName nvarchar(200) NOT NULL, CreatedBy nvarchar(80) NOT NULL,
 CreatedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), FinishedAt datetime2 NULL, Result nvarchar(300) NULL);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('Checks') AND name='IX_Checks_Device_Id')
 CREATE INDEX IX_Checks_Device_Id ON Checks(DeviceId,Id DESC) INCLUDE(RTT,At);
IF COL_LENGTH('Devices','Kind') IS NULL ALTER TABLE Devices ADD
 Kind nvarchar(80) NOT NULL DEFAULT N'', Maker nvarchar(80) NOT NULL DEFAULT N'',
 Model nvarchar(80) NOT NULL DEFAULT N'', AssetTag nvarchar(80) NOT NULL DEFAULT N'',
 Installed date NULL, Warranty date NULL, NextMaintenance date NULL;
IF COL_LENGTH('MaintenanceJobs','AlertCheckId') IS NULL ALTER TABLE MaintenanceJobs ADD AlertCheckId bigint NULL;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('MaintenanceJobs') AND name='UX_MaintenanceJobs_Alert')
 EXEC(N'CREATE UNIQUE INDEX UX_MaintenanceJobs_Alert ON MaintenanceJobs(AlertCheckId) WHERE AlertCheckId IS NOT NULL');

IF OBJECT_ID('WebClients') IS NULL
CREATE TABLE WebClients(
    IP varchar(45) PRIMARY KEY,
    FirstSeen datetime2 NOT NULL,
    LastSeen datetime2 NOT NULL
);

IF COL_LENGTH('WebClients','ClientOS') IS NULL
 ALTER TABLE WebClients ADD ClientOS nvarchar(32) NULL, Browser nvarchar(40) NULL;

IF OBJECT_ID('LanIdentity') IS NULL CREATE TABLE LanIdentity(Mac varchar(17) PRIMARY KEY,IP varchar(45) NOT NULL,Status tinyint NOT NULL DEFAULT 0,FirstSeen datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),LastSeen datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
IF OBJECT_ID('SecurityEvents') IS NULL CREATE TABLE SecurityEvents(Id bigint IDENTITY PRIMARY KEY, Subject nvarchar(80) NOT NULL,Detail nvarchar(max) NOT NULL,Actor nvarchar(80) NOT NULL,At datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
IF OBJECT_ID('HostBaseline') IS NULL CREATE TABLE HostBaseline(Id int PRIMARY KEY, Approved nvarchar(max) NOT NULL,LastObserved nvarchar(max) NOT NULL);

IF OBJECT_ID('dbo.PingEpisodes') IS NULL EXEC(N'CREATE VIEW dbo.PingEpisodes AS             WITH runs AS (
                SELECT *,COUNT(RTT) OVER(PARTITION BY DeviceId ORDER BY Id ROWS UNBOUNDED PRECEDING) AS grp FROM Checks
            ), misses AS (
                SELECT *,ROW_NUMBER() OVER(PARTITION BY DeviceId,grp ORDER BY Id) AS n FROM runs WHERE RTT IS NULL
            ), episodes AS (
                SELECT DeviceId,grp,MAX(CASE WHEN n=3 THEN At END) AS Opened,COUNT(*) AS Failures,MAX(Id) AS LastId
                FROM misses GROUP BY DeviceId,grp HAVING COUNT(*)>=3
            )
            SELECT e.DeviceId,e.Opened,e.Failures,e.LastId,recovery.At Recovered FROM episodes e
            OUTER APPLY(SELECT TOP(1) At FROM Checks WHERE DeviceId=e.DeviceId AND Id>e.LastId AND RTT IS NOT NULL ORDER BY Id)recovery');
IF OBJECT_ID('dbo.BackupLog') IS NULL CREATE TABLE dbo.BackupLog(Id uniqueidentifier PRIMARY KEY, At datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), Actor nvarchar(80) NOT NULL);
IF OBJECT_ID('dbo.LanOptions') IS NULL BEGIN
 CREATE TABLE dbo.LanOptions(Id int PRIMARY KEY, NetworkKey nvarchar(200) NULL, KeepDays int NOT NULL DEFAULT 0);
 INSERT dbo.LanOptions(Id) VALUES(1);
END;
IF COL_LENGTH('Devices','IntervalSec') IS NULL ALTER TABLE Devices ADD IntervalSec int NOT NULL DEFAULT 3;
IF COL_LENGTH('Checks','ObservedIP') IS NULL ALTER TABLE Checks ADD ObservedIP varchar(45), ObservedMac varchar(17), Planned bit NOT NULL DEFAULT 0;
IF OBJECT_ID('dbo.MaintenanceWindow') IS NULL CREATE TABLE dbo.MaintenanceWindow(Id bigint IDENTITY PRIMARY KEY,DeviceId int NOT NULL REFERENCES Devices ON DELETE CASCADE,Starts datetime2 NOT NULL,Ends datetime2 NOT NULL,Actor nvarchar(80) NOT NULL,CHECK(Ends>Starts));
IF OBJECT_ID('dbo.HourlyPing') IS NULL CREATE TABLE dbo.HourlyPing(DeviceId int NOT NULL REFERENCES Devices ON DELETE CASCADE,Bucket datetime2 NOT NULL,Total bigint NOT NULL,Replies bigint NOT NULL,RttSum bigint NOT NULL,PRIMARY KEY(DeviceId,Bucket));
IF OBJECT_ID('dbo.ServiceWatch') IS NULL CREATE TABLE dbo.ServiceWatch(DeviceId int PRIMARY KEY REFERENCES Devices ON DELETE CASCADE, Port int NOT NULL, Path nvarchar(250) NOT NULL,Tls bit NOT NULL,CheckedAt datetime2,Result nvarchar(100));
IF OBJECT_ID('dbo.AlertPeriods') IS NULL BEGIN
 CREATE TABLE dbo.AlertPeriods(DeviceId int NOT NULL REFERENCES Devices ON DELETE CASCADE,Opened datetime2 NOT NULL,Failures int NOT NULL,LastId bigint PRIMARY KEY,Recovered datetime2);
 INSERT dbo.AlertPeriods SELECT DeviceId,Opened,Failures,LastId,Recovered FROM dbo.PingEpisodes;
 CREATE UNIQUE INDEX UX_Alert_Open ON dbo.AlertPeriods(DeviceId) WHERE Recovered IS NULL;
END;
EXEC(N'ALTER VIEW dbo.PingEpisodes AS SELECT DeviceId,Opened,Failures,LastId,Recovered FROM dbo.AlertPeriods');
IF OBJECT_ID('dbo.CapturePing') IS NULL EXEC(N'CREATE TRIGGER dbo.CapturePing ON dbo.Checks AFTER INSERT AS
BEGIN
 SET NOCOUNT ON;
 UPDATE c SET ObservedIP=d.IP,ObservedMac=identityRow.Mac,Planned=IIF(w.Id IS NULL,0,1)
 FROM inserted i JOIN Checks c ON c.Id=i.Id JOIN Devices d ON d.Id=i.DeviceId
 OUTER APPLY(SELECT TOP(1) Mac FROM LanIdentity WHERE IP=d.IP AND LastSeen BETWEEN DATEADD(second,-60,i.At) AND i.At ORDER BY LastSeen DESC,Mac) identityRow
 OUTER APPLY(SELECT TOP(1) Id FROM MaintenanceWindow WHERE DeviceId=d.Id AND Starts<=i.At AND Ends>i.At) w;
 DECLARE @device int,@id bigint,@at datetime2,@rtt bigint,@planned bit;
 DECLARE samples CURSOR LOCAL FAST_FORWARD FOR SELECT c.DeviceId,c.Id,c.At,c.RTT,c.Planned FROM inserted i JOIN Checks c ON c.Id=i.Id ORDER BY c.Id;
 OPEN samples; FETCH NEXT FROM samples INTO @device,@id,@at,@rtt,@planned;
 WHILE @@FETCH_STATUS=0 BEGIN
 IF @rtt IS NOT NULL OR @planned=1
   UPDATE AlertPeriods SET Recovered=@at WHERE DeviceId=@device AND Recovered IS NULL;
 ELSE BEGIN
   UPDATE AlertPeriods WITH(UPDLOCK,HOLDLOCK) SET Failures=Failures+1,LastId=@id WHERE DeviceId=@device AND Recovered IS NULL;
   IF @@ROWCOUNT=0 AND (SELECT COUNT(*) FROM (SELECT TOP(3) RTT,Planned FROM Checks WHERE DeviceId=@device AND Id<=@id ORDER BY Id DESC) recent WHERE RTT IS NULL AND Planned=0)=3
     INSERT AlertPeriods VALUES(@device,@at,3,@id,NULL);
 END;
 FETCH NEXT FROM samples INTO @device,@id,@at,@rtt,@planned;
 END; CLOSE samples; DEALLOCATE samples;
END');

IF OBJECT_ID('dbo.ServiceEvent') IS NULL CREATE TABLE dbo.ServiceEvent(Id bigint IDENTITY PRIMARY KEY,DeviceId int NOT NULL REFERENCES Devices ON DELETE CASCADE,Url nvarchar(350) NOT NULL,Result nvarchar(100) NOT NULL,At datetime2 NOT NULL);


IF OBJECT_ID('dbo.SoftwareInventory') IS NULL CREATE TABLE dbo.SoftwareInventory(
 Id int IDENTITY PRIMARY KEY, DeviceId int NOT NULL REFERENCES Devices ON DELETE CASCADE, Kind nvarchar(30) NOT NULL, Title nvarchar(100) NOT NULL, Version nvarchar(80) NOT NULL, UNIQUE(DeviceId,Kind,Title));
IF OBJECT_ID('dbo.CableInventory') IS NULL CREATE TABLE dbo.CableInventory(
 Id int IDENTITY PRIMARY KEY, Code nvarchar(80) NOT NULL UNIQUE, Rack nvarchar(100) NOT NULL,
 Src int NOT NULL REFERENCES Devices, SrcPort nvarchar(50) NOT NULL, Dst int NOT NULL REFERENCES Devices, DstPort nvarchar(50) NOT NULL,CHECK(Src<>Dst));
IF OBJECT_ID('dbo.NetworkPlans') IS NULL CREATE TABLE dbo.NetworkPlans(
 Id int IDENTITY PRIMARY KEY, Title nvarchar(100) NOT NULL, Vlan int NOT NULL CHECK(Vlan BETWEEN 1 AND 4094), Cidr varchar(24) NOT NULL, UNIQUE(Vlan,Cidr));
IF OBJECT_ID('dbo.DeviceLocation') IS NULL CREATE TABLE dbo.DeviceLocation(
 DeviceId int PRIMARY KEY REFERENCES Devices ON DELETE CASCADE, Building nvarchar(30) NOT NULL, FloorName nvarchar(20) NOT NULL, RoomName nvarchar(30) NOT NULL, Spot nvarchar(80) NOT NULL);

IF OBJECT_ID('dbo.DevicePlan') IS NULL CREATE TABLE dbo.DevicePlan(DeviceId int PRIMARY KEY REFERENCES Devices ON DELETE CASCADE,PlanId int NOT NULL REFERENCES NetworkPlans ON DELETE CASCADE);
IF OBJECT_ID('dbo.ReviewedPeer') IS NULL CREATE TABLE dbo.ReviewedPeer(IP varchar(45) PRIMARY KEY,Purpose nvarchar(150) NOT NULL,ReviewedBy nvarchar(80) NOT NULL,At datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
IF OBJECT_ID('dbo.IncidentLog') IS NULL CREATE TABLE dbo.IncidentLog(Id int IDENTITY PRIMARY KEY,JobId int NOT NULL REFERENCES MaintenanceJobs ON DELETE CASCADE,At datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),Actor nvarchar(80) NOT NULL,Note nvarchar(300) NOT NULL);
IF COL_LENGTH('MaintenanceJobs','EpisodeStart') IS NULL ALTER TABLE MaintenanceJobs ADD EpisodeStart datetime2 NULL;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('MaintenanceJobs') AND name='UX_Job_Episode') EXEC(N'CREATE UNIQUE INDEX UX_Job_Episode ON MaintenanceJobs(DeviceId,EpisodeStart) WHERE EpisodeStart IS NOT NULL');
 
IF OBJECT_ID('dbo.IPReservation') IS NULL CREATE TABLE dbo.IPReservation(
 PlanId int NOT NULL REFERENCES NetworkPlans ON DELETE CASCADE,
 IP varchar(15) NOT NULL, Purpose nvarchar(100) NOT NULL, PRIMARY KEY(PlanId,IP));