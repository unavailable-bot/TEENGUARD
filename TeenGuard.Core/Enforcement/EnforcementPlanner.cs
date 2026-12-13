using TeenGuard.Core.Persistence;
using TeenGuard.Core.Rules;

namespace TeenGuard.Core.Enforcement;

public static class EnforcementPlanner
{
    public static EnforcementPreview Build(
        IReadOnlyList<StoredApplication> applications,
        DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(applications);

        DateOnly today =
            DateOnly.FromDateTime(localNow);

        TimeOnly localTime =
            TimeOnly.FromDateTime(localNow);

        var items =
            new List<EnforcementPlanItem>();

        var paths =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        foreach (StoredApplication app in applications)
        {
            // ==================== VALIDATION ====================

            if (app is null)
            {
                return Failure(
                    localNow,
                    "Обнаружена пустая запись приложения.");
            }

            if (string.IsNullOrWhiteSpace(app.FilePath) ||
                string.IsNullOrWhiteSpace(app.Name))
            {
                return Failure(
                    localNow,
                    "Отсутствует путь или название приложения.");
            }

            if (!app.FilePath.EndsWith(
                    ".exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                return Failure(
                    localNow,
                    "Неподдерживаемый тип файла.");
            }

            if (!paths.Add(app.FilePath))
            {
                return Failure(
                    localNow,
                    "Обнаружен дублирующийся путь.");
            }

            if (app.UsageDay != today)
            {
                return Failure(
                    localNow,
                    "Дневные счётчики требуют обновления.");
            }

            if (app.LimitMinutes is < 1 or > 1440 ||
                app.UsedTicks < 0)
            {
                return Failure(
                    localNow,
                    "Некорректный лимит или счётчик времени.");
            }

            if (app.BlockStart.HasValue !=
                app.BlockEnd.HasValue)
            {
                return Failure(
                    localNow,
                    "Расписание заполнено не полностью.");
            }

            DailyBlockWindow? blockWindow = null;

            if (app.BlockStart is TimeOnly start &&
                app.BlockEnd is TimeOnly end)
            {
                if (start == end)
                {
                    return Failure(
                        localNow,
                        "Начало и конец расписания совпадают.");
                }

                blockWindow =
                    new DailyBlockWindow(start, end);
            }

            // ==================== RULE EVALUATION ====================

            var rule = new AppRule(
                IsEnabled: app.ControlEnabled,

                IsManuallyBlocked:
                    app.ManualBlocked,

                DailyLimit:
                    TimeSpan.FromMinutes(app.LimitMinutes),

                BlockWindow:
                    blockWindow);

            RuleDecision decision =
                RuleEngine.Evaluate(
                    rule,
                    TimeSpan.FromTicks(app.UsedTicks),
                    localTime);

            EnforcementIntent intent =
                decision.IsBlocked

                    ? EnforcementIntent.WouldRestrictLaunch

                    : EnforcementIntent.NoRestriction;

            items.Add(
                new EnforcementPlanItem(
                    app.FilePath,
                    app.Name,
                    decision.Reason,
                    decision.RemainingTime,
                    intent));
        }

        return new EnforcementPreview(
            EvaluatedAt: localNow,
            IsReady: true,
            Items: items.ToArray());
    }

    private static EnforcementPreview Failure(
        DateTime localNow,
        string message)
    {
        return new EnforcementPreview(
            EvaluatedAt: localNow,
            IsReady: false,
            Items: [],
            Error: message);
    }
}