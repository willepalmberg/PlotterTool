using Microsoft.Extensions.DependencyInjection;
using PlotterTool.Core.Application.Services;
using PlotterTool.Core.Domain.Serialization;
using PlotterTool.Core.Infrastructure.Serial;
using PlotterTool.UI.ViewModels;
using PlotterTool.UI.Input;
using PlotterTool.UI.Rendering;
using PlotterTool.UI.Infrastructure;
using PlotterTool.UI.Views.Dialogs;

namespace PlotterTool.App
{
    /// <summary>
    /// DI container konfiguration och service registration.
    /// </summary>
    public static class Bootstrapper
    {
        public static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            // Core services
            services.AddSingleton<SerialPortWrapper>(_ => new SerialPortWrapper(""));
            services.AddSingleton<MachineControlService>();
            services.AddSingleton<UndoRedoService>(_ => new UndoRedoService(AppSettings.Current.UndoSteps));
            services.AddSingleton<FillCacheService>();
            services.AddSingleton<AppSettings>(AppSettings.Current);

            // UI Services
            services.AddSingleton<ThemeService>();
            services.AddSingleton<InputHandler>();
            services.AddSingleton<RenderEngine>();
            services.AddSingleton<ViewManager>();

            // ViewModels
            services.AddSingleton<MainViewModel>();

            // Views (transient för att kunna skapa nya instanser)
            services.AddTransient<Views.MainWindow>();
            services.AddTransient<SettingsWindow>();
            services.AddTransient<EdgeDetectionWindow>();
            services.AddTransient<SplashScreen>();

            return services.BuildServiceProvider();
        }
    }
}