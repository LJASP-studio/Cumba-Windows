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
        try
        {
            host = await AppHost.StartAsync(LaunchOptions.Current);
        }
        catch (Exception e)
        {
            StartFailure.Show(e);
        }
    }
}
