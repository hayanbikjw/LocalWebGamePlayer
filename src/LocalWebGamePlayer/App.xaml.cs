using Microsoft.UI.Xaml;

namespace LocalWebGamePlayer;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 실행 파일에 파일이나 폴더를 끌어다 놓으면 인수로 전달된다.
        var initialPath = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault();

        _window = new MainWindow(initialPath);
        _window.Activate();
    }
}
