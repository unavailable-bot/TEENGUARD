using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TeenGuard.Core.Contracts;

namespace TeenGuard.Service;

public sealed class ChildPipeWorker : BackgroundService
{
    private readonly ServiceRuleStore _store;

    private readonly ILogger<ChildPipeWorker> _logger;

    public ChildPipeWorker(
        ServiceRuleStore store,
        ILogger<ChildPipeWorker> logger)
    {
        _store = store;

        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                string? sid = _store.GetChildSid();

                if (sid is null)
                {
                    await Task.Delay(
                        2000,
                        stoppingToken);

                    continue;
                }

                using var pipe = CreatePipe(sid);

                using (var wait =
                    CancellationTokenSource
                        .CreateLinkedTokenSource(
                            stoppingToken))
                {
                    wait.CancelAfter(
                        TimeSpan.FromSeconds(5));

                    await pipe.WaitForConnectionAsync(
                        wait.Token);
                }

                using var timeout =
                    CancellationTokenSource
                        .CreateLinkedTokenSource(
                            stoppingToken);

                timeout.CancelAfter(
                    TimeSpan.FromSeconds(5));

                ServiceRequest request =
                    await PipeProtocol.ReadAsync<ServiceRequest>(
                        pipe,
                        timeout.Token);

                string? callerSid = null;

                pipe.RunAsClient(() =>
                {
                    using WindowsIdentity? identity =
                        WindowsIdentity.GetCurrent(true);

                    callerSid = identity?.User?.Value;
                });

                ServiceResponse response;

                if (callerSid is null)
                {
                    response = new ServiceResponse(
                        PipeProtocol.Version,
                        false,
                        "Не удалось подтвердить пользователя.",
                        true);
                }
                else
                {
                    response = _store.HandleChild(
                        callerSid,
                        request);
                }

                await PipeProtocol.WriteAsync(
                    pipe,
                    response,
                    timeout.Token);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                // Recreate the listener using current settings.
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "Child IPC error: {ErrorType}",
                    ex.GetType().Name);

                try
                {
                    await Task.Delay(
                        500,
                        stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private static NamedPipeServerStream CreatePipe(
        string childSid)
    {
        var serviceSid = new SecurityIdentifier(
            WellKnownSidType.LocalServiceSid,
            null);

        var networkSid = new SecurityIdentifier(
            WellKnownSidType.NetworkSid,
            null);

        var child = new SecurityIdentifier(childSid);

        var security = new PipeSecurity();

        security.SetAccessRuleProtection(
            true,
            false);

        security.SetOwner(serviceSid);

        security.AddAccessRule(
            new PipeAccessRule(
                networkSid,
                PipeAccessRights.FullControl,
                AccessControlType.Deny));

        security.AddAccessRule(
            new PipeAccessRule(
                serviceSid,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

        security.AddAccessRule(
            new PipeAccessRule(
                child,
                PipeAccessRights.ReadWrite |
                PipeAccessRights.ReadPermissions |
                PipeAccessRights.Synchronize,
                AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            PipeProtocol.InstalledChildPipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous |
                PipeOptions.FirstPipeInstance,
            inBufferSize: 4096,
            outBufferSize: 4096,
            pipeSecurity: security);
    }
}