using Cumba.Shell;
using Microsoft.UI.Xaml;

namespace Cumba;

public partial class App : Application
{
    private AppHost? host;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log.Write($"unhandled {e.Exception}");
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        host = await AppHost.StartAsync(LaunchOptions.Current);
    }
}
