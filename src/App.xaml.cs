using Microsoft.UI.Xaml;

namespace Oblivious;

public partial class App : Application
{
    private MainWindow? _window;
    internal static bool IsSelfTest { get; } = Environment.GetCommandLineArgs().Skip(1).SequenceEqual(["--self-test"]);

    public App()
    {
        InitializeComponent();
#if VERIFY
        UnhandledException += (_, e) => File.AppendAllText(Probe.Log, e.Exception + Environment.NewLine);
#endif
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
#if VERIFY
        try
        {
            _window = new MainWindow();
            _window.AppWindow.Move(new Windows.Graphics.PointInt32(-18000,-18000));
            _window.AppWindow.Show(false);
            _window.VerifyAsync();
        }
        catch (Exception ex) { File.AppendAllText(Probe.Log, ex.ToString()); Exit(); }
#else
        _window = new MainWindow();
        if (IsSelfTest)
        {
            Environment.ExitCode = 2;
            _window.AppWindow.Move(new Windows.Graphics.PointInt32(-18000, -18000));
            _window.AppWindow.Show(false);
            _window.CheckReleaseAsync();
        }
        else _window.Activate();
#endif
    }
}
