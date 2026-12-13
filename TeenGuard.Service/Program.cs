using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using TeenGuard.Service;

bool runningAsService =
    WindowsServiceHelpers.IsWindowsService();

HostApplicationBuilder builder =
    Host.CreateApplicationBuilder(args);

if (runningAsService)
{
    builder.Services.AddWindowsService(options =>
    {
        options.ServiceName = "TeenGuard.Diagnostics";
    });

    builder.Logging.AddFilter<
        Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider>(
            null,
            LogLevel.Information);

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
        .AddHostedService<Worker>();
}

using IHost host = builder.Build();

await host.RunAsync();