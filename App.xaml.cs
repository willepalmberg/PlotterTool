using Dark.Net;
using FluentDialogs;
using FluentDialogs.Enums;
using Microsoft.Extensions.DependencyInjection;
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
            const Theme processTheme = Theme.Auto;
            IDarkNet darkNet = DarkNet.Instance;
            darkNet.SetCurrentProcessTheme(processTheme);

            var services = new ServiceCollection();
            services.AddFluentDialogs(options =>
            {
                options.DefaultPreset = MessageBoxTheme.Dark;
            });
            Services = services.BuildServiceProvider();
        }

    }

}
