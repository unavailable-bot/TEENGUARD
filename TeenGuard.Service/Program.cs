using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TeenGuard.Service;

HostApplicationBuilder builder =
    Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<SetupDraftStore>();

builder.Services.AddHostedService<Worker>();

using IHost host = builder.Build();

await host.RunAsync();