using System.Runtime.InteropServices;
using LocalWebGamePlayer.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;

namespace LocalWebGamePlayer;

public sealed partial class MainWindow : Window
{
    private const string AppTitle = "Local Web Game Player";

    private GameServer? _server;
    private bool _busy;
    private bool _closing;
    private string? _initialPath;

    public MainWindow(string? initialPath)
    {
        InitializeComponent();

        _initialPath = initialPath;
        Title = AppTitle;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        ResizeInLogicalPixels(600, 440);

        AppWindow.Closing += OnClosing;
        Root.Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialPath is { } path)
        {
            _initialPath = null;
            await LaunchAsync(path);
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var accepts = CanAcceptInput && e.DataView.Contains(StandardDataFormats.StorageItems);
        e.AcceptedOperation = accepts ? DataPackageOperation.Copy : DataPackageOperation.None;
        if (accepts)
        {
            e.DragUIOverride.Caption = "게임 실행";
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!CanAcceptInput || !e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        string? path = null;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            path = items.Count > 0 ? items[0].Path : null;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            path = null;
        }
        finally
        {
            // 탐색기가 기다리지 않도록 게임 실행 전에 끌어놓기를 끝낸다.
            deferral.Complete();
        }

        if (!string.IsNullOrEmpty(path))
        {
            await LaunchAsync(path);
        }
        else
        {
            await ShowMessageAsync("열 수 없음", "끌어다 놓은 항목의 경로를 확인할 수 없습니다.");
        }
    }

    private async void OnPickFolderClick(object sender, RoutedEventArgs e)
    {
        await PickAndLaunchAsync(async () =>
        {
            var picker = new FolderPicker(AppWindow.Id) { CommitButtonText = "게임 실행" };
            return (await picker.PickSingleFolderAsync())?.Path;
        });
    }

    private async void OnPickFileClick(object sender, RoutedEventArgs e)
    {
        await PickAndLaunchAsync(async () =>
        {
            var picker = new FileOpenPicker(AppWindow.Id) { CommitButtonText = "게임 실행" };
            picker.FileTypeFilter.Add(".html");
            picker.FileTypeFilter.Add(".htm");
            return (await picker.PickSingleFileAsync())?.Path;
        });
    }

    private async void OnStopClick(object sender, RoutedEventArgs e) => await StopGameAsync();

    private bool CanAcceptInput => !_busy && _server is null;

    private async Task PickAndLaunchAsync(Func<Task<string?>> pick)
    {
        if (!CanAcceptInput)
        {
            return;
        }

        string? path;
        SetBusy(true);
        try
        {
            path = await pick();
        }
        catch (COMException ex)
        {
            await ShowMessageAsync("선택 창을 열 수 없음", ex.Message);
            return;
        }
        finally
        {
            SetBusy(false);
        }

        if (path is not null)
        {
            await LaunchAsync(path);
        }
    }

    private async Task LaunchAsync(string path)
    {
        if (!CanAcceptInput)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await Task.Run(() => GameResolver.Resolve(path));
            if (result.Error is not null)
            {
                await ShowMessageAsync("실행할 수 없음", result.Error);
                return;
            }

            var location = result.Candidates.Count == 1
                ? result.Candidates[0]
                : await ChooseGameAsync(path, result.Candidates);
            if (location is null)
            {
                return;
            }

            if (!DefaultBrowser.IsAvailable())
            {
                await ShowBrowserMissingAsync();
                return;
            }

            var server = await GameServer.StartAsync(location);
            server.PlayerLeft += OnPlayerLeft;
            _server = server;
            ShowRunning(true);

            if (!DefaultBrowser.TryOpen(server.Url))
            {
                await StopGameAsync();
                await ShowBrowserMissingAsync();
            }
        }
        catch (Exception ex)
        {
            await StopGameAsync();
            await ShowMessageAsync("게임을 실행하지 못했습니다", ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnPlayerLeft(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            // 이미 중지했거나 다른 게임을 실행한 뒤에 도착한 알림은 무시한다.
            if (ReferenceEquals(sender, _server))
            {
                await StopGameAsync();
                AppWindow.Show();
            }
        });
    }

    private async Task StopGameAsync()
    {
        if (_server is not { } server)
        {
            return;
        }

        StopButton.IsEnabled = false;
        server.PlayerLeft -= OnPlayerLeft;
        try
        {
            await server.DisposeAsync();
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // 중지가 제한 시간을 넘겨도 입력 화면으로는 돌아간다.
        }
        finally
        {
            _server = null;
            StopButton.IsEnabled = true;
            ShowRunning(false);
        }
    }

    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_server is null || _closing)
        {
            return;
        }

        // 게임 탭에 중지를 알린 뒤에 창을 닫는다.
        args.Cancel = true;
        _closing = true;
        try
        {
            await StopGameAsync();
        }
        finally
        {
            Close();
        }
    }

    private void ShowRunning(bool running)
    {
        IdlePanel.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        RunningPanel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        PickFolderButton.IsEnabled = !busy;
        PickFileButton.IsEnabled = !busy;
    }

    private async Task<GameLocation?> ChooseGameAsync(string basePath, IReadOnlyList<GameLocation> candidates)
    {
        var list = new ListView
        {
            ItemsSource = candidates.Select(c => Path.GetRelativePath(basePath, c.EntryPath)).ToList(),
            SelectedIndex = 0,
            MaxHeight = 200,
        };
        var dialog = CreateDialog("실행할 파일 선택", list);
        dialog.PrimaryButtonText = "실행";
        dialog.CloseButtonText = "취소";
        dialog.DefaultButton = ContentDialogButton.Primary;

        var answer = await dialog.ShowAsync();
        return answer == ContentDialogResult.Primary && list.SelectedIndex >= 0
            ? candidates[list.SelectedIndex]
            : null;
    }

    private Task ShowBrowserMissingAsync() => ShowMessageAsync(
        "게임을 열 수 없습니다",
        "이 컴퓨터에서 사용할 수 있는 웹 브라우저를 찾지 못했습니다.\n브라우저를 설치한 뒤 다시 시도해 주세요.");

    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = CreateDialog(title, new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        dialog.CloseButtonText = "확인";
        await dialog.ShowAsync();
    }

    private ContentDialog CreateDialog(string title, object content) => new()
    {
        XamlRoot = Root.XamlRoot,
        Title = title,
        Content = content,
    };

    private void ResizeInLogicalPixels(int width, int height)
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(width * scale), (int)(height * scale)));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
