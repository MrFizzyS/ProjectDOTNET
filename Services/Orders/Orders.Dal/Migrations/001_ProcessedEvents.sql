IF OBJECT_ID(N'dbo.ProcessedEvents',N'U') IS NULL
CREATE TABLE dbo.ProcessedEvents (
 EventId uniqueidentifier NOT NULL CONSTRAINT PK_ProcessedEvents PRIMARY KEY,
 EventType nvarchar(100) NULL,
 ProcessedAt datetime2(3) NOT NULL CONSTRAINT DF_ProcessedEvents_ProcessedAt DEFAULT SYSUTCDATETIME());
GO
IF COL_LENGTH(N'dbo.ProductSnapshot', N'SourceUpdatedAt') IS NULL
ALTER TABLE dbo.ProductSnapshot ADD SourceUpdatedAt datetime2(3) NULL;
GO