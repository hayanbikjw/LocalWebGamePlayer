namespace LocalWebGamePlayer.Core;

/// <summary>
/// 게임 페이지의 연결 수를 세고, 모두 끊긴 채 유예 시간이 지나면 알린다.
/// 유예 시간은 새로고침이나 페이지 이동을 종료로 오인하지 않기 위한 것이다.
/// 한 번도 연결되지 않은 상태에서는 알리지 않는다.
/// </summary>
internal sealed class SessionTracker(TimeSpan gracePeriod, Action onAllLeft) : IDisposable
{
    private readonly Lock _lock = new();
    private Timer? _timer;
    private int _connections;
    private int _generation;
    private bool _disposed;

    public void Connected()
    {
        lock (_lock)
        {
            _connections++;
            CancelTimer();
        }
    }

    public void Disconnected()
    {
        lock (_lock)
        {
            _connections--;
            if (_connections > 0 || _disposed)
            {
                return;
            }

            CancelTimer();
            _timer = new Timer(OnElapsed, _generation, gracePeriod, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            CancelTimer();
        }
    }

    private void CancelTimer()
    {
        _generation++;
        _timer?.Dispose();
        _timer = null;
    }

    private void OnElapsed(object? state)
    {
        lock (_lock)
        {
            if (_disposed || _connections > 0 || (int)state! != _generation)
            {
                return;
            }
        }

        onAllLeft();
    }
}
