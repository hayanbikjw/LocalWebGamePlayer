using Microsoft.UI.Xaml;

namespace LocalWebGamePlayer;

public partial class App : Application
{
    // 설치·제거 프로그램이 실행 중인 앱을 알아볼 수 있게 앱이 끝날 때까지 들고 있는다.
    // 이름은 installer의 AppMutex와 같아야 한다.
    private readonly Mutex _runningMarker;

    private Window? _window;

    public App()
    {
        _runningMarker = new Mutex(false, "LocalWebGamePlayer.Running");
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
