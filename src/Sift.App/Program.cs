using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Velopack;
using Sift.App.Services;
using Sift.API.Extensions;
using Sift.Core.Extensions;
using Sift.Core.Interfaces;
using Sift.Core.Services;
using Sift.Data.Extensions;
#if ENABLE_MEMORY_READER
using Sift.Memory;
#endif

namespace Sift.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run();

        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Sift");
        Directory.CreateDirectory(dataDir);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Debug()
            .WriteTo.File(
                Path.Combine(dataDir, "logs", "sift-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7)
            .CreateLogger();

        try
        {
            Log.Information("Sift starting up");

            var services = new ServiceCollection();

            services.AddLogging(builder => builder.AddSerilog(dispose: true));

            services.AddSiftCore();
            services.AddSiftApi();
            services.AddSiftData(dataDir);

#if ENABLE_MEMORY_READER
            services.AddSiftMemory();
#else
            services.AddSingleton<NullGameMemoryReader>();
            services.AddSingleton<IGameMemoryReader>(sp =>
                new PermissionedGameMemoryReader(
                    sp.GetRequiredService<IMemoryReaderSettingsService>(),
                    sp.GetRequiredService<NullGameMemoryReader>()));
#endif

            var presetsDir = Path.Combine(dataDir, "presets");
            services.AddSingleton<ICraftingPresetService>(sp =>
                new CraftingPresetService(presetsDir, sp.GetRequiredService<ILogger<CraftingPresetService>>()));

            services.AddSingleton<IClipboardService, ClipboardService>();
            services.AddSingleton<ClipboardMonitorService>();
            services.AddSingleton<IClipboardMonitorService>(sp => sp.GetRequiredService<ClipboardMonitorService>());
            services.AddSingleton<ViewManager>();
            services.AddSingleton<ISettingsWindowService>(sp => sp.GetRequiredService<ViewManager>());
            services.AddSingleton<IOverlayWindowService>(sp => sp.GetRequiredService<ViewManager>());
            services.AddSingleton<ITradeLoginService>(sp => sp.GetRequiredService<ViewManager>());
            services.AddSingleton<HotkeyServiceHolder>();
            services.AddSingleton<IHotkeyService>(sp => sp.GetRequiredService<HotkeyServiceHolder>());
            services.AddSingleton<UpdateService>();
            services.AddSingleton<UpdateNotificationService>();
            services.AddSingleton<IUpdateNotificationService>(sp => sp.GetRequiredService<UpdateNotificationService>());
            services.AddSingleton<GameInputService>();
            services.AddSingleton<GlobalHotkeyService>();
            services.AddSingleton<ChatCommandService>();
            services.AddSingleton<IChatCommandService>(sp => sp.GetRequiredService<ChatCommandService>());

            services.AddWpfBlazorWebView();
#if DEBUG
            services.AddBlazorWebViewDeveloperTools();
#endif

            var serviceProvider = services.BuildServiceProvider();

            var app = new App(serviceProvider);
            app.Run();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Application terminated unexpectedly");
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
