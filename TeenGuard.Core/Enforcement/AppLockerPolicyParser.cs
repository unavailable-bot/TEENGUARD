using System.Xml;
using System.Xml.Linq;

namespace TeenGuard.Core.Enforcement;

public enum AppLockerPolicyState
{
    NotConfigured = 0,

    AuditOnly = 1,

    EnforcedPolicy = 2,

    Unknown = 3
}

public sealed record AppLockerPolicySummary(
    AppLockerPolicyState State,
    string RawMode,
    int RuleCount)
{
    public string StatusCode =>
        State switch
        {
            AppLockerPolicyState.NotConfigured =>
                "NOT_CONFIGURED",

            AppLockerPolicyState.AuditOnly =>
                "AUDIT_ONLY",

            AppLockerPolicyState.EnforcedPolicy =>
                "ENFORCED_POLICY",

            _ => "UNKNOWN"
        };
}

public static class AppLockerPolicyParser
{
    public static AppLockerPolicySummary Parse(
        string xml)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xml);

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,

            XmlResolver = null,

            MaxCharactersInDocument =
                8 * 1024 * 1024
        };

        using var input =
            new StringReader(xml);

        using var reader =
            XmlReader.Create(input, settings);

        XDocument document =
            XDocument.Load(reader);

        XElement? root = document.Root;

        if (root?.Name != "AppLockerPolicy")
        {
            throw new InvalidDataException(
                "Некорректный документ AppLocker.");
        }

        XElement[] collections = root
            .Elements("RuleCollection")
            .Where(x =>
                string.Equals(
                    (string?)x.Attribute("Type"),
                    "Exe",
                    StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (collections.Length == 0)
        {
            return new AppLockerPolicySummary(
                AppLockerPolicyState.NotConfigured,
                "Absent",
                0);
        }

        if (collections.Length > 1)
        {
            throw new InvalidDataException(
                "Обнаружено несколько EXE-коллекций.");
        }

        XElement collection = collections[0];

        string mode =
            (string?)collection.Attribute(
                "EnforcementMode")
            ?? "Unknown";

        int ruleCount = collection.Elements()
            .Count(x =>
                x.Name == "FilePathRule" ||
                x.Name == "FileHashRule" ||
                x.Name == "FilePublisherRule");

        bool knownMode =
            mode is "AuditOnly"
                or "Enabled"
                or "NotConfigured";

        AppLockerPolicyState state;

        if (!knownMode)
        {
            state = AppLockerPolicyState.Unknown;
        }
        else if (ruleCount == 0)
        {
            state = AppLockerPolicyState.NotConfigured;
        }
        else
        {
            state = mode switch
            {
                "AuditOnly" =>
                    AppLockerPolicyState.AuditOnly,

                "Enabled" or "NotConfigured" =>
                    AppLockerPolicyState.EnforcedPolicy,

                _ =>
                    AppLockerPolicyState.Unknown
            };
        }

        return new AppLockerPolicySummary(
            state,
            mode,
            ruleCount);
    }
}