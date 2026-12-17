using Dark.Net;
using FluentDialogs;
using FluentDialogs.Enums;
using Microsoft.Extensions.DependencyInjection;
using PlotterTool.App;
using System.IO;
using System.Windows;

namespace PlotterTool
{
    public partial class App : Application
    {
        public static IServiceProvider? Services { get; private set; }

        public App()
        {
            DispatcherUnhandledException += (s, e) =>
            {
                File.AppendAllText("crash.log", e.Exception + Environment.NewLine);
                e.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                File.AppendAllText("crash.log", e.ExceptionObject + Environment.NewLine);

            TaskScheduler.UnobservedTaskException += (s, e) =>
                File.AppendAllText("crash.log", e.Exception + Environment.NewLine);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Set system theme
            const Theme processTheme = Theme.Auto;
            var darkNet = DarkNet.Instance;
            darkNet.SetCurrentProcessTheme(processTheme);

            // Configure DI
            var services = new ServiceCollection();
            services.AddFluentDialogs(options => options.DefaultPreset = MessageBoxTheme.Dark);

            // Add bootstrapper services
            var bootstrapperServices = Bootstrapper.ConfigureServices();
            foreach (var svc in bootstrapperServices.GetServices<IServiceProvider>())
            {
                // Bootstrapper returns IServiceProvider, we need to copy its services
            }

            // Instead, build directly from bootstrapper
            Services = Bootstrapper.ConfigureServices();

            // Show splash screen
            var splash = Services.GetRequiredService<Views.Dialogs.SplashScreen>();
            splash.Show();

            // Initialize theme service
            var themeService = Services.GetRequiredService<ThemeService>();
            themeService.Initialize();

            // Create and show main window
            var mainWindow = Services.GetRequiredService<Views.MainWindow>();
            mainWindow.Show();

            splash.Close();
        }
    }
}