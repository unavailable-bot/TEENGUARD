using System;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using TeenGuard.App.Services;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App;

public partial class App : Application
{
    private Mutex? _instanceMutex;

    private bool _ownsMutex;

    protected override void OnStartup(
        StartupEventArgs e)
    {
        if (ServiceClient.IsInstalledAdminLab)
        {
            using WindowsIdentity identity =
                WindowsIdentity.GetCurrent();

            var principal = new WindowsPrincipal(identity);

            if (!principal.IsInRole(
                    WindowsBuiltInRole.Administrator))
            {
                MessageBox.Show(
                    "Для административного лабораторного режима " +
                    "необходимы права администратора Windows.",
                    "TEENGUARD",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                Shutdown();

                return;
            }

            StoragePaths.ConfigureInstalledAdminLab();
        }

        _instanceMutex = new Mutex(
            initiallyOwned: false,
            name: ServiceClient.IsInstalledAdminLab

                ? @"Local\TeenGuard.App.AdminLab.SingleInstance"

                : ServiceClient.IsInstalledChild

                    ? @"Local\TeenGuard.App.Child.SingleInstance"

                    : @"Local\TeenGuard.App.SingleInstance");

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

        MouseWheelRouting.Register();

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