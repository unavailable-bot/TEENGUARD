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
                        draftSaved,
                        State: WindowsServiceHelpers.IsWindowsService()
                            ? _ruleStore.ReadState()
                            : null);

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

        ServiceResponse Fail(string message) =>
            new(
                PipeProtocol.Version,
                false,
                message,
                draftSaved);

        ServiceResponse Ok(string message) =>
            new(
                PipeProtocol.Version,
                true,
                message,
                draftSaved);

        if (!WindowsServiceHelpers.IsWindowsService())
        {
            return Fail(
                "Установленная служба недоступна.");
        }

        try
        {
            // Read-only operations on the existing
            // Windows-administrator-only channel.

            if (request.Command ==
                ServiceCommands.ReadViewRules)
            {
                return new ServiceResponse(
                    PipeProtocol.Version,
                    true,
                    "Каталог загружен.",
                    draftSaved,
                    Rules: _ruleStore.ReadPage(
                        request.Offset));
            }

            if (request.Command ==
                ServiceCommands.ReadStatistics)
            {
                return new ServiceResponse(
                    PipeProtocol.Version,
                    true,
                    "Статистика загружена.",
                    draftSaved,
                    History: _ruleStore.ReadHistory(
                        request.Offset,
                        statistics: true));
            }

            // Administrative operations require
            // a valid TEENGUARD parent session.

            ServiceResponse session =
                _profileService.Handle(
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
                return Fail(
                    "Требуется родительская авторизация.");
            }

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
                        return Fail("Правило не передано.");

                    _ruleStore.Save(request.Rule);

                    return Ok("Правило сохранено.");

                case ServiceCommands.RemoveRule:

                    if (string.IsNullOrWhiteSpace(
                            request.ApplicationPath))
                    {
                        return Fail(
                            "Путь приложения не задан.");
                    }

                    _ruleStore.Remove(
                        request.ApplicationPath);

                    return Ok("Правило удалено.");

                case ServiceCommands.ReadJournal:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Журнал загружен.",
                        draftSaved,
                        History: _ruleStore.ReadHistory(
                            request.Offset,
                            statistics: false));

                case ServiceCommands.ReadSettings:

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Настройки загружены.",
                        draftSaved,
                        Settings: _ruleStore.ReadSettings(),
                        State: _ruleStore.ReadState(),
                        BackupDirectories:
                            ServiceCatalogPaths.BackupDirectories);

                case ServiceCommands.SaveSettings:

                    if (request.Settings is null)
                        return Fail("Настройки не переданы.");

                    _ruleStore.SaveSettings(
                        request.Settings);

                    return Ok("Настройки сохранены.");

                case ServiceCommands.SetRestrictionsPaused:

                    if (request.RestrictionsPaused is not bool paused)
                    {
                        return Fail(
                            "Не указано состояние ограничений.");
                    }

                    _ruleStore.SetRestrictionsPaused(paused);

                    return new ServiceResponse(
                        PipeProtocol.Version,
                        true,
                        "Состояние ограничений сохранено.",
                        draftSaved,
                        State: _ruleStore.ReadState());

                default:

                    return Fail("Неизвестная команда.");
            }
        }
        catch (ArgumentException ex)
        {
            return Fail(ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Production storage operation failed.");

            return Fail(
                "Ошибка центрального хранилища.");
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