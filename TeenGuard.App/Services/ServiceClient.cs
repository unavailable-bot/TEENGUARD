using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using TeenGuard.Core.Contracts;
using TeenGuard.Core.Persistence;

namespace TeenGuard.App.Services;

public sealed class ServiceClient
{
    public static bool IsInstalledAdminLab =>
    Environment.GetCommandLineArgs().Contains(
        "--installed-admin",
        StringComparer.OrdinalIgnoreCase);

    public Task<ServiceResponse> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new ServiceRequest(
                PipeProtocol.Version,
                ServiceCommands.GetStatus),
            cancellationToken);
    }

    public Task<ServiceResponse> SaveSetupDraftAsync(
        SetupDraft draft,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new ServiceRequest(
                PipeProtocol.Version,
                ServiceCommands.SaveSetupDraft,
                draft),
            cancellationToken);
    }

    public Task<ServiceResponse> SendProfileAsync(
    string command,
    ProfileRequest? profile = null,
    CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new ServiceRequest(
                PipeProtocol.Version,
                command,
                Profile: profile),
            cancellationToken);
    }

    private static async Task<ServiceResponse>
        SendAsync(
            ServiceRequest request,
            CancellationToken cancellationToken)
    {
        using var timeout =
            CancellationTokenSource
                .CreateLinkedTokenSource(
                    cancellationToken);

        timeout.CancelAfter(15000);

        using var pipe = CreateClientPipe();

        await pipe.ConnectAsync(
            2500,
            timeout.Token)
            .ConfigureAwait(false);

        VerifyServerOwner(pipe);

        await PipeProtocol.WriteAsync(
            pipe,
            request,
            timeout.Token);

        ServiceResponse response =
            await PipeProtocol
                .ReadAsync<ServiceResponse>(
                    pipe,
                    timeout.Token);

        if (response.Version !=
            PipeProtocol.Version)
        {
            throw new InvalidDataException(
                "Несовместимая версия протокола.");
        }

        return response;
    }

    private static NamedPipeClientStream CreateClientPipe()
    {
        if (!IsInstalledAdminLab)
        {
            return new NamedPipeClientStream(
                ".",
                PipeProtocol.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous |
                PipeOptions.CurrentUserOnly);
        }

        return new NamedPipeClientStream(
            ".",
            PipeProtocol.InstalledAdminPipeName,
            PipeAccessRights.ReadWrite |
            PipeAccessRights.ReadPermissions |
            PipeAccessRights.Synchronize,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification,
            HandleInheritability.None);
    }

    private static void VerifyServerOwner(
        NamedPipeClientStream pipe)
    {
        if (!IsInstalledAdminLab)
            return;

        var expectedOwner = new SecurityIdentifier(
            WellKnownSidType.LocalServiceSid,
            null);

        var actualOwner = pipe
            .GetAccessControl()
            .GetOwner(typeof(SecurityIdentifier))
            as SecurityIdentifier;

        if (actualOwner is null ||
            !expectedOwner.Equals(actualOwner))
        {
            throw new UnauthorizedAccessException(
                "Не удалось подтвердить владельца IPC.");
        }
    }

    public Task<ServiceResponse> ReadRulesAsync(
    string sessionToken,
    int offset,
    CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new ServiceRequest(
                PipeProtocol.Version,
                ServiceCommands.ReadRules,
                Profile: new ProfileRequest(
                    SessionToken: sessionToken),
                Offset: offset),
            cancellationToken);
    }

    public Task<ServiceResponse> SaveRuleAsync(
        string sessionToken,
        ManagedApplicationRule rule,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new ServiceRequest(
                PipeProtocol.Version,
                ServiceCommands.SaveRule,
                Profile: new ProfileRequest(
                    SessionToken: sessionToken),
                Rule: rule),
            cancellationToken);
    }

    public Task<ServiceResponse> RemoveRuleAsync(
        string sessionToken,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            new ServiceRequest(
                PipeProtocol.Version,
                ServiceCommands.RemoveRule,
                Profile: new ProfileRequest(
                    SessionToken: sessionToken),
                ApplicationPath: filePath),
            cancellationToken);
    }
}