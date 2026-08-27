using System.Diagnostics;

namespace Weather.Platforms.Windows;

/// <summary>
/// Keeps one copy of the app running. A second launch signals the first one to show its
/// window and then exits, which is what makes clicking the shortcut while it sits in the
/// tray feel right.
/// </summary>
internal static class SingleInstance
{
    private const string MutexName = @"Local\Weather.SingleInstance.Mutex";
    private const string SignalName = @"Local\Weather.SingleInstance.Signal";

    private static Mutex? _mutex;
    private static EventWaitHandle? _signal;
    private static CancellationTokenSource? _listenerCts;

    /// <summary>Raised on a background thread when another launch asks for the window.</summary>
    public static event Action? SecondInstanceStarted;

    /// <summary>True when this process is the owner; false when one is already running.</summary>
    public static bool TryAcquire()
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);

            if (!createdNew)
            {
                _mutex.Dispose();
                _mutex = null;
                return false;
            }

            StartListener();
            return true;
        }
        catch (AbandonedMutexException)
        {
            // The previous owner died without releasing; this process inherits it cleanly.
            StartListener();
            return true;
        }
        catch (Exception ex)
        {
            // If the guard itself is broken, running is better than refusing to start.
            Debug.WriteLine($"Single-instance guard failed: {ex}");
            return true;
        }
    }

    /// <summary>Asks the already-running copy to bring its window up.</summary>
    public static void SignalExistingInstance()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(SignalName, out var handle))
            {
                using (handle)
                {
                    handle.Set();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not signal the running instance: {ex}");
        }
    }

    private static void StartListener()
    {
        try
        {
            _signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName);
            _listenerCts = new CancellationTokenSource();

            var signal = _signal;
            var token = _listenerCts.Token;

            var thread = new Thread(() =>
            {
                try
                {
                    var handles = new WaitHandle[] { signal, token.WaitHandle };

                    while (!token.IsCancellationRequested)
                    {
                        var index = WaitHandle.WaitAny(handles);
                        if (index != 0)
                        {
                            break;
                        }

                        try
                        {
                            SecondInstanceStarted?.Invoke();
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Second-instance handler threw: {ex}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Single-instance listener stopped: {ex}");
                }
            })
            {
                IsBackground = true,
                Name = "WeatherSingleInstanceListener"
            };

            thread.Start();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not start the single-instance listener: {ex}");
        }
    }

    public static void Release()
    {
        try
        {
            _listenerCts?.Cancel();
            _listenerCts?.Dispose();
            _listenerCts = null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Stopping the listener threw: {ex}");
        }

        try
        {
            _signal?.Dispose();
            _signal = null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Disposing the signal threw: {ex}");
        }

        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Releasing the mutex threw: {ex}");
        }
        finally
        {
            _mutex?.Dispose();
            _mutex = null;
        }
    }
}
