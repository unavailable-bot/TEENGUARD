using System.Security.Principal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using TeenGuard.Core.Persistence;
using TeenGuard.Service;

bool runningAsService =
    WindowsServiceHelpers.IsWindowsService();

bool adminLab = args.Contains(
    "--admin-lab",
    StringComparer.OrdinalIgnoreCase);

if (adminLab)
{
    using WindowsIdentity identity =
        WindowsIdentity.GetCurrent();

    if (!runningAsService ||
        identity.User?.IsWellKnown(
            WellKnownSidType.LocalServiceSid) != true)
    {
        throw new InvalidOperationException(
            "AdminLab должен работать как Windows Service " +
            "под учётной записью LocalService.");
    }

    StoragePaths.ConfigureInstalledAdminLab();
}

string[] hostArgs = args
    .Where(arg => !string.Equals(
        arg,
        "--admin-lab",
        StringComparison.OrdinalIgnoreCase))
    .ToArray();

HostApplicationBuilder builder =
    Host.CreateApplicationBuilder(hostArgs);

if (runningAsService)
{
    builder.Services.AddWindowsService(options =>
    {
        options.ServiceName = adminLab

            ? "TeenGuard.AdminLab"

            : "TeenGuard.Diagnostics";
    });

    builder.Logging.AddFilter<
        Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider>(
            null,
            LogLevel.Information);
}

if (runningAsService && !adminLab)
{
    builder.Services
        .AddHostedService<ServiceHealthWorker>();
}
else
{
    builder.Services
        .AddSingleton<SetupDraftStore>();

    builder.Services
        .AddSingleton<ProfileStore>();

    builder.Services
        .AddSingleton<ProfileService>();

    builder.Services
        .AddSingleton<ServiceRuleStore>();

    builder.Services
        .AddHostedService<Worker>();

    if (adminLab)
    {
        builder.Services
            .AddHostedService<ChildPipeWorker>();

        builder.Services
            .AddHostedService<CatalogMaintenanceWorker>();
    }
}

using IHost host = builder.Build();

await host.RunAsync();