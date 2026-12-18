using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using PlotterTool.App;
using PlotterTool.Core.Application.Services;
using PlotterTool.Core.Domain.Serialization;
using PlotterTool.Core.Infrastructure.Serial;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.App;

/// <summary>
/// Interaktionslogik för App.xaml
/// </summary>
public partial class App : Application
{
    public static IServiceProvider? Services { get; private set; }

    public App()
    {
        DispatcherUnhandledException += (s, e) =>
        {
            try { File.AppendAllText("crash.log", e.Exception + Environment.NewLine); } catch { }
            e.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try { File.AppendAllText("crash.log", e.ExceptionObject + Environment.NewLine); } catch { }
        };

        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            try { File.AppendAllText("crash.log", e.Exception + Environment.NewLine); } catch { }
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Services = Bootstrapper.ConfigureServices();

        var mainWindow = Services.GetRequiredService<Views.MainWindow>();
        mainWindow.Show();
    }
}
