-- Optional: dedicated SQL Server login for the ProHorizon Task Portal (option B in DEPLOY.md).
-- Run in SSMS as a SQL Server administrator. Change the password first.
-- Requires "SQL Server and Windows Authentication mode" (Server properties > Security).

CREATE LOGIN prohorizon_app WITH PASSWORD = 'CHANGE_ME_to_a_strong_password!', CHECK_POLICY = ON;
GO
-- lets the portal create the ProHorizonTasks database on its first start
ALTER SERVER ROLE dbcreator ADD MEMBER prohorizon_app;
GO
-- If a DBA prefers to create the database instead, run this block instead of the dbcreator line above:
-- CREATE DATABASE ProHorizonTasks;
-- GO
-- USE ProHorizonTasks;
-- CREATE USER prohorizon_app FOR LOGIN prohorizon_app;
-- ALTER ROLE db_owner ADD MEMBER prohorizon_app;
-- GO
--
-- Connection string for install-iis.ps1:
--   Server=YOUR_SQL_SERVER;Database=ProHorizonTasks;User Id=prohorizon_app;Password=...;TrustServerCertificate=True
