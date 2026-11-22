using System.Threading;

namespace PlayOrder.Game;

/// <summary>
/// Captures the Godot main-thread SynchronizationContext, matching STS2 AI Agent's
/// GameThread. All screen/context lookups and UI clicks must run on this context;
/// coroutine continuations after SceneTree.ProcessFrame are not guaranteed to.
/// </summary>
public static class GameThread
{
    private static SynchronizationContext? _context;
    private static int _threadId;

    public static bool IsCurrent =>
        _context != null && Environment.CurrentManagedThreadId == _threadId;

    public static bool IsInitialized => _context != null;

    public static void Initialize()
    {
        if (_context != null) return;
        _context = SynchronizationContext.Current;
        _threadId = Environment.CurrentManagedThreadId;
        Log.Info($"GameThread captured context={( _context != null )} managedThread={_threadId}");
    }

    public static Task InvokeAsync(Action action)
    {
        if (_context == null || IsCurrent)
        {
            action();
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.Post(_ =>
        {
            try
            {
                action();
                tcs.TrySetResult(true);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        }, null);
        return tcs.Task;
    }

    public static Task<T> InvokeAsync<T>(Func<T> action)
    {
        if (_context == null || IsCurrent)
        {
            return Task.FromResult(action());
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.Post(_ =>
        {
            try
            {
                tcs.TrySetResult(action());
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        }, null);
        return tcs.Task;
    }

    public static void Post(Action action)
    {
        if (_context == null || IsCurrent)
        {
            action();
            return;
        }
        _context.Post(_ => action(), null);
    }
}
