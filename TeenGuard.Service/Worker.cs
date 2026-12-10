using System.IO.Pipes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TeenGuard.Core.Contracts;

namespace TeenGuard.Service;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;

    private readonly SetupDraftStore _setupStore;

    private readonly ProfileService _profileService;

    public Worker(
    ILogger<Worker> logger,
    SetupDraftStore setupStore,
    ProfileService profileService)
    {
        _logger = logger;

        _setupStore = setupStore;

        _profileService = profileService;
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
                using var pipe =
                    new NamedPipeServerStream(
                        PipeProtocol.PipeName,
                        PipeDirection.InOut,
                        maxNumberOfServerInstances: 1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous |
                        PipeOptions.CurrentUserOnly);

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
}