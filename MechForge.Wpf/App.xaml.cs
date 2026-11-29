using MechForge.Cad;
using MechForge.Core.Analysis;
using MechForge.Core.Contracts;
using MechForge.Persistence;
using MechForge.Wpf.Services;
using MechForge.Wpf.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.IO;
using System.Windows;
using WpfRes = MechForge.Wpf.Properties.Resources;

namespace MechForge.Wpf;

public partial class App : Application
{
    private IHost? _host;

    private async void OnStartup(object sender, StartupEventArgs e)
    {
        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            WpfRes.AppDataFolderName);
        Directory.CreateDirectory(dataDir);
        var dbPath = Path.Combine(dataDir, WpfRes.DatabaseFileName);

        _host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddDbContextFactory<MechForgeDbContext>(options =>
                    options.UseSqlite(string.Format(WpfRes.Fmt_SqliteConnectionString, dbPath)));

                services.AddSingleton<JsonProjectStorage>();
                services.AddSingleton<EfCoreProjectStorage>();
                services.AddSingleton<IProjectStorage>(sp => sp.GetRequiredService<EfCoreProjectStorage>());
                services.AddSingleton<ICadService, AdaptiveCadService>();
                services.AddSingleton<IFileDialogService, WpfFileDialogService>();
                services.AddSingleton<AnalysisRunner>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

        await _host.StartAsync();

        var dbFactory = _host.Services.GetRequiredService<IDbContextFactory<MechForgeDbContext>>();
        await EnsureDatabaseSchemaUpToDateAsync(dbFactory, dbPath);

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
        base.OnExit(e);
    }

    private static async Task EnsureDatabaseSchemaUpToDateAsync(IDbContextFactory<MechForgeDbContext> dbFactory, string dbPath)
    {
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            await db.Database.EnsureCreatedAsync();

            var conn = db.Database.GetDbConnection();
            await conn.OpenAsync();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = WpfRes.Sql_CheckCadFilesTable;
                var exists = Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
                if (exists)
                    return;
            }
            finally
            {
                await conn.CloseAsync();
            }
        }

        // Legacy database file without split CAD tables: recreate cleanly
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(dbPath))
        {
            var backupPath = dbPath + WpfRes.DbBackupSuffix;
            File.Copy(dbPath, backupPath, overwrite: true);
            File.Delete(dbPath);
        }

        await using var freshDb = await dbFactory.CreateDbContextAsync();
        await freshDb.Database.EnsureCreatedAsync();
    }
}
