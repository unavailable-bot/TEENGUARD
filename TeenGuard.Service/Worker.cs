using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using TeenGuard.Core.Contracts;

namespace TeenGuard.Service;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;

    private readonly SetupDraftStore _setupStore;

    private readonly ProfileService _profileService;

    private readonly ServiceRuleStore _ruleStore;

    public Worker(
        ILogger<Worker> logger,
        SetupDraftStore setupStore,
        ProfileService profileService,
        ServiceRuleStore ruleStore)
    {
        _logger = logger;

        _setupStore = setupStore;

        _profileService = profileService;

        _ruleStore = ruleStore;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "TEENGUARD development worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var pipe = CreateServerPipe();

                await pipe.WaitForConnectionAsync(
                    stoppingToken);

                using var timeout =
                    CancellationTokenSource
                        .CreateLinkedTokenSource(
                            stoppingToken);

                timeout.CancelAfter(
                    TimeSpan.FromSeconds(15));

                ServiceRequest request =
                    await PipeProtocol
                        .ReadAsync<ServiceRequest>(
                            pipe,
                            timeout.Token);

                ServiceResponse response =
                    await HandleRequestAsync(
                        request,
                        timeout.Token);

                await PipeProtocol.WriteAsync(
                    pipe,
                    response,
                    timeout.Token);
            }
            catch (OperationCanceledException)
                when (stoppingToken
                    .IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning(
                    "IPC request timed out.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "IPC request failed: {ErrorType}",
                    ex.GetType().Name);

                await Task.Delay(
                    250,
                    stoppingToken);
            }
        }

        _logger.LogInformation(
            "TEENGUARD development worker stopped.");
    }

    private async Task<ServiceResponse>
        HandleRequestAsync(
            ServiceRequest request,
            CancellationToken cancellationToken)
    {
        if (request.Version != PipeProtocol.Version)
        {
            return new ServiceResponse(
                PipeProtocol.Version,
                false,
                "Несовместимая версия протокола.",
                false);
        }

        try
        {
            SetupDraft? existing =
                await _setupStore.GetAsync(
                    cancellationToken);

            bool draftSaved = existing is not null;

            if (ServiceCommands.IsRuleCommand(request.Command))
            {
                return HandleRuleCommand(
                    request,
                    existing);
            }

            if (ProfileCommands.Contains(request.Command))
            {
                return _profileService.Handle(
                    request,
                    existing);
            }

            switch (request.Command)
            {
                case ServiceCommands.GetStatus:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Worker подключён.",
                        draftSaved);

                case ServiceCommands.SaveSetupDraft:

                    if (draftSaved)
                    {
                        return new ServiceResponse(
                            PipeProtocol.Version,
                            false,
                            "Черновик уже сохранён.",
                            true);
                    }

                    if (request.Draft is null)
                    {
                        return new ServiceResponse(
                            PipeProtocol.Version,
                            false,
                            "Отсутствуют данные настройки.",
                            false);
                    }

                    SetupDraft normalized;

                    try
                    {
                        normalized =
                            request.Draft.Normalize();
                    }
                    catch (ArgumentException ex)
                    {
                        return new ServiceResponse(
                            PipeProtocol.Version,
                            false,
                            ex.Message,
                            false);
                    }

                    bool saved =
                        await _setupStore.TrySaveAsync(
                            normalized,
                            cancellationToken);

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        saved,
                        saved
                            ? "Черновик сохранён."
                            : "Черновик уже существует.",
                        true);

                default:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        false,
                        "Неизвестная команда.",
                        draftSaved);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Configuration error: {ErrorType}",
                ex.GetType().Name);

            return new ServiceResponse(
                PipeProtocol.Version,
                false,
                "Не удалось прочитать или сохранить конфигурацию.",
                false);
        }
    }

    private ServiceResponse HandleRuleCommand(
    ServiceRequest request,
    SetupDraft? draft)
    {
        bool draftSaved = draft is not null;

        if (!WindowsServiceHelpers.IsWindowsService())
        {
            return new ServiceResponse(
                PipeProtocol.Version,
                false,
                "Установленная служба недоступна.",
                draftSaved);
        }

        ServiceResponse session = _profileService.Handle(
            new ServiceRequest(
                PipeProtocol.Version,
                ProfileCommands.GetSession,
                Profile: request.Profile),
            draft);

        bool authorized =
            session.Success &&
            session.Profile?.VerifiedProfile?.Role
                is ProfileRole.Owner or ProfileRole.Parent;

        if (!authorized)
        {
            return new ServiceResponse(
                PipeProtocol.Version,
                false,
                "Требуется родительская авторизация.",
                draftSaved);
        }

        try
        {
            switch (request.Command)
            {
                case ServiceCommands.ReadRules:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Правила загружены.",
                        draftSaved,
                        Rules: _ruleStore.ReadPage(
                            request.Offset));

                case ServiceCommands.SaveRule:

                    if (request.Rule is null)
                    {
                        return new ServiceResponse(
                            PipeProtocol.Version,
                            false,
                            "Правило не передано.",
                            draftSaved);
                    }

                    _ruleStore.Save(request.Rule);

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Правило сохранено.",
                        draftSaved);

                case ServiceCommands.RemoveRule:

                    if (string.IsNullOrWhiteSpace(
                            request.ApplicationPath))
                    {
                        return new ServiceResponse(
                            PipeProtocol.Version,
                            false,
                            "Путь приложения не задан.",
                            draftSaved);
                    }

                    _ruleStore.Remove(
                        request.ApplicationPath);

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Правило удалено.",
                        draftSaved);

                default:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        false,
                        "Неизвестная команда.",
                        draftSaved);
            }
        }
        catch (ArgumentException ex)
        {
            return new ServiceResponse(
                PipeProtocol.Version,
                false,
                ex.Message,
                draftSaved);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Rule storage operation failed.");

            return new ServiceResponse(
                PipeProtocol.Version,
                false,
                "Ошибка хранилища правил.",
                draftSaved);
        }
    }

    private static NamedPipeServerStream CreateServerPipe()
    {
        if (!WindowsServiceHelpers.IsWindowsService())
        {
            return new NamedPipeServerStream(
                PipeProtocol.PipeName,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous |
                PipeOptions.CurrentUserOnly);
        }

        var serviceSid = new SecurityIdentifier(
            WellKnownSidType.LocalServiceSid,
            null);

        var administratorsSid = new SecurityIdentifier(
            WellKnownSidType.BuiltinAdministratorsSid,
            null);

        var networkSid = new SecurityIdentifier(
            WellKnownSidType.NetworkSid,
            null);

        var security = new PipeSecurity();

        security.SetAccessRuleProtection(
            isProtected: true,
            preserveInheritance: false);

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
                administratorsSid,
                PipeAccessRights.ReadWrite |
                PipeAccessRights.ReadPermissions |
                PipeAccessRights.Synchronize,
                AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            PipeProtocol.InstalledAdminPipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 4096,
            outBufferSize: 4096,
            pipeSecurity: security);
    }
}