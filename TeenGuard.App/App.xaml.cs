using System;
using System.Threading;
using System.Windows;

namespace TeenGuard.App;

public partial class App : Application
{
    private Mutex? _instanceMutex;

    private bool _ownsMutex;

    protected override void OnStartup(
        StartupEventArgs e)
    {
        _instanceMutex = new Mutex(
            initiallyOwned: false,
            name: @"Local\TeenGuard.App.SingleInstance");

        try
        {
            _ownsMutex =
                _instanceMutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            _ownsMutex = true;
        }

        if (!_ownsMutex)
        {
            MessageBox.Show(
                "TEENGUARD уже запущен.",
                "TEENGUARD",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            Shutdown();

            return;
        }

        base.OnStartup(e);
    }

    protected override void OnExit(
        ExitEventArgs e)
    {
        try
        {
            if (_ownsMutex)
            {
                _instanceMutex?.ReleaseMutex();

                _ownsMutex = false;
            }
        }
        finally
        {
            _instanceMutex?.Dispose();

            _instanceMutex = null;

            base.OnExit(e);
        }
    }
}